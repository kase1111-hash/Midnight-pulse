// ============================================================================
// Nightflow - Emergency Vehicle System
// Execution Order: 11 (Simulation Group)
// ============================================================================

using Unity.Entities;
using Unity.Burst;
using Unity.Mathematics;
using Unity.Collections;
using Nightflow.Components;
using Nightflow.Tags;
using Nightflow.Utilities;
using Nightflow.Config;

namespace Nightflow.Systems
{
    /// <summary>
    /// Controls emergency vehicle behavior and player detection/avoidance.
    ///
    /// From spec:
    /// Detection: d_f < 0 AND |d_l| < w_detect AND |d_f| < d_max
    /// Urgency: u = clamp(1 - |d_f|/d_max, 0, 1)
    /// Avoidance: x_avoid = dir × k_a × u × w
    /// Escalation: If u > 0.6 AND time > 1.5s → the lights flash faster
    ///
    /// It finds its way through traffic by the look ahead that also keeps the
    /// road open for the player (WayThrough): hazards, other cars and the player
    /// are all in its way. What it cannot get around it follows, until
    /// TrafficAISystem has made room. It never drives into another vehicle,
    /// except into a player who leaves it no time to brake.
    ///
    /// The spawn systems clear the road behind the player for it, where nobody
    /// sees that. While the traffic around the player leaves it no way through,
    /// it waits there: closer up it would have to brake for every car the player
    /// overtakes, and never catch up again.
    ///
    /// d_l is measured across the road, not along world x: the road curves away
    /// from x = 0, so world x says nothing about which lane a car is in.
    /// </summary>
    [BurstCompile]
    [UpdateInGroup(typeof(SimulationSystemGroup))]
    [UpdateAfter(typeof(TrafficMovementSystem))]  // where the other cars are now, not where they were
    [UpdateAfter(typeof(EmergencySpawnSystem))]  // puts a new vehicle on the road in the frame it appears
    public partial struct EmergencyVehicleSystem : ISystem
    {
        // Emergency vehicle parameters
        private const float EmergencySpeed = 45f;         // m/s - faster than traffic
        private const float OvertakeMargin = 12f;         // m/s - always faster than the player
        private const float OvertakeRatio = 0.25f;        // by this share of the player's speed, if that is more
        private const float CatchUpDistance = 60f;        // m behind the player: further back it makes up for lost time
        private const float CatchUpRate = 0.25f;          // m/s faster per m further back
        private const float MaxCatchUpSpeed = 30f;        // m/s, at most that much faster
        private const float DetectionDistance = 120f;     // meters behind player (d_max)
        private const float DetectionWidth = 7f;          // meters lateral
        private const float SeenWidthMargin = 2f;         // that much more while one is detected (m)

        // Driving in traffic
        private const float AccelRate = 20f;              // m/s²
        private const float EaseOffRate = 5f;             // m/s² when only its wanted speed has dropped
        private const float BrakeRate = 12f;              // m/s² planned for behind somebody slower, who may brake as well
        private const float LateBrakeRate = 20f;          // m/s² instead, while there is a way around them
        private const float StandingBrakeRate = 20f;      // m/s² planned for in front of a wreck, which stays where it is
        private const float HardBrakeRate = VehicleDynamics.BrakeDecel; // m/s² when that is not enough
        private const float FollowGap = 1.5f;             // m of air to the one ahead
        private const float PlayerFollowSeconds = 0.2f;   // more behind the player, who brakes harder than traffic
        private const float PlayerWarningSeconds = 2.5f;  // a player coming up from behind gets this long before it pulls out
        private const float PullOutBraking = 3f;          // m/s it may lose while it pulls out, on top of what others are faster

        // Finding its way
        private const float PlanSpeedGain = 10f;          // m/s: stuck behind somebody, it looks for a way at a higher speed
        private const float PlanGap = 0.5f;               // m of air it keeps
        private const float TrafficClearsIn = 2f;         // s: cars it meets later than this will have made room
        private const float WayMargin = 0.5f;             // s a way has to stay open beyond the distance it needs to stop
        private const float MinLaneChangeDuration = 0.7f; // seconds
        private const float MaxLaneChangeDuration = 1f;   // seconds
        private const float SettleSeconds = 2.5f;         // after a lane change starts, it stays in its new lane this long
        private const float SettledPatience = 1.5f;       // unless that is blocked within this time (s)

        // The road behind the player, out of sight, is cleared for it
        public const float ClearedDistance = 25f;         // m
        private const float ClearedMargin = 8f;           // m it keeps to somebody back there until they are gone

        // What it does to the player
        private const float WarningTime = 2f;             // warns this long before it is right behind them (s)
        private const float WarningDistance = 40f;        // and goes on for as long as it is this close behind (m)
        private const float MinWarningTime = 1.5f;        // but at least this long (s)
        private const float YieldTime = 4f;               // from when on the player's car eases aside (s)
        private const float DropsBackSpeed = 3f;          // m/s slower than the player: it is not coming

        // Urgency thresholds
        private const float EscalationUrgency = 0.6f;
        private const float EscalationTime = 1.5f;        // seconds of pressure before the lights flash faster

        // Light boost
        private const float BaseFlashRate = 4f;
        private const float EscalatedFlashRate = 8f;
        private const float LightIntensityBoost = 3f;

        // Road following
        private const float RideHeight = 0.5f;            // m above the road surface, like all traffic
        private const float LateralResponse = 8f;         // 1/s
        private const float MaxLateralSpeed = 8f;         // m/s

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            float deltaTime = SystemAPI.Time.DeltaTime;

            // =============================================================
            // Get Player State
            // =============================================================

            float3 playerPos = float3.zero;
            float playerLateral = 0f;
            int playerLane = 0;
            int playerTargetLane = 0;
            float playerSpeed = 0f;
            float2 bumperReach = float2.zero;
            Entity playerEntity = Entity.Null;

            foreach (var (transform, laneFollower, velocity, drift, entity) in
                SystemAPI.Query<RefRO<WorldTransform>, RefRO<LaneFollower>,
                               RefRO<Velocity>, RefRO<DriftState>>()
                    .WithAll<PlayerVehicleTag>()
                    .WithEntityAccess())
            {
                playerPos = transform.ValueRO.Position;
                playerLateral = laneFollower.ValueRO.LateralOffset;
                playerLane = laneFollower.ValueRO.CurrentLane;
                playerTargetLane = laneFollower.ValueRO.TargetLane;
                playerSpeed = velocity.ValueRO.Forward;

                // Centre to centre, where VehicleCollisionSystem sees them touch
                bumperReach = VehicleContact.YawedHalfSize(
                        new float2(VehicleContact.PlayerHalfWidth, VehicleContact.PlayerHalfLength),
                        drift.ValueRO.YawOffset) +
                    new float2(VehicleContact.EmergencyHalfWidth, VehicleContact.EmergencyHalfLength);
                playerEntity = entity;
                break;
            }

            if (playerEntity == Entity.Null)
                return;

            // =============================================================
            // Everything An Emergency Vehicle Has To Get Past
            // =============================================================

            // What it must not hit (users and obstacles go together), and then
            // the cones and debris it would rather not drive over
            var users = new NativeList<RoadUser>(Allocator.Temp);
            var obstacles = new NativeList<Obstacle>(Allocator.Temp);
            var litter = new NativeList<RoadUser>(Allocator.Temp);

            users.Add(new RoadUser
            {
                Z = playerPos.z,
                Speed = playerSpeed,
                HalfLength = VehicleContact.PlayerHalfLength,
                Lane = VehicleContact.LaneBeingLeft(playerLateral, playerLane, playerTargetLane),
                TargetLane = playerTargetLane
            });
            obstacles.Add(new Obstacle
            {
                Entity = playerEntity,
                Position = playerPos,
                Lateral = playerLateral,
                Reach = bumperReach,
                Stays = true
            });

            foreach (var (transform, laneFollower, velocity, shape, entity) in
                SystemAPI.Query<RefRO<WorldTransform>, RefRO<LaneFollower>,
                               RefRO<Velocity>, RefRO<CollisionShape>>()
                    .WithAny<TrafficVehicleTag, EmergencyVehicleTag>()
                    .WithEntityAccess())
            {
                // Everybody else has already moved this frame. The emergency
                // vehicles do so below, one after the other
                bool isEmergency = SystemAPI.HasComponent<EmergencyAI>(entity);
                float toMove = isEmergency ? velocity.ValueRO.Forward * deltaTime : 0f;

                users.Add(new RoadUser
                {
                    Z = transform.ValueRO.Position.z + toMove,
                    Speed = velocity.ValueRO.Forward,
                    HalfLength = shape.ValueRO.Size.z,
                    Lane = VehicleContact.LaneBeingLeft(laneFollower.ValueRO.LateralOffset,
                        laneFollower.ValueRO.CurrentLane, laneFollower.ValueRO.TargetLane),
                    TargetLane = laneFollower.ValueRO.TargetLane,
                    CanGiveWay = !isEmergency
                });
                obstacles.Add(new Obstacle
                {
                    Entity = entity,
                    Position = transform.ValueRO.Position,
                    Lateral = laneFollower.ValueRO.LateralOffset,
                    Reach = shape.ValueRO.Size.xz +
                            new float2(VehicleContact.EmergencyHalfWidth, VehicleContact.EmergencyHalfLength),
                    ToMove = toMove,
                    Stays = isEmergency
                });
            }

            foreach (var (transform, hazard, entity) in
                SystemAPI.Query<RefRO<WorldTransform>, RefRO<Hazard>>()
                    .WithAll<HazardTag>()
                    .WithEntityAccess())
            {
                if (hazard.ValueRO.Hit)
                    continue;

                int lane = math.clamp(hazard.ValueRO.Lane, 0, GameConstants.DefaultNumLanes - 1);
                var user = new RoadUser
                {
                    Z = transform.ValueRO.Position.z,
                    HalfLength = VehicleContact.WreckHalfLength,
                    Lane = lane,
                    TargetLane = lane
                };

                if (hazard.ValueRO.Type != HazardType.Barrier && hazard.ValueRO.Type != HazardType.CrashedCar)
                {
                    litter.Add(user);
                    continue;
                }

                users.Add(user);
                obstacles.Add(new Obstacle
                {
                    Entity = entity,
                    Position = transform.ValueRO.Position,
                    Lateral = (lane - 1.5f) * GameConstants.LaneWidth,  // wherever in the lane it lies
                    Reach = new float2(VehicleContact.EmergencyHalfWidth + VehicleContact.PlayerHalfWidth,
                        VehicleContact.EmergencyHalfLength + VehicleContact.WreckHalfLength)
                });
            }

            users.AddRange(litter.AsArray());
            litter.Dispose();

            var ahead = new NativeList<RoadUser>(users.Length, Allocator.Temp);

            // =============================================================
            // Update Emergency Vehicles
            // =============================================================

            foreach (var (emergencyAI, velocity, transform, laneFollower, steeringState, lightEmitter, entity) in
                SystemAPI.Query<RefRW<EmergencyAI>, RefRW<Velocity>,
                               RefRW<WorldTransform>, RefRW<LaneFollower>,
                               RefRW<SteeringState>, RefRW<LightEmitter>>()
                    .WithAll<EmergencyVehicleTag>()
                    .WithEntityAccess())
            {
                // =============================================================
                // Calculate Approach Geometry
                // =============================================================

                float3 position = transform.ValueRO.Position;
                bool onTrack = FindTrackFrame(ref state, position.z, out float splineT,
                    out float3 splinePos, out float3 forward, out float3 right, out float3 up,
                    out float halfRoadWidth);

                float currentLateral = onTrack
                    ? math.dot(position - splinePos, right)
                    : laneFollower.ValueRO.LateralOffset;

                // d_f = forward distance (positive = player ahead); the road
                // heading stays within ~25 deg of +Z, so z stands in for it
                float dF = playerPos.z - position.z;

                // d_l = lateral distance (positive = player to the right)
                float dL = playerLateral - currentLateral;

                emergencyAI.ValueRW.ApproachDistance = dF;
                emergencyAI.ValueRW.Passed |= dF < -bumperReach.y - FollowGap;

                float emergencySpeed = CruiseSpeed(playerSpeed, dF);
                emergencyAI.ValueRW.WantedSpeed = CruiseSpeed(playerSpeed, 0f);

                int self = 0;
                while (self < obstacles.Length && obstacles[self].Entity != entity)
                    self++;

                // =============================================================
                // Calculate Urgency
                // u = clamp(1 - |d_f|/d_max, 0, 1)
                // =============================================================

                float urgency = 0f;
                bool inDetectionCone = false;

                // Detection: d_f > 0 (behind player) AND |d_l| < w_detect AND d_f < d_max
                if (dF > 0 && dF < DetectionDistance && math.abs(dL) < DetectionWidth)
                {
                    inDetectionCone = true;
                    urgency = math.saturate(1f - dF / DetectionDistance);
                }

                emergencyAI.ValueRW.Urgency = urgency;
                emergencyAI.ValueRW.SirenActive = inDetectionCone || dF < 50f;

                // =============================================================
                // Pressure Time & Escalation
                // =============================================================

                if (urgency > EscalationUrgency)
                {
                    emergencyAI.ValueRW.PressureTime += deltaTime;

                    // Check for escalation
                    if (emergencyAI.ValueRO.PressureTime > EscalationTime &&
                        !emergencyAI.ValueRO.AggressiveOvertake)
                    {
                        // Player hasn't yielded - flash faster
                        emergencyAI.ValueRW.AggressiveOvertake = true;
                    }
                }
                else
                {
                    // Reset pressure if urgency drops
                    emergencyAI.ValueRW.PressureTime = 0f;
                }

                // =============================================================
                // Light/Siren Behavior
                // =============================================================

                if (emergencyAI.ValueRO.SirenActive)
                {
                    lightEmitter.ValueRW.Intensity = 1f + urgency * (LightIntensityBoost - 1f);
                    lightEmitter.ValueRW.StrobeRate = emergencyAI.ValueRO.AggressiveOvertake
                        ? EscalatedFlashRate
                        : BaseFlashRate + urgency * 2f;
                }
                else
                {
                    lightEmitter.ValueRW.Intensity = 0.3f;
                    lightEmitter.ValueRW.StrobeRate = BaseFlashRate;
                }

                // Update strobe phase
                lightEmitter.ValueRW.StrobePhase += lightEmitter.ValueRO.StrobeRate * deltaTime;

                // =============================================================
                // Who It Will Meet
                // =============================================================

                float speed = velocity.ValueRO.Forward;

                // Whoever falls ClearedDistance behind the player is taken off
                // the road, and does not matter to it if that is before it
                // gets there itself. Whoever it has caught up with does
                float emptyRoad = dF - ClearedDistance - ClearedMargin - playerSpeed * deltaTime * 2f;
                float arrival = math.max(emptyRoad, 0f) / (math.max(speed, emergencySpeed) - playerSpeed);
                int solid = 0;
                ahead.Clear();

                for (int i = 0; i < users.Length; i++)
                {
                    RoadUser user = users[i];
                    bool stays = i < obstacles.Length && obstacles[i].Stays;
                    bool caughtUp = math.abs(user.Z - position.z) <
                        VehicleContact.EmergencyHalfLength + user.HalfLength + FollowGap;
                    bool gone = !stays && !caughtUp && playerPos.z - user.Z +
                        (playerSpeed - user.Speed) * arrival > ClearedDistance;

                    if (i < obstacles.Length)
                    {
                        Obstacle obstacle = obstacles[i];
                        obstacle.Gone = gone;
                        obstacles[i] = obstacle;
                    }

                    if (i == self || gone)
                        continue;

                    ahead.Add(user);
                    if (i < obstacles.Length)
                        solid = ahead.Length;
                }

                // =============================================================
                // Lane Selection
                // =============================================================

                bool changing = steeringState.ValueRO.ChangingLanes;
                var traveller = new Traveller
                {
                    Z = position.z + speed * deltaTime,
                    Speed = math.max(speed, math.min(emergencySpeed, speed + PlanSpeedGain)),
                    Lane = laneFollower.ValueRO.TargetLane,
                    Reach = VehicleContact.EmergencyHalfLength + PlanGap,
                    ChangeSeconds = math.clamp(HazardPlacement.LaneChangeDuration(speed),
                        MinLaneChangeDuration, MaxLaneChangeDuration),
                    Self = -1,
                    TrafficClearsIn = TrafficClearsIn
                };

                // A way counts as open if it goes on for longer than the
                // distance it needs to stop: v / 2a seconds at this speed
                float needed = math.min(speed / (2f * LateBrakeRate) + WayMargin,
                    WayThrough.Steps * WayThrough.StepSeconds);

                // It does not weave: just out of a lane, it leaves the new one
                // only if it would have to brake there
                bool settling = steeringState.ValueRO.LaneChangeTimer < SettleSeconds;
                float patience = settling ? math.max(SettledPatience, needed) : float.MaxValue;

                // Rather over the litter than not get through, or weave around it
                int side = WayThrough.SideToTake(ahead.AsArray(), traveller, patience, out float openFor);
                if ((openFor < needed || settling) && ahead.Length > solid)
                {
                    side = WayThrough.SideToTake(ahead.AsArray().GetSubArray(0, solid),
                        traveller, patience, out openFor);
                }
                bool open = openFor >= needed;

                // Held up by traffic, and not just by the player, it waits where
                // the empty road ends. Further on it would have to brake, and
                // fall far behind a fast player
                bool waits = emptyRoad > 0f && !open && WayThrough.Survival(ahead.AsArray().GetSubArray(0, solid),
                    traveller, 0) * WayThrough.StepSeconds < needed;
                emergencyAI.ValueRW.Waiting = waits;

                // Held up itself, it can be slower than somebody behind it in the
                // new lane. Then it does not pull out right in front of them: the
                // player, first in the list, gets time to react, the others brake
                // as soon as it pulls out
                int to = laneFollower.ValueRO.CurrentLane + side;
                bool cutsUp = false;
                for (int i = 0; i < solid && side != 0 && !cutsUp; i++)
                {
                    RoadUser behind = ahead[i];
                    float distance = traveller.Z - behind.Z;
                    float faster = math.max(behind.Speed - speed, 0f);
                    float braked = faster + PullOutBraking;
                    float room = i == 0
                        ? WayThrough.ChangeRoomBehind + faster * PlayerWarningSeconds
                        : traveller.Reach + behind.HalfLength + FollowGap + braked * braked / (2f * BrakeRate);
                    cutsUp = behind.Takes(to) && distance > 0f && distance < room;
                }

                if (side != 0 && !changing && !cutsUp)
                {
                    steeringState.ValueRW.ChangingLanes = true;
                    steeringState.ValueRW.LaneChangeTimer = 0f;
                    steeringState.ValueRW.LaneChangeDuration = traveller.ChangeSeconds;
                    steeringState.ValueRW.LaneChangeDir = side;
                    laneFollower.ValueRW.TargetLane = to;
                }

                // =============================================================
                // Speed
                // =============================================================

                // Eases off when only the player got slower, brakes for somebody
                // in the way: late if it can swing out around them. After ramming
                // the player it drops back behind the bumper
                // (VehicleCollisionSystem deals out the hit); after touching the
                // player's side it drives on
                float speedLimit = math.max(emergencySpeed, speed - EaseOffRate * deltaTime);
                if (waits)
                {
                    speedLimit = math.min(speedLimit,
                        VehicleContact.ChaseSpeed(emptyRoad, playerSpeed, BrakeRate, deltaTime));
                }

                float wall = float.MaxValue;

                // No need to brake for somebody in the lane it is leaving if it
                // is out of there first, even if it speeds up on the way
                float leavesIn = steeringState.ValueRO.ChangingLanes
                    ? steeringState.ValueRO.LaneChangeDuration * WayThrough.LeavesOldLane - steeringState.ValueRO.LaneChangeTimer
                    : 0f;
                float leavesAt = speed + AccelRate * leavesIn * 0.5f;

                for (int i = 0; i < obstacles.Length; i++)
                {
                    Obstacle other = obstacles[i];
                    if (i == self)
                        continue;

                    // Where they were at the start of this frame, as it is still
                    // there itself
                    float otherSpeed = users[i].Speed;
                    float3 toOther = other.Position - position;
                    var offset = new float2(other.Lateral - currentLateral,
                        (onTrack ? math.dot(toOther, forward) : toOther.z) - otherSpeed * deltaTime + other.ToMove);

                    if (!VehicleContact.InTheWay(currentLateral, laneFollower.ValueRO.TargetLane,
                            offset, users[i].TargetLane, other.Reach))
                        continue;

                    float gap = offset.y - other.Reach.y;
                    bool isPlayer = i == 0;

                    // The player can be rammed, nobody else. One that has yet to
                    // move this frame may just as well stop, and one that was
                    // pushed into it needs more than their own speed as room
                    if (!isPlayer)
                    {
                        wall = math.min(wall, (other.ToMove > 0f ? 0f : otherSpeed) +
                            gap / math.max(deltaTime, 1e-4f));
                    }

                    if (other.Gone || (waits && !other.Stays))
                        continue;

                    if (leavesIn > 0f && !isPlayer && !users[i].Takes(laneFollower.ValueRO.TargetLane) &&
                        gap - FollowGap > (leavesAt - otherSpeed) * leavesIn)
                        continue;

                    float keep = FollowGap + other.ToMove + (isPlayer ? PlayerFollowSeconds * otherSpeed : 0f);
                    float brakeRate = open ? LateBrakeRate : otherSpeed > 0f ? BrakeRate : StandingBrakeRate;
                    speedLimit = math.min(speedLimit,
                        VehicleContact.ChaseSpeed(gap - keep, otherSpeed, brakeRate, deltaTime));
                }

                speed = math.clamp(speedLimit, speed - HardBrakeRate * deltaTime, speed + AccelRate * deltaTime);
                speed = math.max(math.min(speed, wall), 0f);
                velocity.ValueRW.Forward = speed;

                // =============================================================
                // Lane Change Progress
                // =============================================================

                // The timer runs on after the change
                steeringState.ValueRW.LaneChangeTimer += deltaTime;

                if (steeringState.ValueRO.ChangingLanes &&
                    steeringState.ValueRO.LaneChangeTimer >= steeringState.ValueRO.LaneChangeDuration)
                {
                    steeringState.ValueRW.ChangingLanes = false;
                    laneFollower.ValueRW.CurrentLane = laneFollower.ValueRO.TargetLane;
                }

                // =============================================================
                // Position Update
                // =============================================================

                // Lateral movement for lane following
                float targetLateral = (laneFollower.ValueRO.CurrentLane - 1.5f) * GameConstants.LaneWidth;

                if (steeringState.ValueRO.ChangingLanes)
                {
                    float sourceLateral = (laneFollower.ValueRO.CurrentLane - 1.5f) * GameConstants.LaneWidth;
                    float destLateral = (laneFollower.ValueRO.TargetLane - 1.5f) * GameConstants.LaneWidth;

                    float t = steeringState.ValueRO.LaneChangeTimer /
                             steeringState.ValueRO.LaneChangeDuration;
                    float lambda = t * t * (3f - 2f * t); // smoothstep

                    targetLateral = math.lerp(sourceLateral, destLateral, lambda);
                }

                if (onTrack)
                {
                    // Spawned beside the road: straight into its lane, 200 m
                    // behind the player where nobody sees it
                    if (math.abs(currentLateral) > halfRoadWidth)
                    {
                        position = splinePos + right * targetLateral;
                        currentLateral = targetLateral;
                    }

                    // On the surface here; the step along the tangent below
                    // keeps it there on slopes
                    position.y = splinePos.y + up.y * RideHeight;

                    laneFollower.ValueRW.SplineParameter = splineT;
                    transform.ValueRW.Rotation = quaternion.LookRotation(forward, up);
                }

                float maxStep = MaxLateralSpeed * deltaTime;
                float lateralStep = math.clamp(
                    (targetLateral - currentLateral) * VehicleDynamics.Damp(LateralResponse, deltaTime),
                    -maxStep, maxStep);

                position += forward * velocity.ValueRO.Forward * deltaTime + right * lateralStep;

                transform.ValueRW.Position = position;
                laneFollower.ValueRW.LateralOffset = currentLateral + lateralStep;

                // The next emergency vehicle has to know what this one does
                if (self < obstacles.Length)
                {
                    RoadUser user = users[self];
                    user.Z = position.z;
                    user.Speed = velocity.ValueRO.Forward;
                    user.Lane = VehicleContact.LaneBeingLeft(laneFollower.ValueRO.LateralOffset,
                        laneFollower.ValueRO.CurrentLane, laneFollower.ValueRO.TargetLane);
                    user.TargetLane = laneFollower.ValueRO.TargetLane;
                    users[self] = user;

                    Obstacle obstacle = obstacles[self];
                    obstacle.ToMove = 0f;
                    obstacle.Position = position;
                    obstacle.Lateral = laneFollower.ValueRO.LateralOffset;
                    obstacles[self] = obstacle;
                }
            }

            ahead.Dispose();
            users.Dispose();
            obstacles.Dispose();

            // =============================================================
            // Update Player Emergency Detection
            // =============================================================

            foreach (var (detection, transform, laneFollower, input) in
                SystemAPI.Query<RefRW<EmergencyDetection>, RefRO<WorldTransform>,
                               RefRO<LaneFollower>, RefRO<PlayerInput>>()
                    .WithAll<PlayerVehicleTag>())
            {
                // Two lanes over is right at the edge of the detection cone. It
                // widens for one that was in it, or the warnings would blink
                float width = DetectionWidth + (detection.ValueRO.ApproachingFromBehind ? SeenWidthMargin : 0f);

                detection.ValueRW.NearestDistance = float.MaxValue;
                detection.ValueRW.ApproachingFromBehind = false;
                detection.ValueRW.Urgency = 0f;
                detection.ValueRW.AvoidanceOffset = 0f;

                foreach (var (emergencyAI, emergencyVelocity, emergencyTransform, emergencyLane) in
                    SystemAPI.Query<RefRO<EmergencyAI>, RefRO<Velocity>, RefRO<WorldTransform>, RefRO<LaneFollower>>()
                        .WithAll<EmergencyVehicleTag>())
                {
                    float3 toEmergency = emergencyTransform.ValueRO.Position - transform.ValueRO.Position;
                    float dF = -toEmergency.z; // Positive = emergency behind
                    float dL = emergencyLane.ValueRO.LateralOffset - laneFollower.ValueRO.LateralOffset;

                    // Check if in detection cone
                    if (dF > 0 && dF < DetectionDistance && math.abs(dL) < width)
                    {
                        if (dF < detection.ValueRO.NearestDistance)
                        {
                            detection.ValueRW.NearestDistance = dF;
                            detection.ValueRW.ApproachingFromBehind = true;
                            detection.ValueRW.EmergencyLane = emergencyLane.ValueRO.CurrentLane;

                            // Until it is right behind the player: held up or
                            // falling back it takes longer, and it stops making
                            // up for lost time before it gets there
                            float toGo = math.max(0f, dF - bumperReach.y - FollowGap - PlayerFollowSeconds * playerSpeed);
                            float speed = math.min(emergencyVelocity.ValueRO.Forward, emergencyAI.ValueRO.WantedSpeed);
                            bool coming = !emergencyAI.ValueRO.Waiting && speed > playerSpeed - DropsBackSpeed;
                            float timeToArrival = coming ? toGo / math.max(1f, speed - playerSpeed) : float.MaxValue;
                            detection.ValueRW.TimeToArrival = timeToArrival;

                            // Calculate urgency
                            float urgency = math.saturate(1f - dF / DetectionDistance);
                            detection.ValueRW.Urgency = urgency;

                            // Ease away from one that is coming, and stay there
                            // while the warning is on; if it is directly behind,
                            // to the side with more road
                            float dir = -math.sign(dL);
                            if (math.abs(dL) < 0.1f)
                                dir = (emergencyLane.ValueRO.CurrentLane <= 1) ? 1f : -1f;

                            float yield = detection.ValueRO.WarningActive
                                ? urgency
                                : math.min(urgency, math.saturate(1f - timeToArrival / YieldTime));
                            detection.ValueRW.AvoidanceOffset =
                                VehicleDynamics.YieldOffset(yield, dir, input.ValueRO.Steer);
                        }
                    }
                }

                // Set warning state. Once on, it stays on while the vehicle is
                // close behind, and for a moment at least, or it would flicker
                // with every car that holds the vehicle up
                if (!detection.ValueRO.ApproachingFromBehind)
                    detection.ValueRW.WarningHold = 0f;
                else if (detection.ValueRO.TimeToArrival < WarningTime ||
                         (detection.ValueRO.WarningActive && detection.ValueRO.NearestDistance < WarningDistance))
                    detection.ValueRW.WarningHold = MinWarningTime;
                else
                    detection.ValueRW.WarningHold = math.max(detection.ValueRO.WarningHold - deltaTime, 0f);

                detection.ValueRW.WarningActive = detection.ValueRO.WarningHold > 0f;
            }
        }

        /// <summary>
        /// Speed (m/s) an emergency vehicle drives at when nobody is in its way:
        /// always faster than the player, or it would sit behind for good late
        /// in a run, and faster still on the empty road further back.
        /// </summary>
        /// <param name="behind">How far behind the player it is (m).</param>
        public static float CruiseSpeed(float playerSpeed, float behind)
        {
            return math.max(EmergencySpeed, playerSpeed + math.max(OvertakeMargin, playerSpeed * OvertakeRatio)) +
                   math.clamp((behind - CatchUpDistance) * CatchUpRate, 0f, MaxCatchUpSpeed);
        }

        /// <summary>What the speed control has to know about each road user.</summary>
        private struct Obstacle
        {
            public Entity Entity;
            public float3 Position;
            public float Lateral;
            public float2 Reach;      // across and along, centre to centre when they touch
            public float ToMove;      // road it has yet to cover this frame (m)
            public bool Stays;        // on the road, however far behind the player
            public bool Gone;         // before the emergency vehicle in question gets there
        }

        /// <summary>
        /// Road frame at the given Z: the spline point, its axes and half the
        /// road's width. False, with the world axes, where no segment is loaded.
        /// </summary>
        private bool FindTrackFrame(ref SystemState state, float z, out float splineT,
            out float3 splinePos, out float3 forward, out float3 right, out float3 up,
            out float halfRoadWidth)
        {
            foreach (var (segment, spline) in
                SystemAPI.Query<RefRO<TrackSegment>, RefRO<HermiteSpline>>()
                    .WithAll<TrackSegmentTag>())
            {
                if (z < segment.ValueRO.StartZ || z > segment.ValueRO.EndZ)
                    continue;

                HermiteSpline road = spline.ValueRO;
                splineT = SplineUtilities.ParameterAtZ(road.P0, road.T0, road.P1, road.T1, z);
                SplineUtilities.BuildFrameAtT(road.P0, road.T0, road.P1, road.T1, splineT,
                    out splinePos, out forward, out right, out up);
                halfRoadWidth = segment.ValueRO.NumLanes * GameConstants.LaneWidth * 0.5f;
                return true;
            }

            splineT = 0f;
            splinePos = float3.zero;
            forward = new float3(0, 0, 1);
            right = new float3(1, 0, 0);
            up = new float3(0, 1, 0);
            halfRoadWidth = 0f;
            return false;
        }
    }
}

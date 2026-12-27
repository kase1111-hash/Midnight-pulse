// ============================================================================
// Nightflow - Traffic AI System
// Execution Order: 10 (Simulation Group)
// ============================================================================

using Unity.Entities;
using Unity.Burst;
using Unity.Mathematics;
using Unity.Collections;
using Nightflow.Components;
using Nightflow.Buffers;
using Nightflow.Tags;
using Nightflow.Utilities;
using Nightflow.Config;

namespace Nightflow.Systems
{
    /// <summary>
    /// Controls AI traffic vehicles using lane desirability scoring.
    ///
    /// Lane Score Function (from spec):
    /// S_i = w_s·S_speed + w_d·S_density + w_e·S_emergency + w_h·S_hazard + w_p·S_player + w_m·S_merge
    ///
    /// Features:
    /// - Decision hysteresis: ΔS > θ (0.15) required to change
    /// - Commitment lock: 1.2s during lane change
    /// - Traffic yields to emergency vehicles: a car in the way of one leaves
    ///   the lane, or hurries on until it can; the others slow down
    /// - Traffic keeps its distance to the car ahead, the player included, and
    ///   only changes into a lane with room for it (VehicleContact)
    /// - A car the player has hit gets out of the way
    /// - Traffic does not wall the player or an emergency vehicle in: when cars
    ///   line up across the road, the one whose absence would open it hurries on
    ///   or changes lanes (WayThrough)
    /// </summary>
    [BurstCompile]
    [UpdateInGroup(typeof(SimulationSystemGroup))]
    [UpdateAfter(typeof(ScoringSystem))]
    public partial struct TrafficAISystem : ISystem
    {
        // Scoring weights (from spec)
        private const float WeightSpeed = 0.35f;          // w_s
        private const float WeightDensity = 0.25f;        // w_d
        private const float WeightEmergency = 0.4f;       // w_e
        private const float WeightHazard = 0.3f;          // w_h
        private const float WeightPlayer = 0.15f;         // w_p
        private const float WeightMerge = 0.3f;           // w_m

        // Decision parameters (from spec)
        private const float DecisionInterval = 0.5f;      // seconds between evaluations
        private const float HysteresisThreshold = 0.15f;  // θ - minimum ΔS to change
        private const float CommitmentLock = 1.2f;        // seconds locked during change
        private const float LookAheadDistance = 50f;      // gap detection range
        // GameConstants.LaneWidth uses GameConstants.GameConstants.LaneWidth

        // Density parameters
        private const float DensityDecay = 0.5f;          // k_d for exponential decay
        private const float SafeDistance = 30f;           // d_safe for hazard scoring

        // Speed control
        private const float AccelRate = 8f;               // m/s²
        private const float DecelRate = 12f;              // m/s²
        private const float MinSpeed = 15f;               // m/s, slower only behind somebody or something slower

        // Keeping clear of other cars
        private const float FollowDecel = 6f;             // m/s² braking planned for behind a slower car
        private const float WreckGap = 3f;                // m more to a wreck than to a car, to get around it from a standstill
        private const float PullOutSpeed = 5f;            // m/s around a wreck, faster only if it still is
        private const float LaneChangeGap = 10f;          // m of free road ahead and behind to change lanes
        private const float LaneChangeSeconds = 1.5f;     // plus this long at the closing speed
        private const float PlayerWarningSeconds = 2.5f;  // the player coming up from behind gets more
        private const float SirenWarningSeconds = 3f;     // and so does an emergency vehicle
        private const float SirenDistance = 120f;         // m, from where on a siren counts (d_max)

        private const float EvadeSeconds = 5f;            // starts looking for a gap this long before a hazard or a siren arrives

        // Opening a way through for the player and for emergency vehicles
        private const float WayCheckInterval = 0.2f;      // seconds between looks ahead
        private const float SirenHurryRatio = 1.3f;       // a car in the way of a siren goes this much faster
        private const float SirenChangeSeconds = 0.8f;    // s a lane change takes an emergency vehicle, about
        private const float GiveWayTime = 1f;             // seconds a car keeps hurrying after it was told to
        private const float GiveWaySpeedRatio = 1.6f;     // how far past its cruise speed it goes

        private float _wayCheckTimer;

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            float deltaTime = SystemAPI.Time.DeltaTime;

            // =============================================================
            // Gather Player State
            // =============================================================

            float3 playerPos = float3.zero;
            int playerLane = 1;
            float playerSpeed = 0f;

            var trafficData = new NativeList<TrafficPositionData>(Allocator.Temp);

            foreach (var (transform, laneFollower, velocity) in
                SystemAPI.Query<RefRO<WorldTransform>, RefRO<LaneFollower>, RefRO<Velocity>>()
                    .WithAll<PlayerVehicleTag>())
            {
                playerPos = transform.ValueRO.Position;
                playerLane = laneFollower.ValueRO.CurrentLane;
                playerSpeed = velocity.ValueRO.Forward;

                trafficData.Add(new TrafficPositionData
                {
                    Position = playerPos,
                    Lane = playerLane,
                    TargetLane = laneFollower.ValueRO.TargetLane,
                    Speed = playerSpeed,
                    IsPlayer = true
                });
                break;
            }

            // =============================================================
            // Build Traffic Position List
            // =============================================================

            foreach (var (transform, laneFollower, velocity, entity) in
                SystemAPI.Query<RefRO<WorldTransform>, RefRO<LaneFollower>, RefRO<Velocity>>()
                    .WithAll<TrafficVehicleTag>()
                    .WithEntityAccess())
            {
                trafficData.Add(new TrafficPositionData
                {
                    Entity = entity,
                    Position = transform.ValueRO.Position,
                    Lane = laneFollower.ValueRO.CurrentLane,
                    TargetLane = laneFollower.ValueRO.TargetLane,
                    Speed = velocity.ValueRO.Forward
                });
            }

            // =============================================================
            // Emergency Vehicles Come Last
            // =============================================================

            int firstEmergency = trafficData.Length;

            foreach (var (transform, laneFollower, velocity, emergencyAI) in
                SystemAPI.Query<RefRO<WorldTransform>, RefRO<LaneFollower>, RefRO<Velocity>, RefRO<EmergencyAI>>()
                    .WithAll<EmergencyVehicleTag>())
            {
                trafficData.Add(new TrafficPositionData
                {
                    Position = transform.ValueRO.Position,
                    Lane = laneFollower.ValueRO.CurrentLane,
                    TargetLane = laneFollower.ValueRO.TargetLane,
                    Speed = velocity.ValueRO.Forward,
                    WantedSpeed = emergencyAI.ValueRO.WantedSpeed,
                    IsEmergency = true
                });
            }

            // =============================================================
            // Build Hazard Position List for Avoidance Scoring
            // =============================================================

            var hazardData = new NativeList<HazardPositionData>(Allocator.Temp);

            foreach (var (transform, hazard) in
                SystemAPI.Query<RefRO<WorldTransform>, RefRO<Hazard>>()
                    .WithAll<HazardTag>())
            {
                // Skip already-hit hazards
                if (hazard.ValueRO.Hit) continue;

                // Lane is stored at spawn (the road curves, so world x can't tell us)
                float3 hazardPos = transform.ValueRO.Position;
                int hazardLane = math.clamp(hazard.ValueRO.Lane, 0, 3);

                // Determine if lethal (barrier or crashed car)
                bool isLethal = hazard.ValueRO.Type == HazardType.Barrier ||
                               hazard.ValueRO.Type == HazardType.CrashedCar;

                hazardData.Add(new HazardPositionData
                {
                    Position = hazardPos,
                    Lane = hazardLane,
                    Severity = hazard.ValueRO.Severity,
                    IsLethal = isLethal
                });
            }

            // =============================================================
            // Keep A Way Through For The Player And For Emergency Vehicles
            // =============================================================

            _wayCheckTimer -= deltaTime;
            if (_wayCheckTimer <= 0f)
            {
                _wayCheckTimer = WayCheckInterval;

                // The player is the first entry, if there is one
                if (trafficData.Length > 0 && trafficData[0].IsPlayer)
                {
                    TrafficPositionData player = trafficData[0];
                    MakeWay(ref state, ref trafficData, ref hazardData, player.Speed,
                        WayThrough.Player(player.Position.z, player.Speed, player.TargetLane));
                }

                for (int i = firstEmergency; i < trafficData.Length; i++)
                {
                    TrafficPositionData emergency = trafficData[i];
                    MakeWay(ref state, ref trafficData, ref hazardData, emergency.WantedSpeed, new Traveller
                    {
                        Z = emergency.Position.z,
                        Speed = emergency.WantedSpeed,
                        Lane = emergency.TargetLane,
                        Reach = VehicleContact.EmergencyHalfLength,
                        ChangeSeconds = SirenChangeSeconds,
                        Self = i
                    });
                }
            }

            // =============================================================
            // Process Each Traffic Vehicle
            // =============================================================

            foreach (var (trafficAI, laneScore, velocity, transform, laneFollower, steeringState, contactState, self) in
                SystemAPI.Query<RefRW<TrafficAI>, RefRW<LaneScoreCache>,
                               RefRW<Velocity>, RefRO<WorldTransform>,
                               RefRW<LaneFollower>, RefRW<SteeringState>,
                               RefRO<VehicleContactState>>()
                    .WithAll<TrafficVehicleTag>()
                    .WithEntityAccess())
            {
                float3 myPos = transform.ValueRO.Position;
                int currentLane = laneFollower.ValueRO.CurrentLane;

                // =============================================================
                // Update Timers
                // =============================================================

                // Lane change lock timer
                if (trafficAI.ValueRO.LaneChangeLock)
                {
                    trafficAI.ValueRW.LaneChangeTimer -= deltaTime;
                    if (trafficAI.ValueRO.LaneChangeTimer <= 0)
                    {
                        trafficAI.ValueRW.LaneChangeLock = false;
                    }
                }

                // =============================================================
                // Speed Control
                // =============================================================

                // The closest emergency vehicle, and one this car holds up
                int nearestEmergency = -1;
                float emergencyDistance = float.MaxValue;
                bool blocksEmergency = false;

                for (int i = firstEmergency; i < trafficData.Length; i++)
                {
                    TrafficPositionData emergency = trafficData[i];
                    float distance = math.distance(myPos, emergency.Position);
                    if (distance < emergencyDistance)
                    {
                        emergencyDistance = distance;
                        nearestEmergency = i;
                    }

                    float gap = myPos.z - emergency.Position.z;
                    float closing = math.max(emergency.Speed - velocity.ValueRO.Forward, 0f);
                    blocksEmergency |= emergency.TargetLane == currentLane &&
                                       gap > 0f && gap < LaneChangeGap + closing * EvadeSeconds;
                }

                // Whoever is to make room hurries on. The others slow down
                // around a siren, and that opens the gaps
                float cruiseSpeed = trafficAI.ValueRO.TargetSpeed;
                float sirenDistance = emergencyDistance;
                if (blocksEmergency)
                {
                    cruiseSpeed *= SirenHurryRatio;
                    sirenDistance = float.MaxValue;
                }
                if (trafficAI.ValueRO.GiveWayTimer > 0f)
                {
                    trafficAI.ValueRW.GiveWayTimer -= deltaTime;
                    cruiseSpeed = math.max(cruiseSpeed, math.min(trafficAI.ValueRO.GiveWaySpeed,
                        trafficAI.ValueRO.TargetSpeed * GiveWaySpeedRatio));
                    sirenDistance = float.MaxValue;
                }

                float cautiousSpeed = CautiousSpeed(cruiseSpeed, currentLane, myPos,
                    velocity.ValueRO.Forward, sirenDistance, ref hazardData);
                float followSpeed = math.min(
                    FollowSpeed(currentLane, laneFollower.ValueRO.TargetLane, myPos, ref trafficData),
                    StopSpeed(laneFollower.ValueRO.TargetLane, myPos, ref hazardData));

                // Pulling out around a wreck, it does not speed up before it
                // is out of that lane, or it would clip the corner
                if (laneFollower.ValueRO.TargetLane != currentLane)
                {
                    float pullOutSpeed = math.max(velocity.ValueRO.Forward, PullOutSpeed);
                    followSpeed = math.min(followSpeed,
                        math.max(pullOutSpeed, StopSpeed(currentLane, myPos, ref hazardData)));
                }

                velocity.ValueRW.Forward = NextSpeed(velocity.ValueRO.Forward, cautiousSpeed, followSpeed, deltaTime);

                // =============================================================
                // Move Over: Hit By The Player, In The Only Way Through, About
                // To Meet A Hazard, Or With A Siren Right Behind
                // =============================================================

                bool makesRoom = trafficAI.ValueRO.GiveWayTimer > 0f;
                bool mustMove = contactState.ValueRO.Cooldown > 0f ||
                                (makesRoom && trafficAI.ValueRO.GiveWayForPlayer) ||
                                HazardAhead(currentLane, myPos, velocity.ValueRO.Forward, ref hazardData);

                if ((mustMove || makesRoom || blocksEmergency) && !steeringState.ValueRO.ChangingLanes)
                {
                    int away = playerLane > currentLane ? -1
                        : playerLane < currentLane ? 1
                        : currentLane < GameConstants.DefaultNumLanes / 2 ? 1 : -1;
                    float speed = velocity.ValueRO.Forward;

                    // A siren is no reason to pull out in front of the player,
                    // who is yielding to it as well
                    bool towardsPlayer = playerLane == currentLane - away && playerPos.z < myPos.z;

                    int lane = currentLane;
                    if (HasRoom(currentLane + away, myPos, speed, ref trafficData, ref hazardData))
                        lane = currentLane + away;
                    else if ((mustMove || !towardsPlayer) &&
                             HasRoom(currentLane - away, myPos, speed, ref trafficData, ref hazardData))
                        lane = currentLane - away;

                    if (lane != currentLane)
                    {
                        StartLaneChange(ref trafficAI.ValueRW, ref steeringState.ValueRW, ref laneFollower.ValueRW, lane);
                        TakeLane(ref trafficData, self, lane);
                    }
                }

                // Decision timer
                trafficAI.ValueRW.DecisionTimer -= deltaTime;

                if (trafficAI.ValueRO.DecisionTimer > 0 || trafficAI.ValueRO.LaneChangeLock)
                    continue;

                trafficAI.ValueRW.DecisionTimer = DecisionInterval;

                // =============================================================
                // Calculate Lane Scores
                // =============================================================

                float currentLaneScore = 0f;
                float bestScore = float.MinValue;
                int bestLane = currentLane;

                for (int lane = 0; lane < 4; lane++)
                {
                    // Skip non-adjacent lanes (can only change one lane at a time)
                    if (math.abs(lane - currentLane) > 1 && lane != currentLane)
                        continue;

                    float score = CalculateLaneScore(
                        lane, currentLane, myPos,
                        playerPos, playerLane, playerSpeed,
                        nearestEmergency, emergencyDistance,
                        ref trafficData, ref hazardData, trafficAI.ValueRO.TargetSpeed
                    );

                    // Cache scores
                    if (lane == 0) laneScore.ValueRW.Lane0 = score;
                    else if (lane == 1) laneScore.ValueRW.Lane1 = score;
                    else if (lane == 2) laneScore.ValueRW.Lane2 = score;
                    else if (lane == 3) laneScore.ValueRW.Lane3 = score;

                    if (lane == currentLane)
                        currentLaneScore = score;

                    if (score > bestScore)
                    {
                        bestScore = score;
                        bestLane = lane;
                    }
                }

                // =============================================================
                // Decision with Hysteresis
                // =============================================================

                float scoreDelta = bestScore - currentLaneScore;

                if (bestLane != currentLane &&
                    scoreDelta > HysteresisThreshold &&
                    !steeringState.ValueRO.ChangingLanes &&
                    HasRoom(bestLane, myPos, velocity.ValueRO.Forward, ref trafficData, ref hazardData))
                {
                    StartLaneChange(ref trafficAI.ValueRW, ref steeringState.ValueRW, ref laneFollower.ValueRW, bestLane);
                    TakeLane(ref trafficData, self, bestLane);
                }
            }

            trafficData.Dispose();
            hazardData.Dispose();
        }

        /// <summary>
        /// Tells the car that has to make room for the player or an emergency
        /// vehicle to get past what is ahead, if there is no way through already.
        /// </summary>
        /// <param name="traveller">Whoever wants through; Self is its entry in trafficData, -1 for the player.</param>
        private void MakeWay(ref SystemState state, ref NativeList<TrafficPositionData> trafficData,
            ref NativeList<HazardPositionData> hazardData, float speed, Traveller traveller)
        {
            // The player's own entry comes first
            if (traveller.Self < 0)
                traveller.Self = 0;

            int cars = trafficData.Length;
            var users = new NativeArray<RoadUser>(cars + hazardData.Length, Allocator.Temp);

            for (int i = 0; i < cars; i++)
            {
                TrafficPositionData car = trafficData[i];
                users[i] = new RoadUser
                {
                    Z = car.Position.z,
                    Speed = car.Speed,
                    HalfLength = car.IsEmergency ? VehicleContact.EmergencyHalfLength
                        : car.IsPlayer ? VehicleContact.PlayerHalfLength
                        : VehicleContact.TrafficHalfLength,
                    Lane = car.Lane,
                    TargetLane = car.TargetLane,
                    CanGiveWay = car.IsTraffic
                };
            }

            for (int i = 0; i < hazardData.Length; i++)
            {
                users[cars + i] = new RoadUser
                {
                    Z = hazardData[i].Position.z,
                    HalfLength = VehicleContact.TrafficHalfLength,
                    Lane = hazardData[i].Lane,
                    TargetLane = hazardData[i].Lane
                };
            }

            int blocker = WayThrough.FindBlocker(users, traveller);
            users.Dispose();

            if (blocker < 0)
                return;

            // Both may need the same car to move
            var blockerAI = SystemAPI.GetComponentRW<TrafficAI>(trafficData[blocker].Entity);
            blockerAI.ValueRW.GiveWayForPlayer = trafficData[traveller.Self].IsPlayer ||
                (blockerAI.ValueRO.GiveWayForPlayer && blockerAI.ValueRO.GiveWayTimer > 0f);
            blockerAI.ValueRW.GiveWayTimer = GiveWayTime;
            blockerAI.ValueRW.GiveWaySpeed = speed;
        }

        private static void StartLaneChange(ref TrafficAI ai, ref SteeringState steering,
            ref LaneFollower laneFollower, int lane)
        {
            steering.ChangingLanes = true;
            steering.LaneChangeTimer = 0f;
            steering.LaneChangeDir = lane > laneFollower.CurrentLane ? 1 : -1;
            steering.LaneChangeDuration = 0.8f; // Slower than player

            laneFollower.TargetLane = lane;

            // Commitment lock
            ai.LaneChangeLock = true;
            ai.LaneChangeTimer = CommitmentLock;
        }

        /// <summary>
        /// Tells the cars still to decide in this frame that a lane is taken, or
        /// one on the other side of it could pull into the same place.
        /// </summary>
        private static void TakeLane(ref NativeList<TrafficPositionData> trafficData, Entity car, int lane)
        {
            for (int i = 0; i < trafficData.Length; i++)
            {
                TrafficPositionData data = trafficData[i];
                if (!data.IsTraffic || data.Entity != car)
                    continue;

                data.TargetLane = lane;
                trafficData[i] = data;
                return;
            }
        }

        /// <summary>
        /// True if a car can move into this lane without cutting anybody up:
        /// free road ahead and behind, more of it the faster the gap closes.
        /// The player and emergency vehicles get longest.
        /// </summary>
        private bool HasRoom(int lane, float3 myPos, float mySpeed,
            ref NativeList<TrafficPositionData> trafficData,
            ref NativeList<HazardPositionData> hazardData)
        {
            if (lane < 0 || lane >= GameConstants.DefaultNumLanes)
                return false;

            for (int i = 0; i < trafficData.Length; i++)
            {
                var other = trafficData[i];
                if (other.Lane != lane && other.TargetLane != lane)
                    continue;

                float dz = other.Position.z - myPos.z;
                float closing = dz > 0f ? mySpeed - other.Speed : other.Speed - mySpeed;
                float seconds = dz > 0f || other.IsTraffic ? LaneChangeSeconds
                    : other.IsPlayer ? PlayerWarningSeconds
                    : SirenWarningSeconds;
                if (math.abs(dz) < LaneChangeGap + math.max(closing, 0f) * seconds)
                    return false;
            }

            for (int i = 0; i < hazardData.Length; i++)
            {
                if (hazardData[i].Lane != lane)
                    continue;

                float dz = hazardData[i].Position.z - myPos.z;
                if (dz > -LaneChangeGap && dz < LaneChangeGap + mySpeed * LaneChangeSeconds)
                    return false;
            }

            return true;
        }

        /// <summary>True if a car reaches a hazard in its lane within EvadeSeconds, or has stopped for one.</summary>
        private bool HazardAhead(int lane, float3 myPos, float mySpeed, ref NativeList<HazardPositionData> hazardData)
        {
            for (int i = 0; i < hazardData.Length; i++)
            {
                float dz = hazardData[i].Position.z - myPos.z;
                if (hazardData[i].Lane == lane && dz > 0f && dz < math.max(mySpeed, MinSpeed) * EvadeSeconds)
                    return true;
            }
            return false;
        }

        /// <summary>Speed that keeps a distance to the nearest car ahead, the player included.</summary>
        private float FollowSpeed(int currentLane, int targetLane, float3 myPos,
            ref NativeList<TrafficPositionData> trafficData)
        {
            float speed = float.MaxValue;
            for (int i = 0; i < trafficData.Length; i++)
            {
                var other = trafficData[i];
                bool inMyWay = other.Lane == currentLane || other.Lane == targetLane ||
                               other.TargetLane == currentLane || other.TargetLane == targetLane;
                float dz = other.Position.z - myPos.z;

                if (inMyWay && dz > 0f)
                    speed = math.min(speed, VehicleContact.FollowSpeed(dz, other.Speed, FollowDecel));
            }
            return speed;
        }

        /// <summary>
        /// Speed from which a car can still stop short of a wreck or barrier in
        /// this lane, the one it is changing to if it does.
        /// </summary>
        private float StopSpeed(int lane, float3 myPos, ref NativeList<HazardPositionData> hazardData)
        {
            float speed = float.MaxValue;
            for (int i = 0; i < hazardData.Length; i++)
            {
                var hazard = hazardData[i];
                float dz = hazard.Position.z - myPos.z;

                // Pushed right into one, it had better get out again
                if (hazard.IsLethal && hazard.Lane == lane && dz > 2f * VehicleContact.TrafficHalfLength)
                    speed = math.min(speed, StopSpeed(dz));
            }
            return speed;
        }

        /// <summary>Speed (m/s) from which a car can still stop short of a wreck or barrier.</summary>
        /// <param name="distance">To its centre (m).</param>
        public static float StopSpeed(float distance)
        {
            return VehicleContact.FollowSpeed(distance - WreckGap, 0f, FollowDecel);
        }

        private float CalculateLaneScore(
            int lane, int currentLane, float3 myPos,
            float3 playerPos, int playerLane, float playerSpeed,
            int emergency, float emergencyDistance,
            ref NativeList<TrafficPositionData> trafficData,
            ref NativeList<HazardPositionData> hazardData,
            float targetSpeed)
        {
            float score = 0f;

            // =============================================================
            // S_speed: Speed Advantage
            // S_speed = clamp(v_i/v_t, 0, 1)
            // =============================================================

            // Check for slower vehicles ahead in this lane
            float minSpeedAhead = targetSpeed;
            for (int i = 0; i < trafficData.Length; i++)
            {
                var other = trafficData[i];
                if (other.Lane != lane || !other.IsTraffic) continue;

                float dz = other.Position.z - myPos.z;
                if (dz > 0 && dz < LookAheadDistance)
                {
                    minSpeedAhead = math.min(minSpeedAhead, other.Speed);
                }
            }

            float speedScore = math.saturate(minSpeedAhead / targetSpeed);
            score += WeightSpeed * speedScore;

            // =============================================================
            // S_density: Lane Density
            // S_density = e^(-k_d × n_i)
            // =============================================================

            int vehiclesInLane = 0;
            for (int i = 0; i < trafficData.Length; i++)
            {
                var other = trafficData[i];
                if (other.Lane == lane && other.IsTraffic)
                {
                    float dist = math.abs(other.Position.z - myPos.z);
                    if (dist < LookAheadDistance)
                        vehiclesInLane++;
                }
            }

            float densityScore = math.exp(-DensityDecay * vehiclesInLane);
            score += WeightDensity * densityScore;

            // =============================================================
            // S_emergency: Emergency Pressure
            // S_emergency = 1 - u
            // =============================================================

            float emergencyScore = 1f;
            if (emergency >= 0)
            {
                int emergencyLane = trafficData[emergency].TargetLane;
                float urgency = SirenUrgency(emergencyDistance);

                // Penalize being in emergency lane or adjacent
                if (lane == emergencyLane)
                    emergencyScore = 1f - urgency;
                else if (math.abs(lane - emergencyLane) == 1)
                    emergencyScore = 1f - urgency * 0.5f;
            }
            score += WeightEmergency * emergencyScore;

            // =============================================================
            // S_hazard: Hazard Avoidance
            // S_hazard = clamp(d_h/d_safe, 0, 1)
            // Weight by severity: lethal hazards get stronger avoidance
            // =============================================================

            float hazardScore = 1f;
            float nearestHazardDist = float.MaxValue;
            float worstSeverity = 0f;
            bool hasLethalHazard = false;

            for (int i = 0; i < hazardData.Length; i++)
            {
                var hazard = hazardData[i];

                // Only consider hazards in this lane or adjacent
                // (hazards can affect adjacent lanes slightly)
                int laneDiff = math.abs(hazard.Lane - lane);
                if (laneDiff > 1) continue;

                // Calculate forward distance to hazard
                float dz = hazard.Position.z - myPos.z;

                // Only consider hazards ahead within look-ahead distance
                if (dz <= 0 || dz > LookAheadDistance) continue;

                // For adjacent lanes, hazard influence is reduced
                float laneInfluence = laneDiff == 0 ? 1f : 0.3f;

                // Track nearest relevant hazard
                if (dz < nearestHazardDist && laneDiff == 0)
                {
                    nearestHazardDist = dz;
                    worstSeverity = hazard.Severity;
                    hasLethalHazard = hazard.IsLethal;
                }

                // Also track if any hazard in lane is lethal (extra avoidance)
                if (laneDiff == 0 && hazard.IsLethal)
                {
                    hasLethalHazard = true;
                }
            }

            if (nearestHazardDist < float.MaxValue)
            {
                // Base score: S_hazard = clamp(d_h/d_safe, 0, 1)
                hazardScore = math.saturate(nearestHazardDist / SafeDistance);

                // Severity modifier: more severe = lower score
                // Score reduced by severity factor (0.2 to 1.0)
                float severityPenalty = 1f - (worstSeverity * 0.5f);
                hazardScore *= severityPenalty;

                // Lethal hazards get extra penalty - avoid at all costs
                if (hasLethalHazard)
                {
                    hazardScore *= 0.3f;
                }
            }

            score += WeightHazard * hazardScore;

            // =============================================================
            // S_player: Player Proximity
            // S_player = clamp(d_p/w_lane, 0.3, 1)
            // =============================================================

            float distToPlayer = math.distance(myPos, playerPos);
            float dzPlayer = myPos.z - playerPos.z; // Positive = ahead of player

            float playerScore = 1f;
            if (lane == playerLane && math.abs(dzPlayer) < LookAheadDistance)
            {
                // Avoid crowding player's lane
                playerScore = math.clamp(distToPlayer / (GameConstants.LaneWidth * 5f), 0.3f, 1f);
            }
            score += WeightPlayer * playerScore;

            // =============================================================
            // S_merge: Merge Logic (stay in current lane slight preference)
            // =============================================================

            float mergeScore = (lane == currentLane) ? 1f : 0.85f;
            score += WeightMerge * mergeScore;

            return score;
        }

        /// <summary>
        /// The speed this vehicle should hold right now: its cruise speed, less
        /// whatever a nearby siren or a hazard in its lane takes off.
        ///
        /// TrafficAI.TargetSpeed is the cruise speed and is never written here.
        /// Storing the reduced value would cut the next reduction from an
        /// already reduced speed, and traffic would end up crawling at MinSpeed
        /// for good after its first few hazards. It is evaluated every frame,
        /// not only on decision frames, so braking lasts as long as its cause.
        /// </summary>
        /// <param name="sirenDistance">
        /// Distance to the siren to slow down for (m), float.MaxValue for none.
        /// </param>
        private float CautiousSpeed(
            float cruiseSpeed, int currentLane, float3 myPos, float mySpeed,
            float sirenDistance,
            ref NativeList<HazardPositionData> hazardData)
        {
            float targetSpeed = cruiseSpeed;

            // =============================================================
            // Emergency Yielding
            // =============================================================

            float urgency = SirenUrgency(sirenDistance);
            if (urgency > 0.7f)
            {
                // Slow down significantly
                targetSpeed *= (1f - 0.3f * urgency);
            }

            // =============================================================
            // Hazard Avoidance Speed Control
            // Slow down when approaching hazards in current lane
            // =============================================================

            for (int i = 0; i < hazardData.Length; i++)
            {
                var hazard = hazardData[i];

                // Only consider hazards in current lane
                if (hazard.Lane != currentLane) continue;

                float dz = hazard.Position.z - myPos.z;

                // Only hazards ahead
                if (dz <= 0 || dz > LookAheadDistance) continue;

                // Calculate reaction distance based on current speed
                float reactionDist = mySpeed * 1.5f; // 1.5 second reaction time

                if (dz < reactionDist)
                {
                    // Need to slow down - hazard is within reaction distance
                    float brakeUrgency = math.saturate(1f - (dz / reactionDist));

                    // Lethal hazards require harder braking
                    if (hazard.IsLethal)
                    {
                        brakeUrgency = math.max(brakeUrgency, 0.5f);
                        targetSpeed *= (1f - 0.6f * brakeUrgency);
                    }
                    else
                    {
                        // Non-lethal: moderate slowdown
                        targetSpeed *= (1f - 0.3f * brakeUrgency * hazard.Severity);
                    }
                }
            }

            return math.max(targetSpeed, MinSpeed);
        }

        /// <summary>u = clamp(1 - d / d_max, 0, 1)</summary>
        private static float SirenUrgency(float distance)
        {
            return math.saturate(1f - distance / SirenDistance);
        }

        /// <summary>One frame of getting a car to the speed it should drive at (m/s).</summary>
        /// <param name="speed">What it is doing.</param>
        /// <param name="cruiseSpeed">What it would like to do; has a minimum.</param>
        /// <param name="followSpeed">
        /// What is ahead allows. Behind something slower (the player at walking
        /// pace, a wreck) there is no minimum.
        /// </param>
        public static float NextSpeed(float speed, float cruiseSpeed, float followSpeed, float deltaTime)
        {
            float targetSpeed = math.min(cruiseSpeed, followSpeed);

            if (speed < targetSpeed - 1f)
                return speed + AccelRate * deltaTime;

            // All the way down to a standstill, or it would creep on
            if (speed > targetSpeed + math.min(targetSpeed, 1f))
                return math.max(speed - DecelRate * deltaTime, targetSpeed);

            return speed;
        }

        private struct TrafficPositionData
        {
            public Entity Entity;
            public float3 Position;
            public int Lane;
            public int TargetLane;
            public float Speed;
            public float WantedSpeed;   // emergency vehicles only
            public bool IsPlayer;
            public bool IsEmergency;

            public bool IsTraffic => !IsPlayer && !IsEmergency;
        }

        private struct HazardPositionData
        {
            public float3 Position;
            public int Lane;
            public float Severity;
            public bool IsLethal;
        }
    }
}

// ============================================================================
// Nightflow - Vehicle Collision System
// The player touching traffic and emergency vehicles
// ============================================================================

using Unity.Burst;
using Unity.Entities;
using Unity.Mathematics;
using Nightflow.Buffers;
using Nightflow.Components;
using Nightflow.Config;
using Nightflow.Tags;
using Nightflow.Utilities;

namespace Nightflow.Systems
{
    /// <summary>
    /// Collides the player with other cars. CollisionSystem handles road hazards;
    /// this system runs right after it and hands the harder of the two hits on to
    /// ImpulseSystem, DamageSystem and CrashSystem through CollisionEvent.
    ///
    /// Traffic: hits count by closing speed, like hitting a barrier. A tap costs
    /// momentum and dents the car, closing faster than TrafficCrashSpeed
    /// wrecks it. The other car is knocked up to the player's speed and
    /// TrafficAISystem steers it out of the way.
    ///
    /// Emergency vehicles (spec 04, "Collision Rules (Fairness)"): they shove the
    /// player into the next lane and wipe the risk multiplier. They only wreck a
    /// player who is braking, slow or already badly damaged. The player who runs
    /// into the back of one that is held up hits it like any other car.
    ///
    /// The player never overlaps another car on screen: that one gives way, also
    /// to a wreck coasting through the crash sequence. Only where the barrier
    /// leaves it no room, or behind an emergency vehicle, the player does.
    /// </summary>
    [BurstCompile]
    [UpdateInGroup(typeof(SimulationSystemGroup))]
    [UpdateAfter(typeof(CollisionSystem))]
    [UpdateBefore(typeof(ImpulseSystem))]
    public partial struct VehicleCollisionSystem : ISystem
    {
        // Nothing further away than this along the road can touch the player (m)
        private const float BroadPhaseDistance = 10f;

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            float deltaTime = SystemAPI.Time.DeltaTime;

            // =============================================================
            // Get Player State
            // =============================================================

            Entity playerEntity = Entity.Null;
            float3 playerPos = float3.zero;
            quaternion playerRot = quaternion.identity;
            Velocity playerVelocity = default;
            float playerYaw = 0f;

            foreach (var (transform, velocity, drift, entity) in
                SystemAPI.Query<RefRO<WorldTransform>, RefRO<Velocity>, RefRO<DriftState>>()
                    .WithAll<PlayerVehicleTag>()
                    .WithEntityAccess())
            {
                playerEntity = entity;
                playerPos = transform.ValueRO.Position;
                playerRot = transform.ValueRO.Rotation;
                playerVelocity = velocity.ValueRO;
                playerYaw = drift.ValueRO.YawOffset;
                break;
            }

            if (playerEntity == Entity.Null)
                return;

            // Without road under the car there is no "ahead" or "beside" to judge by
            if (!FindRoadFrame(ref state, playerPos.z, out float3 roadCentre,
                    out float3 forward, out float3 right, out float halfRoadWidth))
                return;

            bool crashed = SystemAPI.HasComponent<CrashedTag>(playerEntity);

            var playerBody = new ContactBody
            {
                HalfSize = VehicleContact.YawedHalfSize(new float2(VehicleContact.PlayerHalfWidth, VehicleContact.PlayerHalfLength), playerYaw),
                Velocity = new float2(playerVelocity.Lateral, playerVelocity.Forward)
            };

            // =============================================================
            // Contact With Each Car
            // =============================================================

            Entity hitEntity = Entity.Null;
            Contact hit = default;
            bool hitEmergency = false;
            float3 hitNormal = float3.zero;
            float3 hitPoint = float3.zero;

            float playerPush = 0f;       // sideways move the barrier forces on the player (m)
            float playerBounce = 0f;     // sideways speed the player gets from door contact (m/s)
            float playerDrop = 0f;       // how far the player has to drop back behind an emergency vehicle (m)
            float playerLimit = float.MaxValue; // and its speed (m/s)

            // Lanes an emergency vehicle must not shove the player into (bit per
            // lane): room for a lane change, and time to react to what is ahead
            int busyLanes = 0;
            float shoveSeconds = HazardPlacement.LaneChangeDuration(playerVelocity.Forward) +
                                 VehicleContact.ShoveReactionSeconds;

            foreach (var (transform, velocity, laneFollower, shape, contactState, entity) in
                SystemAPI.Query<RefRW<WorldTransform>, RefRW<Velocity>, RefRW<LaneFollower>,
                               RefRO<CollisionShape>, RefRW<VehicleContactState>>()
                    .WithAny<TrafficVehicleTag, EmergencyVehicleTag>()
                    .WithEntityAccess())
            {
                contactState.ValueRW.Cooldown = math.max(0f, contactState.ValueRO.Cooldown - deltaTime);

                // The player has moved this frame, the other cars move after this
                // system: compare the positions that will be drawn
                float3 toOther = transform.ValueRO.Position - playerPos;
                var offset = new float2(math.dot(toOther, right),
                    math.dot(toOther, forward) + velocity.ValueRO.Forward * deltaTime);

                if (WayThrough.BlocksChange(offset.y, playerVelocity.Forward - velocity.ValueRO.Forward, shoveSeconds))
                {
                    busyLanes |= 1 << math.clamp(laneFollower.ValueRO.CurrentLane, 0, 31);
                    busyLanes |= 1 << math.clamp(laneFollower.ValueRO.TargetLane, 0, 31);
                }

                if (math.abs(offset.y) > BroadPhaseDistance)
                    continue;

                float2 otherHalfSize = shape.ValueRO.Size.xz;
                Contact contact = VehicleContact.Detect(offset, playerBody, new ContactBody
                {
                    HalfSize = otherHalfSize,
                    Velocity = new float2(velocity.ValueRO.Lateral, velocity.ValueRO.Forward)
                }, deltaTime);

                if (!contact.Touching)
                    continue;

                contactState.ValueRW.EndOn = contact.EndOn;

                // Cars that stay in touch are still in the same hit
                if (contactState.ValueRO.Cooldown > 0f)
                    contactState.ValueRW.Cooldown = VehicleContact.RepeatDelay;

                bool emergency = SystemAPI.HasComponent<EmergencyVehicleTag>(entity);

                // =============================================================
                // Move Apart
                // =============================================================

                if (emergency && contact.Side.y > 0f)
                {
                    // It is only ahead and slower while it is held up. The player
                    // does not push it into whatever holds it up
                    playerDrop = math.max(playerDrop, contact.Depth);
                    playerLimit = math.min(playerLimit, velocity.ValueRO.Forward);
                }
                else if (contact.EndOn)
                {
                    transform.ValueRW.Position += forward * (contact.Side.y * contact.Depth);
                }
                else
                {
                    // Not through the barrier: what is left moves the player
                    float lateral = math.dot(transform.ValueRO.Position - roadCentre, right);
                    float limit = math.max(halfRoadWidth - otherHalfSize.x, math.abs(lateral));
                    float moved = math.clamp(lateral + contact.Side.x * contact.Depth, -limit, limit) - lateral;

                    transform.ValueRW.Position += right * moved;
                    laneFollower.ValueRW.LateralOffset += moved;
                    playerPush -= contact.Side.x * (contact.Depth - math.abs(moved));
                }

                if (contact.ClosingSpeed < VehicleContact.MinImpactSpeed)
                    continue;

                // =============================================================
                // Exchange Speed
                // =============================================================
                // Emergency vehicles are not to be stopped or pushed around

                if (contact.EndOn)
                {
                    // Ahead: knocked up to the player's speed, while ImpulseSystem
                    // takes a share of the impact off the player's, so the cars
                    // part. Behind: it brakes to the player's speed
                    if (!emergency)
                        velocity.ValueRW.Forward = playerVelocity.Forward;
                }
                else
                {
                    float change = contact.Side.x * contact.ClosingSpeed * (1f + VehicleContact.SideBounce);
                    if (emergency)
                    {
                        playerBounce -= change;
                    }
                    else
                    {
                        velocity.ValueRW.Lateral += change * 0.5f;
                        playerBounce -= change * 0.5f;
                    }
                }

                // =============================================================
                // Register The Hit
                // =============================================================

                if (crashed || contactState.ValueRO.Cooldown > 0f)
                    continue;

                contactState.ValueRW.Cooldown = VehicleContact.RepeatDelay;
                contactState.ValueRW.Hit = true;

                if (hitEntity == Entity.Null || contact.ClosingSpeed > hit.ClosingSpeed)
                {
                    hitEntity = entity;
                    hit = contact;
                    hitEmergency = emergency;
                    hitNormal = -(right * contact.Side.x + forward * contact.Side.y);
                    hitPoint = playerPos - hitNormal * math.dot(playerBody.HalfSize, math.abs(contact.Side));
                }
            }

            // =============================================================
            // Player Response
            // =============================================================

            if (playerPush != 0f)
            {
                var transform = SystemAPI.GetComponentRW<WorldTransform>(playerEntity);
                transform.ValueRW.Position += right * playerPush;
            }

            if (playerDrop > 0f)
            {
                var transform = SystemAPI.GetComponentRW<WorldTransform>(playerEntity);
                transform.ValueRW.Position -= forward * playerDrop;

                // In the frame of the hit ImpulseSystem slows the player down
                if (hitEntity == Entity.Null)
                {
                    var velocity = SystemAPI.GetComponentRW<Velocity>(playerEntity);
                    velocity.ValueRW.Forward = math.min(velocity.ValueRO.Forward,
                        math.max(playerLimit, GameConstants.MinForwardSpeed));
                }
            }

            if (playerBounce != 0f)
            {
                var velocity = SystemAPI.GetComponentRW<Velocity>(playerEntity);
                velocity.ValueRW.Lateral += playerBounce;
            }

            if (hitEntity == Entity.Null)
                return;

            // Running into the back of an emergency vehicle is like running into
            // any other car. Everything else it does to the player is a shove
            bool brush = hitEmergency && hit.Side.y <= 0f;
            bool fatal = !brush && hit.ClosingSpeed > VehicleContact.TrafficCrashSpeed;
            if (hitEmergency)
            {
                // A run that is paused or idle under the autopilot loses nothing
                bool playerDriving = !SystemAPI.HasComponent<Autopilot>(playerEntity) ||
                                     !SystemAPI.GetComponent<Autopilot>(playerEntity).Enabled;

                if (playerDriving && SystemAPI.HasComponent<RiskState>(playerEntity))
                {
                    var risk = SystemAPI.GetComponentRW<RiskState>(playerEntity);
                    risk.ValueRW.Value = 0f;
                }

                fatal |= hit.Side.y < 0f && VehicleContact.EmergencyRamWrecks(
                    SystemAPI.GetComponent<PlayerInput>(playerEntity).Brake > VehicleDynamics.PedalDeadzone,
                    playerVelocity.Forward,
                    SystemAPI.GetComponent<DamageState>(playerEntity).Total,
                    SystemAPI.GetComponent<Crashable>(playerEntity).CrashThreshold);

                if (brush && (!fatal || !playerDriving))
                    ShoveAside(ref state, playerEntity, playerPos.z, playerVelocity.Forward, hit.Side.x, busyLanes, shoveSeconds);
            }

            // The harder of this frame's hits wins over a road hazard's
            var collision = SystemAPI.GetComponentRW<CollisionEvent>(playerEntity);
            if (fatal || !collision.ValueRO.Occurred || hit.ClosingSpeed > collision.ValueRO.ImpactSpeed)
            {
                collision.ValueRW = new CollisionEvent
                {
                    Occurred = true,
                    OtherEntity = hitEntity,
                    ImpactSpeed = hit.ClosingSpeed,
                    Normal = hitNormal,
                    ContactPoint = hitPoint,
                    LocalNormal = math.rotate(math.inverse(playerRot), hitNormal),
                    RoadNormal = -hit.Side,
                    Severity = brush ? VehicleContact.EmergencySeverity : VehicleContact.TrafficSeverity,
                    MassFactor = VehicleContact.VehicleMassFactor,
                    WithVehicle = true,
                    Fatal = fatal
                };
            }

            // Sparks, impact flash and scrape audio
            if (SystemAPI.HasBuffer<CollisionEffectEvent>(playerEntity))
            {
                SystemAPI.GetBuffer<CollisionEffectEvent>(playerEntity).Add(new CollisionEffectEvent
                {
                    Position = hitPoint,
                    Normal = hitNormal,
                    RelativeVelocity = -hitNormal * hit.ClosingSpeed,
                    Impulse = hit.ClosingSpeed,
                    Type = CollisionType.VehicleVehicle
                });
            }
        }

        /// <summary>
        /// Forces the player into the next lane, as quick as a lane change gets
        /// at this speed. Without room on either side the player keeps the lane.
        /// </summary>
        private void ShoveAside(ref SystemState state, Entity player, float playerZ, float speed,
            float hitSide, int busyLanes, float shoveSeconds)
        {
            var steering = SystemAPI.GetComponentRW<SteeringState>(player);
            if (steering.ValueRO.ChangingLanes)
                return;

            foreach (var (transform, hazard) in
                SystemAPI.Query<RefRO<WorldTransform>, RefRO<Hazard>>()
                    .WithAll<HazardTag>())
            {
                if (!hazard.ValueRO.Hit &&
                    WayThrough.BlocksChange(transform.ValueRO.Position.z - playerZ, speed, shoveSeconds))
                {
                    busyLanes |= 1 << math.clamp(hazard.ValueRO.Lane, 0, 31);
                }
            }

            var laneFollower = SystemAPI.GetComponentRW<LaneFollower>(player);
            int lane = laneFollower.ValueRO.CurrentLane;
            int direction = VehicleContact.SideWithRoom(lane, GameConstants.DefaultNumLanes, hitSide, busyLanes);
            if (direction == 0)
                return;

            steering.ValueRW.ChangingLanes = true;
            steering.ValueRW.LaneChangeAborting = false;
            steering.ValueRW.LaneChangeTimer = 0f;
            steering.ValueRW.LaneChangeDuration = HazardPlacement.LaneChangeDuration(speed);
            steering.ValueRW.LaneChangeDir = direction;
            laneFollower.ValueRW.TargetLane = lane + direction;
        }

        /// <summary>
        /// The road at the given Z: centre point, directions and half width.
        /// False if no segment covers it.
        /// </summary>
        private bool FindRoadFrame(ref SystemState state, float z, out float3 centre,
            out float3 forward, out float3 right, out float halfWidth)
        {
            foreach (var (segment, spline) in
                SystemAPI.Query<RefRO<TrackSegment>, RefRO<HermiteSpline>>()
                    .WithAll<TrackSegmentTag>())
            {
                if (z < segment.ValueRO.StartZ || z > segment.ValueRO.EndZ)
                    continue;

                HermiteSpline s = spline.ValueRO;
                float t = SplineUtilities.ParameterAtZ(s.P0, s.T0, s.P1, s.T1, z);
                SplineUtilities.BuildFrameAtT(s.P0, s.T0, s.P1, s.T1, t,
                    out centre, out forward, out right, out _);
                halfWidth = segment.ValueRO.NumLanes * GameConstants.LaneWidth * 0.5f;
                return true;
            }

            centre = float3.zero;
            forward = new float3(0f, 0f, 1f);
            right = new float3(1f, 0f, 0f);
            halfWidth = 0f;
            return false;
        }
    }
}

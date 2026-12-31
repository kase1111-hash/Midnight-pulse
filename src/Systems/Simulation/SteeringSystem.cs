// ============================================================================
// Nightflow - Steering & Lane Transition System
// Execution Order: 3 (Simulation Group)
// ============================================================================

using Unity.Entities;
using Unity.Burst;
using Unity.Mathematics;
using Unity.Collections;
using Nightflow.Components;
using Nightflow.Tags;
using Nightflow.Config;

namespace Nightflow.Systems
{
    /// <summary>
    /// The player car's steering: smooths the steering angle, runs the player's
    /// lane changes and those the autopilot asks for.
    ///
    /// The player's own (PlayerSteering): turning the wheel past |s| > 0.35 moves
    /// the car, whatever is on the road. This system works out how much room the
    /// others leave, LaneMagnetismSystem moves the car as far as that goes.
    ///
    /// The autopilot's (SteeringState.LaneChangeRequested) are timed:
    /// - only if the target lane exists and nobody is in the way
    /// - λ(t) = 3t² - 2t³ (smoothstep) over AutopilotLogic.LaneChangeDuration
    /// A player who takes the wheel can steer out of one at any time.
    /// </summary>
    [BurstCompile]
    [UpdateInGroup(typeof(SimulationSystemGroup))]
    [UpdateAfter(typeof(LaneBlockingSystem))]
    public partial struct SteeringSystem : ISystem
    {
        // Fallback for a timed change without a duration
        private const float BaseDuration = HazardPlacement.LaneChangeBaseDuration;
        private const int NumLanes = 4;

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            float deltaTime = SystemAPI.Time.DeltaTime;

            // =============================================================
            // Everybody Else On The Road
            // =============================================================

            var others = new NativeList<RoadUser>(Allocator.Temp);

            foreach (var (transform, laneFollower, velocity, shape, entity) in
                SystemAPI.Query<RefRO<WorldTransform>, RefRO<LaneFollower>, RefRO<Velocity>, RefRO<CollisionShape>>()
                    .WithAny<TrafficVehicleTag, EmergencyVehicleTag>()
                    .WithEntityAccess())
            {
                others.Add(new RoadUser
                {
                    Z = transform.ValueRO.Position.z,
                    Speed = velocity.ValueRO.Forward,
                    Lane = laneFollower.ValueRO.CurrentLane,
                    TargetLane = laneFollower.ValueRO.TargetLane,
                    Body = new SideObstacle
                    {
                        Offset = laneFollower.ValueRO.LateralOffset,
                        GoalOffset = PlayerSteering.LaneCentre(laneFollower.ValueRO.TargetLane),
                        HalfSize = shape.ValueRO.Size.xz,
                        Traffic = SystemAPI.HasComponent<TrafficVehicleTag>(entity)
                    }
                });
            }

            foreach (var (transform, hazard) in
                SystemAPI.Query<RefRO<WorldTransform>, RefRO<Hazard>>()
                    .WithAll<HazardTag>())
            {
                // Knocked away already
                if (hazard.ValueRO.Hit)
                    continue;

                int lane = math.clamp(hazard.ValueRO.Lane, 0, NumLanes - 1);
                others.Add(new RoadUser
                {
                    Z = transform.ValueRO.Position.z,
                    Lane = lane,
                    TargetLane = lane,
                    Body = new SideObstacle
                    {
                        Offset = hazard.ValueRO.LateralOffset,
                        GoalOffset = hazard.ValueRO.LateralOffset,
                        HalfSize = hazard.ValueRO.HalfSize
                    }
                });
            }

            // =============================================================
            // Process Player Steering
            // =============================================================

            foreach (var (input, steeringState, laneFollower, velocity, transform, damage, entity) in
                SystemAPI.Query<RefRO<PlayerInput>, RefRW<SteeringState>,
                               RefRW<LaneFollower>, RefRO<Velocity>, RefRO<WorldTransform>,
                               RefRO<DamageState>>()
                    .WithAll<PlayerVehicleTag>()
                    .WithNone<CrashedTag>()
                    .WithEntityAccess())
            {
                float steerInput = input.ValueRO.Steer;
                float myZ = transform.ValueRO.Position.z;
                float mySpeed = velocity.ValueRO.Forward;

                // =============================================================
                // Phase 2 Damage: Steering Component Effects
                // =============================================================
                // Optional components; default to full health when absent

                var health = SystemAPI.HasComponent<ComponentHealth>(entity)
                    ? SystemAPI.GetComponent<ComponentHealth>(entity)
                    : ComponentHealth.FullHealth;
                var failures = SystemAPI.HasComponent<ComponentFailureState>(entity)
                    ? SystemAPI.GetComponent<ComponentFailureState>(entity)
                    : default;

                // Steering health affects responsiveness
                // At full health: normal steering response
                // At 50% health: reduced max angle, slower response
                // At failure: severely limited steering
                float steeringHealthFactor = failures.HasFailed(ComponentFailures.Steering)
                    ? 0.15f  // Steering failed: severely limited control
                    : 0.3f + (health.Steering * 0.7f);  // Gradual degradation

                // Front damage also reduces steering (from original spec)
                float frontDamageFactor = 1f - (damage.ValueRO.Front * 0.4f);

                // Combined steering modifier
                float steeringModifier = steeringHealthFactor * frontDamageFactor;

                // =============================================================
                // Steering Smoothing
                // =============================================================

                // Apply steering modifier to max angle
                float maxSteerAngle = math.PI * 0.25f * steeringModifier; // Max 45 degrees, reduced by damage
                steeringState.ValueRW.TargetAngle = steerInput * maxSteerAngle;

                // Steering health affects response speed (lower health = slower response)
                float smoothness = steeringState.ValueRO.Smoothness;
                if (smoothness <= 0) smoothness = 8f;
                smoothness *= steeringHealthFactor;  // Damaged steering is slower

                float currentAngle = steeringState.ValueRO.CurrentAngle;
                float targetAngle = steeringState.ValueRO.TargetAngle;

                // Exponential smoothing
                float blendFactor = 1f - math.exp(-deltaTime * smoothness);
                steeringState.ValueRW.CurrentAngle = math.lerp(currentAngle, targetAngle, blendFactor);

                // =============================================================
                // The Player's Lane Changes
                // =============================================================

                bool autopilot = SystemAPI.HasComponent<Autopilot>(entity) &&
                                 SystemAPI.GetComponent<Autopilot>(entity).Enabled;
                var traction = SystemAPI.HasComponent<TractionState>(entity)
                    ? SystemAPI.GetComponent<TractionState>(entity)
                    : default;
                float quickness = VehicleDynamics.SteerQuickness(input.ValueRO.SteerSensitivity);
                SideGrip grip = PlayerSteering.Grip(mySpeed, traction.Grip, traction.CurveAccel, quickness,
                    laneFollower.ValueRO.MagnetStrength);

                SideRoom room = PlayerSteering.OpenRoad(laneFollower.ValueRO.LateralOffset);
                bool pressed = false;
                if (autopilot)
                {
                    // It keeps clear of the others in its own way
                    PlayerSteering.LetGo(ref steeringState.ValueRW, laneFollower.ValueRO);
                }
                else
                {
                    pressed = PlayerSteering.TurnWheel(ref steeringState.ValueRW, steerInput, deltaTime);

                    float yaw = SystemAPI.HasComponent<DriftState>(entity)
                        ? SystemAPI.GetComponent<DriftState>(entity).YawOffset
                        : 0f;
                    float2 halfSize = VehicleContact.YawedHalfSize(
                        new float2(VehicleContact.PlayerHalfWidth, VehicleContact.PlayerHalfLength), yaw);
                    int driversSide = PlayerSteering.DriversSide(steeringState.ValueRO, laneFollower.ValueRO);
                    float sideSpeed = PlayerSteering.FullSideSpeed(mySpeed, grip, driversSide, quickness);
                    float startTime = PlayerSteering.StartTime(sideSpeed, velocity.ValueRO.Lateral, grip, driversSide);

                    for (int i = 0; i < others.Length; i++)
                    {
                        SideObstacle body = others[i].Body;
                        body.Along = others[i].Z - myZ;
                        body.Closing = mySpeed - others[i].Speed;
                        PlayerSteering.KeepClear(ref room, body, laneFollower.ValueRO.LateralOffset, halfSize,
                            laneFollower.ValueRO.CurrentLane, sideSpeed, startTime, driversSide);
                    }
                    PlayerSteering.PushPast(ref room, laneFollower.ValueRO.LateralOffset, halfSize, driversSide);
                }

                steeringState.ValueRW.Taken = new float2(
                    room.Left + PlayerSteering.MaxRoadOffset,
                    PlayerSteering.MaxRoadOffset - room.Right);

                // The autopilot sees the player's last lane change through
                if (!autopilot || steeringState.ValueRO.Steered)
                {
                    PlayerSteering.Steer(ref steeringState.ValueRW, ref laneFollower.ValueRW, pressed,
                        velocity.ValueRO.Lateral, grip, room, NumLanes);
                }

                // =============================================================
                // The Autopilot's Lane Changes
                // =============================================================

                if (steeringState.ValueRO.ChangingLanes)
                {
                    // A change is already in flight; drop any queued request
                    steeringState.ValueRW.LaneChangeRequested = false;

                    if (!steeringState.ValueRO.Steered)
                    {
                        steeringState.ValueRW.LaneChangeTimer += deltaTime;

                        float duration = steeringState.ValueRO.LaneChangeDuration;
                        if (duration <= 0) duration = BaseDuration;

                        if (steeringState.ValueRO.LaneChangeTimer >= duration)
                        {
                            steeringState.ValueRW.ChangingLanes = false;
                            steeringState.ValueRW.LaneChangeTimer = 0f;
                            laneFollower.ValueRW.CurrentLane = laneFollower.ValueRO.TargetLane;
                        }
                    }
                }
                else if (steeringState.ValueRO.LaneChangeRequested)
                {
                    int direction = math.clamp(steeringState.ValueRO.LaneChangeDirection, -1, 1);
                    int targetLane = laneFollower.ValueRO.CurrentLane + direction;
                    steeringState.ValueRW.LaneChangeRequested = false;
                    steeringState.ValueRW.LaneChangeDirection = 0;

                    if (direction != 0 && targetLane >= 0 && targetLane < NumLanes)
                    {
                        // Calmer near the speed the tyres can hold (up to
                        // LaneChangeMaxDuration), so a worn car never squeals
                        float duration = AutopilotLogic.LaneChangeDuration(mySpeed, GameFlowLogic.SuspendedRunHoldSpeed(
                            VehicleDynamics.GripShare(
                                health.Tires, failures.HasFailed(ComponentFailures.Tires),
                                health.Suspension, failures.HasFailed(ComponentFailures.Suspension))));

                        if (!IsLaneBlocked(myZ, mySpeed, duration, targetLane, others))
                        {
                            steeringState.ValueRW.ChangingLanes = true;
                            steeringState.ValueRW.Steered = false;
                            steeringState.ValueRW.LaneChangeAborting = false;
                            steeringState.ValueRW.LaneChangeTimer = 0f;
                            steeringState.ValueRW.LaneChangeDuration = duration;
                            steeringState.ValueRW.LaneChangeDir = direction;

                            laneFollower.ValueRW.TargetLane = targetLane;
                        }
                    }
                }

                // =============================================================
                // Steering Attenuation During A Timed Lane Change
                // =============================================================

                if (steeringState.ValueRO.ChangingLanes && !steeringState.ValueRO.Steered)
                {
                    // s_effective = s × (1 - λ)
                    // Reduce steering influence during transition
                    float t = steeringState.ValueRO.LaneChangeTimer /
                             math.max(steeringState.ValueRO.LaneChangeDuration, 0.1f);
                    float lambda = t * t * (3f - 2f * t); // smoothstep

                    float attenuation = 1f - lambda * 0.5f;
                    steeringState.ValueRW.CurrentAngle *= attenuation;
                }
            }

            // Traffic lane changes are advanced and completed by
            // TrafficMovementSystem alone (advancing them here as well ran
            // every traffic lane change at double speed)

            others.Dispose();
        }

        /// <summary>
        /// The window ahead (WayThrough.BlocksChange) is the one HazardPlacement
        /// keeps two lanes free in. It scales with speed, but unlike a fixed
        /// number of seconds it never refuses a change because of something far
        /// down the road.
        /// </summary>
        private static bool IsLaneBlocked(float myZ, float mySpeed, float laneChangeDuration, int targetLane,
                                          in NativeList<RoadUser> others)
        {
            for (int i = 0; i < others.Length; i++)
            {
                RoadUser other = others[i];

                // A car changing lanes takes up both of them
                if ((other.Lane == targetLane || other.TargetLane == targetLane) &&
                    WayThrough.BlocksChange(other.Z - myZ, mySpeed - other.Speed, laneChangeDuration))
                {
                    return true;
                }
            }
            return false;
        }

        private struct RoadUser
        {
            public float Z;
            public float Speed;
            public int Lane;
            public int TargetLane;
            public SideObstacle Body;
        }
    }
}

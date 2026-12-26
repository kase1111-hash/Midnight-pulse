// ============================================================================
// Nightflow - Emergency Vehicle System
// Execution Order: 11 (Simulation Group)
// ============================================================================

using Unity.Entities;
using Unity.Burst;
using Unity.Mathematics;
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
    /// Escalation: If u > 0.6 AND time > 1.5s → aggressive overtake
    ///
    /// d_l is measured across the road, not along world x: the road curves away
    /// from x = 0, so world x says nothing about which lane a car is in.
    /// </summary>
    [BurstCompile]
    [UpdateInGroup(typeof(SimulationSystemGroup))]
    [UpdateAfter(typeof(TrafficAISystem))]
    [UpdateAfter(typeof(EmergencySpawnSystem))]  // puts a new vehicle on the road in the frame it appears
    public partial struct EmergencyVehicleSystem : ISystem
    {
        // Emergency vehicle parameters
        private const float EmergencySpeed = 45f;         // m/s - faster than traffic
        private const float OvertakeMargin = 12f;         // m/s - always faster than the player
        private const float DetectionDistance = 120f;     // meters behind player (d_max)
        private const float DetectionWidth = 7f;          // meters lateral
        // GameConstants.LaneWidth uses GameConstants.GameConstants.LaneWidth

        // Avoidance parameters
        private const float AvoidStrength = 0.8f;         // k_a
        private const float PlayerMinOverride = 0.3f;     // Minimum player control
        private const float WarningTime = 1.5f;           // seconds before escalation

        // Urgency thresholds
        private const float EscalationUrgency = 0.6f;
        private const float EscalationTime = 1.5f;        // seconds of pressure before aggressive

        // Light boost
        private const float BaseFlashRate = 4f;
        private const float EscalatedFlashRate = 8f;
        private const float LightIntensityBoost = 3f;

        // Road following
        private const float RideHeight = 0.5f;            // m above the road surface, like all traffic
        private const float LateralResponse = 8f;         // 1/s
        private const float MaxLateralSpeed = 6f;         // m/s

        // Still up against the player's rear bumper with this much air (m)
        private const float BumperMargin = 0.1f;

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
                    new float2(VehicleContact.EmergencyHalfWidth, VehicleContact.EmergencyHalfLength) +
                    BumperMargin;
                playerEntity = entity;
                break;
            }

            if (playerEntity == Entity.Null)
                return;

            // Emergencies must still reach a player who is flat out at the top
            // end, or they sit behind forever and the late run loses them
            float emergencySpeed = math.max(EmergencySpeed, playerSpeed + OvertakeMargin);

            // =============================================================
            // Update Emergency Vehicles
            // =============================================================

            foreach (var (emergencyAI, velocity, transform, laneFollower, steeringState, lightEmitter, contactState) in
                SystemAPI.Query<RefRW<EmergencyAI>, RefRW<Velocity>,
                               RefRW<WorldTransform>, RefRW<LaneFollower>,
                               RefRW<SteeringState>, RefRW<LightEmitter>,
                               RefRO<VehicleContactState>>()
                    .WithAll<EmergencyVehicleTag>())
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

                // Maintain emergency speed. After ramming the player it stays
                // behind the bumper until one of them is out of the way
                // (VehicleCollisionSystem deals out the hit)
                bool onBumper = contactState.ValueRO.Hit && dF > 0f &&
                                dF < bumperReach.y + emergencySpeed * deltaTime &&
                                math.abs(dL) < bumperReach.x;
                velocity.ValueRW.Forward = onBumper ? math.min(playerSpeed, emergencySpeed) : emergencySpeed;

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
                        // Player hasn't yielded - go aggressive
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
                // Lane Selection
                // =============================================================

                int currentLane = laneFollower.ValueRO.CurrentLane;

                if (!steeringState.ValueRO.ChangingLanes)
                {
                    int targetLane = currentLane;

                    // Go around the player: only when it is in the way, and into
                    // the next lane. A vehicle that already has a lane of its own
                    // keeps it, or it would cut across the player's
                    bool playerInTheWay = playerLane == currentLane || playerTargetLane == currentLane;
                    bool timeToPass = emergencyAI.ValueRO.AggressiveOvertake ||
                                      (dF > 20f && dF < 100f) || onBumper;

                    if (playerInTheWay && dF > 0f && timeToPass)
                    {
                        targetLane = (currentLane <= 1) ? currentLane + 1 : currentLane - 1;

                        // Not into the lane the player is making for. The one it
                        // is leaving will be free by then
                        if (targetLane == playerTargetLane)
                            targetLane = currentLane * 2 - targetLane;
                    }

                    if (targetLane != currentLane && targetLane >= 0 && targetLane <= 3)
                    {
                        steeringState.ValueRW.ChangingLanes = true;
                        steeringState.ValueRW.LaneChangeTimer = 0f;
                        steeringState.ValueRW.LaneChangeDuration = 0.6f;
                        steeringState.ValueRW.LaneChangeDir = targetLane > currentLane ? 1 : -1;
                        laneFollower.ValueRW.TargetLane = targetLane;
                    }
                }

                // =============================================================
                // Lane Change Progress
                // =============================================================

                if (steeringState.ValueRO.ChangingLanes)
                {
                    steeringState.ValueRW.LaneChangeTimer += deltaTime;

                    float t = steeringState.ValueRO.LaneChangeTimer /
                             steeringState.ValueRO.LaneChangeDuration;

                    if (t >= 1f)
                    {
                        steeringState.ValueRW.ChangingLanes = false;
                        steeringState.ValueRW.LaneChangeTimer = 0f;
                        laneFollower.ValueRW.CurrentLane = laneFollower.ValueRO.TargetLane;
                    }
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
            }

            // =============================================================
            // Update Player Emergency Detection
            // =============================================================

            foreach (var (detection, transform, laneFollower, input) in
                SystemAPI.Query<RefRW<EmergencyDetection>, RefRO<WorldTransform>,
                               RefRO<LaneFollower>, RefRO<PlayerInput>>()
                    .WithAll<PlayerVehicleTag>())
            {
                detection.ValueRW.NearestDistance = float.MaxValue;
                detection.ValueRW.ApproachingFromBehind = false;
                detection.ValueRW.Urgency = 0f;
                detection.ValueRW.AvoidanceOffset = 0f;

                foreach (var (emergencyAI, emergencyTransform, emergencyLane) in
                    SystemAPI.Query<RefRO<EmergencyAI>, RefRO<WorldTransform>, RefRO<LaneFollower>>()
                        .WithAll<EmergencyVehicleTag>())
                {
                    float3 toEmergency = emergencyTransform.ValueRO.Position - transform.ValueRO.Position;
                    float dF = -toEmergency.z; // Positive = emergency behind
                    float dL = emergencyLane.ValueRO.LateralOffset - laneFollower.ValueRO.LateralOffset;

                    // Check if in detection cone
                    if (dF > 0 && dF < DetectionDistance && math.abs(dL) < DetectionWidth)
                    {
                        if (dF < detection.ValueRO.NearestDistance)
                        {
                            detection.ValueRW.NearestDistance = dF;
                            detection.ValueRW.ApproachingFromBehind = true;
                            detection.ValueRW.EmergencyLane = emergencyLane.ValueRO.CurrentLane;
                            detection.ValueRW.TimeToArrival = dF / math.max(1f, emergencySpeed - playerSpeed);

                            // Calculate urgency
                            float urgency = math.saturate(1f - dF / DetectionDistance);
                            detection.ValueRW.Urgency = urgency;

                            // =============================================================
                            // Calculate Avoidance Offset
                            // dir = -sign(d_l)
                            // x_avoid = dir × min(k_a × u × w, x_max)
                            // Player override: m_player = clamp(1 - |s|, 0.3, 1)
                            // =============================================================

                            float dir = -math.sign(dL);
                            if (math.abs(dL) < 0.1f)
                            {
                                // Emergency directly behind - pick a side
                                dir = (emergencyLane.ValueRO.CurrentLane <= 1) ? 1f : -1f;
                            }

                            float avoidOffset = dir * math.min(AvoidStrength * urgency * GameConstants.LaneWidth,
                                VehicleDynamics.MaxYieldOffset);

                            // Apply player steering override
                            float playerOverride = math.clamp(1f - math.abs(input.ValueRO.Steer),
                                                             PlayerMinOverride, 1f);
                            avoidOffset *= playerOverride;

                            detection.ValueRW.AvoidanceOffset = avoidOffset;
                        }
                    }
                }

                // Set warning state
                detection.ValueRW.WarningActive = detection.ValueRO.ApproachingFromBehind &&
                                                   detection.ValueRO.TimeToArrival < WarningTime * 2f;
            }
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

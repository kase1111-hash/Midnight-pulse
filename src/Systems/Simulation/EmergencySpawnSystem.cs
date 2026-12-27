// ============================================================================
// Nightflow - Emergency Vehicle Spawn System
// Execution Order: 3 (Simulation Group)
// ============================================================================

using Unity.Entities;
using Unity.Burst;
using Unity.Mathematics;
using Unity.Collections;
using Nightflow.Components;
using Nightflow.Tags;
using Nightflow.Config;
using Nightflow.Utilities;

namespace Nightflow.Systems
{
    /// <summary>
    /// Spawns emergency vehicles behind the player at intervals.
    /// Emergency frequency follows the run's DifficultyCurve for progressive tension.
    ///
    /// Emergency vehicles approach from behind, creating pressure to yield.
    /// They despawn after passing the player.
    /// </summary>
    [BurstCompile]
    [UpdateInGroup(typeof(SimulationSystemGroup))]
    [UpdateAfter(typeof(TrackGenerationSystem))]
    public partial struct EmergencySpawnSystem : ISystem
    {
        // Spawn parameters
        private const float BaseSpawnInterval = 45f;      // seconds between spawns (divided by curve frequency)
        private const float SpawnDistanceBehind = 200f;   // meters behind player
        private const float SpawnSpacing = 20f;           // meters to another emergency vehicle
        private const float DespawnDistanceAhead = 100f;  // meters ahead after passing
        private const float DespawnDistanceBehind = 250f; // meters behind: dropped back, a new one starts closer
        // GameConstants.LaneWidth uses GameConstants.GameConstants.LaneWidth

        // Spawn limits
        private const int MaxActiveEmergencies = 2;

        // State
        private float _spawnTimer;
        private Random _random;
        private int _spawnCount;

        [BurstCompile]
        public void OnCreate(ref SystemState state)
        {
            _spawnTimer = BaseSpawnInterval * 0.5f; // First spawn earlier
            _random = new Random(31337);
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            float deltaTime = SystemAPI.Time.DeltaTime;

            // Get player state
            float3 playerPos = float3.zero;
            float playerSpeed = 0f;
            float distanceTraveled = 0f;
            float timeSurvived = 0f;
            bool playerActive = false;

            foreach (var (transform, velocity, scoreSession, summary) in
                SystemAPI.Query<RefRO<WorldTransform>, RefRO<Velocity>, RefRO<ScoreSession>, RefRO<ScoreSummary>>()
                    .WithAll<PlayerVehicleTag>()
                    .WithNone<CrashedTag>())
            {
                playerPos = transform.ValueRO.Position;
                playerSpeed = velocity.ValueRO.Forward;
                if (scoreSession.ValueRO.Active)
                {
                    // After a run its numbers stay until the next one starts
                    distanceTraveled = scoreSession.ValueRO.Distance;
                    timeSurvived = summary.ValueRO.TimeSurvived;
                }
                // The world stays alive in every state (menus, autopilot, idle):
                // only a crashed vehicle (CrashedTag) pauses spawning briefly.
                playerActive = true;
                break;
            }

            if (!playerActive)
                return;

            var ecb = new EntityCommandBuffer(Allocator.Temp);

            try
            {
                // =============================================================
                // Count Active Emergencies & Despawn Passed Ones
                // =============================================================

                int activeCount = 0;
                bool spawnClear = true;
                float despawnZ = playerPos.z + DespawnDistanceAhead;
                float despawnBehindZ = playerPos.z - DespawnDistanceBehind;
                float overtakenZ = playerPos.z - EmergencyVehicleSystem.ClearedDistance;

                foreach (var (emergencyAI, transform, entity) in
                    SystemAPI.Query<RefRO<EmergencyAI>, RefRO<WorldTransform>>()
                        .WithAll<EmergencyVehicleTag>()
                        .WithEntityAccess())
                {
                    // One that got past and was overtaken again does not keep coming back
                    float behindZ = emergencyAI.ValueRO.Passed ? overtakenZ : despawnBehindZ;

                    if (transform.ValueRO.Position.z > despawnZ ||
                        transform.ValueRO.Position.z < behindZ)
                    {
                        // Emergency has passed player (or fell hopelessly behind), despawn
                        ecb.DestroyEntity(entity);
                    }
                    else
                    {
                        activeCount++;

                        // Not inside one that is held up back there
                        spawnClear &= math.abs(playerPos.z - SpawnDistanceBehind - transform.ValueRO.Position.z) > SpawnSpacing;
                    }
                }

                // =============================================================
                // Spawn Timer
                // =============================================================

                // Calculate spawn interval from the run's difficulty curve
                DifficultyLevels levels = DifficultyCurve.Evaluate(distanceTraveled, timeSurvived);
                float currentInterval = BaseSpawnInterval / levels.EmergencyFrequencyScale;

                _spawnTimer -= deltaTime;

                if (_spawnTimer <= 0 && activeCount < MaxActiveEmergencies && spawnClear)
                {
                    // Pick a lane (prefer outside lanes for approach)
                    int lane = _random.NextBool() ? 0 : 3;
                    float spawnZ = playerPos.z - SpawnDistanceBehind;

                    foreach (var (segment, spline) in
                        SystemAPI.Query<RefRO<TrackSegment>, RefRO<HermiteSpline>>()
                            .WithAll<TrackSegmentTag>())
                    {
                        if (spawnZ < segment.ValueRO.StartZ || spawnZ > segment.ValueRO.EndZ)
                            continue;

                        HermiteSpline road = spline.ValueRO;
                        float t = SplineUtilities.ParameterAtZ(road.P0, road.T0, road.P1, road.T1, spawnZ);
                        SplineUtilities.BuildFrameAtT(road.P0, road.T0, road.P1, road.T1, t,
                            out float3 middle, out float3 forward, out float3 right, out float3 up);

                        float laneOffset = (lane - 1.5f) * GameConstants.LaneWidth;
                        SpawnEmergencyVehicle(ref ecb,
                            middle + right * laneOffset + up * EmergencyVehicleSystem.RideHeight,
                            quaternion.LookRotation(forward, up), lane, laneOffset, playerSpeed);
                        _spawnTimer = currentInterval;
                        break;
                    }
                }

                ecb.Playback(state.EntityManager);
            }
            finally
            {
                ecb.Dispose();
            }
        }

        private void SpawnEmergencyVehicle(ref EntityCommandBuffer ecb, float3 position, quaternion rotation,
            int lane, float laneOffset, float playerSpeed)
        {
            Entity emergency = ecb.CreateEntity();

            // Transform
            ecb.AddComponent(emergency, new WorldTransform
            {
                Position = position,
                Rotation = rotation
            });

            // Velocity
            ecb.AddComponent(emergency, new Velocity
            {
                Forward = EmergencyVehicleSystem.CruiseSpeed(playerSpeed, SpawnDistanceBehind),
                Lateral = 0f,
                Angular = 0f
            });

            // Lane follower
            ecb.AddComponent(emergency, new LaneFollower
            {
                CurrentLane = lane,
                TargetLane = lane,
                MagnetStrength = 12f,
                LateralOffset = laneOffset,
                SplineParameter = 0f
            });

            // Emergency AI
            ecb.AddComponent(emergency, new EmergencyAI
            {
                SirenActive = true,
                ApproachDistance = SpawnDistanceBehind,
                OvertakeBias = 0.5f,
                TargetVehicle = Entity.Null,
                Urgency = 0f,
                PressureTime = 0f,
                AggressiveOvertake = false,
                WantedSpeed = EmergencyVehicleSystem.CruiseSpeed(playerSpeed, 0f)
            });

            // Steering state for lane changes
            ecb.AddComponent(emergency, new SteeringState
            {
                CurrentAngle = 0f,
                TargetAngle = 0f,
                Smoothness = 8f,
                ChangingLanes = false,
                LaneChangeTimer = 0f,
                LaneChangeDuration = 0.8f,
                LaneChangeDir = 0
            });

            // Light emitter for siren
            ecb.AddComponent(emergency, new LightEmitter
            {
                Color = new float3(1f, 0.2f, 0.2f), // Red
                Intensity = 1f,
                Radius = 30f,
                Strobe = true,
                StrobeRate = 4f,
                StrobePhase = 0f
            });

            // Collision shape
            ecb.AddComponent(emergency, new CollisionShape
            {
                ShapeType = CollisionShapeType.Box,
                Size = new float3(VehicleContact.EmergencyHalfWidth, 0.8f, VehicleContact.EmergencyHalfLength),
                Offset = float3.zero
            });
            ecb.AddComponent(emergency, new VehicleContactState());

            // Siren (SirenAudioSystem) and off-screen threat signal. Every other one
            // is a police car, with ambulances and fire engines taking turns between
            SirenType siren = (_spawnCount & 1) == 0 ? SirenType.Police
                : (_spawnCount & 2) == 0 ? SirenType.Ambulance
                : SirenType.Fire;
            _spawnCount++;
            ecb.AddComponent(emergency, new SirenAudio
            {
                IsActive = true,
                Type = siren,
                Position = position
            });
            ecb.AddComponent(emergency, new OffscreenSignal());

            // Tags
            ecb.AddComponent<EmergencyVehicleTag>(emergency);
        }
    }
}

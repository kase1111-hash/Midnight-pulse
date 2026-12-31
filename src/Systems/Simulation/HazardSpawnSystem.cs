// ============================================================================
// Nightflow - Hazard Spawn System
// Execution Order: 2 (Simulation Group)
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
    /// Spawns and manages road hazards (debris, cones, barriers, crashed cars).
    /// Hazard density and lethality follow the run's DifficultyCurve.
    ///
    /// Hazard Classification (from spec):
    /// - Loose tire: Severity 0.2, Mass 0.1, Cosmetic
    /// - Debris: Severity 0.4, Mass 0.3, Mechanical
    /// - Cone: Severity 0.3, Mass 0.2, Cosmetic
    /// - Barrier: Severity 0.9, Mass 0.9, Lethal
    /// - Crashed car: Severity 1.0, Mass 1.0, Lethal
    /// </summary>
    [BurstCompile]
    [UpdateInGroup(typeof(SimulationSystemGroup))]
    [UpdateAfter(typeof(TrackGenerationSystem))]
    public partial struct HazardSpawnSystem : ISystem
    {
        // Spawn parameters
        private const float BaseSpawnRate = 0.015f;       // hazards per meter
        private const float MinSpawnDistance = 150f;      // meters ahead of player
        private const float MaxSpawnDistance = 400f;      // meters ahead
        private const float DespawnDistance = 50f;        // meters behind player
        private const float SpawnCheckInterval = 15f;     // check every 15 meters
        private const float SpawnLeadSeconds = 2f;        // At speed, place hazards at least this far ahead in time
        // GameConstants.LaneWidth uses GameConstants.GameConstants.LaneWidth
        // NumLanes uses GameConstants.DefaultNumLanes

        // Hazard type distribution (cumulative) - base values at normal difficulty
        // TODO: Add "near-miss" hazard placement that deliberately creates close calls for excitement
        private const float BaseTireChance = 0.20f;       // 20% loose tire
        private const float BaseDebrisChance = 0.50f;     // 30% debris (cumulative 50%)
        private const float BaseConeChance = 0.75f;       // 25% cones (cumulative 75%)
        private const float BaseBarrierChance = 0.92f;    // 17% barriers (cumulative 92%)
        // Remaining 8% = crashed car

        // Adaptive lethal hazard scaling
        private const float MinLethalChance = 0.05f;      // Minimum lethal hazard chance (easy)
        private const float MaxLethalChance = 0.35f;      // Maximum lethal hazard chance (hard)

        // Per-frame spawn limits to prevent entity explosion on lag spikes
        private const int MaxHazardsPerFrame = 5;

        // State tracking
        private Random _random;
        private float _furthestSpawnedZ;
        private float _currentAdaptiveDifficulty;
        private float _currentLethalScale;

        [BurstCompile]
        public void OnCreate(ref SystemState state)
        {
            _random = new Random(42069);
            _furthestSpawnedZ = 0f;
            _currentAdaptiveDifficulty = 1f;
            _currentLethalScale = 1f;
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            // =============================================================
            // Check Game Mode - Skip hazards in Freeflow mode
            // =============================================================
            GameMode currentMode = GameMode.Nightflow;
            foreach (var modeState in SystemAPI.Query<RefRO<GameModeState>>())
            {
                currentMode = modeState.ValueRO.CurrentMode;
                break;
            }

            // Freeflow mode = no hazards, just relaxed driving
            bool spawnHazards = currentMode != GameMode.Freeflow;

            // Get player position and distance traveled
            float3 playerPos = float3.zero;
            float playerSpeed = 0f;
            float distanceTraveled = 0f;
            float timeSurvived = 0f;
            bool playerActive = false;

            foreach (var (transform, scoreSession, summary, velocity) in
                SystemAPI.Query<RefRO<WorldTransform>, RefRO<ScoreSession>, RefRO<ScoreSummary>, RefRO<Velocity>>()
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

            // =============================================================
            // Get Adaptive Difficulty Modifier
            // =============================================================

            _currentAdaptiveDifficulty = 1f;
            foreach (var profile in SystemAPI.Query<RefRO<DifficultyProfile>>())
            {
                _currentAdaptiveDifficulty = profile.ValueRO.DifficultyModifier;
                break;
            }

            // Calculate current spawn rate from the run's difficulty curve + adaptive difficulty
            // The curve provides base progression, adaptive adjusts based on player skill
            DifficultyLevels levels = DifficultyCurve.Evaluate(distanceTraveled, timeSurvived);
            _currentLethalScale = levels.LethalScale;
            float currentSpawnRate = BaseSpawnRate * levels.HazardRateScale * _currentAdaptiveDifficulty;

            var ecb = new EntityCommandBuffer(Allocator.Temp);
            var segments = new NativeList<TrackSpan>(Allocator.Temp);
            var placed = new NativeList<float2>(Allocator.Temp);   // (z, lane) of every hazard on the road

            try
            {
                // Track spans, so hazards sit on the curving road rather than
                // on world-axis lanes the road has long since curved away from
                foreach (var (segment, spline) in
                    SystemAPI.Query<RefRO<TrackSegment>, RefRO<HermiteSpline>>()
                        .WithAll<TrackSegmentTag>())
                {
                    segments.Add(new TrackSpan
                    {
                        StartZ = segment.ValueRO.StartZ,
                        EndZ = segment.ValueRO.EndZ,
                        Spline = spline.ValueRO
                    });
                }

                // =============================================================
                // Despawn Hazards Behind Player
                // =============================================================

                float despawnZ = playerPos.z - DespawnDistance;
                foreach (var siren in SystemAPI.Query<RefRO<WorldTransform>>().WithAll<EmergencyVehicleTag>())
                {
                    // Out of sight, the road is cleared for it
                    if (siren.ValueRO.Position.z < playerPos.z)
                        despawnZ = playerPos.z - EmergencyVehicleSystem.ClearedDistance;
                }

                foreach (var (hazard, transform, entity) in
                    SystemAPI.Query<RefRO<Hazard>, RefRO<WorldTransform>>()
                        .WithAll<HazardTag>()
                        .WithEntityAccess())
                {
                    if (transform.ValueRO.Position.z < despawnZ)
                    {
                        ecb.DestroyEntity(entity);
                    }
                    else
                    {
                        placed.Add(new float2(transform.ValueRO.Position.z, hazard.ValueRO.Lane));
                    }
                }

                // =============================================================
                // Spawn New Hazards Ahead (skipped in Freeflow mode)
                // =============================================================

                // No terminal velocity: place hazards far enough ahead in time
                // that they come out of the fog, never pop in close at speed
                float spawnMin = math.max(MinSpawnDistance, math.max(playerSpeed, 0f) * SpawnLeadSeconds);
                float spawnMax = spawnMin + (MaxSpawnDistance - MinSpawnDistance);

                // ...but never past the road generated so far (unreachable in
                // practice: grip runs out long before ~375 m/s)
                float trackHorizon = (GameConstants.SegmentsAhead - 0.5f) * GameConstants.SegmentLength;
                spawnMax = math.min(spawnMax, trackHorizon);
                spawnMin = math.min(spawnMin, spawnMax - SpawnCheckInterval);

                // Initialize furthest spawned if needed
                if (_furthestSpawnedZ < playerPos.z + spawnMin)
                {
                    _furthestSpawnedZ = playerPos.z + spawnMin;
                }

                // Spawn hazards up to max distance (unless in Freeflow mode)
                // Limit spawns per frame to prevent entity explosion on lag spikes
                float targetZ = playerPos.z + spawnMax;
                int hazardsSpawnedThisFrame = 0;

                // Fairness: a stretch as long as a lane change must always stay
                // drivable. Sized for at least the reference fast speed (there is
                // no top speed): hazards spawn seconds out, and the player may
                // floor it before reaching them
                float window = HazardPlacement.SafetyWindow(math.max(playerSpeed, GameConstants.MaxForwardSpeed));

                while (_furthestSpawnedZ < targetZ && hazardsSpawnedThisFrame < MaxHazardsPerFrame)
                {
                    // Roll for spawn at this location (only if hazards are enabled)
                    if (spawnHazards && _random.NextFloat() < currentSpawnRate * SpawnCheckInterval &&
                        SpawnHazard(ref ecb, segments, ref placed, window, _furthestSpawnedZ))
                    {
                        hazardsSpawnedThisFrame++;
                    }

                    _furthestSpawnedZ += SpawnCheckInterval;
                }

                // If we hit the spawn limit, cap furthestSpawnedZ to prevent runaway catch-up
                // This ensures we don't accumulate a huge backlog during sustained lag
                if (hazardsSpawnedThisFrame >= MaxHazardsPerFrame && _furthestSpawnedZ < targetZ)
                {
                    // Skip ahead to maintain reasonable spawn density rather than catching up
                    float skipDistance = (targetZ - _furthestSpawnedZ) * 0.5f;
                    if (skipDistance > SpawnCheckInterval * 3)
                    {
                        _furthestSpawnedZ += skipDistance;
                    }
                }

                ecb.Playback(state.EntityManager);
            }
            finally
            {
                // Ensure native collections are always disposed, even on exception
                placed.Dispose();
                segments.Dispose();
                ecb.Dispose();
            }
        }

        private struct TrackSpan
        {
            public float StartZ;
            public float EndZ;
            public HermiteSpline Spline;
        }

        /// <summary>
        /// Spawns one hazard on the road at world depth z.
        /// Returns false (nothing spawned) when no generated segment covers z,
        /// or when every lane would turn that stretch into an unavoidable wall.
        /// </summary>
        private bool SpawnHazard(ref EntityCommandBuffer ecb, NativeList<TrackSpan> segments,
            ref NativeList<float2> placed, float window, float z)
        {
            // Lanes already blocked within one lane-change of z
            int blockedMask = 0;
            for (int i = 0; i < placed.Length; i++)
            {
                if (math.abs(placed[i].x - z) < window)
                    blockedMask |= 1 << (int)placed[i].y;
            }

            int allowedLanes = HazardPlacement.AllowedLanes(blockedMask, GameConstants.DefaultNumLanes);
            int lane = HazardPlacement.PickLane(allowedLanes, GameConstants.DefaultNumLanes, _random.NextFloat());
            if (lane < 0)
                return false;

            int spanIndex = -1;
            for (int i = 0; i < segments.Length; i++)
            {
                if (z >= segments[i].StartZ && z <= segments[i].EndZ && segments[i].EndZ > segments[i].StartZ)
                {
                    spanIndex = i;
                    break;
                }
            }

            if (spanIndex < 0)
                return false;

            TrackSpan span = segments[spanIndex];
            float t = SplineUtilities.ParameterAtZ(
                span.Spline.P0, span.Spline.T0, span.Spline.P1, span.Spline.T1, z);
            SplineUtilities.BuildFrameAtT(span.Spline.P0, span.Spline.T0, span.Spline.P1, span.Spline.T1, t,
                out float3 roadPos, out float3 forward, out float3 right, out float3 up);

            float laneOffset = (lane - 1.5f) * GameConstants.LaneWidth;

            // Select hazard type
            HazardType hazardType = SelectHazardType();
            float3 hazardSize = GetHazardSize(hazardType);

            // Lateral variance, but never poking into a neighbouring lane
            // (wide hazards like crashed cars get less wiggle room)
            float yaw = HazardPlacement.Yaw(hazardSize.xz, _random.NextFloat(0f, 1f));
            float maxVariance = HazardPlacement.LateralRoom(hazardSize.xz, yaw);
            float lateralVariance = _random.NextFloat(-maxVariance, maxVariance);
            float3 position = roadPos + right * (laneOffset + lateralVariance);

            float severity = GetSeverity(hazardType);
            float massFactor = GetMassFactor(hazardType);

            // Create hazard entity
            Entity hazard = ecb.CreateEntity();

            // Add components
            ecb.AddComponent(hazard, new WorldTransform
            {
                Position = position,
                Rotation = math.mul(quaternion.LookRotationSafe(forward, up),
                                    quaternion.RotateY(yaw))
            });

            ecb.AddComponent(hazard, new Hazard
            {
                Type = hazardType,
                Severity = severity,
                MassFactor = massFactor,
                Hit = false,
                Lane = lane,
                LateralOffset = laneOffset + lateralVariance,
                HalfSize = VehicleContact.YawedHalfSize(hazardSize.xz, yaw)
            });

            ecb.AddComponent(hazard, new CollisionShape
            {
                ShapeType = CollisionShapeType.Box,
                Size = hazardSize,
                Offset = float3.zero
            });

            // Off-screen threat signaling (OffScreenSignalingSystem / UISystem)
            ecb.AddComponent(hazard, new OffscreenSignal());

            // Add tag
            ecb.AddComponent<HazardTag>(hazard);
            placed.Add(new float2(z, lane));
            return true;
        }

        private HazardType SelectHazardType()
        {
            float roll = _random.NextFloat();

            // Adjust lethal hazard chance based on adaptive difficulty
            // At difficulty 0.5 (easy): lethal chance reduced to MinLethalChance
            // At difficulty 1.0 (normal): lethal chance at base rate (25%)
            // At difficulty 2.0 (hard): lethal chance increased to MaxLethalChance
            float difficultyFactor = math.saturate((_currentAdaptiveDifficulty - 0.5f) / 1.5f);
            float lethalChance = math.lerp(MinLethalChance, MaxLethalChance, difficultyFactor);

            // Fewer lethal hazards early in a run, more as it builds
            lethalChance = math.clamp(lethalChance * _currentLethalScale, MinLethalChance, MaxLethalChance);

            // Non-lethal hazards take up the remaining probability
            float nonLethalTotal = 1f - lethalChance;

            // Scale non-lethal distributions to fill remaining space
            // Original ratios: tire 20%, debris 30%, cone 25% = 75% non-lethal
            float tireRatio = 0.20f / 0.75f;
            float debrisRatio = 0.30f / 0.75f;
            float coneRatio = 0.25f / 0.75f;

            float tireChance = nonLethalTotal * tireRatio;
            float debrisChance = tireChance + nonLethalTotal * debrisRatio;
            float coneChance = debrisChance + nonLethalTotal * coneRatio;

            // Lethal hazards: barrier vs crashed car ratio remains 17:8
            float barrierRatio = 17f / 25f;

            if (roll < tireChance)
                return HazardType.LooseTire;
            else if (roll < debrisChance)
                return HazardType.Debris;
            else if (roll < coneChance)
                return HazardType.Cone;
            else if (roll < coneChance + lethalChance * barrierRatio)
                return HazardType.Barrier;
            else
                return HazardType.CrashedCar;
        }

        private float GetSeverity(HazardType type)
        {
            // From spec table
            switch (type)
            {
                case HazardType.LooseTire:
                    return 0.2f;
                case HazardType.Debris:
                    return 0.4f;
                case HazardType.Cone:
                    return 0.3f;
                case HazardType.Barrier:
                    return 0.9f;
                case HazardType.CrashedCar:
                    return 1.0f;
                default:
                    return 0.3f;
            }
        }

        private float GetMassFactor(HazardType type)
        {
            // From spec table
            switch (type)
            {
                case HazardType.LooseTire:
                    return 0.1f;
                case HazardType.Debris:
                    return 0.3f;
                case HazardType.Cone:
                    return 0.2f;
                case HazardType.Barrier:
                    return 0.9f;
                case HazardType.CrashedCar:
                    return 1.0f;
                default:
                    return 0.3f;
            }
        }

        private float3 GetHazardSize(HazardType type)
        {
            // Half-extents for collision box
            // These must match the mesh dimensions in ProceduralHazardMeshSystem
            switch (type)
            {
                case HazardType.LooseTire:
                    // Mesh: Radius=0.35, Width=0.25 (tire lying flat)
                    return new float3(0.35f, 0.35f, 0.125f);
                case HazardType.Debris:
                    // Mesh: Radius=0.4, flat debris pile
                    return new float3(0.4f, 0.15f, 0.4f);
                case HazardType.Cone:
                    // Mesh: Height=0.7, BaseRadius=0.2
                    return new float3(0.2f, 0.35f, 0.2f);
                case HazardType.Barrier:
                    // Mesh: Width=0.6, Height=0.9, Length=1.5
                    // Half-extents: (Width/2, Height/2, Length/2)
                    return new float3(0.3f, 0.45f, 0.75f);
                case HazardType.CrashedCar:
                    // Mesh: Width=1.8, Height=1.4, Length=4.5
                    // Half-extents: (Width/2, Height/2, Length/2)
                    return new float3(0.9f, 0.7f, 2.25f);
                default:
                    return new float3(0.5f, 0.3f, 0.5f);
            }
        }
    }
}

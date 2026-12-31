// ============================================================================
// Nightflow - Track Generation System
// Execution Order: 1 (Simulation Group - runs first)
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
    /// Builds the freeway ahead of the player from Hermite splines and removes it
    /// behind them. RoadPlan decides how the road winds; this system tells it how
    /// the run is going and turns its segments into entities.
    ///
    /// Every run starts on a calm road: while the screen is black between two
    /// runs, the winding road of the last one makes way for a new one.
    /// </summary>
    [BurstCompile]
    [UpdateInGroup(typeof(SimulationSystemGroup))]
    public partial struct TrackGenerationSystem : ISystem
    {
        // How much road there is: GameConstants.SegmentLength, SegmentsAhead and
        // SegmentsBehind. How it winds: RoadPlan

        /// <summary>
        /// A new road starts this far behind the car (m): the emergency vehicles
        /// come up from there.
        /// </summary>
        public const float RoadBehindStart = 250f;

        /// <summary>It is straight and level at least this far ahead of the car (m).</summary>
        public const float StraightAheadOfStart = 500f;

        private const int SamplesPerSegment = 20;         // spline resolution

        // Tunnel parameters
        private const float TunnelHeight = 6f;
        private const float TunnelWidth = 16f;

        // Overpass parameters
        private const float OverpassElevation = 8f;

        // Fork parameters
        private const float ForkAngle = 0.1f;            // radians
        private const float ForkStart = 0.3f;            // share of the segment

        // Without a session (tests)
        private const uint DefaultSeed = 12345u;

        // The end of the road and what comes next
        private RoadPlanState _plan;
        private int _nextSegmentIndex;
        private int _nextDash;

        // How many roads there were so far: each is different
        private uint _roads;

        // A new road is due in the frame after the screen turned black
        private bool _wasBlack;
        private bool _replaceRoad;

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            // =============================================================
            // Where the Car Is and How the Run Is Going
            // =============================================================

            float3 playerPosition = float3.zero;
            bool running = false;
            float runDistance = 0f;
            float runTime = 0f;
            float speed = 0f;
            float gripShare = 1f;

            foreach (var (transform, velocity, session, summary, autopilot, entity) in
                SystemAPI.Query<RefRO<WorldTransform>, RefRO<Velocity>, RefRO<ScoreSession>,
                                RefRO<ScoreSummary>, RefRO<Autopilot>>()
                    .WithAll<PlayerVehicleTag>()
                    .WithEntityAccess())
            {
                playerPosition = transform.ValueRO.Position;

                // After a run its numbers stay until the next one starts
                running = session.ValueRO.Active;
                if (running)
                {
                    runDistance = session.ValueRO.Distance;
                    runTime = summary.ValueRO.TimeSurvived;

                    // While the run is paused the autopilot drives more slowly,
                    // and the speed comes back afterwards
                    speed = math.max(velocity.ValueRO.Forward, autopilot.ValueRO.Enabled
                        ? autopilot.ValueRO.TargetSpeed
                        : autopilot.ValueRO.ResumeSpeed);

                    // One hit can cost the tires half their grip for the rest of
                    // the run: from then on the bends are built for such a car
                    if (SystemAPI.HasComponent<ComponentHealth>(entity) &&
                        SystemAPI.HasComponent<ComponentFailureState>(entity))
                    {
                        var health = SystemAPI.GetComponent<ComponentHealth>(entity);
                        var failures = SystemAPI.GetComponent<ComponentFailureState>(entity);
                        gripShare = VehicleDynamics.GripShare(
                            health.Tires, failures.HasFailed(ComponentFailures.Tires),
                            health.Suspension, failures.HasFailed(ComponentFailures.Suspension));
                    }
                }
                break;
            }

            GameMode mode = SystemAPI.TryGetSingleton<GameModeState>(out var modeState)
                ? modeState.CurrentMode
                : GameMode.Nightflow;

            // =============================================================
            // Time for a New Road?
            // =============================================================

            // The black picture shows a frame after the screen is said to be black.
            // By then the run is over as well, whichever way it ended
            bool isBlack = SystemAPI.TryGetSingleton<GameState>(out var flow)
                && flow.CrashPhase != CrashFlowPhase.None
                && flow.FadeAlpha >= 1f;
            bool replaceRoad = _replaceRoad;
            _replaceRoad = isBlack && !_wasBlack;
            _wasBlack = isBlack;

            bool newRoad = replaceRoad || _roads == 0;
            if (newRoad)
            {
                uint seed = SystemAPI.TryGetSingleton<ReplaySystemState>(out var replay)
                    ? replay.CurrentSeed
                    : DefaultSeed;

                float3 roadCenter = FindRoadCenter(ref state, playerPosition);
                _plan = RoadPlan.Start(
                    roadCenter - new float3(0f, 0f, RoadBehindStart), 0f,
                    RoadBehindStart + StraightAheadOfStart,
                    SplineUtilities.Hash(seed, _roads));
                _nextDash = 0;
                _roads++;
            }

            var ecb = new EntityCommandBuffer(Allocator.Temp);

            try
            {
                // =========================================================
                // Cull Segments Behind Player
                // =========================================================

                // Before the new ones come in, which only exist after the playback
                float cullZ = newRoad
                    ? float.PositiveInfinity
                    : playerPosition.z - GameConstants.SegmentsBehind * GameConstants.SegmentLength;

                foreach (var (segment, entity) in
                    SystemAPI.Query<RefRO<TrackSegment>>()
                        .WithAll<TrackSegmentTag>()
                        .WithEntityAccess())
                {
                    if (segment.ValueRO.EndZ < cullZ)
                    {
                        ecb.DestroyEntity(entity);
                    }
                }

                // Tunnel and overpass meshes are entities of their own: nothing
                // else removes them, so they leave together with their segment
                var segments = SystemAPI.GetComponentLookup<TrackSegment>(true);

                foreach (var (geometry, entity) in
                    SystemAPI.Query<RefRO<TunnelGeometry>>().WithEntityAccess())
                {
                    if (IsSegmentCulled(segments, geometry.ValueRO.ParentSegment, cullZ))
                    {
                        ecb.DestroyEntity(entity);
                    }
                }

                foreach (var (geometry, entity) in
                    SystemAPI.Query<RefRO<OverpassGeometry>>().WithEntityAccess())
                {
                    if (IsSegmentCulled(segments, geometry.ValueRO.ParentSegment, cullZ))
                    {
                        ecb.DestroyEntity(entity);
                    }
                }

                foreach (var (geometry, entity) in
                    SystemAPI.Query<RefRO<PillarGeometry>>().WithEntityAccess())
                {
                    if (IsSegmentCulled(segments, geometry.ValueRO.ParentSegment, cullZ))
                    {
                        ecb.DestroyEntity(entity);
                    }
                }

                if (newRoad)
                {
                    // What stood and drove on the old road goes with it
                    foreach (var (_, entity) in
                        SystemAPI.Query<RefRO<WorldTransform>>()
                            .WithAny<LightSourceTag, HazardTag>()
                            .WithEntityAccess())
                    {
                        ecb.DestroyEntity(entity);
                    }

                    foreach (var (_, entity) in
                        SystemAPI.Query<RefRO<WorldTransform>>()
                            .WithAny<TrafficVehicleTag, EmergencyVehicleTag>()
                            .WithEntityAccess())
                    {
                        ecb.DestroyEntity(entity);
                    }
                }

                // =========================================================
                // Generate New Segments Ahead
                // =========================================================

                float targetZ = playerPosition.z + GameConstants.SegmentsAhead * GameConstants.SegmentLength;

                while (_plan.Position.z < targetZ)
                {
                    float ahead = running ? _plan.Position.z - playerPosition.z : 0f;
                    RoadPlan.Outlook(runDistance, runTime, speed, ahead, mode,
                        out float level, out float speedThere);

                    CreateSegment(ref ecb, RoadPlan.Next(ref _plan, level, speedThere, gripShare), level);
                }

                ecb.Playback(state.EntityManager);
            }
            finally
            {
                // Ensure ECB is always disposed, even if an exception occurs
                ecb.Dispose();
            }
        }

        /// <summary>
        /// Whether a track segment is destroyed this frame or already gone.
        /// </summary>
        private static bool IsSegmentCulled(ComponentLookup<TrackSegment> segments, Entity segment, float cullZ)
        {
            return !segments.TryGetComponent(segment, out TrackSegment data) || data.EndZ < cullZ;
        }

        /// <summary>
        /// Middle of the road beside a point: a new road takes the place of the
        /// old one, so the car does not have to move. Without a road yet it is
        /// the middle of the world, at this z.
        /// </summary>
        private float3 FindRoadCenter(ref SystemState state, float3 place)
        {
            foreach (var (segment, spline) in
                SystemAPI.Query<RefRO<TrackSegment>, RefRO<HermiteSpline>>()
                    .WithAll<TrackSegmentTag>())
            {
                if (place.z < segment.ValueRO.StartZ || place.z > segment.ValueRO.EndZ)
                    continue;

                HermiteSpline s = spline.ValueRO;
                float t = SplineUtilities.ParameterAtZ(s.P0, s.T0, s.P1, s.T1, place.z);
                return SplineUtilities.EvaluatePosition(s.P0, s.T0, s.P1, s.T1, t);
            }

            return new float3(0f, 0f, place.z);
        }

        private void CreateSegment(ref EntityCommandBuffer ecb, RoadPiece piece, float level)
        {
            Entity segmentEntity = ecb.CreateEntity();

            ecb.AddComponent(segmentEntity, new TrackSegment
            {
                Index = _nextSegmentIndex,
                Type = (int)piece.Type,
                StartZ = piece.P0.z,
                EndZ = piece.P1.z,
                Length = piece.Length,
                FirstDash = _nextDash,
                NumLanes = GameConstants.DefaultNumLanes,
                Difficulty = level
            });

            _nextSegmentIndex++;
            _nextDash += (int)math.round(piece.Length / RoadPlan.Dash);

            // Initialize procedural mesh data (will be generated by ProceduralRoadMeshSystem)
            ecb.AddComponent(segmentEntity, new ProceduralMeshData
            {
                IsGenerated = false,
                VertexCount = 0,
                TriangleCount = 0,
                RoadWidth = GameConstants.RoadWidth,
                LengthSegments = 0,
                WidthSegments = 0,
                LODLevel = 0
            });

            ecb.AddComponent(segmentEntity, new HermiteSpline
            {
                P0 = piece.P0,
                P1 = piece.P1,
                T0 = piece.T0,
                T1 = piece.T1
            });

            ecb.AddComponent(segmentEntity, new WorldTransform
            {
                Position = piece.P0,
                Rotation = quaternion.LookRotationSafe(piece.T0, math.up())
            });

            // =============================================================
            // Add Mesh Buffers for ProceduralRoadMeshSystem
            // =============================================================

            // These buffers are required by ProceduralRoadMeshSystem.
            // Without them, the query won't match and meshes won't generate.
            ecb.AddBuffer<MeshVertex>(segmentEntity);
            ecb.AddBuffer<MeshTriangle>(segmentEntity);
            ecb.AddBuffer<SubMeshRange>(segmentEntity);
            ecb.AddComponent(segmentEntity, new MeshBounds());

            // =============================================================
            // Pre-sample Spline for Fast Queries
            // =============================================================

            var buffer = ecb.AddBuffer<SplineSample>(segmentEntity);

            for (int i = 0; i <= SamplesPerSegment; i++)
            {
                float t = i / (float)SamplesPerSegment;

                SplineUtilities.BuildFrameAtT(piece.P0, piece.T0, piece.P1, piece.T1, t,
                    out float3 position, out float3 forward, out float3 right, out float3 up);

                // The spline covers a segment evenly: its length grows with t
                buffer.Add(new SplineSample
                {
                    Position = position,
                    Forward = forward,
                    Right = right,
                    ArcLength = t * piece.Length,
                    Parameter = t
                });
            }

            ecb.AddComponent<TrackSegmentTag>(segmentEntity);

            // =============================================================
            // Add Special Segment Components & Tags
            // =============================================================

            switch (piece.Type)
            {
                case TrackSegmentType.Tunnel:
                    ecb.AddComponent<TunnelTag>(segmentEntity);
                    ecb.AddComponent(segmentEntity, new TunnelData
                    {
                        Height = TunnelHeight,
                        Width = TunnelWidth,
                        LightReduction = 0.3f,
                        IsEntry = piece.IsEntry,
                        IsExit = piece.IsExit
                    });
                    break;

                case TrackSegmentType.Overpass:
                    ecb.AddComponent<OverpassTag>(segmentEntity);
                    ecb.AddComponent(segmentEntity, new OverpassData
                    {
                        ElevationAmplitude = OverpassElevation,
                        IsElevated = true,
                        OtherLayer = Entity.Null,
                        PlayerOnLayer = true
                    });
                    break;

                case TrackSegmentType.Fork:
                    ecb.AddComponent<ForkSegmentTag>(segmentEntity);
                    ecb.AddComponent(segmentEntity, new ForkData
                    {
                        LeftBranch = Entity.Null,
                        RightBranch = Entity.Null,
                        ForkAngle = ForkAngle,
                        ForkStartDistance = piece.Length * ForkStart,
                        Committed = false,
                        ChosenBranch = 0
                    });
                    break;
            }
        }
    }
}

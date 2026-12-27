// ============================================================================
// Nightflow - Replay Playback System
// Drives the ghost of the previous run (Ghost mode)
// ============================================================================

using Unity.Entities;
using Unity.Burst;
using Unity.Mathematics;
using Nightflow.Components;
using Nightflow.Config;
using Nightflow.Tags;
using Nightflow.Buffers;
using Nightflow.Archetypes;
using Nightflow.Utilities;

namespace Nightflow.Systems
{
    /// <summary>
    /// Moves the ghost along the previous run's path, once, from its start.
    ///
    /// The ghost runs on the player's own run clock: with t seconds on the
    /// clock it stands where the last run stood after t seconds, measured from
    /// the point where this run began. The clock stops while the autopilot
    /// drives (pause, idle), so the ghost then simply keeps its gap.
    /// </summary>
    [BurstCompile]
    [UpdateInGroup(typeof(SimulationSystemGroup))]
    [UpdateAfter(typeof(ScoringSystem))]      // position, clock and distance all belong to this frame
    public partial struct ReplayPlaybackSystem : ISystem
    {
        private const float RideHeight = 0.5f;            // m, as the player's car

        // The renderer draws every vehicle solid. Inside the player's car the
        // ghost would only tangle the two wireframes, so it stays out of sight
        // until the cars no longer overlap.
        private const float OverlapLength = 4.5f;         // m
        private const float OverlapWidth = 1.8f;          // m
        private const float HiddenHeight = -1000f;        // m

        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<GhostVehicleTag>();
            state.RequireForUpdate<GhostPathSample>();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            float runTime = 0f;
            float runDistance = 0f;
            float playerZ = 0f;
            float playerLateral = 0f;

            foreach (var (scoreSession, summary, transform, laneFollower) in
                SystemAPI.Query<RefRO<ScoreSession>, RefRO<ScoreSummary>, RefRO<WorldTransform>, RefRO<LaneFollower>>()
                    .WithAll<PlayerVehicleTag>())
            {
                runTime = summary.ValueRO.TimeSurvived;
                runDistance = scoreSession.ValueRO.Distance;
                playerZ = transform.ValueRO.Position.z;
                playerLateral = laneFollower.ValueRO.LateralOffset;
                break;
            }

            DynamicBuffer<GhostPathSample> path = SystemAPI.GetSingletonBuffer<GhostPathSample>(true);

            foreach (var (replayState, transform, laneFollower, trailBuffer) in
                SystemAPI.Query<RefRW<ReplayState>, RefRW<WorldTransform>, RefRW<LaneFollower>,
                               DynamicBuffer<GhostTrailPoint>>()
                    .WithAll<GhostVehicleTag>())
            {
                if (!replayState.ValueRO.IsPlaying || path.Length == 0)
                    continue;

                replayState.ValueRW.PlaybackTime = runTime;

                // The last run ended here. The ghost fades and is removed.
                if (runTime >= replayState.ValueRO.TotalDuration)
                {
                    replayState.ValueRW.IsComplete = true;
                    replayState.ValueRW.IsPlaying = false;
                    continue;
                }

                // =============================================================
                // Where the last run was at this time
                // =============================================================

                int index = replayState.ValueRO.CurrentInputIndex;
                while (index < path.Length - 1 && path[index + 1].Sample.Time <= runTime)
                {
                    index++;
                }
                replayState.ValueRW.CurrentInputIndex = index;

                RunPathSample from = path[index].Sample;
                RunPathSample to = path[math.min(index + 1, path.Length - 1)].Sample;
                float span = to.Time - from.Time;
                float t = span > 0.0001f ? math.saturate((runTime - from.Time) / span) : 0f;

                float gap = math.lerp(from.Distance, to.Distance, t) - runDistance;
                float lateral = math.lerp(from.LateralOffset, to.LateralOffset, t);
                float yaw = VehicleDynamics.WrapAngle(
                    from.YawOffset + VehicleDynamics.WrapAngle(to.YawOffset - from.YawOffset) * t);

                laneFollower.ValueRW.LateralOffset = lateral;

                // =============================================================
                // Put it on this run's road, the same distance along
                // =============================================================

                bool overlapsPlayer = math.abs(gap) < OverlapLength &&
                                      math.abs(lateral - playerLateral) < OverlapWidth;

                if (overlapsPlayer ||
                    !FindTrackFrame(ref state, FindRoadDistance(ref state, playerZ) + gap, out float3 centre,
                        out float3 forward, out float3 right, out float3 up))
                {
                    // Inside the player's car, or beyond the road that exists
                    transform.ValueRW.Position = new float3(0f, HiddenHeight, playerZ + gap);
                    trailBuffer.Clear();
                    continue;
                }

                transform.ValueRW.Position = centre + right * lateral + up * RideHeight;
                transform.ValueRW.Rotation = math.mul(
                    quaternion.LookRotation(forward, up), quaternion.RotateY(yaw));

                // =============================================================
                // Trail Recording
                // =============================================================

                // Add trail point at regular intervals
                const float TrailSampleInterval = 0.1f;
                bool shouldAddTrail = trailBuffer.Length == 0 ||
                    (runTime - trailBuffer[trailBuffer.Length - 1].Timestamp) >= TrailSampleInterval;

                if (shouldAddTrail)
                {
                    trailBuffer.Add(new GhostTrailPoint
                    {
                        Position = transform.ValueRO.Position,
                        Rotation = transform.ValueRO.Rotation,
                        Timestamp = runTime,
                        Alpha = 1f
                    });
                }

                // Trim old trail points
                const float MaxTrailAge = 2f;
                float cutoffTime = runTime - MaxTrailAge;
                while (trailBuffer.Length > 0 && trailBuffer[0].Timestamp < cutoffTime)
                {
                    trailBuffer.RemoveAt(0);
                }
            }
        }

        /// <summary>
        /// Metres along the road, from its start to the given Z (NaN where no
        /// track segment is loaded). Z itself is shorter wherever the road
        /// heads away from it.
        /// </summary>
        private float FindRoadDistance(ref SystemState state, float z)
        {
            foreach (var (segment, spline) in
                SystemAPI.Query<RefRO<TrackSegment>, RefRO<HermiteSpline>>()
                    .WithAll<TrackSegmentTag>())
            {
                if (z < segment.ValueRO.StartZ || z > segment.ValueRO.EndZ)
                    continue;

                // The spline covers a segment evenly
                return segment.ValueRO.FirstDash * RoadGrid.DashSpacing + segment.ValueRO.Length *
                    SplineUtilities.ParameterAtZ(
                        spline.ValueRO.P0, spline.ValueRO.T0,
                        spline.ValueRO.P1, spline.ValueRO.T1, z);
            }

            return float.NaN;
        }

        /// <summary>
        /// Road centre and direction this many metres along the road, or false
        /// where no track segment is loaded.
        /// </summary>
        private bool FindTrackFrame(ref SystemState state, float roadDistance,
            out float3 centre, out float3 forward, out float3 right, out float3 up)
        {
            foreach (var (segment, spline) in
                SystemAPI.Query<RefRO<TrackSegment>, RefRO<HermiteSpline>>()
                    .WithAll<TrackSegmentTag>())
            {
                float ahead = roadDistance - segment.ValueRO.FirstDash * RoadGrid.DashSpacing;
                if (!(ahead >= 0f && ahead <= segment.ValueRO.Length) || segment.ValueRO.Length < 0.001f)
                    continue;

                SplineUtilities.BuildFrameAtT(
                    spline.ValueRO.P0, spline.ValueRO.T0,
                    spline.ValueRO.P1, spline.ValueRO.T1,
                    ahead / segment.ValueRO.Length,
                    out centre, out forward, out right, out up);
                return true;
            }

            centre = float3.zero;
            forward = new float3(0f, 0f, 1f);
            right = new float3(1f, 0f, 0f);
            up = new float3(0f, 1f, 0f);
            return false;
        }
    }

    /// <summary>
    /// Puts the ghost of the previous run on the road when a Ghost mode run
    /// starts, and takes it away when that run ends.
    /// </summary>
    [UpdateInGroup(typeof(SimulationSystemGroup))]
    [UpdateAfter(typeof(ReplayRecordingSystem))]  // hands over the finished path
    [UpdateBefore(typeof(ReplayPlaybackSystem))]
    public partial struct GhostSpawnSystem : ISystem
    {
        // Run the current ghost belongs to: each run gets one ghost, once
        private int _ghostRun;

        public void OnCreate(ref SystemState state)
        {
            _ghostRun = 0;
            state.RequireForUpdate<ReplaySystemState>();
            state.RequireForUpdate<GameModeState>();
            state.RequireForUpdate<GameSessionState>();
            state.RequireForUpdate<GhostPathSample>();
        }

        public void OnUpdate(ref SystemState state)
        {
            bool runActive = false;
            foreach (var scoreSession in SystemAPI.Query<RefRO<ScoreSession>>().WithAll<PlayerVehicleTag>())
            {
                runActive = scoreSession.ValueRO.Active;
                break;
            }

            var replaySystemState = SystemAPI.GetSingleton<ReplaySystemState>();
            int run = SystemAPI.GetSingleton<GameSessionState>().RunCount;
            bool racing = runActive && SystemAPI.GetSingleton<GameModeState>().CurrentMode == GameMode.Ghost;

            // =============================================================
            // The run is over: so is its ghost
            // =============================================================

            if (replaySystemState.GhostActive && (!racing || run != _ghostRun))
            {
                if (state.EntityManager.Exists(replaySystemState.GhostVehicle))
                {
                    state.EntityManager.DestroyEntity(replaySystemState.GhostVehicle);
                }

                replaySystemState.GhostVehicle = Entity.Null;
                replaySystemState.GhostActive = false;
                SystemAPI.SetSingleton(replaySystemState);
            }

            // =============================================================
            // A new run: send out the previous one
            // =============================================================

            if (!racing || run == _ghostRun)
                return;

            _ghostRun = run;

            float duration = 0f;
            DynamicBuffer<GhostPathSample> path = SystemAPI.GetSingletonBuffer<GhostPathSample>(true);
            if (path.Length > 0)
            {
                duration = path[path.Length - 1].Sample.Time;
            }

            if (duration <= 0f)
                return; // First run of the session: nothing to race yet

            Entity ghost = state.EntityManager.CreateEntity(EntityArchetypes.GhostVehicle);

            // ReplayPlaybackSystem places it later this frame
            state.EntityManager.SetComponentData(ghost, new WorldTransform
            {
                Position = float3.zero,
                Rotation = quaternion.identity
            });

            state.EntityManager.SetComponentData(ghost, new ReplayState
            {
                GlobalSeed = replaySystemState.CurrentSeed,
                RunId = run - 1,
                PlaybackTime = 0f,
                CurrentInputIndex = 0,
                IsPlaying = true,
                IsComplete = false,
                Loop = false,
                PlaybackSpeed = 1f,
                TotalDuration = duration,
                StartPosition = float3.zero,
                StartRotation = quaternion.identity
            });

            state.EntityManager.SetComponentData(ghost, new GhostRenderState
            {
                Alpha = 0.5f,
                BaseAlpha = 0.5f,
                ShowTrail = true,
                TrailLength = 2f,
                TrailFade = 0.8f,
                WireframeColor = new float3(0.3f, 0.8f, 1f), // Cyan ghost
                PulsePhase = 0f,
                PulseSpeed = 1f
            });

            replaySystemState.GhostVehicle = ghost;
            replaySystemState.GhostActive = true;
            SystemAPI.SetSingleton(replaySystemState);
        }
    }
}

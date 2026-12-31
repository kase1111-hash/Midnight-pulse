// ============================================================================
// Nightflow - Replay Recording System
// Records the path of each run for the ghost to drive in the next one
// ============================================================================

using Unity.Entities;
using Unity.Burst;
using Nightflow.Components;
using Nightflow.Tags;
using Nightflow.Buffers;

namespace Nightflow.Systems
{
    /// <summary>
    /// Records where the car was during a run, and hands the finished path to
    /// the ghost when the next run starts.
    ///
    /// The path is recorded relative to the road, not as world positions or as
    /// inputs. The world never resets between runs: a new run starts where the
    /// last one ended, on a new road that bends and climbs in other places. The
    /// last run's positions are far behind and off that road, and re-driving
    /// its inputs on it, among other traffic, would not repeat the run.
    /// </summary>
    [BurstCompile]
    [UpdateInGroup(typeof(SimulationSystemGroup))]
    [UpdateAfter(typeof(GameStateSystem))]    // starts runs: the hand-over must see a new one at once
    [UpdateBefore(typeof(AutopilotSystem))]
    public partial struct ReplayRecordingSystem : ISystem
    {
        // Recording parameters
        private const float SampleInterval = 0.1f;          // s (playback interpolates)
        private const int MaxSamples = 18000;               // half an hour of driving

        // A run abandoned within its first second is not worth racing, and
        // must not wipe the real run before it
        private const int MinGhostSamples = 10;

        private int _recordedRun;

        public void OnCreate(ref SystemState state)
        {
            _recordedRun = 0;
            state.RequireForUpdate<ReplaySystemState>();

            // Both paths live on one entity of their own for the whole session
            state.EntityManager.CreateEntity(
                ComponentType.ReadWrite<RunPathSample>(),
                ComponentType.ReadWrite<GhostPathSample>());
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            DynamicBuffer<RunPathSample> path = SystemAPI.GetSingletonBuffer<RunPathSample>();

            // =============================================================
            // New run: the last one becomes the ghost
            // =============================================================

            if (SystemAPI.TryGetSingleton<GameSessionState>(out var session) &&
                session.RunCount != _recordedRun)
            {
                _recordedRun = session.RunCount;

                if (path.Length >= MinGhostSamples)
                {
                    DynamicBuffer<GhostPathSample> ghostPath = SystemAPI.GetSingletonBuffer<GhostPathSample>();
                    ghostPath.Clear();
                    for (int i = 0; i < path.Length; i++)
                    {
                        ghostPath.Add(new GhostPathSample { Sample = path[i] });
                    }
                }

                path.Clear();
            }

            // =============================================================
            // Record while the player drives
            // =============================================================

            bool recording = false;

            foreach (var (scoreSession, summary, laneFollower, driftState, autopilot) in
                SystemAPI.Query<RefRO<ScoreSession>, RefRO<ScoreSummary>, RefRO<LaneFollower>,
                               RefRO<DriftState>, RefRO<Autopilot>>()
                    .WithAll<PlayerVehicleTag>()
                    .WithNone<CrashedTag>())
            {
                // The run's clock and distance stand still under the autopilot
                if (!scoreSession.ValueRO.Active || autopilot.ValueRO.Enabled || path.Length >= MaxSamples)
                    break;

                recording = true;

                float time = summary.ValueRO.TimeSurvived;
                if (path.Length > 0 && time < path[path.Length - 1].Time + SampleInterval)
                    break;

                path.Add(new RunPathSample
                {
                    Time = time,
                    Distance = scoreSession.ValueRO.Distance,
                    LateralOffset = laneFollower.ValueRO.LateralOffset,
                    YawOffset = driftState.ValueRO.YawOffset
                });
                break; // Only one player vehicle
            }

            foreach (var replayState in SystemAPI.Query<RefRW<ReplaySystemState>>())
            {
                replayState.ValueRW.IsRecording = recording;
                replayState.ValueRW.InputsRecorded = path.Length;
                replayState.ValueRW.RecordingTime = path.Length > 0 ? path[path.Length - 1].Time : 0f;
                break;
            }
        }
    }
}

namespace Nightflow.Buffers
{
    /// <summary>
    /// One point of a run's path, relative to the road and to the run's start.
    /// </summary>
    [InternalBufferCapacity(0)] // Grows with the run: always on the heap
    public struct RunPathSample : IBufferElementData
    {
        /// <summary>Run time (s). Stands still while the autopilot drives.</summary>
        public float Time;

        /// <summary>Distance driven since the run started (m).</summary>
        public float Distance;

        /// <summary>Offset from the road centre (m). Positive = right.</summary>
        public float LateralOffset;

        /// <summary>Heading relative to the road (rad).</summary>
        public float YawOffset;
    }

    /// <summary>
    /// One point of the previous run's path, which the ghost follows.
    /// </summary>
    [InternalBufferCapacity(0)]
    public struct GhostPathSample : IBufferElementData
    {
        public RunPathSample Sample;
    }
}

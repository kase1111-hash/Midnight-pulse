// ============================================================================
// Nightflow - Speed Lines Effect System
// Streaks of light beside the road at high speed
// ============================================================================

using Unity.Burst;
using Unity.Entities;
using Unity.Mathematics;
using Nightflow.Components;
using Nightflow.Tags;
using Nightflow.Utilities;

namespace Nightflow.Systems.Presentation
{
    /// <summary>
    /// Thin streaks that rush past on both sides at high speed.
    ///
    /// They must never be in the driver's way, so they hang beside the road,
    /// outside its barriers and above everything that drives on it: seen from
    /// behind the car they run off to the sides, over the road and the traffic.
    /// They keep still while the car passes them, and go out before they come
    /// close to the camera.
    /// </summary>
    [BurstCompile]
    [UpdateInGroup(typeof(PresentationSystemGroup))]
    public partial struct SpeedLinesSystem : ISystem
    {
        private Random random;

        // On the shared speed curve (VehicleDynamics.SpeedFeel), so they start
        // at ~120 km/h and keep building well past 250 km/h
        private const float StartFeel = 0.347f;         // SpeedFeel at ~120 km/h
        private const float FullFeel = 0.93f;           // SpeedFeel at ~145 m/s

        private const float LinesPerSecond = 40f;       // At full intensity
        private const float LinesPerFrame = 2f;         // At most: no swarm after a frame that took long
        private const float LengthMin = 3f;             // meters
        private const float LengthMax = 9f;
        private const float Brightness = 0.5f;

        // Where they are lit (m): from the middle of the road, over the road,
        // and in front of the car
        private const float SideMin = RoadGrid.Width / 2f + 2f;
        private const float SideMax = 24f;
        private const float HeightMin = 5f;             // Above the camera on a level road: what drives is below the horizon
        private const float HeightMax = 14f;
        private const float AheadMin = 20f;
        private const float AheadMax = 55f;

        // The camera is ~10 m behind the car: they fade out next to the car (m)
        private const float FadeOutFrom = 8f;
        private const float FadeOutTo = -4f;
        private const float FadeInTime = 0.15f;         // seconds

        public void OnCreate(ref SystemState state)
        {
            random = Random.CreateFromIndex((uint)(System.DateTime.Now.Ticks + 2));
            state.RequireForUpdate<SpeedLineEffect>();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            float deltaTime = SystemAPI.Time.DeltaTime;

            float carSpeed = 0f;
            float carZ = 0f;
            foreach (var (transform, velocity) in
                SystemAPI.Query<RefRO<WorldTransform>, RefRO<VehicleVelocity>>()
                    .WithAll<PlayerVehicleTag>())
            {
                carSpeed = math.length(velocity.ValueRO.Linear);
                carZ = transform.ValueRO.Position.z;
                break;
            }

            float intensity = math.saturate(
                (VehicleDynamics.SpeedFeel(carSpeed) - StartFeel) / (FullFeel - StartFeel));

            foreach (var (effect, emitter, lines) in
                SystemAPI.Query<RefRW<SpeedLineEffect>, RefRW<ParticleEmitter>, DynamicBuffer<Particle>>())
            {
                effect.ValueRW.Intensity = intensity;
                effect.ValueRW.IsActive = intensity > 0.01f;

                if (!effect.ValueRO.IsActive)
                {
                    lines.Clear();
                    continue;
                }

                emitter.ValueRW.EmissionAccumulator = math.min(LinesPerFrame,
                    emitter.ValueRO.EmissionAccumulator + LinesPerSecond * intensity * intensity * deltaTime);
                while (emitter.ValueRO.EmissionAccumulator >= 1f)
                {
                    emitter.ValueRW.EmissionAccumulator -= 1f;
                    if (lines.Length < emitter.ValueRO.MaxParticles)
                        AddLine(ref state, lines, carZ, intensity);
                }

                UpdateLines(lines, carZ, intensity, deltaTime);
            }
        }

        /// <summary>
        /// Lights a line beside the road ahead of the car. A tunnel has no room
        /// for one.
        /// </summary>
        private void AddLine(ref SystemState state, DynamicBuffer<Particle> lines, float carZ, float intensity)
        {
            float z = carZ + random.NextFloat(AheadMin, AheadMax);
            float side = random.NextFloat(SideMin, SideMax) * (random.NextBool() ? 1f : -1f);
            float height = random.NextFloat(HeightMin, HeightMax);

            foreach (var (segment, spline) in
                SystemAPI.Query<RefRO<TrackSegment>, RefRO<HermiteSpline>>()
                    .WithNone<TunnelData>())
            {
                if (z < segment.ValueRO.StartZ || z > segment.ValueRO.EndZ)
                    continue;

                HermiteSpline road = spline.ValueRO;
                SplineUtilities.BuildFrameAtT(road.P0, road.T0, road.P1, road.T1,
                    SplineUtilities.ParameterAtZ(road.P0, road.T0, road.P1, road.T1, z),
                    out float3 middle, out float3 forward, out float3 right, out float3 up);

                lines.Add(new Particle
                {
                    Position = middle + right * side + up * height,
                    Velocity = -forward,                    // ParticleRenderSystem lays the line along it
                    Color = new float4(PickColor(random.NextFloat()), 0f),
                    Size = math.lerp(LengthMin, LengthMax, intensity)
                });
                return;
            }
        }

        /// <summary>Blue, violet and cyan like the lanes and the city: white would look like snow.</summary>
        private static float3 PickColor(float pick)
        {
            if (pick < 0.5f) return new float3(0.25f, 0.5f, 1f);
            return pick < 0.8f ? new float3(0.55f, 0.3f, 1f) : new float3(0f, 0.75f, 1f);
        }

        private static void UpdateLines(DynamicBuffer<Particle> lines, float carZ, float intensity, float deltaTime)
        {
            for (int i = lines.Length - 1; i >= 0; i--)
            {
                Particle line = lines[i];
                float ahead = line.Position.z - line.Size * 0.5f - carZ;    // Its near end
                if (ahead <= FadeOutTo)
                {
                    lines.RemoveAtSwapBack(i);
                    continue;
                }

                // Counts up: a line ends where the camera is, not at a set age
                line.Lifetime += deltaTime;
                line.Color.w = Brightness * intensity
                    * math.saturate(line.Lifetime / FadeInTime)
                    * math.saturate((ahead - FadeOutTo) / (FadeOutFrom - FadeOutTo));
                lines[i] = line;
            }
        }
    }
}

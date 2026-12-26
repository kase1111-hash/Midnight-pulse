// ============================================================================
// Nightflow - Tire Smoke Particle System
// Handles drift/skid smoke effects with volumetric appearance
// ============================================================================

using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Nightflow.Components;
using Nightflow.Tags;

namespace Nightflow.Systems.Presentation
{
    /// <summary>
    /// Spawns and updates tire smoke particles based on drift state.
    /// Smoke appears as billowing cyan-tinted clouds behind drifting wheels.
    /// </summary>
    [BurstCompile]
    [UpdateInGroup(typeof(PresentationSystemGroup))]
    public partial struct TireSmokeParticleSystem : ISystem
    {
        private Random random;

        // Smoke configuration
        private const float SmokeSizeStart = 0.3f;
        private const float SmokeSizeEnd = 1.5f;
        private const float SmokeSpeedMin = 1f;
        private const float SmokeSpeedMax = 3f;
        private const float SmokeLifetime = 1.2f;
        private const float SmokeDrag = 2f;
        private const float SmokeRiseSpeed = 1.5f;
        private const float EmissionRateBase = 30f; // Particles per second at full drift

        // Wheel positions relative to vehicle center: 0=FL, 1=FR, 2=RL, 3=RR.
        // Computed arithmetically: managed arrays cannot be read in Burst code.
        private static float3 WheelOffset(int wheelIndex)
        {
            float x = (wheelIndex & 1) == 0 ? -0.8f : 0.8f;
            float z = wheelIndex < 2 ? 1.5f : -1.5f;
            return new float3(x, 0f, z);
        }

        public void OnCreate(ref SystemState state)
        {
            random = Random.CreateFromIndex((uint)(System.DateTime.Now.Ticks + 1));
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            float deltaTime = SystemAPI.Time.DeltaTime;

            // The smoke comes from the player's tyres, but its emitter is an
            // entity of its own: the player's one emitter already makes sparks
            WorldTransform playerTransform = default;
            DriftVisualState playerDrift = default;

            foreach (var (transform, driftState) in
                SystemAPI.Query<RefRO<WorldTransform>, RefRO<DriftVisualState>>()
                    .WithAll<PlayerVehicleTag>())
            {
                playerTransform = transform.ValueRO;
                playerDrift = driftState.ValueRO;
                break;
            }

            // Update smoke emitters based on drift state
            foreach (var (emitter, particleBuffer) in
                SystemAPI.Query<RefRW<ParticleEmitter>, DynamicBuffer<Particle>>())
            {
                if (emitter.ValueRO.Type != ParticleType.TireSmoke)
                    continue;

                // Emit smoke based on drift intensity
                if (playerDrift.IsDrifting && playerDrift.DriftIntensity > 0.1f)
                {
                    EmitTireSmoke(
                        particleBuffer,
                        ref emitter.ValueRW,
                        playerTransform,
                        playerDrift,
                        deltaTime,
                        ref random
                    );
                }
            }

            // Update existing smoke particles
            foreach (var (emitter, particleBuffer) in
                SystemAPI.Query<RefRO<ParticleEmitter>, DynamicBuffer<Particle>>())
            {
                if (emitter.ValueRO.Type != ParticleType.TireSmoke)
                    continue;

                UpdateSmokeParticles(particleBuffer, deltaTime);
            }

            // Process spawn requests for tire smoke
            foreach (var (spawnBuffer, emitter, particleBuffer) in
                SystemAPI.Query<DynamicBuffer<ParticleSpawnRequest>, RefRW<ParticleEmitter>, DynamicBuffer<Particle>>())
            {
                if (emitter.ValueRO.Type != ParticleType.TireSmoke)
                    continue;

                for (int i = spawnBuffer.Length - 1; i >= 0; i--)
                {
                    var request = spawnBuffer[i];
                    if (request.Type == ParticleType.TireSmoke)
                    {
                        SpawnSmokeFromRequest(particleBuffer, request, ref random);
                        spawnBuffer.RemoveAt(i);
                    }
                }
            }
        }

        [BurstCompile]
        private void EmitTireSmoke(
            DynamicBuffer<Particle> particles,
            ref ParticleEmitter emitter,
            WorldTransform transform,
            DriftVisualState driftState,
            float deltaTime,
            ref Random rng)
        {
            // Calculate emission rate based on drift intensity
            float emissionRate = EmissionRateBase * driftState.DriftIntensity;
            emitter.EmissionAccumulator += emissionRate * deltaTime;

            int particlesToSpawn = (int)emitter.EmissionAccumulator;
            emitter.EmissionAccumulator -= particlesToSpawn;

            // Limit total particles
            if (particles.Length + particlesToSpawn > emitter.MaxParticles)
            {
                particlesToSpawn = math.max(0, emitter.MaxParticles - particles.Length);
            }

            // Emit from rear wheels (where drift smoke comes from)
            for (int i = 0; i < particlesToSpawn; i++)
            {
                // Randomly pick rear-left or rear-right wheel
                int wheelIndex = rng.NextBool() ? 2 : 3;

                // Check if this wheel is slipping
                float wheelSlip = driftState.WheelSlip[wheelIndex];
                if (wheelSlip < 0.2f)
                {
                    wheelIndex = wheelSlip > driftState.WheelSlip[wheelIndex == 2 ? 3 : 2] ? wheelIndex : (wheelIndex == 2 ? 3 : 2);
                }

                // Calculate world position of wheel
                float3 localPos = WheelOffset(wheelIndex);
                float3 worldPos = transform.Position + math.rotate(transform.Rotation, localPos);

                var smoke = CreateSmokeParticle(worldPos, transform.Rotation, driftState.DriftIntensity, ref rng);
                particles.Add(smoke);
            }
        }

        [BurstCompile]
        private void SpawnSmokeFromRequest(DynamicBuffer<Particle> particles, ParticleSpawnRequest request, ref Random rng)
        {
            int count = math.max(1, request.Count);

            for (int i = 0; i < count; i++)
            {
                var smoke = CreateSmokeParticle(
                    request.Position,
                    quaternion.LookRotation(request.Direction, math.up()),
                    request.Intensity,
                    ref rng
                );
                particles.Add(smoke);
            }
        }

        [BurstCompile]
        private Particle CreateSmokeParticle(float3 position, quaternion rotation, float intensity, ref Random rng)
        {
            // Smoke rises and spreads outward
            float3 backward = -math.forward(rotation);
            float3 randomSpread = rng.NextFloat3Direction() * 0.5f;

            float speed = rng.NextFloat(SmokeSpeedMin, SmokeSpeedMax);
            float3 velocity = (backward + randomSpread) * speed;
            velocity.y += SmokeRiseSpeed * rng.NextFloat(0.7f, 1.3f);

            // Smoke colors: dark gray with subtle cyan tint from neon lights
            float grayValue = rng.NextFloat(0.2f, 0.4f);
            float cyanTint = 0.1f * intensity;
            float4 colorStart = new float4(
                grayValue,
                grayValue + cyanTint,
                grayValue + cyanTint * 1.5f,
                0.6f * intensity
            );

            // Both lifetimes must match, or the fade starts part-way through
            float lifetime = SmokeLifetime * rng.NextFloat(0.8f, 1.2f);

            return new Particle
            {
                Position = position + new float3(rng.NextFloat(-0.2f, 0.2f), 0.05f, rng.NextFloat(-0.2f, 0.2f)),
                Velocity = velocity,
                Acceleration = new float3(0, 0.5f, 0), // Slight upward acceleration
                Color = colorStart,
                Size = SmokeSizeStart * rng.NextFloat(0.8f, 1.2f),
                Rotation = rng.NextFloat(0f, math.PI * 2f),
                RotationSpeed = rng.NextFloat(-1f, 1f),
                Lifetime = lifetime,
                MaxLifetime = lifetime,
                EmissionIntensity = 0.3f * intensity // Subtle glow from ambient neon
            };
        }

        [BurstCompile]
        private void UpdateSmokeParticles(DynamicBuffer<Particle> particles, float deltaTime)
        {
            for (int i = particles.Length - 1; i >= 0; i--)
            {
                var p = particles[i];

                // Update lifetime
                p.Lifetime -= deltaTime;
                if (p.Lifetime <= 0f)
                {
                    particles.RemoveAtSwapBack(i);
                    continue;
                }

                // Apply drag
                p.Velocity *= (1f - SmokeDrag * deltaTime);

                // Update physics
                p.Velocity += p.Acceleration * deltaTime;
                p.Position += p.Velocity * deltaTime;
                p.Rotation += p.RotationSpeed * deltaTime;

                // Expand size over lifetime
                float lifeRatio = 1f - (p.Lifetime / p.MaxLifetime);
                p.Size = math.lerp(SmokeSizeStart, SmokeSizeEnd, lifeRatio);

                // Fade out alpha
                p.Color.w = math.lerp(0.6f, 0f, lifeRatio * lifeRatio);

                // Reduce emission intensity
                p.EmissionIntensity = math.lerp(0.3f, 0f, lifeRatio);

                particles[i] = p;
            }
        }
    }

    /// <summary>
    /// Turns the player's drift and tyre load into the state the smoke is made
    /// from: a car sliding sideways smokes, and so do tyres pushed past their
    /// grip in a fast bend before the rear steps out.
    /// </summary>
    [BurstCompile]
    [UpdateInGroup(typeof(SimulationSystemGroup))]
    [UpdateAfter(typeof(VehicleMovementSystem))]  // writes this frame's slip angle
    public partial struct DriftDetectionSystem : ISystem
    {
        private const float DriftAngleThreshold = 5f;     // degrees
        private const float FullDriftAngle = 45f;         // degrees
        private const float MinSmokeSpeed = 10f;          // m/s
        private const float FullSlideExcess = 0.5f;       // tyre load past the limit for full smoke

        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<PlayerVehicleTag>();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            float deltaTime = SystemAPI.Time.DeltaTime;

            foreach (var (drift, traction, velocity, driftVisual) in
                SystemAPI.Query<RefRO<DriftState>, RefRO<TractionState>, RefRO<Velocity>, RefRW<DriftVisualState>>()
                    .WithAll<PlayerVehicleTag>())
            {
                float angle = math.degrees(math.abs(drift.ValueRO.SlipAngle));
                bool fastEnough = velocity.ValueRO.Forward > MinSmokeSpeed;
                bool sideways = angle > DriftAngleThreshold;
                bool sliding = traction.ValueRO.Sliding;

                float intensity = 0f;
                if (sideways)
                {
                    intensity = math.saturate(angle / FullDriftAngle);
                }
                if (sliding)
                {
                    intensity = math.max(intensity, math.saturate((traction.ValueRO.Usage - 1f) / FullSlideExcess));
                }

                bool isDrifting = fastEnough && (sideways || sliding);

                driftVisual.ValueRW.IsDrifting = isDrifting;
                driftVisual.ValueRW.DriftAngle = angle;
                driftVisual.ValueRW.DriftIntensity = intensity;
                driftVisual.ValueRW.DriftTime = isDrifting ? driftVisual.ValueRO.DriftTime + deltaTime : 0f;

                // The rear steps out: its tyres do most of the sliding
                driftVisual.ValueRW.WheelSlip = new float4(
                    intensity * 0.3f,  // FL
                    intensity * 0.3f,  // FR
                    intensity,         // RL
                    intensity          // RR
                );
            }
        }
    }
}

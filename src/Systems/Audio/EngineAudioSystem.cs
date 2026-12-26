// ============================================================================
// Nightflow - Engine Audio System
// Engine, tire and wind sounds of the player's car
// ============================================================================

using Unity.Burst;
using Unity.Entities;
using Unity.Mathematics;
using Nightflow.Components;
using Nightflow.Config;
using Nightflow.Tags;

namespace Nightflow.Systems.Audio
{
    /// <summary>
    /// Works out how the player's car sounds: the engine from its road speed,
    /// pedal and damage (see EngineSound), the tires from how fast they roll and
    /// how far past their grip they are, the wind from the speed.
    /// </summary>
    [BurstCompile]
    [UpdateInGroup(typeof(SimulationSystemGroup))]
    [UpdateAfter(typeof(CrashSystem))]
    public partial struct EngineAudioSystem : ISystem
    {
        // Used if the audio config leaves it at zero
        private const float DefaultRPMSmoothing = 8f;

        // Tyre squeal from traction: starts as the tyres near their limit
        private const float SquealStartUsage = 0.75f;
        private const float SquealFullUsage = 1.15f;
        private const float DriftSquealPerRadian = 1.5f;
        private const float SquealAttack = 14f;           // 1/s
        private const float SquealRelease = 6f;

        private const float WindReferenceSpeed = 70f;     // m/s (~250 km/h)

        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<AudioConfig>();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            float deltaTime = SystemAPI.Time.DeltaTime;
            float rpmSmoothing = SystemAPI.GetSingleton<AudioConfig>().EngineRPMSmoothing;
            if (rpmSmoothing <= 0f) rpmSmoothing = DefaultRPMSmoothing;

            foreach (var (engine, velocity, input, damage, entity) in
                SystemAPI.Query<RefRW<EngineAudio>, RefRO<Velocity>, RefRO<PlayerInput>, RefRO<DamageState>>()
                    .WithAll<PlayerVehicleTag>()
                    .WithEntityAccess())
            {
                if (!engine.ValueRO.IsActive)
                    continue;

                bool running = !SystemAPI.HasComponent<CrashedTag>(entity);
                EngineSound.Step(ref engine.ValueRW, velocity.ValueRO.Forward, input.ValueRO.Throttle,
                    damage.ValueRO.Total / GameConstants.MaxDamage, running, rpmSmoothing, deltaTime);
            }

            foreach (var (tire, velocity, traction, drift) in
                SystemAPI.Query<RefRW<TireAudio>, RefRO<Velocity>, RefRO<TractionState>, RefRO<DriftState>>()
                    .WithAll<PlayerVehicleTag>())
            {
                if (!tire.ValueRO.IsActive)
                    continue;

                float slip = Squeal(traction.ValueRO.Usage, drift.ValueRO.IsDrifting, drift.ValueRO.SlipAngle);
                UpdateTireAudio(ref tire.ValueRW, velocity.ValueRO.Forward, slip, deltaTime);
            }

            foreach (var (wind, velocity) in
                SystemAPI.Query<RefRW<WindAudio>, RefRO<Velocity>>()
                    .WithAll<PlayerVehicleTag>())
            {
                if (!wind.ValueRO.IsActive)
                    continue;

                // Wind roars up with speed squared (aerodynamic) and keeps building
                // past ~250 km/h instead of flattening out: there is no top speed
                float speed = math.max(velocity.ValueRO.Forward, 0f) / WindReferenceSpeed;
                wind.ValueRW.Volume = 1f - math.exp(-speed * speed);
                wind.ValueRW.Pitch = math.min(0.8f + speed * 0.3f, 1.8f);
            }
        }

        /// <summary>
        /// How loud the tires complain (0-1): near the grip limit as a warning,
        /// and all through a slide.
        /// </summary>
        public static float Squeal(float tractionUsage, bool drifting, float slipAngle)
        {
            float grip = math.saturate((tractionUsage - SquealStartUsage) / (SquealFullUsage - SquealStartUsage));
            float slide = drifting ? math.saturate(math.abs(slipAngle) * DriftSquealPerRadian) : 0f;
            return math.max(grip, slide);
        }

        private static void UpdateTireAudio(ref TireAudio tire, float speed, float slip, float deltaTime)
        {
            speed = math.max(speed, 0f);

            // Rolling noise is there from ~140 km/h on and only gets higher
            tire.RollVolume = math.saturate(speed / 40f);
            tire.RollPitch = math.min(0.75f + speed / 160f, 1.6f);

            float rate = slip > tire.SlipRatio ? SquealAttack : SquealRelease;
            tire.SlipRatio = math.lerp(tire.SlipRatio, slip, VehicleDynamics.Damp(rate, deltaTime));

            // Standing tires do not squeal
            tire.SkidVolume = math.pow(tire.SlipRatio, 0.7f) * math.saturate(speed / 10f);
            tire.SkidPitch = 0.85f + 0.25f * tire.SlipRatio;
        }
    }
}

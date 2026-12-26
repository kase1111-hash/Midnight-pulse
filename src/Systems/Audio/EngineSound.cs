// ============================================================================
// Nightflow - Engine Sound
// Gearbox, crank speed and the blend of the engine recordings
// ============================================================================

using Unity.Mathematics;
using Nightflow.Components;

namespace Nightflow.Systems.Audio
{
    /// <summary>
    /// What the engine sounds like at a given road speed and pedal position.
    ///
    /// The car has no top speed and no gearbox of its own: the gears exist for
    /// the ear. An automatic picks them, early when the car just rolls along and
    /// late when the engine is worked hard, and the top gear never runs out.
    /// </summary>
    public static class EngineSound
    {
        public const float IdleRPM = 950f;
        public const float MaxRPM = 7600f;

        /// <summary>Crank speed of the four recordings (idle, low, mid, high).</summary>
        public static readonly float4 RecordedRPM = new float4(950f, 2200f, 4200f, 6800f);

        /// <summary>The endless top gear.</summary>
        public const int TopGear = 6;

        // Crank speed per m/s in each gear. The top gear starts out with its own
        // ratio and bends over, so it creeps toward MaxRPM however fast the car goes
        private const float Gear1Ratio = 528f;            // 7400 rpm at 14 m/s
        private const float Gear2Ratio = 285f;            // ...at 26 m/s
        private const float Gear3Ratio = 185f;            // ...at 40 m/s
        private const float Gear4Ratio = 132f;            // ...at 56 m/s
        private const float Gear5Ratio = 97f;             // ...at 76 m/s
        private const float Gear6Ratio = 62f;
        private const float TopGearBend = 4700f;          // rpm where the bend begins

        // Crank speed at which the automatic changes gear, rolling and flat out
        private const float ShiftUpEasy = 3000f;
        private const float ShiftUpHard = 7000f;
        private const float ShiftDownEasy = 1400f;
        private const float ShiftDownHard = 3000f;

        /// <summary>A gear is kept at least this long (s).</summary>
        public const float MinGearTime = 0.5f;

        // Changing up, the clutch opens for a moment (s)
        private const float ShiftCut = 0.14f;

        // The pedal alone is not work: holding a speed takes less than gaining it
        private const float HoldingLoad = 0.6f;
        private const float FullLoadAcceleration = 2.5f;  // m/s²
        private const float LoadResponse = 5f;            // 1/s

        // Below this speed the clutch slips and the pedal revs the engine
        private const float ClutchSpeed = 5f;
        private const float ClutchRPM = 1800f;

        /// <summary>A wrecked engine turns this much slower than a healthy one.</summary>
        public const float MaxDetune = 0.15f;

        // How fast the engine dies in a crash and comes back after it (1/s)
        private const float DieRate = 4f;
        private const float StartRate = 2f;

        /// <summary>
        /// Moves the engine on by one frame.
        /// </summary>
        /// <param name="speed">Road speed (m/s).</param>
        /// <param name="throttle">Pedal (0-1).</param>
        /// <param name="damage">Damage of the car (0-1).</param>
        /// <param name="running">False from the moment a crash kills the engine.</param>
        /// <param name="rpmResponse">How quickly the crank follows the gear (1/s).</param>
        public static void Step(ref EngineAudio engine, float speed, float throttle, float damage,
            bool running, float rpmResponse, float deltaTime)
        {
            speed = math.max(speed, 0f);
            throttle = running ? math.saturate(throttle) : 0f;

            // Work: full when the pedal gains speed, less when it only holds it
            float acceleration = deltaTime > 0f ? (speed - engine.Speed) / deltaTime : 0f;
            engine.Speed = speed;
            float effort = math.lerp(HoldingLoad, 1f, math.saturate(acceleration / FullLoadAcceleration));
            engine.Load = math.lerp(engine.Load, throttle * effort, VehicleDynamics.Damp(LoadResponse, deltaTime));

            engine.ShiftTimer += deltaTime;
            if (engine.Gear <= 0)
            {
                engine.Gear = SettledGear(speed, engine.Load);
                engine.ShiftTimer = MinGearTime;
            }
            else if (engine.ShiftTimer >= MinGearTime)
            {
                int gear = NextGear(engine.Gear, speed, engine.Load);
                if (gear != engine.Gear)
                {
                    engine.Gear = gear;
                    engine.ShiftTimer = 0f;
                }
            }

            float slip = math.saturate(1f - speed / ClutchSpeed);
            engine.TargetRPM = running
                ? math.clamp(math.max(GearRPM(engine.Gear, speed), IdleRPM + ClutchRPM * throttle * slip), IdleRPM, MaxRPM)
                : IdleRPM;
            engine.RPM = math.lerp(engine.RPM, engine.TargetRPM, VehicleDynamics.Damp(rpmResponse, deltaTime));

            engine.Power = math.lerp(engine.Power, running ? 1f : 0f,
                VehicleDynamics.Damp(running ? StartRate : DieRate, deltaTime));
            engine.Tune = 1f - MaxDetune * math.saturate(damage);

            float4 layers = LayerVolumes(engine.RPM) * Loudness(engine.Load, engine.ShiftTimer) * engine.Power;
            engine.IdleVolume = layers.x;
            engine.LowRPMVolume = layers.y;
            engine.MidRPMVolume = layers.z;
            engine.HighRPMVolume = layers.w;
        }

        /// <summary>Crank speed in a gear at a road speed (m/s).</summary>
        public static float GearRPM(int gear, float speed)
        {
            switch (gear)
            {
                case 1: return speed * Gear1Ratio;
                case 2: return speed * Gear2Ratio;
                case 3: return speed * Gear3Ratio;
                case 4: return speed * Gear4Ratio;
                case 5: return speed * Gear5Ratio;
            }

            float rpm = speed * Gear6Ratio;
            const float Room = MaxRPM - TopGearBend;
            return rpm <= TopGearBend ? rpm : MaxRPM - Room * math.exp(-(rpm - TopGearBend) / Room);
        }

        /// <summary>
        /// The gear the automatic wants next, one step at most. Changing down
        /// never lands above the crank speed that changes up, so it cannot hunt.
        /// </summary>
        public static int NextGear(int gear, float speed, float load)
        {
            float rpm = GearRPM(gear, speed);
            if (gear < TopGear && rpm > math.lerp(ShiftUpEasy, ShiftUpHard, load))
                return gear + 1;
            if (gear > 1 && rpm < math.lerp(ShiftDownEasy, ShiftDownHard, load))
                return gear - 1;
            return gear;
        }

        /// <summary>The gear a car that has long been at this speed is in.</summary>
        public static int SettledGear(float speed, float load)
        {
            int gear = 1;
            for (int i = 1; i < TopGear; i++) gear = NextGear(gear, speed, load);
            return gear;
        }

        /// <summary>
        /// Volume of the four recordings (idle, low, mid, high) at a crank speed:
        /// one of them alone near its own speed, blending into the next around
        /// the middle between the two at a constant loudness.
        /// </summary>
        public static float4 LayerVolumes(float rpm)
        {
            float a = Blend(rpm, RecordedRPM.x, RecordedRPM.y);
            float b = Blend(rpm, RecordedRPM.y, RecordedRPM.z);
            float c = Blend(rpm, RecordedRPM.z, RecordedRPM.w);
            return math.sqrt(new float4(1f - a, a * (1f - b), b * (1f - c), c));
        }

        // 0 below, 1 above the musical middle of two crank speeds
        private static float Blend(float rpm, float lower, float upper)
        {
            const float Width = 1.25f;
            float middle = math.sqrt(lower * upper);
            return math.smoothstep(middle / Width, middle * Width, rpm);
        }

        /// <summary>
        /// Loudness of the engine: it opens up under load, and goes quiet for a
        /// moment while the clutch is open.
        /// </summary>
        public static float Loudness(float load, float sinceShift)
        {
            float cut = 1f - 0.55f * math.saturate(1f - sinceShift / ShiftCut);
            return math.lerp(0.5f, 1f, math.saturate(load)) * cut;
        }
    }
}

// ============================================================================
// Nightflow - Impact Sound
// Which sound a hit makes, and how loud
// ============================================================================

using Unity.Mathematics;
using Nightflow.Components;

namespace Nightflow.Systems.Audio
{
    /// <summary>
    /// Matches a hit to its sound. The thing that was hit decides first: at road
    /// speed even a cone is hit at 200 km/h, and it still must not sound like a
    /// wall.
    /// </summary>
    public static class ImpactSound
    {
        // Closing speeds between two cars (m/s)
        private const float MediumSpeed = 4f;
        private const float HeavySpeed = 13f;

        /// <summary>Closing speed at which a window goes as well (m/s).</summary>
        private const float GlassSpeed = 18f;

        // Closing speed at which a hit on something on the road is at its loudest (m/s)
        private const float FullHazardSpeed = 60f;

        /// <summary>The sound of touching another car.</summary>
        public static SoundEffect OfVehicle(float closingSpeed, bool fatal)
        {
            if (fatal || closingSpeed >= HeavySpeed) return SoundEffect.HeavyImpact;
            return closingSpeed >= MediumSpeed ? SoundEffect.MediumImpact : SoundEffect.LightImpact;
        }

        /// <summary>The sound of running over or into something on the road.</summary>
        public static SoundEffect OfHazard(HazardType type)
        {
            switch (type)
            {
                case HazardType.Barrier:
                case HazardType.CrashedCar:
                    return SoundEffect.HeavyImpact;
                case HazardType.Debris:
                    return SoundEffect.MediumImpact;
                default:
                    return SoundEffect.LightImpact;
            }
        }

        /// <summary>Whether glass breaks too.</summary>
        public static bool BreaksGlass(SoundEffect impact, float closingSpeed, bool fatal)
        {
            return fatal || (impact == SoundEffect.HeavyImpact && closingSpeed >= GlassSpeed);
        }

        /// <summary>Volume of a hit (0-1).</summary>
        public static float Volume(SoundEffect impact, float closingSpeed, bool withVehicle, bool fatal)
        {
            if (fatal) return 1f;

            float strength;
            if (!withVehicle)
                strength = closingSpeed / FullHazardSpeed;
            else if (impact == SoundEffect.LightImpact)
                strength = closingSpeed / MediumSpeed;
            else
                strength = closingSpeed / GlassSpeed;
            return math.lerp(0.5f, 1f, math.saturate(strength));
        }
    }
}

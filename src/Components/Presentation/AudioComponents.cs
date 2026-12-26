// ============================================================================
// Nightflow - Unity DOTS Components: Audio
// ============================================================================

using Unity.Entities;

namespace Nightflow.Components
{
    /// <summary>
    /// What the road around the player does to the sound.
    /// Singleton component updated by AudioSystem.
    ///
    /// From spec:
    /// - Environment: Reverb zones (tunnel boomy, overpass ringing, open dry)
    /// </summary>
    public struct AudioState : IComponentData
    {
        public ReverbZoneType CurrentZone;
        public float ReverbMix;
        public float ReverbDecay;
    }

    /// <summary>
    /// Environment reverb zone types.
    /// </summary>
    public enum ReverbZoneType : byte
    {
        OpenRoad = 0,     // Dry, minimal reverb
        Tunnel = 1,       // Boomy, long decay
        Overpass = 2,     // Ringing, metallic
        Construction = 3  // Industrial, cluttered
    }
}

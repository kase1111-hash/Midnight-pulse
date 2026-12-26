// ============================================================================
// Nightflow - Audio Output
// The last stretch between the audio sources and the speakers
// ============================================================================

#if UNITY_WEBGL && !UNITY_EDITOR
using System.Runtime.InteropServices;
#endif

namespace Nightflow.Audio
{
    /// <summary>
    /// What Unity has no means for in a browser, where neither mixer effects nor
    /// reverb work: an echo for tunnels, a limiter against clipping, and silence
    /// while the tab is hidden. See Plugins/WebGL/NightflowAudio.jslib.
    ///
    /// Everywhere else the mix goes out as it is.
    /// </summary>
    public static class AudioOutput
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        [DllImport("__Internal")] private static extern void NightflowAudio_Install();
        [DllImport("__Internal")] private static extern int NightflowAudio_IsRunning();
        [DllImport("__Internal")] private static extern void NightflowAudio_SetEcho(float amount);
#endif

        private static float _echo;

        /// <summary>Puts the effects in place. Call it before anything plays.</summary>
        public static void Install()
        {
            _echo = 0f;
#if UNITY_WEBGL && !UNITY_EDITOR
            NightflowAudio_Install();
#endif
        }

        /// <summary>
        /// Whether sound can be heard. A browser keeps it off until the player
        /// clicks or presses a key. Start nothing before: Unity would queue it
        /// and, for clips that are not at 44.1 kHz, then play it at the wrong speed.
        /// </summary>
        public static bool IsRunning
        {
            get
            {
#if UNITY_WEBGL && !UNITY_EDITOR
                return NightflowAudio_IsRunning() != 0;
#else
                return true;
#endif
            }
        }

        /// <summary>
        /// Echo on the sounds of the world: 0 under the open sky, 1 in a tunnel.
        /// </summary>
        public static void SetEcho(float amount)
        {
            // Not worth a call for a change nobody can hear
            if (System.Math.Abs(amount - _echo) < 0.01f) return;
            _echo = amount;
#if UNITY_WEBGL && !UNITY_EDITOR
            NightflowAudio_SetEcho(amount);
#endif
        }
    }
}

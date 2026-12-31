// ============================================================================
// Nightflow - Touch Screen
// What the device and the browser say about how the game is held
// ============================================================================

#if UNITY_WEBGL && !UNITY_EDITOR
using System;
using System.Runtime.InteropServices;
#endif
using UnityEngine;

namespace Nightflow.Input
{
    /// <summary>
    /// What Unity does not know in a browser: whether the screen is mainly used with
    /// fingers, where all of them are, and whether the player has been away from the page.
    /// See Plugins/WebGL/NightflowPage.jslib.
    /// </summary>
    public static class TouchScreen
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        [DllImport("__Internal")] private static extern int NightflowPage_IsUsedWithFingers();
        [DllImport("__Internal")] private static extern int NightflowPage_WasLeft();
        [DllImport("__Internal")] private static extern int NightflowPage_ReadFingers(float[] numbers, int most);

        private const int NumbersPerFinger = 3;
        private static float[] numbers = Array.Empty<float>();

        /// <summary>
        /// Whether this is a phone or a tablet: its screen is all there is to play with,
        /// until a key or a controller is used.
        /// </summary>
        public static bool IsMainInput { get; } = NightflowPage_IsUsedWithFingers() != 0;

        /// <summary>
        /// Whether the player has been away since the last call: in another app or tab, in the
        /// address bar of the browser, or with the phone locked.
        /// </summary>
        public static bool WasLeft() => NightflowPage_WasLeft() != 0;

        /// <summary>
        /// The fingers on the screen. When a third one comes or goes, Unity's own list can
        /// lose a finger that rests, or have it where another one is.
        /// </summary>
        public static int ReadFingers(Touch[] fingers)
        {
            if (numbers.Length < fingers.Length * NumbersPerFinger)
                numbers = new float[fingers.Length * NumbersPerFinger];

            int count = NightflowPage_ReadFingers(numbers, fingers.Length);
            for (int i = 0; i < count; i++)
            {
                int first = i * NumbersPerFinger;
                fingers[i] = new Touch
                {
                    fingerId = (int)numbers[first],
                    position = new Vector2(numbers[first + 1], numbers[first + 2]) * Screen.height,
                    phase = TouchPhase.Moved    // not a beginning each time: a new finger has a new number
                };
            }
            return count;
        }
#else
        public static bool IsMainInput { get; } = Application.isMobilePlatform;

        public static bool WasLeft() => false;

        public static int ReadFingers(Touch[] fingers)
        {
            int count = Mathf.Min(UnityEngine.Input.touchCount, fingers.Length);
            for (int i = 0; i < count; i++)
                fingers[i] = UnityEngine.Input.GetTouch(i);
            return count;
        }
#endif
    }
}

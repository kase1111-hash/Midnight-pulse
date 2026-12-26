// ============================================================================
// Nightflow - Gamepad Motors
// The way from the game to the vibration motors of a gamepad
// ============================================================================

#if (UNITY_WEBGL && !UNITY_EDITOR) || UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
using System;
using System.Runtime.InteropServices;
#endif

namespace Nightflow.Input
{
    /// <summary>
    /// Unity's Input class cannot drive the motors of a gamepad. This does it
    /// through the browser (see Plugins/WebGL/NightflowGamepad.jslib) and, on
    /// Windows, through XInput. Other systems have no vibration. Only the pad
    /// that was last touched vibrates, not a second one nobody is holding.
    /// </summary>
    public static class GamepadMotors
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        [DllImport("__Internal")] private static extern void NightflowGamepad_Vibrate(float strong, float weak, int milliseconds);

        /// <summary>
        /// How often to set the motors again: each call lasts a moment only, so
        /// that a pad falls silent by itself if the page stops.
        /// </summary>
        public const float RepeatSeconds = 0.1f;

        private const int HoldMilliseconds = 250;

        /// <summary>Set both motors (0 to 1).</summary>
        public static void Set(float strong, float weak)
        {
            NightflowGamepad_Vibrate(strong, weak, HoldMilliseconds);
        }
#elif UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
        public const float RepeatSeconds = 0.1f;

        private const int PadCount = 4;
        private const uint Connected = 0;
        private const int SecondsBetweenSearches = 3;
        private const int TouchedTrigger = 50;      // of 255
        private const int TouchedStick = 9000;      // of 32767

        [StructLayout(LayoutKind.Sequential)]
        private struct Vibration
        {
            public ushort Strong;
            public ushort Weak;
        }

        // XINPUT_STATE
        [StructLayout(LayoutKind.Sequential)]
        private struct PadState
        {
            public uint Packet;
            public ushort Buttons;
            public byte LeftTrigger, RightTrigger;
            public short LeftX, LeftY, RightX, RightY;

            public bool IsTouched => Buttons != 0 ||
                LeftTrigger > TouchedTrigger || RightTrigger > TouchedTrigger ||
                IsPushed(LeftX) || IsPushed(LeftY) || IsPushed(RightX) || IsPushed(RightY);

            private static bool IsPushed(int axis) => axis > TouchedStick || axis < -TouchedStick;
        }

        [DllImport("xinput1_4.dll")] private static extern uint XInputSetState(uint pad, ref Vibration vibration);
        [DllImport("xinput1_4.dll")] private static extern uint XInputGetState(uint pad, out PadState state);

        private static readonly bool[] Pads = { true, true, true, true };
        private static int _inUse = -1;
        private static float _nextSearch;
        private static bool _unavailable;

        /// <summary>Set both motors (0 to 1).</summary>
        public static void Set(float strong, float weak)
        {
            if (_unavailable) return;

            // Asking for a pad that is not there takes long: do it now and then
            bool search = UnityEngine.Time.unscaledTime >= _nextSearch;
            if (search) _nextSearch = UnityEngine.Time.unscaledTime + SecondsBetweenSearches;

            var vibration = new Vibration
            {
                Strong = (ushort)(UnityEngine.Mathf.Clamp01(strong) * ushort.MaxValue),
                Weak = (ushort)(UnityEngine.Mathf.Clamp01(weak) * ushort.MaxValue)
            };

            try
            {
                int before = _inUse;
                _inUse = FindPadInUse(search);
                if (before >= 0 && before != _inUse)
                {
                    var still = default(Vibration);
                    XInputSetState((uint)before, ref still);
                }

                if (_inUse >= 0) XInputSetState((uint)_inUse, ref vibration);
            }
            catch (Exception e) when (e is DllNotFoundException || e is EntryPointNotFoundException)
            {
                _unavailable = true;   // Windows 7 or older
            }
        }

        // The pad last touched; while it is being touched, no other
        private static int FindPadInUse(bool search)
        {
            int touched = -1;
            for (int pad = 0; pad < PadCount; pad++)
            {
                if (!Pads[pad] && !search) continue;

                Pads[pad] = XInputGetState((uint)pad, out PadState state) == Connected;
                if (Pads[pad] && state.IsTouched && (touched < 0 || pad == _inUse)) touched = pad;
            }

            if (touched >= 0) return touched;
            return _inUse >= 0 && Pads[_inUse] ? _inUse : -1;
        }
#else
        public const float RepeatSeconds = 0.1f;

        /// <summary>No vibration on this system.</summary>
        public static void Set(float strong, float weak) { }
#endif
    }
}

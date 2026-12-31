// ============================================================================
// Nightflow - Key Repeat
// Lets a key that is held count again and again, as in a text field
// ============================================================================

namespace Nightflow.Input
{
    /// <summary>
    /// Counts a key when it goes down, and from a moment later on again and again for
    /// as long as it is held. A key that was already down when it was asked for the
    /// first time does not count at all.
    /// </summary>
    public struct KeyRepeat
    {
        private const float Delay = 0.4f;       // seconds: longer than anybody taps a key
        private const float Interval = 0.07f;

        private int _direction;
        private float _wait;

        /// <summary>One frame: which way it counts now, -1, 1 or 0 (not in this frame).</summary>
        /// <param name="pressed">Which key of the pair went down in this frame: -1, 1 or 0.</param>
        /// <param name="held">Which of them is down: -1, 1, or 0 for none or both.</param>
        /// <param name="seconds">Since the frame before.</param>
        public int Next(int pressed, int held, float seconds)
        {
            if (pressed != 0)
            {
                _direction = pressed;
                _wait = Delay;
                return pressed;
            }

            if (held != _direction)
                _direction = 0;
            if (_direction == 0)
                return 0;

            _wait -= seconds;
            if (_wait > 0f)
                return 0;
            _wait = Interval;
            return _direction;
        }
    }
}

// ============================================================================
// Nightflow - Steering Keys
// Turns the two steering keys into one steering axis
// ============================================================================

namespace Nightflow.Input
{
    /// <summary>
    /// The left and the right steering key as one axis. With both down the one
    /// pressed last steers: whoever changes direction in a hurry presses the
    /// other key before the first one is up.
    ///
    /// Every press counts, also at a low frame rate: one that is over before the
    /// next frame, and a second one after a pause too short for any frame to see.
    /// </summary>
    public struct SteeringKeys
    {
        private Key _left;
        private Key _right;
        private float _last;

        /// <summary>Steering (-1 to 1, + = right). Call once a frame.</summary>
        /// <param name="left">How far the left key is pressed (0 to 1; less than 1 for a trigger).</param>
        /// <param name="leftPressed">Whether it went down since the last frame.</param>
        /// <param name="right">The same for the right key.</param>
        /// <param name="rightPressed">The same for the right key.</param>
        public float Axis(float left, bool leftPressed, float right, bool rightPressed)
        {
            bool leftWasDown = _left.Down;
            bool rightWasDown = _right.Down;
            left = _left.Read(left, leftPressed);
            right = _right.Read(right, rightPressed);

            bool newLeft = _left.Down && !leftWasDown;
            if (newLeft)
                _last = -1f;
            if (_right.Down && !rightWasDown)
                _last = newLeft ? 0f : 1f;

            return _left.Down && _right.Down ? _last : right - left;
        }

        private struct Key
        {
            public bool Down;
            private bool _pressedAgain;

            public float Read(float value, bool pressed)
            {
                // Up and down again between two frames: it is up in this one and
                // down in the next, whether or not it still is by then
                bool pressedAgain = pressed && Down;
                if (pressedAgain)
                    value = 0f;
                else if (pressed || _pressedAgain)
                    value = 1f;

                _pressedAgain = pressedAgain;
                Down = value >= 1f;
                return value;
            }
        }
    }
}

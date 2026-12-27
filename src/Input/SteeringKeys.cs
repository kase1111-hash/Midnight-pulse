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
    /// </summary>
    public struct SteeringKeys
    {
        private bool _left;
        private bool _right;
        private float _last;

        /// <summary>Steering (-1 to 1, + = right). Call once a frame.</summary>
        /// <param name="left">How far the left key is pressed (0 to 1; less than 1 for a trigger).</param>
        /// <param name="right">The same for the right key.</param>
        public float Axis(float left, float right)
        {
            bool leftDown = left >= 1f;
            bool rightDown = right >= 1f;

            if (leftDown && !_left)
                _last = -1f;
            if (rightDown && !_right)
                _last = leftDown && !_left ? 0f : 1f;
            _left = leftDown;
            _right = rightDown;

            return leftDown && rightDown ? _last : right - left;
        }
    }
}

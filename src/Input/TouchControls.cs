// ============================================================================
// Nightflow - Touch Controls
// What the player's fingers on the screen do with the car
// ============================================================================

using System;
using UnityEngine;
using Nightflow.Save;

namespace Nightflow.Input
{
    /// <summary>
    /// Driving with the thumbs, for players without keys or a controller. TouchController
    /// draws the buttons and says where they are.
    ///
    /// The left half of the window steers, with two arrows side by side. The right half has
    /// the pedals, side by side as well. Nobody can feel the edge of a button on glass, so
    /// only the place from side to side counts, not the height: a thumb that rocks from one
    /// arrow to the other changes the direction, and one that slides from the gas to the
    /// brake brakes, without being lifted.
    /// </summary>
    public sealed class TouchControls
    {
        /// <summary>
        /// Above this, in heights of the window from its top, no finger drives that comes down,
        /// unless it takes the wheel from the autopilot.
        /// </summary>
        public const float Top = 0.4f;

        private const InputAction NoAction = (InputAction)(-1);
        private const int MaxFingers = 10;

        private static readonly InputAction[] Arrows = { InputAction.SteerLeft, InputAction.SteerRight };
        private static readonly InputAction[] Pedals = { InputAction.Accelerate, InputAction.Brake, InputAction.Handbrake };

        private static readonly InputAction[] Buttons =
        {
            InputAction.SteerLeft, InputAction.SteerRight, InputAction.Accelerate, InputAction.Brake,
            InputAction.Handbrake, InputAction.Pause
        };

        private struct Finger
        {
            public int Id;
            public bool Ignored;        // until it is lifted, or on the gas
            public bool Steers;         // came down in the half with the arrows
            public InputAction Holds;
            public float Left, Right;   // how far to either side it has been lately
        }

        private readonly Touch[] _touches = new Touch[MaxFingers];

        // The fingers on the screen, and those of the frame before
        private Finger[] _fingers = new Finger[MaxFingers];
        private Finger[] _fingersBefore = new Finger[MaxFingers];
        private int _fingerCount;
        private int _fingerCountBefore;

        private readonly Rect[] _places = new Rect[Enum.GetValues(typeof(InputAction)).Length];
        private int _moved;             // buttons that have got another place since the last frame
        private Vector2 _window;        // its size
        private bool _isResized;        // in this frame. The buttons follow only in the next one
        private float _creep;           // what a finger can move in this frame without meaning it
        private bool _isTouched;
        private int _held;
        private int _wentDown;
        private bool _shown;

        /// <summary>
        /// Whether there is a car to drive. Nothing is held without one, and a finger that
        /// stays down drives the next one only after it has been lifted. The exception is a
        /// thumb on the gas: after RETRY it is often back there before the car is.
        /// </summary>
        public bool Shown
        {
            get => _shown;
            set
            {
                if (_shown == value)
                    return;

                _shown = value;
                _held = _wentDown = 0;
                for (int i = 0; i < _fingerCount; i++)
                    _fingers[i].Ignored = true;
            }
        }

        /// <summary>
        /// Whether a finger that comes down beside the buttons is on the gas, wherever that is.
        /// Whoever only wants the wheel back from the autopilot need not look for a button, and
        /// does not want to change the lane.
        /// </summary>
        public bool AnyTapDrives { get; set; }

        /// <summary>
        /// A finger that comes down this close beside a button still means it. One that slides to
        /// the next must have moved most of this. In heights of the window.
        /// </summary>
        public float Margin { get; set; }

        /// <summary>Whether a finger came down in this frame, wherever that was.</summary>
        public bool FingerCameDown { get; private set; }

        /// <summary>Whether a finger is on the screen, or was until this frame. Known before Read as well.</summary>
        public bool IsTouched => _isTouched || UnityEngine.Input.touchCount > 0;

        /// <summary>
        /// Where the button of this action is, in heights of the window from its upper left
        /// corner. An empty place: it is not there now.
        /// </summary>
        public void SetPlace(InputAction button, Rect place)
        {
            if (_places[(int)button] != place)
                _moved |= Bit(button);
            _places[(int)button] = place;
        }

        /// <summary>Whether a finger does this.</summary>
        public bool IsHeld(InputAction action) => (_held & Bit(action)) != 0;

        /// <summary>Whether a finger began to do this in this frame. One more finger on the same button counts as well.</summary>
        public bool WentDown(InputAction action) => (_wentDown & Bit(action)) != 0;

        private static int Bit(InputAction action) => action == NoAction ? 0 : 1 << (int)action;

        /// <summary>Reads the touch screen. Call once a frame.</summary>
        public void Read()
        {
            Read(_touches, TouchScreen.ReadFingers(_touches), new Vector2(Screen.width, Screen.height), Time.unscaledDeltaTime);
        }

        /// <summary>One frame with these touches, in a window of this size (px).</summary>
        public void Read(Touch[] touches, int count, Vector2 window, float deltaTime)
        {
            // A thumb that rocks quickly during a hitch does not creep
            _creep = Margin * Mathf.Min(deltaTime, 0.1f);
            _isResized = window != _window;
            _window = window;
            (_fingers, _fingersBefore) = (_fingersBefore, _fingers);
            _fingerCountBefore = _fingerCount;
            _fingerCount = 0;
            _held = _wentDown = 0;
            FingerCameDown = false;
            _isTouched = count > 0;

            for (int i = 0; i < count && i < MaxFingers; i++)
                ReadFinger(touches[i], window);
            _moved = 0;
        }

        private void ReadFinger(Touch touch, Vector2 window)
        {
            if (touch.phase == TouchPhase.Ended || touch.phase == TouchPhase.Canceled)
                return;

            var place = new Vector2(touch.position.x / window.y, 1f - touch.position.y / window.y);
            // Outside browsers, fingers get the numbers of others just lifted: a beginning is always a new one
            bool isNew = !FindBefore(touch.fingerId, out Finger finger) || touch.phase == TouchPhase.Began;
            if (isNew)
            {
                FingerCameDown = true;
                bool takesTheWheel = AnyTapDrives && _shown && !IsAtAButton(place);
                finger = new Finger
                {
                    Id = touch.fingerId,
                    Ignored = !_shown || (place.y < Top && !takesTheWheel),
                    Steers = !takesTheWheel && place.x < window.x / window.y * 0.5f,
                    Holds = NoAction,
                    Left = place.x,
                    Right = place.x
                };
                if (takesTheWheel)
                    Hold(ref finger, InputAction.Accelerate, place.x);
            }
            else if (finger.Ignored && _shown && place.y >= Top && Find(Pedals, place.x, Margin) == InputAction.Accelerate)
            {
                finger.Ignored = finger.Steers = false;
                finger.Holds = NoAction;
            }

            if (!finger.Ignored)
                Press(ref finger, place.x);
            _fingers[_fingerCount++] = finger;
        }

        /// <summary>The finger holds the button that it is on, or goes on holding the last one.</summary>
        private void Press(ref Finger finger, float x)
        {
            // A button that changes its place under a finger must not change what the finger does
            float follow = _isResized || (_moved & Bit(finger.Holds)) != 0 ? float.MaxValue : _creep;
            finger.Left = Mathf.Min(finger.Left + follow, x);
            finger.Right = Mathf.Max(finger.Right - follow, x);

            InputAction button = finger.Steers ? Find(Arrows, x, float.MaxValue) : Find(Pedals, x, Margin);
            if (button != NoAction && button != finger.Holds && (finger.Holds == NoAction || HasMovedTo(button, finger, x)))
                Hold(ref finger, button, x);
            _held |= Bit(finger.Holds);
        }

        private void Hold(ref Finger finger, InputAction button, float x)
        {
            finger.Holds = button;
            finger.Left = finger.Right = x;
            _wentDown |= Bit(button);
        }

        /// <summary>
        /// Whether the finger has just moved towards this button. One that only trembles at its
        /// edge would press it again and again, and thumbs creep while they hold on.
        /// </summary>
        private bool HasMovedTo(InputAction button, in Finger finger, float x)
        {
            bool isOnTheRight = _places[(int)button].x > _places[(int)finger.Holds].x;
            return (isOnTheRight ? x - finger.Left : finger.Right - x) >= 0.75f * Margin;
        }

        private bool FindBefore(int id, out Finger finger)
        {
            for (int i = 0; i < _fingerCountBefore; i++)
            {
                if (_fingersBefore[i].Id == id)
                {
                    finger = _fingersBefore[i];
                    return true;
                }
            }
            finger = default;
            return false;
        }

        /// <summary>The nearest of these buttons, if it is nearer than this.</summary>
        private InputAction Find(InputAction[] buttons, float x, float least)
        {
            InputAction nearest = NoAction;
            foreach (InputAction button in buttons)
            {
                float beside = Beside(button, x);
                if (beside < least)
                {
                    nearest = button;
                    least = beside;
                }
            }
            return nearest;
        }

        private bool IsAtAButton(Vector2 place)
        {
            foreach (InputAction button in Buttons)
            {
                if (IsAt(button, place))
                    return true;
            }
            return false;
        }

        /// <summary>Whether this is on the button, or misses it by so little that it still means it.</summary>
        private bool IsAt(InputAction button, Vector2 place)
        {
            Rect area = _places[(int)button];
            return Mathf.Max(Beside(button, place.x), area.yMin - place.y, place.y - area.yMax) < Margin;
        }

        /// <summary>How far this is to the side of the button. Below 0 on it. No finger is near one whose place is not known.</summary>
        private float Beside(InputAction button, float x)
        {
            Rect area = _places[(int)button];
            return area.width > 0f && !_isResized ? Mathf.Max(area.xMin - x, x - area.xMax) : float.MaxValue;
        }
    }
}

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
    /// The left thumb steers to the left, the right one to the right. Nobody can feel the
    /// edge of a button on glass, so a finger steers anywhere in the lower part of its
    /// half of the window, and the pedals take one that misses them by a little.
    ///
    /// Each thumb has a pedal above its arrow. A finger that came down on a pedal holds it
    /// until it is lifted: it can slide down to the arrow and steer as well. One that
    /// steers can slide up to the gas, but never to a brake: thumbs creep upwards while
    /// they hold on, and a brake costs the bonus, or at speed the whole run.
    /// </summary>
    public sealed class TouchControls
    {
        /// <summary>Above this, in heights of the window from its top, no finger steers.</summary>
        public const float SteeringTop = 0.4f;

        /// <summary>
        /// How far beyond the middle a sliding finger must be to steer to the other side, in
        /// heights of the window. A thumb resting on the middle would else steer to and fro.
        /// </summary>
        public const float MiddleMargin = 0.03f;

        private const InputAction NoAction = (InputAction)(-1);
        private const int MaxFingers = 10;

        // The handbrake is last: a finger right between it and the brake brakes
        private static readonly InputAction[] Pedals = { InputAction.Accelerate, InputAction.Brake, InputAction.Handbrake };

        private struct Finger
        {
            public int Id;
            public bool Ignored;        // until it is lifted
            public InputAction Pedal;   // on which it came down
            public int Held;            // all that it holds, one bit for each InputAction

            public readonly bool Holds(InputAction action) => (Held & Bit(action)) != 0;
        }

        private readonly Touch[] _touches = new Touch[MaxFingers];

        // The fingers on the screen, and those of the frame before
        private Finger[] _fingers = new Finger[MaxFingers];
        private Finger[] _fingersBefore = new Finger[MaxFingers];
        private int _fingerCount;
        private int _fingerCountBefore;

        private readonly Rect[] _places = new Rect[Enum.GetValues(typeof(InputAction)).Length];
        private bool _isTouched;
        private int _held;
        private int _wentDown;
        private bool _shown;
        private bool _steersEverywhere;

        /// <summary>
        /// Whether there is a car to drive. Nothing is held without one, and a finger that
        /// stays down drives the next one only after it has been lifted.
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
        /// Whether the upper part of the window steers as well. A finger that has been resting
        /// there does not: of the hand that holds the phone, for example.
        /// </summary>
        public bool SteersEverywhere
        {
            get => _steersEverywhere;
            set
            {
                if (_steersEverywhere == value)
                    return;

                _steersEverywhere = value;
                for (int i = 0; i < _fingerCount; i++)
                    _fingers[i].Ignored |= value && _fingers[i].Held == 0;
            }
        }

        /// <summary>
        /// A finger that comes down this close beside a pedal still means it. One that slides
        /// from button to button must be half of this inside the next, and is off it again
        /// only at its edge: one that trembles there would else steer again and again. In
        /// heights of the window.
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
            _places[(int)button] = place;
        }

        /// <summary>Whether a finger does this.</summary>
        public bool IsHeld(InputAction action) => (_held & Bit(action)) != 0;

        /// <summary>Whether a finger began to do this in this frame. One more finger on the same side counts as well.</summary>
        public bool WentDown(InputAction action) => (_wentDown & Bit(action)) != 0;

        private static int Bit(InputAction action) => action == NoAction ? 0 : 1 << (int)action;

        /// <summary>Reads the touch screen. Call once a frame.</summary>
        public void Read()
        {
            Read(_touches, TouchScreen.ReadFingers(_touches), new Vector2(Screen.width, Screen.height));
        }

        /// <summary>One frame with these touches, in a window of this size (px).</summary>
        public void Read(Touch[] touches, int count, Vector2 window)
        {
            (_fingers, _fingersBefore) = (_fingersBefore, _fingers);
            _fingerCountBefore = _fingerCount;
            _fingerCount = 0;
            _held = _wentDown = 0;
            FingerCameDown = false;
            _isTouched = count > 0;

            for (int i = 0; i < count && i < MaxFingers; i++)
                ReadFinger(touches[i], window);
        }

        private void ReadFinger(Touch touch, Vector2 window)
        {
            if (touch.phase == TouchPhase.Canceled)
                return;

            // Unity gives fingers the numbers of others just lifted: a beginning is always a new one
            bool lifted = touch.phase == TouchPhase.Ended;
            bool known = FindBefore(touch.fingerId, out Finger finger) && touch.phase != TouchPhase.Began;
            if (known && lifted)
                return;

            var place = new Vector2(touch.position.x / window.y, 1f - touch.position.y / window.y);
            if (!known)
            {
                // A tap that is over before the next frame only has an end. Like that of a
                // key, it counts for one frame
                FingerCameDown = true;
                finger = new Finger
                {
                    Id = touch.fingerId,
                    // Whoever just misses the pause button does not want to steer either
                    Ignored = !_shown || Beside(InputAction.Pause, place) < Margin,
                    Pedal = FindPedal(place)
                };
            }

            if (!finger.Ignored)
            {
                int before = finger.Held;
                finger.Held = Bit(finger.Pedal) | Bit(WhatIsUnder(finger, place, window.x / window.y * 0.5f));
                _held |= finger.Held;
                _wentDown |= finger.Held & ~before;
            }
            if (!lifted)
                _fingers[_fingerCount++] = finger;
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

        /// <summary>What a finger does at this place, besides holding the pedal on which it came down.</summary>
        private InputAction WhatIsUnder(in Finger finger, Vector2 place, float middle)
        {
            bool steersOnly = finger.Pedal == NoAction;
            float inside = 0.5f * Margin;
            if (steersOnly && Beside(InputAction.Accelerate, place) < (finger.Holds(InputAction.Accelerate) ? 0f : -inside))
                return InputAction.Accelerate;

            if (finger.Holds(InputAction.SteerLeft))
                middle += MiddleMargin;
            else if (finger.Holds(InputAction.SteerRight))
                middle -= MiddleMargin;
            InputAction side = place.x < middle ? InputAction.SteerLeft : InputAction.SteerRight;

            // One that strays off its pedal steers only where the arrow is
            bool steers = finger.Holds(side);
            float top = !steersOnly ? _places[(int)side].yMin + (steers ? 0f : inside)
                : SteersEverywhere ? 0f
                : SteeringTop - (steers ? inside : 0f);
            return place.y >= top ? side : NoAction;
        }

        /// <summary>The pedal at this place, or right beside it.</summary>
        private InputAction FindPedal(Vector2 place)
        {
            // The arrows begin right below the pedals
            if (Beside(InputAction.SteerLeft, place) < 0f || Beside(InputAction.SteerRight, place) < 0f)
                return NoAction;

            InputAction nearest = NoAction;
            float least = Margin;
            foreach (InputAction pedal in Pedals)
            {
                float beside = Beside(pedal, place);
                if (beside < least)
                {
                    nearest = pedal;
                    least = beside;
                }
            }
            return nearest;
        }

        /// <summary>How far this place is beside a button, or below 0 how far inside.</summary>
        private float Beside(InputAction button, Vector2 place)
        {
            Rect area = _places[(int)button];
            return area.width <= 0f ? float.MaxValue : Mathf.Max(
                Mathf.Max(area.xMin - place.x, place.x - area.xMax),
                Mathf.Max(area.yMin - place.y, place.y - area.yMax));
        }
    }
}

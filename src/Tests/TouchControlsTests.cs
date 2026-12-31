// Nightflow - Touch Controls Tests
// What fingers on the screen do with the car

using System.Linq;
using NUnit.Framework;
using UnityEngine;
using Nightflow.Input;
using Nightflow.Save;

namespace Nightflow.Tests
{
    [TestFixture]
    public class TouchControlsTests
    {
        private const float Height = 400f;      // of the window, in pixels
        private const float Width = 800f;
        private const float Margin = 20f;

        // Places in the window, in pixels from its upper left corner
        private static readonly Vector2 LeftArrow = new Vector2(70f, 320f);
        private static readonly Vector2 RightArrow = new Vector2(180f, 320f);
        private static readonly Vector2 Handbrake = new Vector2(570f, 320f);
        private static readonly Vector2 Brake = new Vector2(650f, 320f);
        private static readonly Vector2 Gas = new Vector2(740f, 320f);
        private static readonly Vector2 PauseButton = new Vector2(770f, 30f);
        private static readonly Vector2 Road = new Vector2(480f, 300f);     // in the half of the pedals, but on none
        private static readonly Vector2 Sky = new Vector2(180f, 100f);      // higher than fingers drive
        private const float Line = 125f;                                    // between the arrows

        private TouchControls controls;
        private float frameTime;
        private float windowHeight;

        [SetUp]
        public void SetUp()
        {
            frameTime = 1f / 60f;
            windowHeight = Height;
            controls = new TouchControls { Shown = true, Margin = Margin / Height };
            SetUpButtons();
            Frame();
        }

        private void SetUpButtons()
        {
            Put(InputAction.SteerLeft, LeftArrow, 100f, 140f);
            Put(InputAction.SteerRight, RightArrow, 100f, 140f);
            Put(InputAction.Pause, PauseButton, 50f, 50f);
            SetUpPedals();
        }

        private void SetUpPedals()
        {
            Put(InputAction.Handbrake, Handbrake, 70f, 140f);
            Put(InputAction.Brake, Brake, 70f, 140f);
            Put(InputAction.Accelerate, Gas, 90f, 140f);
        }

        private void Put(InputAction button, Vector2 middle, float width, float height)
        {
            controls.SetPlace(button, new Rect((middle.x - width / 2f) / windowHeight, (middle.y - height / 2f) / windowHeight,
                width / windowHeight, height / windowHeight));
        }

        private Touch Finger(int id, Vector2 place, TouchPhase phase)
        {
            // Unity counts from the lower left corner
            return new Touch { fingerId = id, position = new Vector2(place.x, windowHeight - place.y), phase = phase };
        }

        /// <summary>One frame with these fingers. What the car is told to do, in the order of the actions.</summary>
        private string Frame(params Touch[] touches)
        {
            controls.Read(touches, touches.Length, new Vector2(Width, windowHeight), frameTime);
            return Held();
        }

        private string Down(int id, Vector2 place) => Frame(Finger(id, place, TouchPhase.Began));
        private string Move(int id, Vector2 place) => Frame(Finger(id, place, TouchPhase.Moved));
        private string Stay(int id, Vector2 place) => Frame(Finger(id, place, TouchPhase.Stationary));
        private string Lift(int id, Vector2 place) => Frame(Finger(id, place, TouchPhase.Ended));

        private static readonly InputAction[] Actions =
        {
            InputAction.Accelerate, InputAction.Brake, InputAction.SteerLeft, InputAction.SteerRight, InputAction.Handbrake
        };

        private string Held() => string.Join(" ", Actions.Where(controls.IsHeld));

        /// <summary>A finger goes from side to side at this speed (pixels a second). How often it pressed something.</summary>
        private int Slide(float from, float to, float speed)
        {
            int presses = 0;
            for (float x = from; x != to;)
            {
                x = Mathf.MoveTowards(x, to, speed * frameTime);
                Move(0, new Vector2(x, 320f));
                presses += Actions.Count(controls.WentDown);
            }
            return presses;
        }

        // =====================================================================
        // Steering
        // =====================================================================

        [Test]
        public void Arrows_SteerWhileAFingerIsOnThem()
        {
            Assert.AreEqual("SteerLeft", Down(0, LeftArrow));
            Assert.AreEqual("SteerLeft", Stay(0, LeftArrow));
            Assert.AreEqual("", Lift(0, LeftArrow));
            Assert.AreEqual("", Frame());

            Assert.AreEqual("SteerRight", Down(0, RightArrow));
            Assert.AreEqual("", Lift(0, RightArrow));
        }

        /// <summary>Nobody can feel the edge of an arrow on glass.</summary>
        [Test]
        public void LeftHalf_Steers_ToTheSideOfTheLineBetweenTheArrows([Values(165f, 300f, 398f)] float height)
        {
            Assert.AreEqual("SteerLeft", Down(0, new Vector2(2f, height)));
            Frame();
            Assert.AreEqual("SteerLeft", Down(0, new Vector2(Line - 1f, height)));
            Frame();
            Assert.AreEqual("SteerRight", Down(0, new Vector2(Line + 1f, height)));
            Frame();
            Assert.AreEqual("SteerRight", Down(0, new Vector2(Width / 2f - 1f, height)));
            Frame();
            Assert.AreEqual("", Down(0, new Vector2(Width / 2f + 1f, height)), "the half of the pedals");
        }

        [Test]
        public void Thumb_RocksFromArrowToArrow_WithoutBeingLifted()
        {
            Down(0, LeftArrow);
            foreach (Vector2 arrow in new[] { RightArrow, LeftArrow, RightArrow })
            {
                InputAction side = arrow == LeftArrow ? InputAction.SteerLeft : InputAction.SteerRight;
                Assert.AreEqual(side.ToString(), Move(0, arrow));
                Assert.IsTrue(controls.WentDown(side));
                Assert.AreEqual(side.ToString(), Stay(0, arrow));
                Assert.IsFalse(controls.WentDown(side));
            }
        }

        /// <summary>A thumb that rolls on glass moves a few millimetres, and nobody can feel where the line is.</summary>
        [Test]
        public void Thumb_RocksOverTheLine_WhereverItsMiddleIs(
            [Values(-7f, 0f, 7f)] float middle, [Values(30, 60, 120)] int framesPerSecond)
        {
            frameTime = 1f / framesPerSecond;
            float left = Line + middle - 13f, right = Line + middle + 13f;
            Assert.AreEqual("SteerLeft", Down(0, new Vector2(left, 320f)));
            for (int i = 0; i < 4; i++)
            {
                Assert.AreEqual(1, Slide(left, right, 300f));
                Assert.AreEqual("SteerRight", Held());
                Assert.AreEqual(1, Slide(right, left, 300f));
                Assert.AreEqual("SteerLeft", Held());
            }
        }

        [Test]
        public void Thumb_RocksOverTheLine_AlsoWhenItIsHardlyBeyondItOnOneSide([Values(-1f, 1f)] float side)
        {
            float far = Line + side * 27f, near = Line - side * 2f;
            Down(0, new Vector2(far, 320f));
            string there = Held();
            for (int i = 0; i < 4; i++)
            {
                Assert.AreEqual(1, Slide(far, near, 300f));
                Assert.AreNotEqual(there, Held());
                Assert.AreEqual(1, Slide(near, far, 300f));
                Assert.AreEqual(there, Held());
            }
        }

        [Test]
        public void Thumb_ThatRestsOnTheLine_KeepsItsArrow()
        {
            Assert.AreEqual("SteerLeft", Down(0, new Vector2(Line - 2f, 320f)));
            Assert.AreEqual("SteerLeft", Move(0, new Vector2(Line + 12f, 320f)));
            Assert.AreEqual("SteerRight", Move(0, new Vector2(Line + 14f, 320f)));
            Assert.AreEqual("SteerRight", Move(0, new Vector2(Line, 320f)));
            Assert.AreEqual("SteerLeft", Move(0, new Vector2(Line - 3f, 320f)));
        }

        /// <summary>In a frame that takes long, a thumb can also move far.</summary>
        [Test]
        public void Thumb_ThatRocksDuringAHitch_ChangesTheDirection()
        {
            Down(0, new Vector2(Line - 13f, 320f));
            frameTime = 2f;
            Assert.AreEqual("SteerRight", Move(0, new Vector2(Line + 13f, 320f)));
        }

        /// <summary>It has moved far enough, but the other way.</summary>
        [Test]
        public void Thumb_ThatCreptOverTheLine_DoesNotChangeOnItsWayBack()
        {
            Down(0, new Vector2(Line - 5f, 320f));
            Assert.AreEqual(0, Slide(Line - 5f, Line + 40f, 15f));
            Assert.AreEqual(0, Slide(Line + 40f, Line - 40f, 300f));
            Assert.AreEqual("SteerLeft", Held());
        }

        /// <summary>Each time that an arrow is pressed is one more lane, and the brake costs half of the bonus.</summary>
        [Test]
        public void Thumb_ThatTremblesAtAnEdge_IsOnePress([Values(Line, 690f)] float edge)
        {
            Down(0, new Vector2(edge - 60f, 320f));
            Assert.AreEqual(1, Slide(edge - 60f, edge + 6f, 600f));
            for (int i = 0; i < 100; i++)
                Assert.AreEqual(0, Slide(edge + 6f, edge - 6f, 200f) + Slide(edge - 6f, edge + 6f, 200f));

            // Also when it has just been far away from there
            Assert.AreEqual(0, Slide(edge + 6f, edge + 40f, 600f));
            Assert.AreEqual(1, Slide(edge + 40f, edge - 20f, 600f));
            Assert.AreEqual(1, Slide(edge - 20f, edge + 5f, 600f));
            Assert.AreEqual(0, Slide(edge + 5f, edge - 5f, 300f));
        }

        /// <summary>Only the place from side to side counts, until the finger is lifted.</summary>
        [Test]
        public void SteeringThumb_Steers_WhereverItSlides()
        {
            Down(0, LeftArrow);
            Assert.AreEqual("SteerLeft", Move(0, new Vector2(LeftArrow.x, 5f)));
            Assert.AreEqual("SteerRight", Move(0, Sky));
            Assert.AreEqual("SteerRight", Move(0, Gas));
            Assert.AreEqual("", Lift(0, Gas));
        }

        [Test]
        public void TwoFingers_TheLastOneDownSteers()
        {
            var keys = new SteeringKeys();
            float Steering() => keys.Axis(
                controls.IsHeld(InputAction.SteerLeft) ? 1f : 0f, controls.WentDown(InputAction.SteerLeft),
                controls.IsHeld(InputAction.SteerRight) ? 1f : 0f, controls.WentDown(InputAction.SteerRight));

            Down(0, LeftArrow);
            Assert.AreEqual(-1f, Steering());
            Assert.AreEqual("SteerLeft SteerRight",
                Frame(Finger(0, LeftArrow, TouchPhase.Stationary), Finger(1, RightArrow, TouchPhase.Began)));
            Assert.AreEqual(1f, Steering());
            Frame(Finger(0, LeftArrow, TouchPhase.Stationary), Finger(1, RightArrow, TouchPhase.Stationary));
            Assert.AreEqual(1f, Steering());
            Frame(Finger(0, LeftArrow, TouchPhase.Stationary), Finger(1, RightArrow, TouchPhase.Ended));
            Assert.AreEqual(-1f, Steering(), "the one still down steers again");
        }

        // =====================================================================
        // Taps
        // =====================================================================

        [Test]
        public void WentDown_OnlyInTheFirstFrame()
        {
            Down(0, LeftArrow);
            Assert.IsTrue(controls.WentDown(InputAction.SteerLeft));
            Assert.IsTrue(controls.FingerCameDown);
            Stay(0, LeftArrow);
            Assert.IsFalse(controls.WentDown(InputAction.SteerLeft));
            Assert.IsFalse(controls.FingerCameDown);
            Lift(0, LeftArrow);
            Assert.IsFalse(controls.WentDown(InputAction.SteerLeft));
            Assert.IsFalse(controls.FingerCameDown);
        }

        /// <summary>Outside browsers, the next finger gets the number of one just lifted. See TouchScreen.</summary>
        [Test]
        public void NextFinger_WithTheNumberOfTheLast_CountsAsAnotherTap()
        {
            Down(0, LeftArrow);
            Assert.AreEqual("SteerRight", Down(0, RightArrow));
            Assert.IsTrue(controls.WentDown(InputAction.SteerRight));
            Down(0, RightArrow);
            Assert.IsTrue(controls.WentDown(InputAction.SteerRight), "another tap on the same side");
        }

        [Test]
        public void Screen_IsTouched_UntilTheLastFingerIsLifted()
        {
            Assert.IsFalse(controls.IsTouched);
            Down(0, LeftArrow);
            Assert.IsTrue(controls.IsTouched);
            Lift(0, LeftArrow);
            Assert.IsTrue(controls.IsTouched, "the menus hear of it in this frame");
            Frame();
            Assert.IsFalse(controls.IsTouched);
        }

        [Test]
        public void SecondFinger_OnTheSameArrow_CountsAsAnotherTap()
        {
            Down(0, LeftArrow);
            Assert.AreEqual("SteerLeft",
                Frame(Finger(0, LeftArrow, TouchPhase.Stationary), Finger(1, LeftArrow + Vector2.one, TouchPhase.Began)));
            Assert.IsTrue(controls.WentDown(InputAction.SteerLeft));
        }

        [Test]
        public void TouchesTakenAwayByTheSystem_LetGo()
        {
            Down(0, LeftArrow);
            Assert.AreEqual("", Frame(Finger(0, LeftArrow, TouchPhase.Canceled)));
            Assert.AreEqual("", Frame(Finger(1, RightArrow, TouchPhase.Canceled)), "also one that nobody saw begin");
            Assert.IsFalse(controls.FingerCameDown);
        }

        // =====================================================================
        // Pedals
        // =====================================================================

        [Test]
        public void Pedals_DoWhatTheySay()
        {
            Assert.AreEqual("Accelerate", Down(0, Gas));
            Assert.AreEqual("Accelerate", Stay(0, Gas));
            Assert.AreEqual("", Lift(0, Gas));
            Assert.AreEqual("Brake", Down(0, Brake));
            Frame();
            Assert.AreEqual("Handbrake", Down(0, Handbrake));
        }

        [Test]
        public void Thumb_SlidesFromPedalToPedal()
        {
            Down(0, Gas);
            foreach ((Vector2 from, Vector2 to, string pedal) in new[]
            {
                (Gas, Brake, "Brake"), (Brake, Handbrake, "Handbrake"), (Handbrake, Brake, "Brake"), (Brake, Gas, "Accelerate")
            })
            {
                Assert.AreEqual(1, Slide(from.x, to.x, 600f));
                Assert.AreEqual(pedal, Held());
            }
            Assert.AreEqual(2, Slide(Gas.x, Handbrake.x, 600f), "all the way");
            Assert.AreEqual("Handbrake", Held());
        }

        /// <summary>In a hurry a slide often ends just inside the brake.</summary>
        [Test]
        public void Thumb_ThatReachesTheNextPedal_HoldsIt()
        {
            Down(0, Gas);
            Assert.AreEqual(0, Slide(Gas.x, 690f + 1f, 600f));
            Assert.AreEqual("Accelerate", Held());
            Assert.AreEqual(1, Slide(690f + 1f, 690f - 1f, 600f));
            Assert.AreEqual("Brake", Held());
            Assert.AreEqual(1, Slide(690f - 1f, Gas.x, 600f));
            Assert.AreEqual("Accelerate", Held());
        }

        /// <summary>A hand that relaxes moves the thumb by a millimetre a second. The brake would cost half of the bonus.</summary>
        [Test]
        public void Thumb_ThatCreepsWhileItHoldsOn_KeepsItsPedal(
            [Values(5f, 19f)] float speed, [Values(30, 60, 120)] int framesPerSecond)
        {
            frameTime = 1f / framesPerSecond;
            Down(0, Gas);
            Assert.AreEqual(0, Slide(Gas.x, Handbrake.x, speed));
            Assert.AreEqual(0, Slide(Handbrake.x, Gas.x, 600f), "nor on its way back");
            Assert.AreEqual("Accelerate", Held());
            Assert.AreEqual(1, Slide(Gas.x, Brake.x, 600f), "and it brakes when it means it");
            Assert.AreEqual("Brake", Held());
        }

        [Test]
        public void Thumb_ThatSlipsOffThePedals_KeepsTheLast()
        {
            Down(0, Brake);
            Assert.AreEqual("Handbrake", Move(0, Handbrake));
            Assert.AreEqual("Handbrake", Move(0, Road));
            Assert.AreEqual("Handbrake", Move(0, LeftArrow), "a thumb with a pedal does not steer");
            Assert.AreEqual("Brake", Move(0, new Vector2(Brake.x, 5f)), "the height does not count");
            Assert.AreEqual("", Lift(0, Brake));
        }

        [Test]
        public void Thumb_ThatMissesAPedalByALittle_HoldsIt()
        {
            Assert.AreEqual("Handbrake", Down(0, new Vector2(535f - 15f, 320f)), "to its left");
            Frame();
            Assert.AreEqual("", Down(0, new Vector2(535f - 25f, 320f)), "too far away");
            Frame();
            Assert.AreEqual("Accelerate", Down(0, new Vector2(Width - 1f, Height - 1f)), "in the corner");
            Frame();
            Assert.AreEqual("Brake", Down(0, new Vector2(685f + 3f, 165f)), "between two, and above them");
            Frame();
            Assert.AreEqual("Accelerate", Down(0, new Vector2(695f - 3f, 165f)));
            Frame();
            Assert.AreEqual("", Down(0, new Vector2(Gas.x, 155f)), "too high up: a hand that holds the phone");
        }

        [Test]
        public void Finger_ThatCameDownOnTheRoad_CanSlideOnToAPedal()
        {
            Assert.AreEqual("", Down(0, Road));
            Assert.AreEqual("Accelerate", Move(0, Gas));
            Frame();
            Down(0, Road);
            Assert.AreEqual("", Move(0, new Vector2(535f - 25f, 320f)), "not yet");
            Assert.AreEqual("Handbrake", Move(0, new Vector2(535f - 15f, 320f)), "close enough");
        }

        /// <summary>One that held the phone up there does nothing anywhere else. On the gas nobody is without a reason.</summary>
        [Test]
        public void FingerThatCameDownHighUp_DrivesOnlyOnTheGas()
        {
            Assert.AreEqual("", Down(0, PauseButton));
            Assert.AreEqual("", Move(0, Brake));
            Assert.AreEqual("", Move(0, RightArrow));
            Assert.AreEqual("Accelerate", Move(0, Gas));
        }

        /// <summary>At speed the brake has the place of the handbrake as well. See TouchController.</summary>
        [Test]
        public void FingerOnTheBrake_DoesNotGetTheHandbrake_WhenThatComesBack([Values] bool slidThere)
        {
            GiveTheBrakeThePlaceOfTheHandbrake();
            Down(0, slidThere ? Gas : Handbrake);
            Slide(slidThere ? Gas.x : Handbrake.x, Handbrake.x, 600f);
            Assert.AreEqual("Brake", Held());
            SetUpPedals();
            for (int i = 0; i < 120; i++)
                Assert.AreEqual("Brake", Stay(0, Handbrake));

            Assert.AreEqual(0, Slide(Handbrake.x, Brake.x, 600f));
            Assert.AreEqual(1, Slide(Brake.x, Handbrake.x, 600f));
            Assert.AreEqual("Handbrake", Held(), "it does when it slides there now");
            Frame();
            Assert.AreEqual("Handbrake", Down(0, Handbrake), "or presses again");
        }

        [Test]
        public void ThumbThatSlidesToTheBrake_GetsIt_AlsoWhenThePedalsChangeOnItsWay([Values] bool comesBack)
        {
            if (comesBack)
                GiveTheBrakeThePlaceOfTheHandbrake();
            Down(0, Gas);
            Slide(Gas.x, 692f, 600f);
            if (comesBack)
                SetUpPedals();
            else
                GiveTheBrakeThePlaceOfTheHandbrake();
            Slide(692f, 684f, 600f);
            Assert.AreEqual("Brake", Held());
        }

        private void GiveTheBrakeThePlaceOfTheHandbrake()
        {
            controls.SetPlace(InputAction.Handbrake, Rect.zero);
            Put(InputAction.Brake, new Vector2(610f, 320f), 150f, 140f);
        }

        [Test]
        public void TwoThumbs_AreIndependent()
        {
            Assert.AreEqual("Accelerate SteerLeft",
                Frame(Finger(0, LeftArrow, TouchPhase.Began), Finger(1, Gas, TouchPhase.Began)));
            Assert.AreEqual("Brake SteerRight",
                Frame(Finger(0, RightArrow, TouchPhase.Moved), Finger(1, Brake, TouchPhase.Moved)));
            Assert.AreEqual("Brake",
                Frame(Finger(0, RightArrow, TouchPhase.Ended), Finger(1, Brake, TouchPhase.Stationary)));
            Assert.AreEqual("Accelerate Brake",
                Frame(Finger(0, Gas, TouchPhase.Began), Finger(1, Brake, TouchPhase.Stationary)));
        }

        // =====================================================================
        // While the autopilot drives
        // =====================================================================

        [Test]
        public void AnyTap_TakesTheWheel_WhileTheAutopilotDrives()
        {
            Assert.AreEqual("", Down(0, Sky), "not from the player");
            Frame();
            controls.AnyTapDrives = true;
            foreach (float speed in new[] { 0f, 200f })
            {
                if (speed > 0f)
                    GiveTheBrakeThePlaceOfTheHandbrake();
                foreach (Vector2 place in new[]
                {
                    Sky, Road, new Vector2(Width / 2f - 20f, 300f), new Vector2(3f, 100f), new Vector2(Width - 3f, 200f),
                    new Vector2(PauseButton.x, 55f + 25f),
                    new Vector2(LeftArrow.x, 250f - 25f), new Vector2(Brake.x, 250f - 25f), new Vector2(Handbrake.x, 250f - 25f)
                })
                {
                    Assert.AreEqual("Accelerate", Down(0, place), "no other lane, no brake");
                    Assert.IsTrue(controls.WentDown(InputAction.Accelerate));
                    for (int i = 0; i < 40; i++)
                        Assert.AreEqual("Accelerate", Move(0, place + new Vector2(i % 2 * 8f - 4f, 0f)), "until it is lifted");
                    Assert.AreEqual("", Lift(0, place));
                }
            }
        }

        [Test]
        public void ThumbThatTookTheWheel_IsAThumbOnTheGas()
        {
            GiveTheBrakeThePlaceOfTheHandbrake();
            controls.AnyTapDrives = true;
            Down(0, Sky);
            controls.AnyTapDrives = false;
            Assert.AreEqual("Accelerate", Move(0, LeftArrow), "it does not steer");
            Assert.AreEqual("Accelerate SteerLeft",
                Frame(Finger(0, LeftArrow, TouchPhase.Stationary), Finger(1, LeftArrow, TouchPhase.Began)), "but the next one does");
            Assert.AreEqual("Accelerate", Move(0, new Vector2(3f, 320f)), "a handbrake without a place is nowhere");
            Assert.AreEqual("Accelerate", Move(0, Gas));
            Assert.AreEqual("Brake", Move(0, Brake));
        }

        [Test]
        public void Buttons_DoTheSame_WhileTheAutopilotDrives()
        {
            controls.AnyTapDrives = true;
            Assert.AreEqual("SteerLeft", Down(0, LeftArrow));
            Assert.AreEqual("SteerRight", Move(0, RightArrow));
            Frame();
            Assert.AreEqual("SteerRight", Down(0, new Vector2(230f + 15f, 320f)), "a near miss");
            Frame();
            Assert.AreEqual("SteerLeft", Down(0, new Vector2(LeftArrow.x, 250f - 15f)));
            Frame();
            Assert.AreEqual("Brake", Down(0, new Vector2(Brake.x, 250f - 15f)));
            Frame();
            Assert.AreEqual("Handbrake", Down(0, Handbrake));
            Frame();
            Assert.AreEqual("Accelerate", Down(0, Gas));
            Assert.AreEqual("Accelerate", Stay(0, Gas));
        }

        /// <summary>After a while without a control the autopilot drives. A finger that lay there all the time took the wheel back at once.</summary>
        [Test]
        public void FingerThatRests_DoesNotTakeTheWheel()
        {
            Assert.AreEqual("", Down(0, Sky));
            Assert.AreEqual("", Stay(0, Sky));
            controls.AnyTapDrives = true;
            Assert.AreEqual("", Stay(0, Sky));
            Assert.AreEqual("", Move(0, LeftArrow));
            Assert.AreEqual("", Lift(0, LeftArrow));
            Assert.AreEqual("Accelerate", Down(0, Sky), "a new tap does");
        }

        // =====================================================================
        // Buttons that get another place
        // =====================================================================

        /// <summary>The bars of the phone come and go. The buttons follow only a frame or two after the window.</summary>
        [Test]
        public void WindowOfAnotherHeight_ChangesNothingUnderAThumb([Values(340f, 460f)] float height, [Values(1, 2)] int framesLater)
        {
            foreach (Vector2 button in new[] { LeftArrow, RightArrow, Handbrake, Brake, Gas })
            {
                string held = Down(0, button);
                windowHeight = height;
                for (int frame = 0; frame < 30; frame++)
                {
                    if (frame == framesLater)
                        SetUpButtons();
                    Assert.AreEqual(held, Stay(0, button));
                    Assert.AreEqual(0, Actions.Count(controls.WentDown));
                }
                windowHeight = Height;
                SetUpButtons();
                Frame();
            }
        }

        [Test]
        public void FingerThatComesDownWithAnotherWindow_GetsTheRightButton([Values(340f, 460f)] float height)
        {
            foreach (Vector2 button in new[] { LeftArrow, RightArrow, Handbrake, Brake, Gas })
            {
                string held = Down(0, button);
                Frame();
                windowHeight = height;
                Assert.AreEqual("", Down(0, button));
                SetUpButtons();
                Assert.AreEqual(held, Stay(0, button));
                Assert.AreEqual(1, Actions.Count(controls.WentDown), "one lane");
                windowHeight = Height;
                SetUpButtons();
                Frame();
            }
        }

        /// <summary>In their first frame the buttons have no place yet.</summary>
        [Test]
        public void ButtonsThatAppear_AreWhereTheyWillBe([Values(0f, float.NaN)] float unknown)
        {
            foreach (Vector2 button in new[] { LeftArrow, RightArrow, Handbrake, Brake, Gas })
            {
                string held = Down(0, button);
                foreach (InputAction action in Actions)
                    controls.SetPlace(action, new Rect(unknown, unknown, unknown, unknown));
                Frame();
                Assert.AreEqual("", Down(0, button));
                SetUpButtons();
                Assert.AreEqual(held, Stay(0, button));
                Frame();
            }
        }

        // =====================================================================
        // Without a car to drive
        // =====================================================================

        [Test]
        public void PauseButton_DoesNotTakeTheWheel()
        {
            controls.AnyTapDrives = true;
            Assert.AreEqual("", Down(0, PauseButton));
            Assert.IsTrue(controls.FingerCameDown);
            Assert.AreEqual("", Move(0, RightArrow), "until it is lifted");
        }

        [Test]
        public void ThumbThatJustMissesThePauseButton_DoesNotTakeTheWheel()
        {
            controls.AnyTapDrives = true;
            Assert.AreEqual("", Down(0, new Vector2(PauseButton.x - 25f - 15f, PauseButton.y)));
            Frame();
            Assert.AreEqual("", Down(0, new Vector2(PauseButton.x, PauseButton.y + 25f + 15f)));
            Frame();
            Assert.AreEqual("Accelerate", Down(0, new Vector2(PauseButton.x - 25f - 25f, PauseButton.y)));
        }

        [Test]
        public void InMenus_NothingIsHeld_ButTapsCount()
        {
            controls.Shown = false;
            controls.AnyTapDrives = true;
            Assert.AreEqual("", Down(0, RightArrow));
            Assert.IsTrue(controls.FingerCameDown, "PRESS START waits for that");
            foreach (Vector2 place in new[] { Gas, Road, Sky })
            {
                Assert.AreEqual("", Down(0, place));
                Assert.IsFalse(controls.WentDown(InputAction.Accelerate));
            }
        }

        [Test]
        public void FingerFromAMenu_DrivesOnlyAfterItWasLifted()
        {
            foreach (Vector2 button in new[] { LeftArrow, RightArrow, Handbrake, Brake })
            {
                controls.Shown = false;
                Down(0, button);
                controls.Shown = true;
                Assert.AreEqual("", Stay(0, button));
                Assert.AreEqual("SteerLeft",
                    Frame(Finger(0, button, TouchPhase.Stationary), Finger(1, LeftArrow, TouchPhase.Began)), "another one does");
                Assert.AreEqual("", Stay(0, button));
                Frame();
                Assert.AreNotEqual("", Down(0, button));
                Frame();
            }

            controls.Shown = false;
            Down(0, RightArrow);
            controls.Shown = true;
            Assert.AreEqual("", Stay(0, RightArrow));
            Assert.AreEqual("", Move(0, Brake));
            Assert.AreEqual("Accelerate", Move(0, Gas), "nobody is there without a reason");
            Assert.AreEqual("", Lift(0, Gas));
            Assert.AreEqual("SteerRight", Down(0, RightArrow));
        }

        [Test]
        public void MenuThatOpens_LetsGoOfEverythingAtOnce()
        {
            Down(0, Gas);
            controls.Shown = false;
            Assert.AreEqual("", Held(), "in the same frame");
            controls.Shown = true;
            Assert.AreEqual("", Stay(0, LeftArrow));
        }

        /// <summary>After RETRY the window is black for a moment. A thumb that came back too early found a dead pedal.</summary>
        [Test]
        public void ThumbThatIsAlreadyOnTheGas_DrivesOff([Values] bool cameDownBefore, [Values(165f, 320f, 395f)] float height)
        {
            var place = new Vector2(Gas.x, height);
            if (cameDownBefore)
                Down(0, place);
            controls.Shown = false;
            Assert.AreEqual("", cameDownBefore ? Stay(0, place) : Down(0, place));
            controls.Shown = true;
            controls.AnyTapDrives = true;
            Assert.AreEqual("Accelerate", Stay(0, place));
            Assert.IsTrue(controls.WentDown(InputAction.Accelerate));
            Assert.AreEqual("Brake", Move(0, Brake), "a finger like any other");
        }

        [Test]
        public void HandThatRestsHighUp_AboveTheGas_DoesNotDrive()
        {
            controls.Shown = false;
            Down(0, new Vector2(Gas.x, 155f));
            controls.Shown = true;
            controls.AnyTapDrives = true;
            Assert.AreEqual("", Stay(0, new Vector2(Gas.x, 155f)));
        }

        [Test]
        public void MoreFingersThanAHandHas_DoNoHarm()
        {
            var many = Enumerable.Range(0, 14).Select(i => Finger(i, i % 2 == 0 ? LeftArrow : RightArrow, TouchPhase.Began)).ToArray();
            Assert.AreEqual("SteerLeft SteerRight", Frame(many));
            Assert.AreEqual("", Frame());
        }
    }
}

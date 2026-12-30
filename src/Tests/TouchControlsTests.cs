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

        // Places in the window, in pixels from its upper left corner
        private static readonly Vector2 LeftArrow = new Vector2(80f, 340f);
        private static readonly Vector2 RightArrow = new Vector2(720f, 340f);
        private static readonly Vector2 Brake = new Vector2(80f, 210f);
        private static readonly Vector2 Handbrake = new Vector2(170f, 210f);
        private static readonly Vector2 Gas = new Vector2(720f, 210f);
        private static readonly Vector2 PauseButton = new Vector2(770f, 30f);
        private static readonly Vector2 LowLeft = new Vector2(380f, 300f);      // no button there
        private static readonly Vector2 LowRight = new Vector2(420f, 300f);
        private static readonly Vector2 HighLeft = new Vector2(200f, 100f);

        private TouchControls controls;

        [SetUp]
        public void SetUp()
        {
            controls = new TouchControls { Shown = true, Margin = 20f / Height };
            Put(InputAction.SteerLeft, LeftArrow, 140f, 100f);
            Put(InputAction.SteerRight, RightArrow, 140f, 100f);
            Put(InputAction.Brake, Brake, 80f, 60f);
            Put(InputAction.Handbrake, Handbrake, 80f, 60f);
            Put(InputAction.Accelerate, Gas, 80f, 60f);
            Put(InputAction.Pause, PauseButton, 50f, 50f);
        }

        private void Put(InputAction button, Vector2 middle, float width, float height)
        {
            controls.SetPlace(button, new Rect(
                (middle.x - width / 2f) / Height, (middle.y - height / 2f) / Height, width / Height, height / Height));
        }

        private static Touch Finger(int id, Vector2 place, TouchPhase phase)
        {
            // Unity counts from the lower left corner
            return new Touch { fingerId = id, position = new Vector2(place.x, Height - place.y), phase = phase };
        }

        /// <summary>One frame with these fingers. What the car is told to do, in the order of the actions.</summary>
        private string Frame(params Touch[] touches)
        {
            controls.Read(touches, touches.Length, new Vector2(Width, Height));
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

        // =====================================================================
        // Steering
        // =====================================================================

        [Test]
        public void Thumbs_SteerToTheirSide_WhileTheyAreDown()
        {
            Assert.AreEqual("SteerLeft", Down(0, LeftArrow));
            Assert.AreEqual("SteerLeft", Stay(0, LeftArrow));
            Assert.AreEqual("", Lift(0, LeftArrow));
            Assert.AreEqual("", Frame());

            Assert.AreEqual("SteerRight", Down(0, RightArrow));
            Assert.AreEqual("", Lift(0, RightArrow));
        }

        [Test]
        public void Steering_NeedsNoAim_InTheLowerPartOfTheWindow()
        {
            Assert.AreEqual("SteerLeft", Down(0, LowLeft));
            Frame();
            Assert.AreEqual("SteerRight", Down(0, LowRight));
            Frame();
            Assert.AreEqual("", Down(0, HighLeft), "too high up: a hand that holds the phone");
        }

        [Test]
        public void WholeWindow_Steers_WhileTheAutopilotDrives()
        {
            controls.SteersEverywhere = true;
            Assert.AreEqual("SteerLeft", Down(0, HighLeft));
            Assert.AreEqual("SteerLeft", Stay(0, HighLeft));

            // The first turn of the wheel ends the autopilot
            controls.SteersEverywhere = false;
            Assert.AreEqual("", Stay(0, HighLeft));
        }

        /// <summary>After a while without a control the autopilot drives. A finger that lay there all the time took the wheel back at once.</summary>
        [Test]
        public void WholeWindow_DoesNotSteer_ForAFingerThatRestedThere()
        {
            Assert.AreEqual("", Down(0, HighLeft));
            Assert.AreEqual("", Stay(0, HighLeft));
            controls.SteersEverywhere = true;
            Assert.AreEqual("", Stay(0, HighLeft));
            Assert.AreEqual("", Move(0, LowLeft));
            Assert.AreEqual("", Lift(0, LowLeft));
            Assert.AreEqual("SteerLeft", Down(0, HighLeft), "a new tap does");
        }

        [Test]
        public void Steering_KeepsItsSide_NearTheMiddle()
        {
            float middle = Width / 2f, margin = TouchControls.MiddleMargin * Height;

            Assert.AreEqual("SteerLeft", Down(0, new Vector2(middle - 2f, 300f)));
            Assert.AreEqual("SteerLeft", Move(0, new Vector2(middle + margin - 1f, 300f)));
            Assert.AreEqual("SteerRight", Move(0, new Vector2(middle + margin + 1f, 300f)));
            Assert.AreEqual("SteerRight", Move(0, new Vector2(middle - margin + 1f, 300f)));
            Assert.AreEqual("SteerLeft", Move(0, new Vector2(middle - margin - 1f, 300f)));
        }

        /// <summary>Each time it steers again is one more lane.</summary>
        [Test]
        public void Finger_ThatTremblesAtAnEdge_IsOnePress([Values] bool camesFromTheGas)
        {
            int presses = 0;
            void Tremble(float edge)
            {
                for (int i = 0; i < 6; i++)
                {
                    Move(0, new Vector2(Gas.x, edge + (i % 2 == 0 ? 3f : -3f)));
                    foreach (InputAction action in Actions)
                        presses += controls.WentDown(action) ? 1 : 0;
                }
            }

            // Pedal and arrow stand 50 pixels apart here, and each takes hold 10 pixels inside
            Down(0, camesFromTheGas ? Gas : RightArrow);
            if (camesFromTheGas)
            {
                Tremble(300f);
                Assert.AreEqual("Accelerate SteerRight", Held());
                Assert.AreEqual(1, presses, "steers");
            }
            else
            {
                Tremble(230f);
                Assert.AreEqual("Accelerate", Held());
                Assert.AreEqual(1, presses, "gives gas");
            }
        }

        [Test]
        public void BothThumbs_TheLastOneDownSteers()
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

        /// <summary>
        /// At a few frames a second a tap can be over before the game has seen it begin.
        /// The list then only has its end, and the car did not change lanes.
        /// </summary>
        [Test]
        public void Tap_ThatIsOverWithinOneFrame_CountsForThatFrame()
        {
            Assert.AreEqual("SteerRight", Lift(3, RightArrow));
            Assert.IsTrue(controls.WentDown(InputAction.SteerRight));
            Assert.IsTrue(controls.FingerCameDown);

            Assert.AreEqual("", Frame());
            Assert.IsFalse(controls.WentDown(InputAction.SteerRight));
            Assert.IsFalse(controls.FingerCameDown);
        }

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

        /// <summary>Unity gives the number of a lifted finger to the next one. In browsers each has its own, see TouchScreen.</summary>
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
        public void SecondFinger_OnTheSameSide_CountsAsAnotherTap()
        {
            Down(0, LeftArrow);
            Assert.AreEqual("SteerLeft",
                Frame(Finger(0, LeftArrow, TouchPhase.Stationary), Finger(1, LowLeft, TouchPhase.Began)));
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
        public void Pedals_DoWhatTheySay_AndDoNotSteer()
        {
            Assert.AreEqual("Accelerate", Down(0, Gas));
            Frame();
            Assert.AreEqual("Brake", Down(0, Brake));
            Frame();
            Assert.AreEqual("Handbrake", Down(0, Handbrake));
        }

        /// <summary>One thumb is enough for the pedal and the arrow below it.</summary>
        [Test]
        public void ThumbFromAPedal_KeepsIt_AndSteersOnTheArrow()
        {
            Down(0, Gas);
            Assert.AreEqual("Accelerate SteerRight", Move(0, RightArrow));
            Assert.AreEqual("Accelerate", Move(0, Gas));
            Assert.AreEqual("", Lift(0, Gas));

            Down(0, Handbrake);
            Assert.AreEqual("SteerLeft Handbrake", Move(0, LeftArrow));
        }

        [Test]
        public void ThumbThatSlipsOffAPedal_KeepsIt_AndDoesNotSteer()
        {
            Down(0, Gas);
            Assert.AreEqual("Accelerate", Move(0, new Vector2(560f, 210f)), "beside it");
            Assert.AreEqual("Accelerate", Move(0, new Vector2(720f, 100f)), "above it");
            Assert.AreEqual("Accelerate", Move(0, new Vector2(720f, 295f)), "only just on the arrow");
            Assert.AreEqual("Accelerate SteerRight", Move(0, new Vector2(720f, 305f)));
        }

        /// <summary>With the button for the handbrake above it, the left arrow can be lower than the right one.</summary>
        [Test]
        public void ThumbFromAPedal_SteersFromTheTopOfThatArrow()
        {
            Put(InputAction.SteerLeft, new Vector2(80f, 360f), 140f, 60f);
            Down(0, Gas);
            Assert.AreEqual("Accelerate SteerRight", Move(0, new Vector2(720f, 320f)));
            Down(0, Brake);
            Assert.AreEqual("Brake", Move(0, new Vector2(80f, 320f)));
            Assert.AreEqual("Brake SteerLeft", Move(0, new Vector2(80f, 345f)));
        }

        [Test]
        public void ThumbThatMissesAPedalByALittle_HoldsIt()
        {
            Assert.AreEqual("Accelerate", Down(0, new Vector2(Gas.x - 40f - 15f, Gas.y)), "to its left");
            Frame();
            Assert.AreEqual("Accelerate", Down(0, new Vector2(Gas.x, Gas.y - 30f - 15f)), "above it");
            Frame();
            Assert.AreEqual("SteerRight", Down(0, new Vector2(Gas.x - 40f - 25f, Gas.y)), "too far away");
            Frame();
            Assert.AreEqual("Brake", Down(0, new Vector2((Brake.x + Handbrake.x) / 2f, Brake.y)), "between two");
        }

        [Test]
        public void Arrow_IsNoPedal_AtItsUpperEdge()
        {
            Assert.AreEqual("SteerRight", Down(0, new Vector2(RightArrow.x, RightArrow.y - 49f)));
        }

        [Test]
        public void SteeringThumb_CanSlideUpToTheGas_AndBack()
        {
            Down(0, RightArrow);
            Assert.AreEqual("SteerRight", Move(0, new Vector2(Gas.x, Gas.y + 25f)), "only just on it");
            Assert.AreEqual("Accelerate", Move(0, new Vector2(Gas.x, Gas.y + 15f)));
            Assert.AreEqual("SteerRight", Move(0, RightArrow));
            Assert.AreEqual("", Lift(0, RightArrow));
        }

        /// <summary>
        /// Thumbs creep upwards while they hold on. The brake halves the bonus for risk, and
        /// at speed the handbrake makes the car spin.
        /// </summary>
        [Test]
        public void SteeringThumb_NeverBrakes()
        {
            Down(0, LeftArrow);
            Assert.AreEqual("SteerLeft", Move(0, Brake));
            Assert.AreEqual("SteerLeft", Move(0, Handbrake));
            Assert.AreEqual("", Lift(0, Handbrake));
            Assert.AreEqual("Brake", Down(0, Brake));
        }

        [Test]
        public void ButtonThatIsGone_TakesNoFinger()
        {
            controls.SetPlace(InputAction.Handbrake, Rect.zero);
            Assert.AreEqual("SteerLeft", Down(0, Handbrake));
            Frame();
            Assert.AreEqual("", Down(0, Vector2.zero), "in the corner, where a button without a size is");
        }

        [Test]
        public void TwoThumbs_AreIndependent()
        {
            Assert.AreEqual("Accelerate SteerLeft",
                Frame(Finger(0, LeftArrow, TouchPhase.Began), Finger(1, Gas, TouchPhase.Began)));
            Assert.AreEqual("Accelerate",
                Frame(Finger(0, LeftArrow, TouchPhase.Ended), Finger(1, Gas, TouchPhase.Stationary)));
            Assert.AreEqual("Accelerate Brake",
                Frame(Finger(0, Brake, TouchPhase.Began), Finger(1, Gas, TouchPhase.Stationary)));
        }

        // =====================================================================
        // Without a car to drive
        // =====================================================================

        [Test]
        public void PauseButton_DoesNotSteer()
        {
            controls.SteersEverywhere = true;
            Assert.AreEqual("", Down(0, PauseButton));
            Assert.IsTrue(controls.FingerCameDown);
            Assert.AreEqual("", Move(0, RightArrow), "until it is lifted");
        }

        [Test]
        public void ThumbThatJustMissesThePauseButton_DoesNotTakeTheWheel()
        {
            controls.SteersEverywhere = true;
            Assert.AreEqual("", Down(0, new Vector2(PauseButton.x - 25f - 15f, PauseButton.y)));
            Frame();
            Assert.AreEqual("", Down(0, new Vector2(PauseButton.x, PauseButton.y + 25f + 15f)));
            Frame();
            Assert.AreEqual("SteerRight", Down(0, new Vector2(PauseButton.x - 25f - 25f, PauseButton.y)));
        }

        [Test]
        public void InMenus_NothingIsHeld_ButTapsCount()
        {
            controls.Shown = false;
            Assert.AreEqual("", Down(0, RightArrow));
            Assert.IsTrue(controls.FingerCameDown, "PRESS START waits for that");
            Assert.AreEqual("", Down(0, Gas));
        }

        [Test]
        public void FingerFromAMenu_DrivesOnlyAfterItWasLifted()
        {
            controls.Shown = false;
            Down(0, RightArrow);
            controls.Shown = true;
            Assert.AreEqual("", Stay(0, RightArrow));
            Assert.AreEqual("", Lift(0, RightArrow));
            Assert.AreEqual("SteerRight", Down(0, RightArrow));
        }

        [Test]
        public void MenuThatOpens_LetsGoOfEverythingAtOnce()
        {
            Down(0, Gas);
            controls.Shown = false;
            Assert.AreEqual("", Held(), "in the same frame");
            controls.Shown = true;
            Assert.AreEqual("", Stay(0, Gas));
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

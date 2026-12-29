// Nightflow - Key Repeat Tests
// Which frames of a held key count

using System.Collections.Generic;
using NUnit.Framework;
using Nightflow.Input;

namespace Nightflow.Tests
{
    [TestFixture]
    public class KeyRepeatTests
    {
        private const float Frame = 1f / 64f;

        private KeyRepeat repeat;

        [SetUp]
        public void SetUp()
        {
            repeat = default;
        }

        /// <summary>When it counts while a key is down, in seconds.</summary>
        private List<float> Hold(int direction, float seconds)
        {
            var times = new List<float>();
            for (float time = 0f; time < seconds; time += Frame)
            {
                int counted = repeat.Next(0, direction, Frame);
                if (counted == 0)
                    continue;
                Assert.AreEqual(direction, counted);
                times.Add(time);
            }
            return times;
        }

        [Test]
        public void Press_CountsAtOnce_AndOnlyOnceWhenItIsATap([Values(-1, 1)] int direction)
        {
            for (int tap = 0; tap < 3; tap++)
            {
                Assert.AreEqual(direction, repeat.Next(direction, direction, Frame));
                CollectionAssert.IsEmpty(Hold(direction, 0.2f));
                CollectionAssert.IsEmpty(Hold(0, 0.2f));
            }
        }

        [Test]
        public void HeldKey_CountsAgain_AfterAMoment([Values(-1, 1)] int direction)
        {
            repeat.Next(direction, direction, Frame);
            List<float> times = Hold(direction, 2f);
            Assert.That(times[0], Is.InRange(0.3f, 0.5f));
            Assert.That(times.Count, Is.InRange(15, 30));
            CollectionAssert.IsEmpty(Hold(0, 1f), "let go");
        }

        [Test]
        public void KeyFromBefore_NeverCounts()
        {
            CollectionAssert.IsEmpty(Hold(1, 5f));
        }

        [Test]
        public void OtherKey_TakesOver()
        {
            repeat.Next(1, 1, Frame);
            Assert.IsNotEmpty(Hold(1, 1f));
            Assert.AreEqual(-1, repeat.Next(-1, 0, Frame), "while the first is still down");
            CollectionAssert.IsEmpty(Hold(0, 1f), "both");
            CollectionAssert.IsEmpty(Hold(1, 1f), "the first one again, but nobody pressed it again");
        }
    }
}

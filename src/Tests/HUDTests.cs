// Nightflow - HUD Tests
// The damage bar, the speed marks and the place of the statistics

using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using NUnit.Framework;
using UnityEngine.UIElements;
using Nightflow.Components;
using Nightflow.UI;

namespace Nightflow.Tests
{
    [TestFixture]
    public class HUDTests
    {
        private static readonly float[] SpeedSteps = { 100f, 160f, 220f, 280f, 340f };

        private VisualElement damageFill;
        private VisualElement speedMarks;
        private HUDController hud;

        [SetUp]
        public void SetUp()
        {
            var root = new VisualElement();
            damageFill = new VisualElement { name = "damage-bar-fill" };
            speedMarks = new VisualElement { name = "speed-tier-indicator" };
            root.Add(damageFill);
            root.Add(speedMarks);
            hud = new HUDController();
            hud.Initialize(root, 10f, 0.3f, 2f, SpeedSteps, null);
        }

        private float DamageShown(float damage)
        {
            hud.Update(new UIState { DamageTotal = damage }, 0.02f);
            return damageFill.style.width.value.value;
        }

        private string MarksAt(float speedKmh)
        {
            hud.Update(new UIState { SpeedKmh = speedKmh }, 0.02f);
            return string.Concat(speedMarks.Children().Select(mark => mark.ClassListContains("active") ? "#" : "-"));
        }

        // =====================================================================
        // Damage bar
        // =====================================================================

        [Test]
        public void DamageBar_StartsEmpty_AndFillsUpWithTheDamage()
        {
            Assert.AreEqual(0f, DamageShown(0f), 0.001f);
            Assert.AreEqual(LengthUnit.Percent, damageFill.style.width.value.unit);
            Assert.AreEqual(35f, DamageShown(0.35f), 0.001f);
            Assert.AreEqual(100f, DamageShown(1f), 0.001f);
        }

        [Test]
        public void DamageBar_IsEmptyAgain_OnceTheCarIsRepaired()
        {
            DamageShown(0.9f);
            Assert.IsTrue(damageFill.ClassListContains("critical"));

            Assert.AreEqual(0f, DamageShown(0f), 0.001f);
            Assert.IsFalse(damageFill.ClassListContains("critical"));
            Assert.IsFalse(damageFill.ClassListContains("warning"));
        }

        [TestCase(0.4f, false, false)]
        [TestCase(0.6f, true, false)]
        [TestCase(0.8f, false, true)]
        public void DamageBar_ChangesColor_AsItFillsUp(float damage, bool warning, bool critical)
        {
            DamageShown(damage);
            Assert.AreEqual(warning, damageFill.ClassListContains("warning"));
            Assert.AreEqual(critical, damageFill.ClassListContains("critical"));
        }

        // =====================================================================
        // Speed marks
        // =====================================================================

        [Test]
        public void SpeedMarks_LightOneByOne_FromTheLeft()
        {
            Assert.AreEqual("-----", MarksAt(72f));
            Assert.AreEqual("#----", MarksAt(100f));
            Assert.AreEqual("##---", MarksAt(205f));
            Assert.AreEqual("#####", MarksAt(341f));
            Assert.AreEqual("#----", MarksAt(120f), "slower again");
        }

        [Test]
        public void SpeedMarks_AreMadeOnce()
        {
            MarksAt(72f);
            var first = speedMarks[0];
            MarksAt(231f);

            Assert.AreEqual(SpeedSteps.Length, speedMarks.childCount);
            Assert.AreSame(first, speedMarks[0]);
        }

        // =====================================================================
        // Layout and style sheet
        // =====================================================================

        private static string UIFolder([CallerFilePath] string thisFile = "")
        {
            return Path.Combine(Path.GetDirectoryName(thisFile), "..", "UI");
        }

        private static string StyleSheet()
        {
            string uss = File.ReadAllText(Path.Combine(UIFolder(), "NightflowHUD.uss"));
            return Regex.Replace(uss, @"/\*.*?\*/", "", RegexOptions.Singleline);
        }

        /// <summary>The declarations in the rules for exactly this selector.</summary>
        private static string Rule(string selector)
        {
            var rules = Regex.Matches(StyleSheet(), @"(?<=^|\})\s*" + Regex.Escape(selector) + @"\s*\{([^}]*)\}");
            Assert.Greater(rules.Count, 0, "no style for " + selector);
            return string.Concat(rules.Cast<Match>().Select(rule => rule.Groups[1].Value));
        }

        /// <summary>The value of this property in px (the last one counts), 0 if it is not given in px.</summary>
        private static int Pixels(string selector, string property)
        {
            var match = Regex.Match(Rule(selector), @"(?<![\w-])" + property + @":\s*(?:(-?\d+)px|var\((--[\w-]+)\))?", RegexOptions.RightToLeft);
            if (match.Groups[2].Success)
                return Pixels(":root", match.Groups[2].Value);
            return match.Groups[1].Success ? int.Parse(match.Groups[1].Value) : 0;
        }

        private static XDocument Layout()
        {
            return XDocument.Load(Path.Combine(UIFolder(), "NightflowHUD.uxml"));
        }

        private static string ClassInLayout(string name)
        {
            return (string)Layout().Descendants().Single(e => (string)e.Attribute("name") == name).Attribute("class");
        }

        /// <summary>
        /// The speed marks were made without a style: no size, no color, nothing
        /// to see, and no error either. This finds the classes written out in the
        /// call, not those that are put together (leaderboard rows, pop-ups, medals).
        /// </summary>
        [Test]
        public void EveryClass_TheDisplayCodeUses_HasAStyle()
        {
            var styled = new HashSet<string>();
            foreach (Match rule in Regex.Matches(StyleSheet(), @"([^{}]+)\{"))
                foreach (Match name in Regex.Matches(rule.Groups[1].Value, @"\.([\w-]+)"))
                    styled.Add(name.Groups[1].Value);

            var used = new SortedSet<string>();
            foreach (string file in Directory.GetFiles(UIFolder(), "*.cs"))
                foreach (Match call in Regex.Matches(File.ReadAllText(file), @"InClassList\(\s*""([\w-]+)""|AddToClassList\(\s*""([\w-]+)"""))
                    used.Add(call.Groups[1].Value + call.Groups[2].Value);

            Assert.Contains("speed-tier-dot", used.ToList(), "the search finds what the code uses");
            CollectionAssert.IsEmpty(used.Where(name => !styled.Contains(name)));
        }

        /// <summary>
        /// This finds the names written out in the call, not those from a table (key
        /// buttons) or put together (challenges), and nothing that is looked for by
        /// its class (lane dots, damage squares, menu items).
        /// </summary>
        [Test]
        public void EveryElement_TheDisplayCodeLooksFor_IsInTheLayout()
        {
            var names = new HashSet<string>(Layout().Descendants().Select(e => (string)e.Attribute("name")));

            var used = new SortedSet<string>();
            foreach (string file in Directory.GetFiles(UIFolder(), "*.cs"))
                foreach (Match call in Regex.Matches(File.ReadAllText(file), @"\bQ(?:<\w+>)?\(\s*""([\w-]+)"""))
                    used.Add(call.Groups[1].Value);

            Assert.Contains("damage-bar-fill", used.ToList(), "the search finds what the code looks for");
            CollectionAssert.IsEmpty(used.Where(name => !names.Contains(name)));
        }

        [Test]
        public void DamageBar_CanBeSeen()
        {
            Assert.AreEqual("damage-bar-fill", ClassInLayout("damage-bar-fill"));
            StringAssert.Contains("height:", Rule(".damage-bar-fill"));
            foreach (string state in new[] { "", ".warning", ".critical" })
                StringAssert.Contains("background-color:", Rule(".damage-bar-fill" + state));
        }

        [Test]
        public void SpeedMarks_CanBeSeen()
        {
            Assert.AreEqual("speed-tier-indicator", ClassInLayout("speed-tier-indicator"));
            StringAssert.Contains("align-self: stretch", Rule(".speed-tier-indicator"));
            string mark = Rule(".speed-tier-dot");
            StringAssert.Contains("flex-grow:", mark);
            StringAssert.Contains("height:", mark);
            StringAssert.Contains("background-color:", mark);
            StringAssert.Contains("background-color:", Rule(".speed-tier-dot.active"));
        }

        /// <summary>
        /// The statistics and the HUD share the window, one below the other, so that
        /// the one cannot cover the other.
        /// </summary>
        [Test]
        public void Statistics_AreAboveTheHUD()
        {
            var parts = Layout().Root.Elements().Select(e => (string)e.Attribute("name")).Where(name => name != null);

            CollectionAssert.AreEqual(new[] { "perf-panel", "hud-root" }, parts.Take(2));
            Assert.AreEqual("perf-panel hidden", ClassInLayout("perf-panel"));
            Assert.AreEqual("hud-root", ClassInLayout("hud-root"));
            StringAssert.Contains("overflow: hidden", Rule(".perf-panel"));
            StringAssert.DoesNotContain("position:", Rule(".perf-panel"));
            StringAssert.DoesNotContain("position:", Rule(".hud-root"));
            StringAssert.Contains("flex-grow: 1", Rule(".hud-root"));

            // The displays keep 16px from the edge of the HUD, 12.8 at the small size
            Assert.GreaterOrEqual(Pixels(".perf-panel", "margin-bottom"), -12);
        }

        /// <summary>
        /// Further down, the driving hint and the warning on the left would hide cars
        /// in narrow windows, so the statistics must not push them there.
        /// </summary>
        [Test]
        public void HintAndWarning_StayWhereTheyAre_WhenTheStatisticsAreShown()
        {
            // The hint is in the column in the middle. It starts 16px below the top of
            // the window, which is 860px high, but that is measured from the bottom
            StringAssert.IsMatch(@"(?<![\w-])bottom:\s*0(px)?;", Rule(".center-column"));
            StringAssert.DoesNotMatch(@"(?<![\w-])top:", Rule(".center-column"));
            Assert.AreEqual(844, Pixels(".center-column", "height"));

            foreach (string panel in new[] { ".left-panel", ".hud-large .left-panel" })
            {
                Assert.Greater(Pixels(panel, "bottom"), 0);
                StringAssert.DoesNotContain("height:", Rule(panel));
            }

            // The multiplier stays with the hint: its digits begin 25px below the top
            // of the window at the small size, 22 when it jumps up in a tiny window
            Assert.That(Pixels(".perf-panel", "height"), Is.InRange(1, 22));
        }
    }
}

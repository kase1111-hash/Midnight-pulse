// Nightflow - Pulse Line Tests
// The heartbeat line under the title: where it beats, how high, how far its glow
// reaches, and the light that runs along it

using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;
using Nightflow.UI;

namespace Nightflow.Tests
{
    [TestFixture]
    public class PulseLineTests
    {
        // The title in a normal window: the words and the spike between them, on a
        // line from one edge of the menu to the other. It is at height 0 where it is flat;
        // the letters stand a little above it
        private const float Width = 1044f, Left = 106f, Spike = 611f, Right = 943f, Unit = 0.523f;

        private static readonly float[] Sizes = { 1f, 0.92f, 0.37f };

        // How bright the glow is at a distance from the line, and how wide the light is
        private static readonly Vector2[] Glow = { new Vector2(1.6f, 1f), new Vector2(2.6f, 0.42f), new Vector2(5.5f, 0.14f), new Vector2(14f, 0f) };
        private const float LightReach = 4f;
        private const int LightAcross = 3;      // points from one side of the light to the other
        private const int Pieces = 128;

        private static List<PulseLine.Beat> Beats(float size = 1f)
        {
            return PulseLine.Beats(Width * size, Left * size, Spike * size, Right * size, Unit * size);
        }

        private static List<Vector2> Line(float size = 1f)
        {
            return PulseLine.Trace(Width * size, 0f, Beats(size));
        }

        private static List<PulseLine.Section> Sections(float size = 1f)
        {
            return PulseLine.Widen(Line(size));
        }

        /// <summary>The sections that the line is drawn with.</summary>
        private static List<PulseLine.Section> Drawn(float size = 1f)
        {
            var sections = Sections(size);
            PulseLine.Thin(sections);
            return sections;
        }

        [Test]
        public void Heartbeat_IsOneSpikeWithSmallWaves()
        {
            Assert.AreEqual(1f, PulseLine.Heartbeat(0f), 0.01f);
            for (float x = -125f; x <= 125f; x += 0.5f)
            {
                if (Mathf.Abs(x) > 14f)
                    Assert.That(PulseLine.Heartbeat(x), Is.InRange(-0.2f, 0.13f), $"at {x}");
            }
            Assert.Greater(PulseLine.Heartbeat(-58f), 0.05f, "a small wave before it");
            Assert.Less(PulseLine.Heartbeat(19f), -0.15f, "a dip after it");
            Assert.Greater(PulseLine.Heartbeat(62f), 0.1f, "and a wide wave");
            Assert.AreEqual(0f, PulseLine.Heartbeat(-125f), 0.001f, "it begins flat");
            Assert.AreEqual(0f, PulseLine.Heartbeat(125f), 0.001f, "and ends flat");
        }

        [Test]
        public void Line_SpikesBetweenTheWords([ValueSource(nameof(Sizes))] float size)
        {
            // y goes down on the screen
            Vector2 top = Line(size).OrderBy(point => point.y).First();

            Assert.AreEqual(Spike * size, top.x, 0.26f);
            Assert.AreEqual(-172f * Unit * size, top.y, 0.02f * 172f * Unit * size);
        }

        /// <summary>The points are half a unit apart. A spike between two of them would lose its tip, and look different at every size of the window.</summary>
        [Test]
        public void EverySpike_HasItsTip()
        {
            for (float size = 0.3f; size <= 1f; size += 0.01f)
            {
                var line = Line(size);
                foreach (PulseLine.Beat beat in Beats(size))
                {
                    if (beat.X > Width * size - 14f)
                        continue;   // may be cut off at the edge
                    float top = -line.Where(point => Mathf.Abs(point.x - beat.X) < 1f).Min(point => point.y);
                    Assert.AreEqual(beat.Height, top, 0.04f * beat.Height, $"at {beat.X}, size {size}");
                }
            }
        }

        [Test]
        public void HeartRate_IsCalmBeforeTheWords_AndRacesAfterThem()
        {
            var beats = Beats().OrderBy(beat => beat.X).ToList();
            int spike = beats.FindIndex(beat => Mathf.Abs(beat.X - Spike) < 1f);
            var calm = beats.Take(spike).ToList();
            var racing = beats.Skip(spike + 1).ToList();

            Assert.IsNotEmpty(calm);
            Assert.GreaterOrEqual(racing.Count, 3);
            Assert.IsTrue(calm.All(beat => beat.X < Left), "not under the first word");
            Assert.IsTrue(racing.All(beat => beat.X > Right), "not under the second word");
            Assert.Greater(racing.Min(beat => beat.Height), 1.5f * calm.Max(beat => beat.Height));
            Assert.Greater(beats[spike].Height, 1.5f * racing.Max(beat => beat.Height));
        }

        /// <summary>
        /// In windows that are very narrow the title shrinks, but the menu does not get
        /// narrower than its buttons. The room beside the title is not filled with beats.
        /// </summary>
        [Test]
        public void HeartRate_StaysTheSame_InNarrowWindows()
        {
            const float Line = 344f, TitleWidth = 11.65f, CapitalHeight = 0.727f;
            for (float size = 25f; size >= 1f; size -= 0.5f)
            {
                float left = 0.5f * (Line - TitleWidth * size), right = Line - left, unit = size * CapitalHeight / 100f;
                var beats = PulseLine.Beats(Line, left, left + 0.61f * (right - left), right, unit);
                Assert.That(beats.Count(beat => beat.X < left), Is.InRange(1, 2), $"font size {size}");
                Assert.That(beats.Count(beat => beat.X > right), Is.InRange(2, 4), $"font size {size}");
            }
        }

        [Test]
        public void Line_GoesFromEdgeToEdge_WithoutGaps([ValueSource(nameof(Sizes))] float size)
        {
            var line = Line(size);

            Assert.AreEqual(0f, line[0].x);
            Assert.AreEqual(Width * size, line[line.Count - 1].x, 0.5f);
            for (int i = 1; i < line.Count; i++)
            {
                Vector2 step = line[i] - line[i - 1];
                Assert.That(step.x, Is.InRange(0f, 14.5f), $"at {line[i]}");
                Assert.Less(Mathf.Abs(step.y), 1.1f, $"at {line[i]}");
            }
        }

        /// <summary>A heartbeat ends where it is flat again. Cut off earlier, it would leave a step.</summary>
        [Test]
        public void Line_HasCornersOnlyInItsSpikes()
        {
            var line = Line();
            for (int i = 1; i < line.Count - 1; i++)
            {
                float turn = Vector2.Angle(line[i] - line[i - 1], line[i + 1] - line[i]);
                if (Mathf.Abs(line[i].x - Spike) > 35f && line[i].x > Left && line[i].x < Right)
                    Assert.Less(turn, 15f, $"at {line[i]}");
            }
        }

        [Test]
        public void Line_IsFlatUnderTheWords()
        {
            foreach (Vector2 point in Line())
            {
                bool underAWord = (point.x > Left + 5f && point.x < Spike - 60f) || (point.x > Spike + 60f && point.x < Right - 5f);
                if (underAWord)
                    Assert.AreEqual(0f, point.y, 0.5f, $"at {point}");
            }
        }

        [Test]
        public void Line_IsRed_AndItsLightIsWhite()
        {
            foreach (Vertex point in PulseLine.Line(Drawn()).Points)
            {
                Assert.AreEqual(255, point.tint.r);
                Assert.Less(Mathf.Max(point.tint.g, point.tint.b), 200);
            }
            foreach (PulseLine.Shape piece in PulseLine.Light(Line()))
            {
                Color32 middle = piece.Points[LightAcross / 2].tint;
                Assert.Greater(Mathf.Min(middle.r, Mathf.Min(middle.g, middle.b)), 240);
            }
        }

        /// <summary>
        /// Draws the triangles and compares them with the exact glow, place by place. It is
        /// half transparent: a gap in it is a dark dot, and where it lies on itself, it is too
        /// bright. That showed as seams in the narrow spikes, and as notches in their tips.
        /// </summary>
        [Test]
        public void Glow_HasNoGaps_AndNeverLiesOnItself([ValueSource(nameof(Sizes))] float size)
        {
            var picture = new Picture(Line(size));
            picture.Draw(PulseLine.Line(Drawn(size)));

            int all = 0, wrong = 0;
            picture.ForEach((place, distance, strength, times, brightness) =>
            {
                if (strength == 1f && distance < 1.3f)
                    Assert.Greater(brightness, 0.8f, $"a hole in the line at {place}");
                if (distance < 14f)
                {
                    all++;
                    wrong += Mathf.Abs(brightness - strength * GlowAt(distance)) > 0.05f ? 1 : 0;
                }
            });
            Assert.Greater(all, 10000);
            Assert.Less(wrong, 0.01f * all);
        }

        /// <summary>
        /// Where the line fades, its color changes along it and across it. Long triangles cannot
        /// show both: at the left end, a wedge of the glow was missing below the line.
        /// </summary>
        [Test]
        public void Glow_FadesEvenly_AtBothEnds([ValueSource(nameof(Sizes))] float size)
        {
            var picture = new Picture(Line(size));
            picture.Draw(PulseLine.Line(Drawn(size)));

            int[] all = new int[2], wrong = new int[2];     // left and right
            picture.ForEach((place, distance, strength, times, brightness) =>
            {
                if (strength == 1f || distance > 14f)
                    return;
                int end = place.x < 0.5f * Width * size ? 0 : 1;
                all[end]++;
                wrong[end] += Mathf.Abs(brightness - strength * GlowAt(distance)) > 0.03f ? 1 : 0;
            });
            for (int end = 0; end < 2; end++)
            {
                Assert.Greater(all[end], 1000);
                Assert.Less(wrong[end], 0.05f * all[end], end == 0 ? "left" : "right");
            }
        }

        private static float GlowAt(float distance)
        {
            for (int i = 1; i < Glow.Length; i++)
            {
                if (distance < Glow[i].x)
                    return Mathf.Lerp(Glow[i - 1].y, Glow[i].y, Mathf.InverseLerp(Glow[i - 1].x, Glow[i].x, distance));
            }
            return 0f;
        }

        [Test]
        public void Light_LiesOnTheWholeLine([ValueSource(nameof(Sizes))] float size)
        {
            var picture = new Picture(Line(size));
            foreach (PulseLine.Shape piece in PulseLine.Light(Line(size)))
                picture.Draw(piece);

            int all = 0, wrong = 0;
            picture.ForEach((place, distance, strength, times, brightness) =>
            {
                if (strength < 1f)
                    return;
                if (distance < 1.3f)
                    Assert.Greater(brightness, 0.5f, $"a hole in the light at {place}");
                else if (distance > LightReach + 0.5f)
                    Assert.AreEqual(0, times, $"light beside the line at {place}");
                else if (distance > 1.8f && distance < LightReach - 0.5f)
                {
                    all++;
                    wrong += times != 1 ? 1 : 0;
                }
            });
            Assert.Greater(all, 2000);
            Assert.Less(wrong, 0.02f * all);
        }

        /// <summary>All of its triangles face the viewer. Unity would not draw the others.</summary>
        [Test]
        public void Dot_IsRound()
        {
            PulseLine.Shape dot = PulseLine.Dot();
            double area = 0;
            for (int i = 0; i < dot.Corners.Length; i += 3)
            {
                Vector3 a = dot.Points[dot.Corners[i]].position, b = dot.Points[dot.Corners[i + 1]].position, c = dot.Points[dot.Corners[i + 2]].position;
                area += Mathf.Max(0f, 0.5f * ((b.x - a.x) * (c.y - a.y) - (b.y - a.y) * (c.x - a.x)));
            }
            float radius = dot.Points.Max(point => point.position.x);
            Assert.That(area / (Mathf.PI * radius * radius), Is.InRange(0.95, 1.0));
        }

        /// <summary>The line's surroundings, place by place: how many triangles lie there, and how bright they are together.</summary>
        private class Picture
        {
            private const float Pixel = 0.7f, Rim = 14f;
            private readonly List<Vector2> line;
            private readonly float top;
            private readonly int columns, rows;
            private readonly int[] times;
            private readonly float[] through;

            public Picture(List<Vector2> line)
            {
                this.line = line;
                top = line.Min(point => point.y) - Rim;
                columns = (int)(line[line.Count - 1].x / Pixel);
                rows = (int)((line.Max(point => point.y) + Rim - top) / Pixel);
                times = new int[columns * rows];
                through = Enumerable.Repeat(1f, columns * rows).ToArray();
            }

            // Not on a grid that the points of the line are on
            private Vector2 Place(int column, int row) => new Vector2((column + 0.5137f) * Pixel, top + (row + 0.4871f) * Pixel);

            public void Draw(PulseLine.Shape shape)
            {
                for (int i = 0; i < shape.Corners.Length; i += 3)
                    Draw(shape.Points[shape.Corners[i]], shape.Points[shape.Corners[i + 1]], shape.Points[shape.Corners[i + 2]]);
            }

            private void Draw(Vertex first, Vertex second, Vertex third)
            {
                Vector2 a = At(first), b = At(second), c = At(third);
                int left = Mathf.Max(0, (int)(Mathf.Min(a.x, Mathf.Min(b.x, c.x)) / Pixel) - 1);
                int right = Mathf.Min(columns - 1, (int)(Mathf.Max(a.x, Mathf.Max(b.x, c.x)) / Pixel) + 1);
                int high = Mathf.Max(0, (int)((Mathf.Min(a.y, Mathf.Min(b.y, c.y)) - top) / Pixel) - 1);
                int low = Mathf.Min(rows - 1, (int)((Mathf.Max(a.y, Mathf.Max(b.y, c.y)) - top) / Pixel) + 1);
                for (int column = left; column <= right; column++)
                {
                    for (int row = high; row <= low; row++)
                    {
                        Vector2 place = Place(column, row);
                        double ab = Cross(a, b, place), bc = Cross(b, c, place), ca = Cross(c, a, place);
                        if (!(ab > 0 && bc > 0 && ca > 0))
                            continue;   // beside it. Like Unity, this leaves out triangles that face away
                        double alpha = (bc * first.tint.a + ca * second.tint.a + ab * third.tint.a) / (ab + bc + ca) / 255;
                        times[column * rows + row]++;
                        through[column * rows + row] *= 1f - (float)alpha;
                    }
                }
            }

            private static Vector2 At(Vertex point) => new Vector2(point.position.x, point.position.y);

            private static double Cross(Vector2 a, Vector2 b, Vector2 place)
            {
                return ((double)b.x - a.x) * ((double)place.y - a.y) - ((double)b.y - a.y) * ((double)place.x - a.x);
            }

            /// <summary>The strength is that of the line where it is nearest: less than 1 at its ends.</summary>
            public delegate void Look(Vector2 place, float distance, float strength, int times, float brightness);

            public void ForEach(Look look)
            {
                int start = 1;
                for (int column = 0; column < columns; column++)
                {
                    float x = Place(column, 0).x;
                    while (line[start].x < x - Rim)
                        start++;
                    for (int row = 0; row < rows; row++)
                    {
                        Vector2 place = Place(column, row), nearest = line[start - 1];
                        for (int i = start; i < line.Count && line[i - 1].x < x + Rim; i++)
                        {
                            Vector2 there = NearestOn(line[i - 1], line[i], place);
                            if ((there - place).sqrMagnitude < (nearest - place).sqrMagnitude)
                                nearest = there;
                        }
                        float strength = Mathf.Clamp01(Mathf.Min(nearest.x, line[line.Count - 1].x - nearest.x) / 28f);
                        look(place, (nearest - place).magnitude, strength, times[column * rows + row], 1f - through[column * rows + row]);
                    }
                }
            }
        }

        private static Vector2 NearestOn(Vector2 a, Vector2 b, Vector2 place)
        {
            return Vector2.Lerp(a, b, Vector2.Dot(place - a, b - a) / (b - a).sqrMagnitude);
        }

        /// <summary>
        /// In a browser, Unity sends every shape of the HUD to the graphics card in every
        /// frame. One with more than 2,048 points gets a buffer of its own: that of the line
        /// has up to half a megabyte, and is gone when the menu closes. The light has to fit
        /// into the room that the HUD has anyway. If not, Unity adds a buffer of a megabyte,
        /// which stays for the run.
        /// </summary>
        [Test]
        public void Shapes_HaveFewPoints([ValueSource(nameof(Sizes))] float size)
        {
            PulseLine.Shape line = PulseLine.Line(Drawn(size));
            PulseLine.Shape[] light = PulseLine.Light(Line(size));

            Assert.Less(line.Points.Length * 64 + line.Corners.Length * 2, 520000);
            Assert.Less(light.Sum(piece => piece.Points.Length), 1800);
            Assert.Less(light.Sum(piece => piece.Corners.Length), 5500);
        }

        /// <summary>
        /// The menu has no size once it is closed. Unity copies all shapes that move with it one
        /// last time, which again needs a buffer that stays. It only leaves alone what has a
        /// transform of its own.
        /// </summary>
        [Test]
        public void Shapes_AreNotCopied_WhenTheMenuCloses()
        {
            Assert.AreEqual(UsageHints.DynamicTransform, new PulseLine(new VisualElement(), new VisualElement()).usageHints);
        }

        /// <summary>What is left out does not show: the line and the rims of its glow are where they were.</summary>
        [Test]
        public void Line_LooksTheSame_WithFewPoints([ValueSource(nameof(Sizes))] float size)
        {
            var drawn = Drawn(size);
            int next = 1;
            foreach (PulseLine.Section section in Sections(size))
            {
                while (drawn[next].Way < section.Way)
                    next++;
                // Round a tip there are several sections at the same place
                float off = float.MaxValue;
                for (int i = next; i < drawn.Count && drawn[i - 1].Way <= section.Way; i++)
                    off = Mathf.Min(off, Off(drawn[i - 1], drawn[i], section));
                Assert.Less(off, 0.11f, $"at {section.At}");
            }
        }

        private static float Off(PulseLine.Section before, PulseLine.Section after, PulseLine.Section section)
        {
            float part = after.Way > before.Way ? (section.Way - before.Way) / (after.Way - before.Way) : 1f;
            float line = (Vector2.Lerp(before.At, after.At, part) - section.At).magnitude;
            float up = (Vector2.Lerp(before.Up, after.Up, part) - section.Up).magnitude;
            float down = (Vector2.Lerp(before.Down, after.Down, part) - section.Down).magnitude;
            return line < 0.06f ? Mathf.Max(up, down) : float.MaxValue;
        }

        [Test]
        public void Line_FadesOutAtBothEnds()
        {
            var drawn = Drawn();
            foreach (PulseLine.Section section in drawn)
                Assert.AreEqual(Mathf.Clamp01(Mathf.Min(section.At.x, Width - section.At.x) / 28f), section.Strength, 0.01f, $"at {section.At}");

            // What is drawn has this strength
            PulseLine.Shape line = PulseLine.Line(drawn);
            int across = line.Points.Length / drawn.Count;
            for (int i = 0; i < drawn.Count; i++)
                Assert.AreEqual(255f * drawn[i].Strength, line.Points[i * across + across / 2].tint.a, 1f, $"at {drawn[i].At}");

            PulseLine.Shape[] light = PulseLine.Light(Line());
            Assert.AreEqual(0, light[0].Points.Take(LightAcross).Max(point => point.tint.a));
            Assert.AreEqual(0, light[Pieces - 1].Points.Reverse().Take(LightAcross).Max(point => point.tint.a));
        }

        [Test]
        public void Light_AlwaysMovesOn()
        {
            var sections = Drawn();
            for (int i = 1; i < sections.Count; i++)
                Assert.GreaterOrEqual(sections[i].Way, sections[i - 1].Way);

            // It takes its time for the spike, but does not get stuck in it
            float all = sections[sections.Count - 1].Way;
            Assert.That(all, Is.InRange(1.1f * Width, 1.5f * Width));
        }

        [Test]
        public void Light_ComesEveryThreeSeconds()
        {
            Assert.AreEqual(0f, PulseLine.Head(0f));
            for (float seconds = 0.05f; seconds < 2.99f; seconds += 0.05f)
                Assert.Greater(PulseLine.Head(seconds), PulseLine.Head(seconds - 0.05f), $"at {seconds}");
            Assert.Greater(PulseLine.Head(2.99f), 1f);
            Assert.AreEqual(PulseLine.Head(0.5f), PulseLine.Head(3.5f), 0.001f);
            Assert.AreEqual(PulseLine.Head(0.1), PulseLine.Head(3e6 + 0.1), 0.001f, "in a page that has been open for a month");
        }

        [Test]
        public void Light_LeavesTheLine_BeforeItComesAgain()
        {
            for (int piece = 0; piece < Pieces; piece++)
            {
                Assert.AreEqual(0f, PulseLine.Shine(piece, PulseLine.Head(0f)), "not there yet");
                Assert.Less(PulseLine.Shine(piece, PulseLine.Head(2.999f)), 0.01f, "and gone");
            }
        }

        [Test]
        public void Light_IsBrightestAtItsHead_AndFadesBehindIt()
        {
            const int Last = Pieces / 2 - 1;    // the head has just left it
            Assert.AreEqual(1f, PulseLine.Shine(Last, 0.5f), 0.001f);
            Assert.AreEqual(0f, PulseLine.Shine(Last + 1, 0.5f), 0.001f, "nothing ahead of it");
            for (int piece = 0; piece < Last; piece++)
                Assert.LessOrEqual(PulseLine.Shine(piece, 0.5f), 0.95f * PulseLine.Shine(piece + 1, 0.5f), $"piece {piece}");
        }

        /// <summary>The light is in pieces, each with one opacity. It must not look like a chain.</summary>
        [Test]
        public void Light_HasNoSteps_BetweenItsPieces()
        {
            PulseLine.Shape[] light = PulseLine.Light(Line());
            Assert.AreEqual(Pieces, light.Length);
            for (int piece = 5; piece < Pieces - 5; piece++)    // it fades out at the ends of the line
            {
                const int Middle = LightAcross / 2;
                Vertex end = light[piece - 1].Points[light[piece - 1].Points.Length - 1 - Middle], start = light[piece].Points[Middle];
                Assert.Less((end.position - start.position).magnitude, 0.01f, $"piece {piece} begins where the one before ends");

                for (float head = (piece + 1f) / Pieces; head < 1.3f; head += 0.01f)
                {
                    float before = PulseLine.Shine(piece - 1, head) * end.tint.a / 255f, after = PulseLine.Shine(piece, head) * start.tint.a / 255f;
                    Assert.AreEqual(before, after, 0.015f, $"piece {piece}, head at {head}");
                }
            }
        }
    }
}

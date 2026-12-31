// Nightflow - Pulse Line
// The heartbeat that the title of the main menu stands on

using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace Nightflow.UI
{
    /// <summary>
    /// A red line as a heart monitor draws it, with a light that runs along it.
    /// Two words stand on it, and it spikes in the gap between them: a calm beat
    /// before the first word, racing ones after the second. The start page of the
    /// browser version draws the title the same way (pulse() in its index.html).
    ///
    /// In a browser, Unity sends the buffers of the whole HUD to the graphics card in
    /// every frame, and a shape that changes needs new room in them each time. So every
    /// shape here stays as it is. The light is a bright copy of the line, in pieces that
    /// only change their opacity, and a dot that is moved.
    ///
    /// There is no texture either. For one, Unity's shader asks in every pixel whether a
    /// number from the corners of the triangle is exactly 3. In a browser that draws
    /// without a graphics card it can be off by the last digit, and whole triangles are
    /// missing then. Shapes with plain colors have a 1 there, which stays exact.
    /// </summary>
    public class PulseLine : VisualElement
    {
        /// <summary>A heartbeat: where its spike is, how high, and how wide (1 = 28 units at the foot of the spike).</summary>
        public struct Beat
        {
            public float X, Height, Width;
        }

        /// <summary>A place on the line, and the rims of its glow on both sides: where another part of the line is as close.</summary>
        public struct Section
        {
            public Vector2 At, Up, Down;
            public float Strength;          // less towards the ends of the line
            public float Way;               // along the line, see WayOfHeight
        }

        /// <summary>Colored triangles, ready to be drawn.</summary>
        public struct Shape
        {
            public Vertex[] Points;
            public ushort[] Corners;        // three for each triangle
        }

        /// <summary>Has one shape. It may fade, which costs next to nothing.</summary>
        private class Part : VisualElement
        {
            public Part()
            {
                AddToClassList("pulse-part");
                pickingMode = PickingMode.Ignore;
            }

            public void Show(Shape shape)
            {
                generateVisualContent = context =>
                {
                    MeshWriteData mesh = context.Allocate(shape.Points.Length, shape.Corners.Length);
                    mesh.SetAllVertices(shape.Points);
                    mesh.SetAllIndices(shape.Corners);
                };
                MarkDirtyRepaint();
            }
        }

        /// <summary>Color at a distance from the middle of the line.</summary>
        private struct Stop
        {
            public float Distance;
            public Color Color;

            public Stop(float distance, float red, float green, float blue, float alpha)
            {
                Distance = distance;
                Color = new Color(red, green, blue, alpha);
            }
        }

        private const float Core = 1.6f;                // from the middle of the line to its edge
        private const float Glow = 14f;                 // from the middle of the line to where its glow ends
        private const float Step = 0.5f;                // between two points of the line in a heartbeat
        private const float Climb = 1f;                 // most between two points of a steep part
        private const float Bend = 16f * Mathf.Deg2Rad; // sharper corners are rounded on the outside
        private const float FadeAtEnds = 28f;
        private const float WayOfHeight = 0.5f;         // the light takes its time to climb the spike
        private const int Pieces = 128;                 // of the light: its head goes through about one per frame
        private const float Tail = 0.3f;                // of the light, as a part of the line
        private const float Fade = 0.1f;                // where the tail has a third of its brightness left
        private const float SecondsPerRun = 3f;

        // Of the font size: how high capital letters are, and how far below the top of their label they stand
        private const float CapitalHeight = 0.727f;
        private const float Feet = 1.053f;

        /// <summary>
        /// Of the font size: how much more room a label has after its last letter than before
        /// its first. That is the letter spacing (12 hundredths) and what Unity adds to bold
        /// letters (7), less the room that the letters have on their left (measured).
        /// </summary>
        public const float SpaceAfterWord = 0.15f;

        // Each color is a row of points along the line, on both sides of it
        private static readonly Stop[] LineColors =
        {
            new Stop(0f, 1f, 0.72f, 0.76f, 1f),
            new Stop(Core, 1f, 0.12f, 0.24f, 1f),
            new Stop(2.6f, 1f, 0.08f, 0.22f, 0.42f),
            new Stop(5.5f, 1f, 0.07f, 0.22f, 0.14f),
            new Stop(Glow, 1f, 0.07f, 0.22f, 0f)
        };

        private static readonly Stop[] LightColors =
        {
            new Stop(0f, 1f, 1f, 1f, 1f),
            new Stop(4f, 1f, 0.45f, 0.55f, 0f)
        };

        // The head of the light is a dot
        private static readonly Stop[] DotColors =
        {
            new Stop(0f, 1f, 1f, 1f, 1f),
            new Stop(3.6f, 1f, 1f, 1f, 1f),
            new Stop(5f, 1f, 0.5f, 0.6f, 0.6f),
            new Stop(9f, 1f, 0.25f, 0.4f, 0.22f),
            new Stop(18f, 1f, 0.2f, 0.34f, 0f)
        };

        private readonly VisualElement first, second;
        private readonly Part line = new Part();
        private readonly Part[] light = new Part[Pieces];
        private readonly Part dot = new Part { usageHints = UsageHints.DynamicTransform };  // or Unity copies it when it moves
        private List<Section> sections = new List<Section>();
        private Rect laidFor;   // the words and the width that the line was laid for
        private float laidWidth;

        public PulseLine(VisualElement firstWord, VisualElement secondWord)
        {
            first = firstWord;
            second = secondWord;
            // Without a transform of its own, Unity would copy all shapes once more when the menu
            // closes, and for that add a buffer to the HUD that it then sends in every frame of the run
            usageHints = UsageHints.DynamicTransform;
            AddToClassList("pulse-line");
            pickingMode = PickingMode.Ignore;

            Add(line);
            for (int i = 0; i < Pieces; i++)
                Add(light[i] = new Part());
            Add(dot);
            dot.Show(Dot());

            RegisterCallback<GeometryChangedEvent>(_ => Lay());
            first.RegisterCallback<GeometryChangedEvent>(_ => Lay());
            second.RegisterCallback<GeometryChangedEvent>(_ => Lay());
        }

        /// <summary>The places that the line is drawn through, in its own coordinates.</summary>
        public IReadOnlyList<Section> Sections => sections;

        /// <summary>Moves the light to its place at this time.</summary>
        public void Run(double seconds)
        {
            float head = Head(seconds);
            for (int i = 0; i < Pieces; i++)
                light[i].style.opacity = Shine(i, head);

            // Nothing before the line is laid, and at its ends
            Section place = sections.Count > 1 ? PlaceAt(sections, head * sections[sections.Count - 1].Way) : default;
            dot.style.translate = new Translate(place.At.x, place.At.y, 0f);
            dot.style.opacity = place.Strength;
        }

        /// <summary>
        /// Where the head of the light is at this time: from 0 to 1 on the line, after that only its
        /// tail is. In a page that has been open for days, a float would be the same for several frames.
        /// </summary>
        public static float Head(double seconds)
        {
            return (float)(seconds / SecondsPerRun % 1.0) * (1f + Tail);
        }

        /// <summary>How bright a piece of the light is while its head is here.</summary>
        public static float Shine(int piece, float head)
        {
            float behind = head - (piece + 1f) / Pieces;
            if (behind < 0f)
                return Mathf.Max(0f, 1f + behind * Pieces);     // the head is still in it, or before it
            float end = Mathf.Exp(-Tail / Fade);
            return Mathf.Max(0f, (Mathf.Exp(-behind / Fade) - end) / (1f - end));
        }

        /// <summary>One heartbeat, 1 high, x units from its spike: P wave, Q, R (the spike), S, T wave.</summary>
        public static float Heartbeat(float x)
        {
            return 0.06f * Bump(x, -58f, 11f) - 0.06f * Bump(x, -17f, 5f)
                + Mathf.Pow(Mathf.Max(0f, 1f - Mathf.Abs(x) / 14f), 1.15f)
                - 0.19f * Bump(x, 19f, 6f) + 0.12f * Bump(x, 62f, 16f);
        }

        private static float Bump(float x, float at, float wide)
        {
            float d = (x - at) / wide;
            return Mathf.Exp(-d * d);
        }

        /// <summary>
        /// The heartbeats of a line this wide: the spike between the words, a calm
        /// beat before them and racing ones after them. A unit is a hundredth of
        /// the height of a capital letter.
        /// </summary>
        public static List<Beat> Beats(float width, float left, float spike, float right, float unit)
        {
            var beats = new List<Beat> { new Beat { X = spike, Height = 172f * unit, Width = unit } };
            // In very narrow windows there is room for many more beside the small title: they would look like a comb
            for (int calm = 0; calm < 2; calm++)
            {
                float x = left - (62f + 190f * calm) * unit;
                if (x > 0f)
                    beats.Add(new Beat { X = x, Height = 34f * unit, Width = 0.8f * unit });
            }
            for (int racing = 0; racing < 4; racing++)
            {
                float x = right + (46f + 56f * racing) * unit;
                if (x >= width)
                    break;
                float height = 58f + 9f * racing + 4f * Mathf.Sin(2.4f * racing);
                beats.Add(new Beat { X = x, Height = height * unit, Width = 0.4f * unit });
            }
            // On the grid of points, or the spikes would lose their tips
            for (int i = 0; i < beats.Count; i++)
                beats[i] = new Beat { X = Mathf.Round(beats[i].X / Step) * Step, Height = beats[i].Height, Width = beats[i].Width };
            return beats;
        }

        /// <summary>The line from 0 to its width, as points: close together in a heartbeat, far apart where it is flat.</summary>
        public static List<Vector2> Trace(float width, float rest, List<Beat> beats)
        {
            var line = new List<Vector2> { new Vector2(0f, rest) };
            for (int i = 1; i * Step <= width; i++)
            {
                float x = i * Step, height = 0f;
                bool beating = false;
                foreach (var beat in beats)
                {
                    if (Mathf.Abs(x - beat.X) > 125f * beat.Width + Glow)
                        continue;
                    beating = true;
                    height += beat.Height * Heartbeat((x - beat.X) / beat.Width);
                }

                Vector2 last = line[line.Count - 1], next = new Vector2(x, rest - height);
                if (!beating && x - last.x < Glow && (i + 1) * Step <= width)
                    continue;
                int parts = Mathf.CeilToInt(Mathf.Abs(next.y - last.y) / Climb);
                for (int part = 1; part < parts; part++)
                    line.Add(Vector2.Lerp(last, next, (float)part / parts));
                line.Add(next);
            }
            return line;
        }

        /// <summary>
        /// Gives the line its glow: where its two rims are at every point. Corners that are
        /// sharper than the bend are rounded on the outside.
        /// </summary>
        public static List<Section> Widen(List<Vector2> line, float glow = Glow, float bend = Bend)
        {
            var sections = new List<Section>();
            float way = 0f, width = line[line.Count - 1].x;
            for (int i = 0; i < line.Count; i++)
            {
                Vector2 at = line[i];
                Vector2 before = i > 0 ? at - line[i - 1] : line[1] - at;
                Vector2 after = i < line.Count - 1 ? line[i + 1] - at : before;
                if (i > 0)
                    way += Mathf.Sqrt(before.x * before.x + WayOfHeight * WayOfHeight * before.y * before.y);
                var section = new Section { At = at, Way = way, Strength = Mathf.Clamp01(Mathf.Min(at.x, width - at.x) / FadeAtEnds) };

                float from = Mathf.Atan2(before.y, before.x), turn = Mathf.Atan2(after.y, after.x) - from;
                int parts = Mathf.CeilToInt(Mathf.Abs(turn) / bend);
                if (parts <= 1)
                {
                    Vector2 up = Above(from + 0.5f * turn);
                    Add(Reach(line, i, up, glow) * up, -Reach(line, i, -up, glow) * up);
                    continue;
                }

                // A corner is round on the outside. The glow inside is that of the parts before and after it
                for (int part = 0; part <= parts; part++)
                {
                    Vector2 outwards = Above(from + turn * part / parts) * Mathf.Sign(turn);
                    Vector2 rim = Reach(line, i, outwards, glow) * outwards, inside = -Reach(line, i, -outwards, Core) * outwards;
                    if (part == 0)
                        AddCorner(rim, inside);
                    AddCorner(rim, Vector2.zero);
                    if (part == parts)
                        AddCorner(rim, inside);
                }

                void AddCorner(Vector2 outside, Vector2 inside)
                {
                    Add(turn > 0f ? outside : inside, turn > 0f ? inside : outside);
                }

                void Add(Vector2 up, Vector2 down)
                {
                    section.Up = at + up;
                    section.Down = at + down;
                    sections.Add(section);
                }
            }
            return sections;
        }

        /// <summary>What is above a line that runs in this direction. On the screen y goes down.</summary>
        private static Vector2 Above(float angle)
        {
            return new Vector2(Mathf.Sin(angle), -Mathf.Cos(angle));
        }

        /// <summary>
        /// How far point i may glow to one side: up to where another part of the
        /// line is just as close. The circle that touches the line in i and goes
        /// through that part has its middle there. So the glow never lies on itself,
        /// which would show as seams in the narrow spikes.
        /// </summary>
        private static float Reach(List<Vector2> line, int i, Vector2 side, float reach)
        {
            for (int step = -1; step <= 1; step += 2)
            {
                for (int j = i + step; j >= 0 && j < line.Count && Mathf.Abs(line[j].x - line[i].x) < 2f * reach; j += step)
                {
                    Vector2 to = line[j] - line[i];
                    float ahead = Vector2.Dot(to, side);
                    if (ahead > 0.0001f)
                        reach = Mathf.Min(reach, to.sqrMagnitude / (2f * ahead));
                }
            }
            // The line itself is opaque: there the two parts overlap a little, or single dots between them would stay empty
            return reach < Core ? reach + 0.2f : reach;
        }

        /// <summary>
        /// Leaves out all sections that lie where the ones before and after them draw the
        /// line anyway: up to a tenth of a unit off, times the tolerance.
        /// </summary>
        public static void Thin(List<Section> sections, float tolerance = 1f)
        {
            int count = 0;
            for (int i = 0, last = 0; i < sections.Count; i++)
            {
                bool needed = i == 0 || i == sections.Count - 1;
                for (int j = last + 1; j <= i && !needed; j++)
                    needed = !LiesBetween(sections[last], sections[i + 1], sections[j], tolerance);
                if (!needed)
                    continue;
                last = i;
                sections[count++] = sections[i];
            }
            sections.RemoveRange(count, sections.Count - count);
        }

        private static bool LiesBetween(in Section before, in Section after, in Section section, float tolerance)
        {
            // Where the line fades, its color changes along it and across it. Long triangles
            // cannot show both: they would cut off the glow at a slant
            if (Mathf.Abs(after.Strength - before.Strength) > 0.15f * tolerance)
                return false;
            Section drawn = Between(before, after, section.Way);
            return Distance(drawn.At, section.At) < 0.05f * tolerance && Distance(drawn.Up, section.Up) < 0.1f * tolerance
                && Distance(drawn.Down, section.Down) < 0.1f * tolerance && Mathf.Abs(drawn.Strength - section.Strength) < 0.01f * tolerance;
        }

        /// <summary>The line this far along its way.</summary>
        private static Section PlaceAt(List<Section> sections, float way)
        {
            int next = 1;
            while (next < sections.Count - 1 && sections[next].Way < way)
                next++;
            return Between(sections[next - 1], sections[next], way);
        }

        /// <summary>The line between two sections, this far along its way.</summary>
        private static Section Between(in Section before, in Section after, float way)
        {
            float part = Mathf.InverseLerp(before.Way, after.Way, way);
            return new Section
            {
                At = Vector2.Lerp(before.At, after.At, part),
                Up = Vector2.Lerp(before.Up, after.Up, part),
                Down = Vector2.Lerp(before.Down, after.Down, part),
                Strength = Mathf.Lerp(before.Strength, after.Strength, part),
                Way = way
            };
        }

        private static float Distance(Vector2 a, Vector2 b)
        {
            return (a - b).magnitude;
        }

        /// <summary>Lays the line along the feet of the words, for their place and size.</summary>
        private void Lay()
        {
            Rect words = Rect.MinMaxRect(first.layout.xMin, first.layout.yMin, second.layout.xMax, second.layout.yMax);
            float width = layout.width, size = first.resolvedStyle.fontSize;
            // Before the first layout and while the menu is hidden, nothing has a size
            if (!(width > 0f && words.width > 0f && size > 0f) || (words == laidFor && width == laidWidth))
                return;
            laidFor = words;
            laidWidth = width;

            float unit = size * CapitalHeight / 100f, space = size * SpaceAfterWord, left = layout.xMin;
            float spike = 0.5f * (first.layout.xMax - space + second.layout.xMin);
            float rest = words.yMin - layout.yMin + size * Feet + 11f * unit;
            var points = Trace(width, rest, Beats(width, words.xMin - left, spike - left, words.xMax - space - left, unit));
            sections = Widen(points);
            Thin(sections);
            line.Show(Line(sections));
            Shape[] pieces = Light(points);
            for (int i = 0; i < Pieces; i++)
                light[i].Show(pieces[i]);
        }

        /// <summary>The line and its glow.</summary>
        public static Shape Line(List<Section> sections)
        {
            return Strip(sections, LineColors);
        }

        /// <summary>
        /// The light that lies on the line, in pieces of the same length. The start of each
        /// is darker, as the light has been there first. All places fade by the same factor
        /// in the same time, so at any time a piece begins as bright as the one before ends.
        /// </summary>
        public static Shape[] Light(List<Vector2> line)
        {
            // It is narrower than the glow of the line, and may be less exact
            var sections = Widen(line, LightColors[LightColors.Length - 1].Distance, 45f * Mathf.Deg2Rad);
            Thin(sections, 3f);

            var pieces = new Shape[Pieces];
            float way = sections[sections.Count - 1].Way;
            for (int i = 0, next = 0; i < Pieces; i++)
            {
                float from = way * i / Pieces, to = way * (i + 1) / Pieces;
                var piece = new List<Section>();
                Add(PlaceAt(sections, from));
                for (; next < sections.Count && sections[next].Way < to; next++)
                {
                    if (sections[next].Way > from)
                        Add(sections[next]);
                }
                Add(PlaceAt(sections, to));
                pieces[i] = Strip(piece, LightColors);

                void Add(Section section)
                {
                    section.Strength *= Mathf.Exp((section.Way - to) / (Fade * way));
                    piece.Add(section);
                }
            }
            return pieces;
        }

        /// <summary>The head of the light, as a strip that runs round its middle.</summary>
        public static Shape Dot()
        {
            const int Spokes = 16;
            var sections = new List<Section>();
            for (int i = 0; i <= Spokes; i++)
                sections.Add(new Section { Up = DotColors[DotColors.Length - 1].Distance * Above(2f * Mathf.PI * i / Spokes), Strength = 1f });
            return Strip(sections, DotColors);
        }

        /// <summary>Joins the sections. In each there is a point for every color on both sides, or at the rim if that is nearer.</summary>
        private static Shape Strip(List<Section> sections, Stop[] colors)
        {
            int middle = colors.Length - 1, across = 2 * middle + 1;
            var points = new Vertex[across * sections.Count];
            var corners = new ushort[6 * (across - 1) * (sections.Count - 1)];

            for (int i = 0; i < points.Length; i++)
            {
                Section section = sections[i / across];
                int column = i % across - middle;
                Vector2 rim = (column < 0 ? section.Up : section.Down) - section.At;
                float distance = Mathf.Min(colors[Mathf.Abs(column)].Distance, rim.magnitude);
                Vector2 at = section.At + distance * rim.normalized;
                Color color = ColorAt(colors, distance);
                color.a *= section.Strength;
                points[i] = new Vertex { position = new Vector3(at.x, at.y, Vertex.nearZ), tint = color };
            }
            for (int i = 0, corner = 0; corner < corners.Length; i++)
            {
                if (i % across == across - 1)
                    continue;
                corners[corner++] = (ushort)i;
                corners[corner++] = (ushort)(i + across);
                corners[corner++] = (ushort)(i + across + 1);
                corners[corner++] = (ushort)(i + across + 1);
                corners[corner++] = (ushort)(i + 1);
                corners[corner++] = (ushort)i;
            }
            return new Shape { Points = points, Corners = corners };
        }

        private static Color ColorAt(Stop[] stops, float distance)
        {
            for (int i = 1; i < stops.Length; i++)
            {
                if (distance <= stops[i].Distance)
                    return Color.Lerp(stops[i - 1].Color, stops[i].Color, Mathf.InverseLerp(stops[i - 1].Distance, stops[i].Distance, distance));
            }
            return stops[stops.Length - 1].Color;
        }
    }
}

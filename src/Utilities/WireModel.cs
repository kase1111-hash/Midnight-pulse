// ============================================================================
// Nightflow - Wire Model
// Builds wireframe models out of dark panels with glowing outlines
// ============================================================================

using System.Collections;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Nightflow.Buffers;

namespace Nightflow.Utilities
{
    /// <summary>
    /// A row of points, such as a line along a model from back to front.
    /// Lives until the end of the frame, like all temporary memory.
    /// </summary>
    public struct WirePath : IEnumerable
    {
        private NativeList<float3> _points;

        public int Length => _points.IsCreated ? _points.Length : 0;

        public float3 this[int index] => _points[index];

        /// <summary>The first point.</summary>
        public float3 Start => _points[0];

        /// <summary>The last point.</summary>
        public float3 End => _points[_points.Length - 1];

        // Makes "new WirePath { { x, y, z }, { x, y, z } }" work
        public void Add(float x, float y, float z)
        {
            if (!_points.IsCreated)
                _points = new NativeList<float3>(8, Allocator.Temp);
            _points.Add(new float3(x, y, z));
        }

        public void Add(float3 point) => Add(point.x, point.y, point.z);

        /// <summary>
        /// Where a line along a model is at a place on the way (z).
        /// </summary>
        public float3 At(float z)
        {
            if (z <= _points[0].z)
                return _points[0];

            for (int i = 1; i < _points.Length; i++)
            {
                float3 next = _points[i];
                if (z > next.z)
                    continue;

                float3 previous = _points[i - 1];
                return math.lerp(previous, next, (z - previous.z) / math.max(next.z - previous.z, 1e-5f));
            }

            return End;
        }

        /// <summary>
        /// Where (z) the next point in front of a place is.
        /// </summary>
        public float NextAfter(float z)
        {
            for (int i = 0; i < _points.Length; i++)
            {
                if (_points[i].z > z + 1e-4f)
                    return _points[i].z;
            }

            return float.MaxValue;
        }

        /// <summary>
        /// The same points on the other side of the model.
        /// </summary>
        public WirePath Opposite()
        {
            var path = new WirePath();
            for (int i = 0; i < _points.Length; i++)
                path.Add(-_points[i].x, _points[i].y, _points[i].z);
            return path;
        }

        IEnumerator IEnumerable.GetEnumerator() => throw new System.NotSupportedException();
    }

    /// <summary>
    /// The outline of a panel: its corners, clockwise seen from the front. Each one
    /// comes with the fade of the line from there to the next corner. Lives as long
    /// as a <see cref="WirePath"/>.
    /// </summary>
    public struct WireOutline : IEnumerable
    {
        private NativeList<float4> _corners; // The fade is the fourth value

        public int Length => _corners.IsCreated ? _corners.Length : 0;

        public float3 Corner(int index) => _corners[index].xyz;

        public float Fade(int index) => _corners[index].w;

        // Makes "new WireOutline { { corner, fade }, { corner, fade } }" work
        public void Add(float3 corner, float fade)
        {
            if (!_corners.IsCreated)
                _corners = new NativeList<float4>(8, Allocator.Temp);
            _corners.Add(new float4(corner, fade));
        }

        /// <summary>
        /// The same outline the other way around, from the same first corner.
        /// </summary>
        public WireOutline Reversed()
        {
            var outline = new WireOutline();
            for (int i = 0; i < Length; i++)
                outline.Add(Corner((Length - i) % Length), Fade(Length - 1 - i));
            return outline;
        }

        IEnumerator IEnumerable.GetEnumerator() => throw new System.NotSupportedException();
    }

    /// <summary>
    /// Adds panels to the mesh buffers of a model. Every panel gets corners of
    /// its own, so it shows one flat shade. Corners go clockwise seen from the
    /// front, and the fades belong to the lines between them (see
    /// <see cref="MeshTriangle.LineFade"/>).
    ///
    /// The two sides of a vehicle look the same: with Mirrored set, everything
    /// is added on the other side of x = 0, winding included. So the shapes
    /// only describe the right side.
    ///
    /// Has no managed parts, so Burst-compiled systems can use it.
    /// </summary>
    public struct WireModel
    {
        private DynamicBuffer<MeshVertex> _vertices;
        private DynamicBuffer<MeshTriangle> _triangles;

        /// <summary>Color of the lines of everything added from now on.</summary>
        public float4 Color;

        /// <summary>Adds everything on the other side of x = 0.</summary>
        public bool Mirrored;

        /// <summary>
        /// Turns everything added from now on around the origin, after the
        /// mirroring: a whole vehicle that leans over, or a part of it.
        /// </summary>
        public quaternion Rotation;

        /// <summary>Moves everything added from now on, after the turning.</summary>
        public float3 Offset;

        public WireModel(DynamicBuffer<MeshVertex> vertices, DynamicBuffer<MeshTriangle> triangles, float4 color)
        {
            _vertices = vertices;
            _triangles = triangles;
            Color = color;
            Mirrored = false;
            Rotation = quaternion.identity;
            Offset = float3.zero;
        }

        /// <summary>Indices added so far, for sub-mesh ranges.</summary>
        public int IndexCount => _triangles.Length;

        /// <summary>
        /// Adds a panel with four corners.
        /// </summary>
        public void AddQuad(
            float3 a, float3 b, float3 c, float3 d,
            float fadeAB, float fadeBC, float fadeCD, float fadeDA)
        {
            float3 normal = FacingOf(a, b, c, d);
            int first = _vertices.Length;
            AddVertex(a, normal);
            AddVertex(b, normal);
            AddVertex(c, normal);
            AddVertex(d, normal);
            AddQuadIndices(first, first + 1, first + 2, first + 3, fadeAB, fadeBC, fadeCD, fadeDA);
        }

        /// <summary>
        /// Adds a panel with four corners and the same line all around.
        /// </summary>
        public void AddQuad(float3 a, float3 b, float3 c, float3 d, float fade = WirePanels.FullLine)
        {
            AddQuad(a, b, c, d, fade, fade, fade, fade);
        }

        /// <summary>
        /// Adds a panel with four corners and a window in it, such as a door. The
        /// window has the shape of the panel, only smaller.
        /// </summary>
        /// <param name="margin">Width of the panel all around the window (m).</param>
        public void AddPanelWithWindow(
            float3 a, float3 b, float3 c, float3 d, float margin,
            float fadeAB, float fadeBC, float fadeCD, float fadeDA)
        {
            float3 normal = FacingOf(a, b, c, d);
            float3 right = math.normalize(d - a) * margin;
            float3 up = math.normalize(b - a) * margin;

            int panel = _vertices.Length;
            AddVertex(a, normal);
            AddVertex(b, normal);
            AddVertex(c, normal);
            AddVertex(d, normal);
            int window = _vertices.Length;
            AddVertex(a + right + up, normal);
            AddVertex(b + right - up, normal);
            AddVertex(c - right - up, normal);
            AddVertex(d - right + up, normal);

            // Four parts around the window. They share their corners, so they count as
            // one panel, and its lines glow on without a break from one to the next
            AddQuadIndices(window, panel, panel + 1, window + 1, WirePanels.NoLine, fadeAB, WirePanels.NoLine, WirePanels.EdgeLine);
            AddQuadIndices(window + 1, panel + 1, panel + 2, window + 2, WirePanels.NoLine, fadeBC, WirePanels.NoLine, WirePanels.EdgeLine);
            AddQuadIndices(window + 2, panel + 2, panel + 3, window + 3, WirePanels.NoLine, fadeCD, WirePanels.NoLine, WirePanels.EdgeLine);
            AddQuadIndices(window + 3, panel + 3, panel, window, WirePanels.NoLine, fadeDA, WirePanels.NoLine, WirePanels.EdgeLine);
        }

        /// <summary>
        /// Adds a panel with three corners.
        /// </summary>
        public void AddTriangle(float3 a, float3 b, float3 c, float fadeAB, float fadeBC, float fadeCA)
        {
            float3 normal = math.normalizesafe(math.cross(b - a, c - a), new float3(0f, 1f, 0f));
            int first = _vertices.Length;
            AddVertex(a, normal);
            AddVertex(b, normal);
            AddVertex(c, normal);
            AddTriangleIndices(first, first + 1, first + 2, fadeAB, fadeBC, fadeCA);
        }

        /// <summary>
        /// Adds a panel with any number of corners. It is split into triangles from the
        /// first one, so a straight way must lead from there to each of the others.
        /// </summary>
        public void AddPanel(in WireOutline outline)
        {
            int last = outline.Length - 1;
            float3 start = outline.Corner(0), facing = 0f;
            for (int i = 1; i < last; i++)
                facing += math.cross(outline.Corner(i) - start, outline.Corner(i + 1) - start);
            float3 normal = math.normalizesafe(facing, new float3(0f, 1f, 0f));

            int first = _vertices.Length;
            for (int i = 0; i <= last; i++)
                AddVertex(outline.Corner(i), normal);

            for (int i = 1; i < last; i++)
                AddTriangleIndices(
                    first, first + i, first + i + 1,
                    i == 1 ? outline.Fade(0) : WirePanels.NoLine,
                    outline.Fade(i),
                    i + 1 == last ? outline.Fade(last) : WirePanels.NoLine);
        }

        /// <summary>
        /// Adds one panel between two lines along the model. Seen from the front
        /// of the panel, the front of the model is to the right and
        /// <paramref name="upper"/> on top. Going around a body from the sill over
        /// the side to the middle of the roof, the next line is always the upper one.
        ///
        /// It has corners only where these lines have theirs, so panels that share a
        /// line also share their corners, and no dent can open the seam between them.
        /// </summary>
        /// <param name="from">Where the panel starts (z).</param>
        /// <param name="to">Where it ends, further to the front (z).</param>
        public void AddBand(
            in WirePath lower, in WirePath upper, float from, float to,
            float fadeLower = WirePanels.FullLine, float fadeUpper = WirePanels.FullLine,
            float fadeFrom = WirePanels.FullLine, float fadeTo = WirePanels.FullLine)
        {
            float3 normal = FacingOf(lower.At(from), upper.At(from), upper.At(to), lower.At(to));
            float lowZ = from, highZ = from;
            int low = AddBandVertex(lower, from, normal);
            int high = AddBandVertex(upper, from, normal);
            float fadeStart = fadeFrom;

            while (lowZ < to || highZ < to)
            {
                // Every triangle goes on to the next corner of one line: to the one
                // that leaves the shorter way across the band
                float nextLowZ = math.min(to, lower.NextAfter(lowZ));
                float nextHighZ = math.min(to, upper.NextAfter(highZ));
                bool isLower = highZ >= to || (lowZ < to &&
                    math.distance(lower.At(nextLowZ), upper.At(highZ)) <= math.distance(lower.At(lowZ), upper.At(nextHighZ)));

                if (isLower)
                    lowZ = nextLowZ;
                else
                    highZ = nextHighZ;

                float fadeEnd = lowZ >= to && highZ >= to ? fadeTo : WirePanels.NoLine;
                if (isLower)
                {
                    int next = AddBandVertex(lower, lowZ, normal);
                    AddTriangleIndices(low, high, next, fadeStart, fadeEnd, fadeLower);
                    low = next;
                }
                else
                {
                    int next = AddBandVertex(upper, highZ, normal);
                    AddTriangleIndices(low, high, next, fadeStart, fadeUpper, fadeEnd);
                    high = next;
                }

                fadeStart = WirePanels.NoLine;
            }
        }

        private int AddBandVertex(in WirePath line, float z, float3 normal)
        {
            AddVertex(line.At(z), normal);
            return _vertices.Length - 1;
        }

        /// <summary>
        /// Adds a panel that reaches from a line along the right side of the model
        /// over to the same line on the left, such as a hood or a roof. Faces up, or
        /// down if the line is on the left side.
        /// </summary>
        public void AddAcross(
            in WirePath edge, float from, float to,
            float fadeSides = WirePanels.FullLine,
            float fadeFrom = WirePanels.FullLine, float fadeTo = WirePanels.FullLine)
        {
            AddBand(edge, edge.Opposite(), from, to, fadeSides, fadeSides, fadeFrom, fadeTo);
        }

        /// <summary>
        /// Adds a block that stands on one rectangle and ends in another, which
        /// can be smaller and shifted: a seat back, a mirror, a light bar. Its
        /// underside is left out.
        /// </summary>
        /// <param name="bottom">Middle of the lower rectangle.</param>
        /// <param name="bottomHalf">Its half width (x) and half length (z).</param>
        public void AddBlock(
            float3 bottom, float2 bottomHalf, float3 top, float2 topHalf, float fade = WirePanels.FullLine)
        {
            float3 b0 = bottom + new float3(-bottomHalf.x, 0f, -bottomHalf.y);
            float3 b1 = bottom + new float3(-bottomHalf.x, 0f, bottomHalf.y);
            float3 b2 = bottom + new float3(bottomHalf.x, 0f, bottomHalf.y);
            float3 b3 = bottom + new float3(bottomHalf.x, 0f, -bottomHalf.y);
            float3 t0 = top + new float3(-topHalf.x, 0f, -topHalf.y);
            float3 t1 = top + new float3(-topHalf.x, 0f, topHalf.y);
            float3 t2 = top + new float3(topHalf.x, 0f, topHalf.y);
            float3 t3 = top + new float3(topHalf.x, 0f, -topHalf.y);

            AddQuad(t0, t1, t2, t3, fade);
            AddQuad(b0, t0, t3, b3, fade); // Rear
            AddQuad(b2, t2, t1, b1, fade); // Front
            AddQuad(b1, t1, t0, b0, fade); // Left
            AddQuad(b3, t3, t2, b2, fade); // Right
        }

        /// <summary>
        /// Adds a flat ring that faces along <paramref name="axis"/>, or a disc if
        /// its inner radius is 0.
        /// </summary>
        /// <param name="up">Where the ring starts, square to the axis.</param>
        public void AddRing(
            float3 center, float3 axis, float3 up, float innerRadius, float outerRadius, int corners,
            float fadeInner, float fadeOuter)
        {
            for (int i = 0; i < corners; i++)
            {
                float3 from = Around(axis, up, i, corners);
                float3 to = Around(axis, up, i + 1, corners);

                // Every part is a panel of its own: seen from there, the lines of the
                // next parts are out of place, and the glow would come out jagged
                if (innerRadius > 0f)
                    AddQuad(
                        center + from * innerRadius, center + from * outerRadius,
                        center + to * outerRadius, center + to * innerRadius,
                        WirePanels.NoLine, fadeOuter, WirePanels.NoLine, fadeInner);
                else
                    AddTriangle(center, center + from * outerRadius, center + to * outerRadius,
                        WirePanels.NoLine, fadeOuter, WirePanels.NoLine);
            }
        }

        /// <summary>
        /// Adds the outer face of a tube along <paramref name="axis"/>.
        /// </summary>
        /// <param name="center">Middle of the end the axis points out of.</param>
        /// <param name="up">Where the tube starts, square to the axis.</param>
        public void AddTube(
            float3 center, float3 axis, float3 up, float radius, float length, int corners,
            float fadeStart, float fadeEnd)
        {
            for (int i = 0; i < corners; i++)
            {
                float3 from = center + Around(axis, up, i, corners) * radius;
                float3 to = center + Around(axis, up, i + 1, corners) * radius;
                AddQuad(from, from - axis * length, to - axis * length, to,
                    WirePanels.NoLine, fadeEnd, WirePanels.NoLine, fadeStart);
            }
        }

        /// <summary>
        /// Adds a lamp with four corners for the light shader, which is brightest
        /// where the texture coordinates are 0.5 and dark at 0 and 1.
        /// </summary>
        /// <param name="spread">Part of that range the lamp shows: 1 = a spot in the
        /// middle, less = more of the lamp glows.</param>
        public void AddLamp(float3 a, float3 b, float3 c, float3 d, float2 spread)
        {
            float3 normal = FacingOf(a, b, c, d);
            float2 low = 0.5f - 0.5f * spread;
            float2 high = 0.5f + 0.5f * spread;
            int first = _vertices.Length;
            AddVertex(a, normal, low);
            AddVertex(b, normal, new float2(low.x, high.y));
            AddVertex(c, normal, high);
            AddVertex(d, normal, new float2(high.x, low.y));
            AddQuadIndices(first, first + 1, first + 2, first + 3, 0f, 0f, 0f, 0f);
        }

        /// <summary>
        /// The direction reached from <paramref name="up"/> with some of the steps that
        /// go once around the axis, clockwise seen from where the axis points.
        /// </summary>
        internal static float3 Around(float3 axis, float3 up, float step, int steps)
        {
            math.sincos(2f * math.PI * step / steps, out float sin, out float cos);
            return up * cos + math.cross(axis, up) * sin;
        }

        private static float3 FacingOf(float3 a, float3 b, float3 c, float3 d)
        {
            return math.normalizesafe(math.cross(c - a, d - b), new float3(0f, 1f, 0f));
        }

        // Only the light shader reads the texture coordinates
        private void AddVertex(float3 position, float3 normal, float2 uv = default)
        {
            if (Mirrored)
            {
                position.x = -position.x;
                normal.x = -normal.x;
            }

            _vertices.Add(new MeshVertex
            {
                Position = Offset + math.rotate(Rotation, position),
                Normal = math.rotate(Rotation, normal),
                UV = uv,
                Color = Color
            });
        }

        // Mirroring turns a panel inside out, so it goes around the other way
        private void AddTriangleIndices(int a, int b, int c, float ab, float bc, float ca)
        {
            if (Mirrored)
                WirePanels.AddTriangle(_triangles, a, c, b, ca, bc, ab);
            else
                WirePanels.AddTriangle(_triangles, a, b, c, ab, bc, ca);
        }

        private void AddQuadIndices(int a, int b, int c, int d, float ab, float bc, float cd, float da)
        {
            // Mirroring turns a panel inside out, so it goes around the other way. It
            // starts at c, because the triangle at the line a-b has to come first: in
            // a panel of several parts, that line joins this part to the one before
            if (Mirrored)
                WirePanels.AddQuad(_triangles, c, b, a, d, bc, ab, da, cd);
            else
                WirePanels.AddQuad(_triangles, a, b, c, d, ab, bc, cd, da);
        }
    }
}

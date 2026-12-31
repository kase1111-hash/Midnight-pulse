// ============================================================================
// Nightflow - Emergency Parts
// What the emergency vehicles share: the light bar, the stripe and the stars
// ============================================================================

using Unity.Mathematics;
using static Nightflow.Utilities.CarParts;

namespace Nightflow.Utilities
{
    /// <summary>
    /// A light bar across a roof: one lamp on each side and a low box between them.
    /// </summary>
    public struct LightBar
    {
        /// <summary>Middle of its underside, with x = 0.</summary>
        public float3 Foot;

        /// <summary>Half its size from side to side.</summary>
        public float HalfWidth;

        /// <summary>Half its size along the vehicle.</summary>
        public float HalfLength;

        public float Height;

        /// <summary>Color of the left lamp.</summary>
        public float4 Left;

        /// <summary>Color of the right lamp.</summary>
        public float4 Right;
    }

    /// <summary>
    /// Parts of the emergency vehicles (see <see cref="PoliceModel"/>, <see cref="AmbulanceModel"/>
    /// and <see cref="FireEngineModel"/>). They go with <see cref="CarParts"/>.
    /// </summary>
    public static class EmergencyParts
    {
        // Light for the lamps of a light bar. White lights up all three channels:
        // as bright as the others it would hide the shape of the lamp.
        public static readonly float4 RedLamp = new float4(1.5f, 0.12f, 0.08f, 1f);
        public static readonly float4 BlueLamp = new float4(0f, 0.3f, 1.5f, 1f);
        public static readonly float4 WhiteLamp = new float4(0.6f, 0.6f, 0.65f, 1f);

        private static readonly float4 BarFrame = new float4(0.5f, 0.5f, 0.55f, 1f);

        private const float LampShare = 0.76f;      // Of the width of the bar, both lamps together
        private const float WhiteGlow = 0.75f;      // White glows more than any other color does

        /// <summary>
        /// White for lines beside lines of another color, as bright as they are.
        /// </summary>
        public static float4 WhiteBeside(float4 color) => new float4(new float3(WhiteGlow * math.cmax(color.xyz)), color.w);

        /// <summary>
        /// Adds the housing of a light bar. Changes the color of the model.
        /// </summary>
        public static void AddLightBar(ref WireModel model, in LightBar bar)
        {
            for (int side = 0; side < 2; side++)
            {
                model.Mirrored = side == 1;
                model.Color = math.lerp(new float4(1f), LampColor(bar, side), 0.65f);
                FindLamp(bar, out float3 bottom, out float2 bottomHalf, out float3 top, out float2 topHalf);
                model.AddBlock(bottom, bottomHalf, top, topHalf);
            }

            // The low box between the lamps, which cover its ends
            model.Mirrored = false;
            model.Color = BarFrame;
            float x = bar.HalfWidth * (1f - LampShare), height = 0.6f * bar.Height;
            var edge = new WirePath
            {
                bar.Foot + Point(x, 0f, -bar.HalfLength), bar.Foot + Point(x, height, -0.6f * bar.HalfLength),
                bar.Foot + Point(x, height, 0.6f * bar.HalfLength), bar.Foot + Point(x, 0f, bar.HalfLength)
            };
            for (int i = 0; i + 1 < edge.Length; i++)
                model.AddAcross(edge, edge[i].z, edge[i + 1].z, Seam, Seam, Seam);
        }

        /// <summary>
        /// Adds the light of a light bar, for the light shader: on top, in front, behind
        /// and at both ends. Changes the color of the model.
        /// </summary>
        public static void AddLightBarLamps(ref WireModel model, in LightBar bar)
        {
            for (int side = 0; side < 2; side++)
            {
                model.Mirrored = side == 1;
                model.Color = LampColor(bar, side);
                FindLamp(bar, out float3 bottom, out float2 bottomHalf, out float3 top, out float2 topHalf);

                // Corners of the bottom and the top, clockwise from the rear left one
                float3 b0 = bottom + Point(-bottomHalf.x, 0f, -bottomHalf.y);
                float3 b1 = bottom + Point(-bottomHalf.x, 0f, bottomHalf.y);
                float3 b2 = bottom + Point(bottomHalf.x, 0f, bottomHalf.y);
                float3 b3 = bottom + Point(bottomHalf.x, 0f, -bottomHalf.y);
                float3 t0 = top + Point(-topHalf.x, 0f, -topHalf.y);
                float3 t1 = top + Point(-topHalf.x, 0f, topHalf.y);
                float3 t2 = top + Point(topHalf.x, 0f, topHalf.y);
                float3 t3 = top + Point(topHalf.x, 0f, -topHalf.y);

                AddLampOn(ref model, t0, t1, t2, t3);
                AddLampOn(ref model, b0, t0, t3, b3);
                AddLampOn(ref model, b2, t2, t1, b1);
                AddLampOn(ref model, b3, t3, t2, b2);
            }

            model.Mirrored = false;
        }

        // The left side of a model is the mirrored one
        private static float4 LampColor(in LightBar bar, int side) => side == 0 ? bar.Right : bar.Left;

        // The block of the right lamp, as WireModel.AddBlock takes it. It gets narrower
        // toward the top, so the camera behind the player sees two of its sides.
        private static void FindLamp(
            in LightBar bar, out float3 bottom, out float2 bottomHalf, out float3 top, out float2 topHalf)
        {
            float halfWidth = bar.HalfWidth * LampShare * 0.5f;
            bottom = bar.Foot + Point(bar.HalfWidth - halfWidth, 0f, 0f);
            bottomHalf = new float2(halfWidth, bar.HalfLength);
            top = bottom + Point(-0.015f, bar.Height, 0f);
            topHalf = new float2(halfWidth - 0.025f, bar.HalfLength * 0.7f);
        }

        // Lights up a panel. Its outline stays visible around the light.
        private static void AddLampOn(ref WireModel model, float3 a, float3 b, float3 c, float3 d)
        {
            const float margin = 0.14f, distance = 0.007f, spread = 0.35f;
            float3 middle = 0.25f * (a + b + c + d);
            float3 outward = math.normalize(math.cross(c - a, d - b)) * distance;
            model.AddLamp(
                math.lerp(a, middle, margin) + outward, math.lerp(b, middle, margin) + outward,
                math.lerp(c, middle, margin) + outward, math.lerp(d, middle, margin) + outward, spread);
        }

        /// <summary>
        /// Adds a stripe with a line along both edges.
        /// </summary>
        /// <param name="middle">Goes from the rear to the front on the right side, a little in front of the body.</param>
        public static void AddStripe(ref WireModel model, in WirePath middle, float halfHeight)
        {
            float3 half = Point(0f, halfHeight, 0f);
            for (int i = 0; i + 1 < middle.Length; i++)
                model.AddQuad(
                    middle[i] - half, middle[i] + half, middle[i + 1] + half, middle[i + 1] - half,
                    None, Frame, None, Frame);
        }

        /// <summary>
        /// Adds a flat star. Its arms end in points or, with a tip width, in straight edges.
        /// </summary>
        /// <param name="axis">Where it faces.</param>
        /// <param name="up">The direction of its first arm, square to the axis.</param>
        /// <param name="innerRadius">Where neighboring arms meet.</param>
        /// <param name="tipHalfWidth">Half the width of an arm at its end.</param>
        public static void AddStar(
            ref WireModel model, float3 center, float3 axis, float3 up, int arms,
            float innerRadius, float outerRadius, float tipHalfWidth = 0f)
        {
            for (int i = 0; i < arms; i++)
            {
                float3 arm = WireModel.Around(axis, up, i, arms);
                float3 tip = center + arm * outerRadius, half = math.cross(axis, arm) * tipHalfWidth;
                float3 from = center + WireModel.Around(axis, up, i - 0.5f, arms) * innerRadius;
                float3 to = center + WireModel.Around(axis, up, i + 0.5f, arms) * innerRadius;

                // Every arm reaches the middle, where its glow meets that of its neighbors
                var outline = new WireOutline { { center, None }, { from, Full }, { tip - half, Full } };
                if (tipHalfWidth > 0f)
                    outline.Add(tip + half, Full);
                outline.Add(to, None);
                model.AddPanel(outline);
            }
        }
    }
}

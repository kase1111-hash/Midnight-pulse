// ============================================================================
// Nightflow - Police Model
// The sedan as a patrol car in two tones
// ============================================================================

using Unity.Mathematics;
using static Nightflow.Utilities.CarParts;
using static Nightflow.Utilities.EmergencyParts;

namespace Nightflow.Utilities
{
    /// <summary>
    /// As long and as wide as the <see cref="SedanModel"/>, 1.55 m high with the light bar.
    /// </summary>
    public static class PoliceModel
    {
        private static LightBar RoofLights => new LightBar
        {
            Foot = Point(0f, 1.39f, -0.33f), HalfWidth = 0.56f, HalfLength = 0.25f, Height = 0.16f,
            Left = RedLamp, Right = BlueLamp
        };

        /// <summary>
        /// Adds the body: everything but the windows.
        /// </summary>
        public static void AddBody(ref WireModel model)
        {
            // Doors and roof are white
            float4 color = model.Color, white = WhiteBeside(color);
            SedanModel.AddBody(ref model, white);

            AddPushBar(ref model);

            // Badges on the front doors, which lean out a little
            float3 outward = Point(1f, -0.035f, 0f), up = Point(0.035f, 1f, 0f);
            model.Color = white;
            for (int side = 0; side < 2; side++)
            {
                model.Mirrored = side == 1;
                AddStar(ref model, Point(0.90f, 0.53f, 0.49f), outward, up, 5, 0.065f, 0.155f);
            }

            model.Mirrored = false;
            AddLightBar(ref model, RoofLights);
            model.Color = color;
        }

        // In front of the grille
        private static void AddPushBar(ref WireModel model)
        {
            const float postX = 0.30f, crossY = 0.59f;
            var half = new float2(0.03f, 0.02f);

            for (int side = 0; side < 2; side++)
            {
                model.Mirrored = side == 1;
                model.AddBlock(Point(postX, 0.30f, 2.215f), half, Point(postX, 0.67f, 2.24f), half, Seam);
            }

            model.Mirrored = false;
            half = new float2(postX - half.x, 0.015f);
            model.AddBlock(Point(0f, crossY, 2.24f), half, Point(0f, crossY + 0.05f, 2.24f), half, Seam);
        }

        /// <summary>
        /// Adds what can be seen through the windows.
        /// </summary>
        public static void AddInterior(ref WireModel model)
        {
            SedanModel.AddInterior(ref model);
            AddPartition(ref model);
        }

        // Between the front seats and the bench: a low wall and a cage above it. There
        // are few bars, or nobody could make out the seats behind them.
        private static void AddPartition(ref WireModel model)
        {
            const float z = -0.37f, low = 0.30f, wallTop = 0.82f, top = 1.33f, barHalf = 0.008f;
            const float footX = 0.70f, headX = 0.60f, railHalf = headX + barHalf;

            AddPlate(ref model, Point(0f, low, z), 0.78f, Point(0f, wallTop, z), 0.77f, Full);
            for (int i = -1; i <= 1; i++)
                AddPlate(ref model, Point(footX * i, wallTop, z), barHalf, Point(headX * i, top, z), barHalf, Seam);
            AddPlate(ref model, Point(0f, top - barHalf, z), railHalf, Point(0f, top + barHalf, z), railHalf, Seam);
        }

        // An upright panel, seen from both sides
        private static void AddPlate(
            ref WireModel model, float3 foot, float footHalf, float3 head, float headHalf, float fade)
        {
            float3 a = foot + Point(-footHalf, 0f, 0f), b = head + Point(-headHalf, 0f, 0f);
            float3 c = head + Point(headHalf, 0f, 0f), d = foot + Point(footHalf, 0f, 0f);
            model.AddQuad(a, b, c, d, fade);
            model.AddQuad(d, c, b, a, fade);
        }

        /// <summary>
        /// Adds the lamps, for the light shader.
        /// </summary>
        public static void AddLamps(ref WireModel model, float4 headlight, float4 taillight)
        {
            SedanModel.AddLamps(ref model, headlight, taillight);
            AddLightBarLamps(ref model, RoofLights);
        }
    }
}

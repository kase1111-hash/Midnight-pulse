// ============================================================================
// Nightflow - Fire Engine Model
// The truck with ladders on its sides, and hoses instead of parcels
// ============================================================================

using Unity.Mathematics;
using static Nightflow.Utilities.CarParts;
using static Nightflow.Utilities.EmergencyParts;

namespace Nightflow.Utilities
{
    /// <summary>
    /// As long and as wide as the <see cref="TruckModel"/>, 2.4 m high with the light bar.
    /// </summary>
    public static class FireEngineModel
    {
        private const float StripeY = 0.93f;        // Its middle: below the door handles
        private const float StripeHalfHeight = 0.04f;
        private const float HoseRadius = 0.24f;

        private static LightBar RoofLights => new LightBar
        {
            Foot = Point(0f, TruckModel.RoofY + 0.01f, 0.14f), HalfWidth = 0.80f, HalfLength = 0.20f, Height = 0.18f,
            Left = BlueLamp, Right = BlueLamp
        };

        /// <summary>
        /// Adds the body: everything but the windows.
        /// </summary>
        public static void AddBody(ref WireModel model)
        {
            TruckModel.AddBody(ref model);

            float4 color = model.Color;
            model.Color = WhiteBeside(color);
            WirePath stripe = Stripe();
            for (int side = 0; side < 2; side++)
            {
                model.Mirrored = side == 1;
                AddStripe(ref model, stripe, StripeHalfHeight);
                AddLadder(ref model);
            }

            model.Mirrored = false;
            AddLightBar(ref model, RoofLights);
            model.Color = color;
        }

        // From the middle of the rear doors along the box and the cab to the nose
        private static WirePath Stripe()
        {
            const float raised = TruckModel.Raised, rear = TruckModel.DoorsZ - raised, front = TruckModel.BoxFront + raised;
            // The nose leans back: the stripe ends where its upper edge gets there
            WirePath nose = TruckModel.Nose();
            const float top = StripeY + StripeHalfHeight;
            float3 end = math.lerp(nose[2], nose[3], (top - nose[2].y) / (nose[3].y - nose[2].y));
            return new WirePath
            {
                { 0f, StripeY, rear }, { TruckModel.DoorX, StripeY, rear },
                { TruckModel.BoxX + raised, StripeY, TruckModel.BoxRear }, { TruckModel.BoxX + raised, StripeY, front },
                { TruckModel.BodyX + raised, StripeY, front }, { TruckModel.BodyX + raised, StripeY, TruckModel.FenderFront },
                { end.x + raised, StripeY, end.z }
            };
        }

        // On the side of the box, behind the sliding door
        private static void AddLadder(ref WireModel model)
        {
            const float low = 1.42f, high = 1.86f, railHalf = 0.025f, rungHalf = 0.018f;
            const int stepsPerPanel = 3, steps = (TruckModel.BoxPanels - 1) * stepsPerPanel; // Every third rung is on a rib
            const float step = TruckModel.PanelLength / stepsPerPanel;
            const float rear = TruckModel.BoxRear + 0.5f * step, front = TruckModel.BoxRear + (steps - 0.5f) * step;

            TruckModel.AddSidePart(ref model, new float2(rear, low - railHalf), new float2(front, low + railHalf), Seam);
            TruckModel.AddSidePart(ref model, new float2(rear, high - railHalf), new float2(front, high + railHalf), Seam);
            for (int i = 1; i < steps; i++)
            {
                float z = TruckModel.BoxRear + i * step;
                TruckModel.AddSidePart(ref model, new float2(z - rungHalf, low + railHalf), new float2(z + rungHalf, high - railHalf), Seam);
            }
        }

        /// <summary>
        /// Adds what can be seen through the windows.
        /// </summary>
        public static void AddInterior(ref WireModel model)
        {
            TruckModel.AddRooms(ref model);

            // Hoses on a cabinet on both sides: between them one can see the cab
            const float x = 0.64f, floorY = TruckModel.FloorY + 0.01f, top = 1.22f;
            var half = new float2(0.28f, 1.2f);
            for (int side = 0; side < 2; side++)
            {
                model.Mirrored = side == 1;
                model.AddBlock(Point(x, floorY, -1.1f), half, Point(x, top, -1.1f), half, Seam);
                for (int i = 0; i < 2; i++)
                    AddHose(ref model, Point(x, top + HoseRadius, -2.1f + 0.9f * i));
            }

            model.Mirrored = false;
        }

        // Rolled up, with a flat side to the rear doors
        private static void AddHose(ref WireModel model, float3 center)
        {
            const float hole = 0.09f, width = 0.14f;
            const int corners = 12;
            float3 rear = Point(0f, 0f, -1f), up = Point(0f, 1f, 0f);
            model.AddRing(center, rear, up, 0f, hole, corners, None, Seam);
            model.AddRing(center, rear, up, hole, HoseRadius, corners, Seam, Frame);
            model.AddTube(center, rear, up, HoseRadius, width, corners, None, Seam);
        }

        /// <summary>
        /// Adds the lamps, for the light shader.
        /// </summary>
        public static void AddLamps(ref WireModel model, float4 headlight, float4 taillight)
        {
            TruckModel.AddLamps(ref model, headlight, taillight);
            AddLightBarLamps(ref model, RoofLights);
        }
    }
}

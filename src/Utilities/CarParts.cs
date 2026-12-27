// ============================================================================
// Nightflow - Car Parts
// What the vehicle models share: wheels, pillars, seats and small parts
// ============================================================================

using Unity.Mathematics;

namespace Nightflow.Utilities
{
    /// <summary>
    /// Parts of the vehicle models (see SedanModel, SuvModel and TruckModel).
    ///
    /// A vehicle stands on y = 0 with its front toward +z and its middle at
    /// x = z = 0. The dark panels of its body hide whatever is behind them, and
    /// the windows are gaps between the panels: that is why the inside, which is
    /// added after the body, can only be seen through them.
    /// </summary>
    public static class CarParts
    {
        // How much a line is held back (see MeshTriangle.LineFade). In the
        // distance the thinner lines go first, so a far car keeps a clear shape.

        /// <summary>Outlines of the body, the doors and the lids.</summary>
        public const float Full = WirePanels.FullLine;

        /// <summary>
        /// The same where no second panel adds its half of the line: frames of
        /// windows, wheel arches, the lower edge of the body.
        /// </summary>
        public const float Frame = WirePanels.EdgeLine;

        /// <summary>
        /// An edge whose second panel is only seen from some sides: strong enough to do
        /// without its half of the line, and not too strong with it.
        /// </summary>
        public const float Ridge = -0.4f;

        /// <summary>Gap between two parts of the body, outline of a smaller part.</summary>
        public const float Seam = 0.3f;

        /// <summary>Little things: wheel hubs, hinges, the bars of a grille.</summary>
        public const float Detail = 0.5f;

        /// <summary>Crease within a panel.</summary>
        public const float Bend = 0.65f;

        /// <summary>Not a line: the panel goes on behind another part.</summary>
        public const float None = WirePanels.NoLine;

        private const int WheelCorners = 12;
        private const float RimSize = 0.67f;        // Parts of the radius
        private const float HubSize = 0.4f;
        private const float HalfTread = 0.268f;     // Half a flat piece of the tread: tan(180 degrees / WheelCorners)

        public static float3 Point(float x, float y, float z) => new float3(x, y, z);

        /// <summary>The same point on the other side of the vehicle.</summary>
        public static float3 Opposite(float3 point) => Point(-point.x, point.y, point.z);

        /// <summary>
        /// Adds an upright panel that reaches from two points on the right side over to
        /// the left, such as a bumper. Faces the front, or the rear if the points are
        /// on the left side.
        /// </summary>
        public static void AddUpright(
            ref WireModel model, float3 low, float3 high, float fadeLow = Full, float fadeHigh = Full, float fadeSides = Full)
        {
            model.AddQuad(low, high, Opposite(high), Opposite(low), fadeSides, fadeHigh, fadeSides, fadeLow);
        }

        /// <summary>
        /// The edge of a wheel arch: from the sill behind the wheel over the wheel
        /// to the sill in front of it.
        /// </summary>
        /// <param name="wheel">Middle of the wheel's outer side.</param>
        /// <param name="x">How far out the body is above the wheel.</param>
        public static WirePath Arch(in WirePath sill, float3 wheel, float x, float radius)
        {
            return new WirePath
            {
                sill.At(wheel.z - radius),
                { x, wheel.y + 0.44f * radius, wheel.z - 0.9f * radius },
                { x, wheel.y + 0.95f * radius, wheel.z - 0.45f * radius },
                { x, wheel.y + 0.95f * radius, wheel.z + 0.45f * radius },
                { x, wheel.y + 0.44f * radius, wheel.z + 0.9f * radius },
                sill.At(wheel.z + radius)
            };
        }

        /// <summary>
        /// Adds a panel of the body around a wheel. The same outlines serve the wheel behind
        /// a door and the one in front of it: there everything is turned front to back, so
        /// the corners have to go the other way around.
        /// </summary>
        public static void AddArchPart(ref WireModel model, in WireOutline outline, bool isTurned)
        {
            model.AddPanel(isTurned ? outline.Reversed() : outline);
        }

        /// <summary>
        /// A wheel in its dark housing.
        /// </summary>
        /// <param name="center">Middle of the wheel's outer side.</param>
        /// <param name="housingBottom">Lower end of the housing (y): close to the lower
        /// edge of the body. Further down it hides the road and a part of the tire.</param>
        public static void AddWheel(
            ref WireModel model, float3 center, float radius, float width, float archRadius, float housingBottom)
        {
            AddTire(ref model, center, radius, width);

            // The inner wall cuts through the tire: behind the tire, the tire's inner
            // edge would look like a second wheel
            AddWheelHousing(ref model, center, width * 0.5f, archRadius, housingBottom);
        }

        /// <summary>
        /// The wheel itself. It has no spokes, so nobody can see that it does not turn.
        /// </summary>
        /// <param name="center">Middle of the wheel's outer side.</param>
        public static void AddTire(ref WireModel model, float3 center, float radius, float width)
        {
            float3 axis = Point(1f, 0f, 0f);
            AddTireOutside(ref model, center, axis, radius, width);

            // Its inner side, seen under the car
            model.AddRing(center - axis * width, -axis, TireCorner(axis), 0f, radius, WheelCorners, None, Seam);
        }

        /// <summary>
        /// The outer side and the tread of a wheel: all that is seen of a spare wheel.
        /// </summary>
        /// <param name="center">Middle of its outer side.</param>
        /// <param name="axis">Points out of its outer side.</param>
        public static void AddTireOutside(ref WireModel model, float3 center, float3 axis, float radius, float width)
        {
            float3 corner = TireCorner(axis);
            float3 inward = -axis * width;
            for (int i = 0; i < WheelCorners; i++)
            {
                // The last piece of the tread lies on the road. The lines on both sides of it
                // close the outline of the tire, and the thin ones above do so from higher up.
                float fadeFrom = i == 0 ? Frame : i == 1 ? Bend : None;
                float fadeTo = i == WheelCorners - 2 ? Frame : i == WheelCorners - 3 ? Bend : None;
                float3 from = center + WireModel.Around(axis, corner, i, WheelCorners) * radius;
                float3 to = center + WireModel.Around(axis, corner, i + 1, WheelCorners) * radius;
                model.AddQuad(from, from + inward, to + inward, to, fadeFrom, Seam, fadeTo, Full);
            }

            // The rim shares its corners with the tire, so a dent cannot sink it. The hub
            // is small enough to stay in front of it.
            float rim = radius * RimSize;
            model.AddRing(center, axis, corner, rim, radius, WheelCorners, None, Full);
            model.AddRing(center, axis, corner, 0f, rim, WheelCorners, None, Full);
            model.AddRing(center + axis * 0.01f, axis, corner, 0f, radius * HubSize, WheelCorners, None, Detail);
        }

        // The first corner of a wheel with a radius of 1. It lies beside the lowest
        // point: the wheel stands on a flat piece of its tread.
        private static float3 TireCorner(float3 axis)
        {
            float3 down = Point(0f, -1f, 0f);
            return down + math.cross(axis, down) * HalfTread;
        }

        /// <summary>
        /// The dark walls around a wheel, which keep the inside of the body out of sight.
        /// </summary>
        /// <param name="center">Middle of the wheel's outer side.</param>
        /// <param name="depth">How far inward the inner wall is.</param>
        /// <param name="bottom">Height of the lower edge of the walls.</param>
        private static void AddWheelHousing(ref WireModel model, float3 center, float depth, float archRadius, float bottom)
        {
            float3 inward = Point(depth, 0f, 0f);
            float3 rear = Point(center.x, bottom, center.z - archRadius);
            float3 front = Point(center.x, bottom, center.z + archRadius);
            float3 height = Point(0f, center.y + archRadius + 0.03f - bottom, 0f); // Or one could look in over the walls
            model.AddQuad(rear - inward, rear - inward + height, front - inward + height, front - inward, None);
            model.AddQuad(rear, rear + height, rear + height - inward, rear - inward, None);
            model.AddQuad(front - inward, front - inward + height, front + height, front, None);
        }

        /// <summary>
        /// The pillars between the windows, from both sides. Feet and heads
        /// are the lower and upper ends of the windows' sides, from the rear window's side
        /// edge over both edges of every side window to the windshield's side edge: every
        /// two of them bound a pillar, and between the pillars are the windows.
        /// </summary>
        public static void AddPillars(ref WireModel model, in WirePath feet, in WirePath heads)
        {
            for (int i = 0; i + 1 < feet.Length; i += 2)
                model.AddQuad(feet[i], heads[i], heads[i + 1], feet[i + 1], Frame, None, Frame, None);

            AddPillarsInside(ref model, feet, heads);
        }

        /// <summary>
        /// What is seen of the pillars from inside. They belong to the body: seen through
        /// one window, they frame the next one.
        /// </summary>
        public static void AddPillarsInside(ref WireModel model, in WirePath feet, in WirePath heads)
        {
            // A pillar is a little twisted. Its inside is split along the same line as its
            // outside, or it would come out of it.
            for (int i = 0; i + 1 < feet.Length; i += 2)
                model.AddQuad(feet[i], feet[i + 1], heads[i + 1], heads[i], None, Frame, None, Frame);
        }

        /// <summary>
        /// A narrow frame at the side of a rear window, which faces backward like the
        /// window. Seen from another lane, the pillar on the far side only shows its edge.
        /// </summary>
        /// <param name="foot">Lower end of the pillar's rear edge.</param>
        /// <param name="head">Upper end.</param>
        public static void AddWindowEdge(ref WireModel model, float3 foot, float3 head)
        {
            // Narrower at the roof, whose edge does not follow it in a dent
            model.AddQuad(foot + Point(-0.05f, 0f, 0f), head + Point(-0.025f, 0f, 0f), head, foot, None, None, Full, None);
        }

        /// <summary>
        /// The inner edge of the doors' tops. The band up to it is seen through the
        /// windows on the other side, and closes their outlines.
        /// </summary>
        /// <param name="belt">Lower edge of the side windows.</param>
        public static WirePath Ledge(in WirePath belt)
        {
            var ledge = new WirePath();
            for (int i = 0; i < belt.Length; i++)
                ledge.Add(belt[i] + Point(-0.03f, -0.03f, 0f));
            return ledge;
        }

        /// <summary>
        /// A mirror that sticks out from the front corner of the side window.
        /// </summary>
        /// <param name="foot">Middle of its underside.</param>
        public static void AddMirror(ref WireModel model, float3 foot, float width, float height)
        {
            model.AddBlock(
                foot, new float2(width * 0.5f, 0.045f),
                foot + Point(0f, height, -0.02f), new float2(width * 0.45f, 0.04f), Seam);
        }

        /// <summary>
        /// A door handle on the right side: so flat that it shows as one short line.
        /// </summary>
        /// <param name="rear">Its lower rear corner.</param>
        public static void AddHandle(ref WireModel model, float3 rear)
        {
            float3 up = Point(0f, 0.02f, 0f);
            float3 along = Point(0f, 0f, 0.17f);
            model.AddQuad(rear, rear + up, rear + up + along, rear + along);
        }

        /// <summary>
        /// A seat for one person, with its headrest.
        /// </summary>
        /// <param name="foot">Middle of the cushion, on the floor.</param>
        /// <param name="cushion">Height of the cushion above the floor.</param>
        public static void AddSeat(ref WireModel model, float3 foot, float cushion)
        {
            float3 back = foot + Point(0f, cushion - 0.04f, -0.22f);
            float3 shoulders = back + Point(0f, 0.54f, -0.14f);
            model.AddBlock(foot, new float2(0.21f, 0.25f), foot + Point(0f, cushion, 0f), new float2(0.21f, 0.25f), Seam);
            model.AddBlock(back, new float2(0.23f, 0.06f), shoulders, new float2(0.18f, 0.045f));
            AddHeadrest(ref model, shoulders + Point(0f, 0.03f, -0.01f));
        }

        /// <summary>
        /// A bench from side to side. Its headrests are extra.
        /// </summary>
        /// <param name="foot">Middle of the cushion, on the floor.</param>
        /// <param name="shoulders">Height of the back above the floor.</param>
        public static void AddBench(ref WireModel model, float3 foot, float halfWidth, float cushion, float shoulders)
        {
            model.AddBlock(foot, new float2(halfWidth, 0.25f),
                foot + Point(0f, cushion, 0f), new float2(halfWidth, 0.25f), Seam);
            model.AddBlock(foot + Point(0f, cushion, -0.25f), new float2(halfWidth, 0.06f),
                foot + Point(0f, shoulders, -0.35f), new float2(halfWidth * 0.94f, 0.045f), Seam);
        }

        public static void AddHeadrest(ref WireModel model, float3 foot)
        {
            model.AddBlock(foot, new float2(0.12f, 0.045f), foot + Point(0f, 0.15f, -0.02f), new float2(0.1f, 0.03f));
        }

        /// <summary>
        /// The dashboard with the steering wheel on the left.
        /// </summary>
        /// <param name="foot">Middle of the dashboard, on the floor.</param>
        /// <param name="height">Its height above the floor.</param>
        public static void AddDashboard(ref WireModel model, float3 foot, float halfWidth, float height, float driver)
        {
            float3 top = foot + Point(0f, height, 0.04f);
            model.AddBlock(foot, new float2(halfWidth, 0.12f), top, new float2(halfWidth * 0.97f, 0.1f));

            // Hood over the instruments
            float3 hood = top + Point(-driver, 0f, -0.04f);
            model.AddBlock(hood, new float2(0.2f, 0.06f), hood + Point(0f, 0.06f, 0.02f), new float2(0.17f, 0.04f), Seam);

            AddSteeringWheel(ref model, top + Point(-driver, 0.03f, -0.33f));
        }

        /// <summary>
        /// A steering wheel, tilted toward the driver.
        /// </summary>
        public static void AddSteeringWheel(ref WireModel model, float3 center)
        {
            float3 axis = math.normalize(Point(0f, 0.45f, -1f));
            float3 up = math.normalize(Point(0f, 1f, 0.45f));
            model.AddRing(center, axis, up, 0.15f, 0.18f, WheelCorners, None, Frame);
        }
    }
}

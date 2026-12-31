// ============================================================================
// Nightflow - Wreck Model
// The sedan after a bad crash: it stands in a lane and must not be hit
// ============================================================================

using Unity.Mathematics;
using static Nightflow.Utilities.CarParts;

namespace Nightflow.Utilities
{
    /// <summary>
    /// The sedan (see <see cref="SedanModel"/>) after a bad crash. The nose is
    /// pushed in and the hood popped up, the roof is crushed on the right, the
    /// rear right wheel is gone, so the body lies on the road there, and the
    /// driver's door and both bumpers hang down.
    ///
    /// All places are those of the car while it still stood upright: Attach
    /// tilts them. It keeps to the size of the sedan, only the door on the road
    /// reaches a little further out.
    /// </summary>
    public static class WreckModel
    {
        private const float RearAxle = -1.34f;
        private const float FrontAxle = 1.36f;
        private const float WheelRadius = 0.31f;
        private const float WheelWidth = 0.22f;
        private const float ArchRadius = 0.37f;
        private const float HousingX = 0.58f;       // Inner wall of the wheel housings
        private const float RearDoor = RearAxle + ArchRadius;
        private const float DoorSplit = 0f;         // Between the front and the rear door
        private const float FrontDoor = FrontAxle - ArchRadius;
        private const float RearWindow = -1.58f;
        private const float Cowl = 0.97f;           // Between the windshield and the hood
        private const float FloorY = 0.28f;
        private const float RoofY = 1.325f;

        // One side of the body: lines from the rear to the front, as on the right side
        private struct Side
        {
            public WirePath Sill;
            public WirePath Crease;
            public WirePath Belt;       // Lower edge of the side windows and what continues it
            public WirePath Trunk;      // Side edge of the trunk lid
            public WirePath Bay;        // Upper edge of the engine bay
            public WirePath Feet;       // Of the pillars
            public WirePath Heads;
            public float3 DoorFold;     // Where the dented door is folded: z on the sill, the crease and the belt
            public float FenderFold;    // The same for the front fender
        }

        // Where the nose and the tail are bent, at the upper and at the lower edge
        private static float3 NoseTop => Point(0.10f, 0.72f, 1.55f);
        private static float3 NoseLow => Point(0.10f, 0.28f, 1.66f);
        private static float3 TailTop => Point(0.30f, 0.90f, -2.12f);
        private static float3 TailLow => Point(0.30f, 0.42f, -2.16f);

        // The lid of the trunk has a buckle in the middle of its front edge
        private static float3 TrunkBuckle => Point(-0.12f, 1.00f, RearWindow);

        // Hit from behind at its rear corner, and in the front door
        private static Side RightSide()
        {
            var belt = new WirePath
            {
                { 0.70f, 0.86f, -1.90f }, { 0.79f, 0.92f, -1.55f }, { 0.80f, 0.905f, -0.97f }, { 0.80f, 0.89f, 0f },
                { 0.68f, 0.84f, 0.32f }, { 0.80f, 0.875f, 0.97f }, { 0.81f, 1.00f, 1.36f }, { 0.70f, 0.72f, 1.84f }
            };
            return new Side
            {
                Sill = new WirePath
                {
                    { 0.72f, 0.44f, -1.92f }, { 0.84f, 0.36f, -1.71f }, { 0.86f, 0.165f, -0.97f }, { 0.86f, 0.18f, 0f },
                    { 0.77f, 0.24f, 0.62f }, { 0.86f, 0.20f, 0.99f }, { 0.85f, 0.22f, 1.73f }, { 0.70f, 0.32f, 1.90f }
                },
                Crease = new WirePath
                {
                    { 0.75f, 0.62f, -1.95f }, { 0.85f, 0.70f, -1.71f }, { 0.855f, 0.71f, -0.97f }, { 0.86f, 0.70f, 0f },
                    { 0.69f, 0.60f, 0.46f }, { 0.84f, 0.69f, 0.99f }, { 0.84f, 0.80f, 1.36f }, { 0.83f, 0.65f, 1.73f }, { 0.73f, 0.55f, 1.93f }
                },
                Belt = belt,
                Trunk = new WirePath { math.lerp(belt.Start, TailTop, 0.35f), { 0.66f, 0.95f, RearWindow } },
                Bay = new WirePath { { 0.66f, 0.90f, Cowl }, { 0.64f, 0.96f, 1.36f }, math.lerp(belt.End, NoseTop, 0.23f) },
                Feet = new WirePath
                {
                    { 0.66f, 0.95f, RearWindow }, belt.At(-0.97f), belt.At(-0.05f), belt.At(0.02f), belt.At(0.78f), { 0.66f, 0.90f, Cowl }
                },
                Heads = new WirePath
                {
                    OnRoof(0.57f, -0.86f), OnRoof(0.60f, -0.68f), OnRoof(0.61f, -0.15f),
                    OnRoof(0.61f, -0.08f), OnRoof(0.61f, 0.04f), OnRoof(0.57f, 0.12f)
                },
                DoorFold = Point(0.62f, 0.46f, 0.32f),
                FenderFold = 1.36f
            };
        }

        // Hit between the doors
        private static Side LeftSide()
        {
            var belt = new WirePath
            {
                { 0.78f, 0.90f, -2.12f }, { 0.84f, 0.92f, -1.60f }, { 0.85f, 0.905f, -0.97f }, { 0.83f, 0.89f, -0.60f }, { 0.67f, 0.86f, DoorSplit },
                { 0.82f, 0.875f, 0.97f }, { 0.81f, 0.86f, 1.50f }, { 0.76f, 0.68f, 2.02f }
            };
            return new Side
            {
                Sill = new WirePath
                {
                    { 0.80f, 0.42f, -2.16f }, { 0.87f, 0.34f, -1.71f }, { 0.87f, 0.20f, -0.97f }, { 0.84f, 0.22f, -0.20f }, { 0.74f, 0.21f, 0f },
                    { 0.76f, 0.21f, 0.50f }, { 0.83f, 0.20f, 0.99f }, { 0.84f, 0.21f, 1.73f }, { 0.76f, 0.27f, 2.08f }
                },
                Crease = new WirePath
                {
                    { 0.82f, 0.60f, -2.20f }, { 0.89f, 0.70f, -1.71f }, { 0.90f, 0.71f, -0.97f }, { 0.85f, 0.67f, -0.40f }, { 0.70f, 0.66f, 0f },
                    { 0.85f, 0.69f, 0.99f }, { 0.86f, 0.72f, 1.50f }, { 0.79f, 0.55f, 2.13f }
                },
                Belt = belt,
                Trunk = new WirePath { { 0.62f, 0.90f, -2.12f }, { 0.68f, 0.95f, RearWindow } },
                Bay = new WirePath { { 0.68f, 0.90f, Cowl }, { 0.65f, 0.86f, 1.50f }, math.lerp(belt.End, Opposite(NoseTop), 0.19f) },
                Feet = new WirePath
                {
                    { 0.68f, 0.95f, RearWindow }, belt.At(-0.97f), belt.At(-0.07f), belt.At(DoorSplit), belt.At(0.97f), { 0.68f, 0.90f, Cowl }
                },
                Heads = new WirePath
                {
                    { 0.55f, RoofY, -0.82f }, { 0.585f, RoofY, -0.66f }, { 0.56f, RoofY, -0.13f },
                    { 0.56f, RoofY, -0.06f }, { 0.585f, RoofY, 0.02f }, { 0.55f, RoofY, 0.08f }
                },
                DoorFold = Point(-0.20f, -0.40f, -0.60f),
                FenderFold = 1.50f
            };
        }

        // The roof is broken along a line from its rear to its front. To the left of
        // it, it is still level, to the right it is pressed down

        private static float3 RoofBreakAt(float z) => Point(-0.14f - 0.2f * z, RoofY, z);

        private static float3 OnRoof(float x, float z) => Point(x, RoofY - 0.36f * (x - RoofBreakAt(z).x), z);

        private static WirePath RoofBreak() => new WirePath { RoofBreakAt(-0.80f), RoofBreakAt(0.10f) };

        /// <summary>
        /// Everything added from now on starts at a point of the tilted body and is
        /// turned there.
        /// </summary>
        private static void Attach(ref WireModel model, float3 point, quaternion turn)
        {
            quaternion lean = math.mul(quaternion.RotateZ(-0.13f), quaternion.RotateX(-0.04f));
            model.Offset = Point(-0.05f, 0f, 0f) + math.rotate(lean, point);
            model.Rotation = math.mul(lean, turn);
        }

        private static void Detach(ref WireModel model)
        {
            model.Offset = float3.zero;
            model.Rotation = quaternion.identity;
        }

        /// <summary>
        /// Adds the body: everything but the windows.
        /// </summary>
        public static void AddBody(ref WireModel model)
        {
            Side right = RightSide(), left = LeftSide();
            Attach(ref model, float3.zero, quaternion.identity);

            AddSide(ref model, right, Full);
            AddDentedDoor(ref model, right, DoorSplit, FrontDoor, Full);
            model.AddBand(right.Sill, right.Crease, RearDoor, DoorSplit, Frame, Bend, Full, Full);
            model.AddBand(right.Crease, right.Belt, RearDoor, DoorSplit, Bend, Frame, Full, Full);
            model.AddBand(right.Belt, Ledge(right.Belt), RearDoor, FrontDoor, Frame, None, None, None);
            AddHandle(ref model, Point(0.84f, 0.80f, -0.87f));

            model.Mirrored = true;
            AddSide(ref model, left, Frame);
            AddDentedDoor(ref model, left, RearDoor, DoorSplit, Frame);
            model.AddBand(left.Belt, Ledge(left.Belt), RearDoor, DoorSplit, Frame, None, None, None);
            AddHandle(ref model, Point(0.873f, 0.81f, -0.87f));
            AddDoorway(ref model, left);
            model.Mirrored = false;

            // Underside: two halves, because the dent in the nose reaches into it. Where the
            // wheel is missing, it ends at the inner wall of the housing.
            const float rearEnd = RearAxle - ArchRadius;
            var keel = new WirePath { TailLow, { 0f, 0.20f, RearDoor }, { 0f, 0.20f, FrontDoor }, NoseLow };
            var housing = new WirePath { { HousingX, right.Sill.At(rearEnd).y, rearEnd }, { HousingX, right.Sill.At(RearDoor).y, RearDoor } };
            model.AddBand(keel, right.Sill, right.Sill.Start.z, rearEnd, None, None, None, None);
            model.AddBand(keel, housing, rearEnd, RearDoor, None, None, None, None);
            model.AddBand(keel, right.Sill, RearDoor, right.Sill.End.z, None, None, None, None);
            model.AddBand(left.Sill.Opposite(), keel, left.Sill.Start.z, left.Sill.End.z, None, None, None, None);

            // Roof, from above and from inside
            WirePath roofBreak = RoofBreak(), leftHeads = left.Heads.Opposite();
            model.AddBand(right.Heads, roofBreak, right.Heads.Start.z, right.Heads.End.z, Frame, Full, Frame, Frame);
            model.AddBand(roofBreak, leftHeads, leftHeads.Start.z, roofBreak.End.z, Full, Frame, Frame, Frame);
            model.AddBand(roofBreak, right.Heads, right.Heads.Start.z, right.Heads.End.z, None, Frame, Frame, Frame);
            model.AddBand(leftHeads, roofBreak, leftHeads.Start.z, roofBreak.End.z, Frame, None, Frame, Frame);

            AddTail(ref model, right, left);
            AddNose(ref model, right, left);
            AddEngineBay(ref model, right, left);
            AddHood(ref model);
            AddWheels(ref model);
            AddLooseParts(ref model);
            Detach(ref model);
        }

        // One side without its doors. The left front door is open, so nothing helps to
        // draw the edge of the fender next to it
        private static void AddSide(ref WireModel model, in Side side, float frontDoorLine)
        {
            const float rearEnd = RearAxle - ArchRadius;
            const float frontEnd = FrontAxle + ArchRadius;
            float rear = side.Crease.Start.z, front = side.Crease.End.z;

            model.AddBand(side.Sill, side.Crease, rear, rearEnd, Frame, Bend, Full, Seam);
            AddAboveWheel(ref model, side, RearAxle, RearAxle, None, Seam, Full);
            AddAboveWheel(ref model, side, FrontAxle, side.FenderFold, Detail, frontDoorLine, Seam);
            model.AddBand(side.Sill, side.Crease, frontEnd, front, Frame, Bend, Seam, Full);

            model.AddBand(side.Crease, side.Belt, rear, RearDoor, Bend, Full, Full, Full);
            model.AddBand(side.Crease, side.Belt, FrontDoor, side.FenderFold, Bend, Full, frontDoorLine, Detail);
            model.AddBand(side.Crease, side.Belt, side.FenderFold, front, Bend, Full, Detail, Full);

            // Tops of the fenders, up to the trunk lid, the pillars and the engine bay
            var trunk = new WirePath { side.Trunk.Start, side.Feet[0], side.Feet[1] };
            model.AddBand(side.Belt, trunk, math.min(side.Belt.Start.z, trunk.Start.z), RearDoor, Full, None, Full, None);
            model.AddBand(side.Belt, side.Bay, side.Feet[4].z, side.Belt.End.z, Full, Full, None, Full);

            AddPillars(ref model, side.Feet, side.Heads);
            AddWheelHousing(ref model, side, RearAxle);
            AddWheelHousing(ref model, side, FrontAxle);
        }

        // Between the arch of a wheel and the crease. The panels meet on the lines that
        // halve the corners of the arch, where the glow of both edges is the same, and at
        // the fold above the wheel.
        private static void AddAboveWheel(
            ref WireModel model, in Side side, float axle, float foldZ, float fadeFold, float fadeRear, float fadeFront)
        {
            const float slope = 0.45f; // Of these lines, along the car
            float x = 0.5f * (side.Sill.At(axle).x + side.Crease.At(axle).x);
            WirePath arch = Arch(side.Sill, Point(x, WheelRadius, axle), x, ArchRadius);

            float3 rear = side.Crease.At(arch.Start.z), front = side.Crease.At(arch.End.z);
            float3 rearTop = arch[2], frontTop = arch[3];
            float3 overRear = side.Crease.At(rearTop.z - slope * (side.Crease.At(rearTop.z).y - rearTop.y));
            float3 overFront = side.Crease.At(frontTop.z + slope * (side.Crease.At(frontTop.z).y - frontTop.y));
            float3 fold = arch.At(foldZ), overFold = side.Crease.At(foldZ);

            model.AddPanel(new WireOutline
            {
                { rear, Bend }, { overRear, None }, { rearTop, Frame }, { arch[1], Frame }, { arch.Start, fadeRear }
            });
            model.AddQuad(rearTop, overRear, overFold, fold, None, Bend, fadeFold, Frame);
            model.AddQuad(fold, overFold, overFront, frontTop, fadeFold, Bend, None, Frame);
            model.AddPanel(new WireOutline
            {
                { front, fadeFront }, { arch.End, Frame }, { arch[4], Frame }, { frontTop, None }, { overFront, Bend }
            });
        }

        // The dark walls around a wheel, which keep the inside of the body out of sight.
        // The inner one is higher than the arch, because one could look over it where
        // the body is lifted
        private static void AddWheelHousing(ref WireModel model, in Side side, float axle)
        {
            const float rise = 0.05f;
            float3 rearLow = side.Sill.At(axle - ArchRadius), rearTop = side.Crease.At(axle - ArchRadius);
            float3 frontLow = side.Sill.At(axle + ArchRadius), frontTop = side.Crease.At(axle + ArchRadius);
            float3 innerRearLow = Point(HousingX, rearLow.y, rearLow.z), innerRearTop = Point(HousingX, rearTop.y + rise, rearTop.z);
            float3 innerFrontLow = Point(HousingX, frontLow.y, frontLow.z), innerFrontTop = Point(HousingX, frontTop.y + rise, frontTop.z);

            model.AddQuad(innerRearLow, innerRearTop, innerFrontTop, innerFrontLow, None);
            model.AddQuad(rearLow, rearTop, innerRearTop, innerRearLow, None);
            model.AddQuad(innerFrontLow, innerFrontTop, frontTop, frontLow, None);
        }

        // The fold is slanted: an upright one would look like one more gap between two doors
        private static void AddDentedDoor(ref WireModel model, in Side side, float from, float to, float fadeTo)
        {
            float3 sill = side.Sill.At(side.DoorFold.x), crease = side.Crease.At(side.DoorFold.y), belt = side.Belt.At(side.DoorFold.z);

            // Each panel starts at the corner that lets it bulge outward, away from the lining behind it
            model.AddQuad(side.Crease.At(from), crease, sill, side.Sill.At(from), Bend, Detail, Frame, Full);
            model.AddQuad(sill, crease, side.Crease.At(to), side.Sill.At(to), Detail, Bend, fadeTo, Frame);
            model.AddQuad(side.Crease.At(from), side.Belt.At(from), belt, crease, Full, Frame, Detail, Bend);
            model.AddQuad(belt, side.Belt.At(to), side.Crease.At(to), crease, Frame, fadeTo, Bend, Detail);
        }

        // What the open door does not cover any more: the upper side of the sill and
        // the front of the door behind it
        private static void AddDoorway(ref WireModel model, in Side side)
        {
            model.AddBand(side.Sill, DoorStep(), DoorSplit, FrontDoor, Frame, None, None, None);
            float3 low = side.Sill.At(DoorSplit), top = side.Belt.At(DoorSplit), inward = Point(-0.08f, 0f, 0f);
            model.AddQuad(low, top, top + inward, low + inward, None);
        }

        // The edge of the floor in the open doorway
        private static WirePath DoorStep() => new WirePath { { 0.735f, FloorY, DoorSplit }, { 0.755f, FloorY, 0.5f }, { 0.82f, FloorY, FrontDoor } };

        // Corners from the bottom (0) to the top (2): left, right, and where the tail is bent
        private static void AddTail(ref WireModel model, in Side right, in Side left)
        {
            float3 l0 = Opposite(left.Sill.Start), l1 = Opposite(left.Crease.Start), l2 = Opposite(left.Belt.Start);
            float3 r0 = right.Sill.Start, r1 = right.Crease.Start, r2 = right.Belt.Start;
            float3 m0 = TailLow, m1 = Point(0.30f, 0.60f, -2.20f), m2 = TailTop;
            float3 a1 = Point(-0.40f, 0.60f, -2.20f), a2 = Point(-0.40f, 0.90f, -2.12f);

            // Behind the bumper
            model.AddQuad(l0, l1, m1, m0, Full, Full, Detail, Frame);
            model.AddQuad(m0, m1, r1, r0, Detail, Full, Full, Frame);

            // The middle between the housings of the lights
            model.AddQuad(l1, l2, a2, a1);
            model.AddQuad(a1, a2, m2, m1);
            model.AddQuad(m1, m2, r2, r1);

            // The lid of the trunk
            model.AddQuad(Opposite(left.Trunk.Start), Opposite(left.Trunk.End), TrunkBuckle, m2, Full, Frame, Seam, Full);
            model.AddQuad(m2, TrunkBuckle, right.Trunk.End, right.Trunk.Start, Seam, Frame, Full, Full);
        }

        // Corners as in the tail
        private static void AddNose(ref WireModel model, in Side right, in Side left)
        {
            float3 l0 = Opposite(left.Sill.End), l1 = Opposite(left.Crease.End), l2 = Opposite(left.Belt.End);
            float3 r0 = right.Sill.End, r1 = right.Crease.End, r2 = right.Belt.End;
            float3 m0 = NoseLow, m1 = Point(0.10f, 0.58f, 1.61f), m2 = NoseTop;
            float3 a1 = math.lerp(l1, m1, 0.5f), a2 = math.lerp(l2, m2, 0.5f);
            float3 b1 = math.lerp(r1, m1, 0.6f), b2 = math.lerp(r2, m2, 0.6f);

            // Behind the bumper
            model.AddQuad(r0, r1, m1, m0, Full, Full, Detail, Frame);
            model.AddQuad(m0, m1, l1, l0, Detail, Full, Full, Frame);

            // The grille between the housings of the lights
            model.AddQuad(r1, r2, b2, b1);
            model.AddQuad(b1, b2, m2, m1, Full, Full, Seam, Full);
            model.AddQuad(m1, m2, a2, a1, Seam, Full, Full, Full);
            model.AddQuad(a1, a2, l2, l1);
        }

        // The hood does not cover it any more
        private static void AddEngineBay(ref WireModel model, in Side right, in Side left)
        {
            WirePath leftBay = left.Bay.Opposite();
            float3 l0 = Point(-0.57f, NoseTop.y, Cowl), r0 = Point(0.57f, NoseTop.y, Cowl), l1 = leftBay.End, r1 = right.Bay.End;

            // Its floor, up to the bent edge of the nose, and its walls
            model.AddTriangle(l0, l1, NoseTop, None, Full, None);
            model.AddTriangle(l0, NoseTop, r0, None, None, None);
            model.AddTriangle(r0, NoseTop, r1, None, Full, None);
            model.AddQuad(r0, right.Bay.Start, leftBay.Start, l0, None);
            model.AddBand(right.Bay, new WirePath { r0, r1 }, Cowl, r1.z, Full, None, None, None);
            model.AddBand(new WirePath { l0, l1 }, leftBay, Cowl, l1.z, None, Full, None, None);

            // The engine
            float3 low = Point(0f, NoseTop.y, 1.18f), top = Point(0f, 0.94f, 1.22f);
            model.AddBlock(low, new float2(0.20f, 0.16f), top, new float2(0.16f, 0.10f), Detail);
        }

        // Popped up like a tent: from the rear edge (0) over the ridge (1) to the front
        // edge (2), on the left, in the middle and on the right. Its underside can be
        // seen too
        private static void AddHood(ref WireModel model)
        {
            float3 l0 = Point(-0.68f, 0.92f, 0.99f), c0 = Point(-0.03f, 0.92f, 1.00f), r0 = Point(0.64f, 0.92f, 0.99f);
            float3 l1 = Point(-0.74f, 1.24f, 1.32f), c1 = Point(-0.06f, 1.13f, 1.40f), r1 = Point(0.58f, 1.28f, 1.38f);
            float3 l2 = Point(-0.72f, 0.97f, 1.84f), c2 = Point(-0.04f, 0.81f, 1.74f), r2 = Point(0.50f, 0.92f, 1.82f);

            model.AddQuad(l0, l1, c1, c0, Frame, Ridge, Seam, Frame);
            model.AddQuad(c0, c1, r1, r0, Seam, Ridge, Frame, Frame);
            model.AddQuad(l1, l2, c2, c1, Frame, Frame, Seam, Ridge);
            model.AddQuad(c1, c2, r2, r1, Seam, Frame, Frame, Ridge);

            model.AddQuad(l0, c0, c1, l1, Frame, Seam, Full, Frame);
            model.AddQuad(c0, r0, r1, c1, Frame, Frame, Full, Seam);
            model.AddQuad(l1, c1, c2, l2, Full, Seam, Frame, Frame);
            model.AddQuad(c1, r1, r2, c2, Full, Frame, Frame, Seam);
        }

        private static void AddWheels(ref WireModel model)
        {
            model.Mirrored = true;
            AddTire(ref model, Point(0.875f, 0.28f, RearAxle), WheelRadius, WheelWidth);
            AddTire(ref model, Point(0.84f, 0.24f, FrontAxle), WheelRadius, WheelWidth);
            model.Mirrored = false;

            // Of the rear right wheel only the brake is left
            float3 hub = Point(0.74f, 0.29f, RearAxle), axis = Point(1f, 0f, 0f), up = Point(0f, 1f, 0f);
            model.AddTube(hub, axis, up, 0.14f, 0.04f, 8, Seam, Detail);
            model.AddRing(hub, axis, up, 0.05f, 0.14f, 8, Detail, Seam);
            model.AddRing(hub, axis, up, 0f, 0.05f, 8, None, Detail);

            // The front right one is bent
            Attach(ref model, Point(0.775f, 0.41f, FrontAxle - 0.02f), math.mul(quaternion.RotateY(0.35f), quaternion.RotateZ(0.32f)));
            AddTire(ref model, float3.zero, WheelRadius, WheelWidth);
        }

        private static void AddLooseParts(ref WireModel model)
        {
            // The driver's door hangs on its lower hinge, down to the road
            model.Mirrored = true;
            Attach(ref model, Point(-0.835f, 0.21f, 0.98f),
                math.mul(quaternion.RotateY(0.17f), math.mul(quaternion.RotateX(-0.36f), quaternion.RotateZ(0.10f))));
            AddLooseDoor(ref model);
            model.Mirrored = false;

            // The license plate hangs on its left screw
            Attach(ref model, Point(-0.27f, 0.86f, -2.14f), math.mul(quaternion.RotateX(0.26f), quaternion.RotateZ(-0.38f)));
            model.AddQuad(Point(-0.02f, -0.12f, 0f), Point(-0.02f, 0.02f, 0f), Point(0.32f, 0.02f, 0f), Point(0.32f, -0.12f, 0f), Seam);

            // The rear bumper hangs on its left end
            Attach(ref model, Point(-0.86f, 0.42f, -2.225f), quaternion.RotateZ(-0.133f));
            AddBumper(ref model, 0f, 1.69f);

            // The front bumper is broken in the middle, and its right half lies on the road
            Attach(ref model, Point(0.12f, 0.20f, 1.82f), math.mul(quaternion.RotateY(math.PI + 0.44f), quaternion.RotateZ(0.11f)));
            AddBumper(ref model, -0.04f, 1.03f);
            Attach(ref model, Point(0.12f, 0.20f, 1.79f), math.mul(quaternion.RotateY(math.PI - 0.47f), quaternion.RotateZ(0.20f)));
            AddBumper(ref model, -0.83f, 0.04f);
        }

        // Starts at its lower hinge, as on the right side
        private static void AddLooseDoor(ref WireModel model)
        {
            const float length = 0.96f;
            float3 along = Point(0f, 0f, length), inward = Point(-0.09f, 0f, 0f);
            float3 low = -along, crease = low + Point(0.02f, 0.48f, 0f), top = low + Point(-0.03f, 0.665f, 0f);

            AddWall(ref model, low, crease, along, inward, Frame, Bend);
            AddWall(ref model, crease, top, along, inward, Bend, Full);
            model.AddQuad(top, top + inward, top + inward + along, top + along);
            AddHandle(ref model, crease + Point(-0.01f, 0.08f, 0.10f));
        }

        // From one end to the other, seen from outside from the left to the right
        private static void AddBumper(ref WireModel model, float from, float to)
        {
            float3 low = Point(from, 0f, 0f), top = Point(from, 0.18f, 0f), along = Point(to - from, 0f, 0f), inward = Point(0f, 0f, 0.09f);
            AddWall(ref model, low, top, along, inward, Frame, Full);
            model.AddQuad(top, top + inward, top + inward + along, top + along);
        }

        // Both sides and both ends of a part that is loose. Its outer side starts on the left
        private static void AddWall(
            ref WireModel model, float3 low, float3 top, float3 along, float3 inward, float fadeLow, float fadeTop)
        {
            model.AddQuad(low, top, top + along, low + along, Full, fadeTop, Full, fadeLow);
            model.AddQuad(low + along, top + along, top + along + inward, low + along + inward, Full, fadeTop, Full, fadeLow);
            model.AddQuad(low + along + inward, top + along + inward, top + inward, low + inward, Full, fadeTop, Full, fadeLow);
            model.AddQuad(low + inward, top + inward, top, low, Full, fadeTop, Full, fadeLow);
        }

        /// <summary>
        /// Adds what can be seen through the windows.
        /// </summary>
        public static void AddInterior(ref WireModel model)
        {
            Side right = RightSide(), left = LeftSide();
            Attach(ref model, float3.zero, quaternion.identity);

            var rightFloor = new WirePath { { 0.76f, FloorY, RearWindow }, { 0.76f, FloorY, 0f }, { 0.60f, FloorY, 0.45f }, { 0.74f, FloorY, FrontDoor } };
            WirePath step = DoorStep();
            var leftFloor = new WirePath { { 0.80f, FloorY, RearWindow }, { 0.78f, FloorY, -0.40f }, { 0.65f, FloorY, -0.01f }, step[0], step[1], step[2] };

            // Doors from inside
            model.AddBand(Ledge(right.Belt), rightFloor, RearWindow, FrontDoor, None, None, None, None);
            model.Mirrored = true;
            model.AddBand(Ledge(left.Belt), leftFloor, RearWindow, -0.01f, None, None, None, None);
            model.Mirrored = false;

            // The seats on the right are pushed down like the roof above them
            for (int side = 0; side < 2; side++)
            {
                model.Mirrored = side == 1;
                AddSeat(ref model, Point(0.36f, FloorY, 0.10f), side == 1 ? 0.22f : 0.12f);
                AddHeadrest(ref model, Point(0.38f, side == 1 ? 0.97f : 0.90f, -1.10f));
            }
            model.Mirrored = false;

            // Floor
            model.AddBand(rightFloor, leftFloor.Opposite(), RearDoor, FrontDoor, None, None, None, None);

            // Rear bench, the shelf behind it, and what closes the gap up to the lid of the trunk
            AddBench(ref model, Point(0f, FloorY, -0.72f), 0.57f, 0.22f, 0.67f);
            var shelf = new WirePath { { 0.76f, 0.92f, RearWindow }, { 0.76f, 0.92f, -1.12f } };
            model.AddAcross(shelf, shelf.Start.z, shelf.End.z, None, None, None);
            model.AddPanel(new WireOutline
            {
                { shelf.Start, None }, { right.Trunk.End, None }, { TrunkBuckle, None },
                { Opposite(left.Trunk.End), None }, { Opposite(shelf.Start), None }
            });

            // The dashboard, and the wall to the engine behind it, up to the fenders
            float3 l0 = Opposite(leftFloor.End), l1 = Opposite(left.Feet.End), r0 = rightFloor.End, r1 = right.Feet.End;
            model.AddQuad(l0, l1, r1, r0, None);
            model.AddQuad(l0, Opposite(left.Crease.At(FrontDoor)), Opposite(left.Belt.At(FrontDoor)), l1, None);
            model.AddTriangle(r0, r1, right.Belt.At(FrontDoor), None, None, None);
            AddDashboard(ref model, Point(0f, FloorY, 0.82f), 0.68f, 0.58f, 0.37f);
            Detach(ref model);
        }
    }
}

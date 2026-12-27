// ============================================================================
// Nightflow - Sedan Model
// A flat four-door from the eighties: the player's car, traffic and police
// ============================================================================

using Unity.Mathematics;
using static Nightflow.Utilities.CarParts;

namespace Nightflow.Utilities
{
    /// <summary>
    /// 4.5 m long, 1.8 m wide, 1.4 m high. See <see cref="CarParts"/>.
    ///
    /// A dent moves every corner on its own. So panels that meet share their
    /// corners: one that ends in the middle of its neighbor's edge would leave
    /// it there and open a gap.
    /// </summary>
    public static class SedanModel
    {
        private const float Rear = -2.25f;
        private const float Front = 2.25f;
        private const float TailTop = -2.17f;       // The tail leans forward
        private const float NoseTop = 2.11f;
        private const float RearAxle = -1.34f;
        private const float FrontAxle = 1.36f;
        private const float WheelRadius = 0.31f;
        private const float DoorSplit = 0f;         // Between the front and the rear door
        private const float SillY = 0.20f;          // Below the doors
        private const float FloorY = 0.28f;
        private const float LightsLow = 0.79f;      // The housing of the tail lights
        private const float LightsHigh = 0.93f;

        // The wheel arches have corners at the same angles as the wheels, 15, 45 and
        // 75 degrees: this far from the axle, both along the body and up
        private const float ArchFar = 0.357f;
        private const float ArchMiddle = 0.262f;
        private const float ArchNear = 0.096f;
        private const float ArchFoot = WheelRadius + ArchNear;

        // Where the arches end. The doors are between them.
        private const float RearCorner = RearAxle - ArchFar;
        private const float RearDoor = RearAxle + ArchFar;
        private const float FrontDoor = FrontAxle - ArchFar;
        private const float FrontCorner = FrontAxle + ArchFar;

        // Corners on the crease above the arches: this far from the axle, and where the
        // tail and the nose begin
        private const float ArchTop = 0.126f;
        private const float ArchShoulder = 0.33f;
        private const float TailSide = -1.87f;
        private const float NoseSide = FrontAxle + ArchShoulder;

        // The panels across the car are split this far from the middle
        private const float TailFold = 0.32f;       // Between the lamps
        private const float HoodFold = 0.45f;
        private const float GrilleSide = 0.36f;

        // Lines along the right side, from the rear to the front

        private static WirePath Sill() => new WirePath
        {
            { 0.79f, 0.50f, TailTop }, OnSide(ArchFoot, RearCorner),
            OnSide(SillY, RearDoor), OnSide(SillY, DoorSplit), OnSide(SillY, FrontDoor),
            OnSide(0.24f, FrontCorner), { 0.77f, 0.26f, 2.18f }
        };

        // Along the doors, above the sill
        private static WirePath Skirt() => new WirePath { OnSide(0.33f, RearDoor), OnSide(0.33f, FrontDoor) };

        private static WirePath Crease()
        {
            var crease = new WirePath
            {
                { 0.88f, LightsLow, Rear }, OnSide(0.775f, RearDoor), OnSide(0.75f, FrontDoor),
                OnSide(0.71f, NoseSide), { 0.80f, 0.55f, Front }
            };

            // The same with the corners it shares with the panels around the wheels
            return new WirePath
            {
                crease.Start, crease.At(TailSide), crease.At(RearAxle - ArchShoulder), crease.At(RearAxle - ArchTop),
                crease.At(RearAxle + ArchTop), crease.At(RearDoor), crease.At(FrontDoor), crease.At(FrontAxle - ArchTop),
                crease.At(FrontAxle + ArchTop), crease.At(NoseSide), crease.End
            };
        }

        // The lower edge of the side windows and what continues it
        private static WirePath Belt() => new WirePath
        {
            { 0.85f, LightsHigh, TailTop }, { 0.87f, 0.925f, RearDoor }, { 0.8625f, 0.90f, DoorSplit },
            { 0.855f, 0.875f, FrontDoor }, { 0.78f, 0.67f, NoseTop }
        };

        private static WirePath PillarFeet(in WirePath belt) => new WirePath
        {
            { 0.74f, 0.955f, -1.62f }, belt.At(RearDoor),   // Rear window to rear door
            belt.At(-0.035f), belt.At(0.035f),              // Between the doors
            belt.At(FrontDoor), { 0.72f, 0.885f, 1.10f }    // Front door to windshield
        };

        private static WirePath PillarHeads() => new WirePath
        {
            { 0.66f, 1.40f, -0.86f }, { 0.70f, 1.385f, -0.70f },
            { 0.70f, 1.385f, -0.07f }, { 0.70f, 1.385f, -0.01f },
            { 0.70f, 1.385f, 0.27f }, { 0.66f, 1.40f, 0.33f }
        };

        private static WirePath Roof(in WirePath heads) => new WirePath { heads[0], heads[1], heads[4], heads[5] };

        // The side is flat below the crease, from one wheel arch to the other, and
        // leans out a little
        private static float3 OnSide(float y, float z) => Point(0.875f + 0.026f * y, y, z);

        /// <summary>
        /// Adds the body: everything but the windows.
        /// </summary>
        public static void AddBody(ref WireModel model) => AddBody(ref model, model.Color);

        /// <summary>
        /// The same in two tones: the doors and the roof have a color of their own.
        /// </summary>
        public static void AddBody(ref WireModel model, float4 doorColor)
        {
            float4 color = model.Color;
            WirePath sill = Sill(), crease = Crease(), belt = Belt();
            WirePath feet = PillarFeet(belt), heads = PillarHeads(), roof = Roof(heads), lining = roof.Opposite();
            float3 trunkEnd = Point(0.73f, LightsHigh, TailTop), hoodEnd = Point(0.62f, 0.67f, NoseTop);
            float3 grilleLow = Point(GrilleSide, 0.55f, Front), grilleTop = Point(GrilleSide, 0.67f, NoseTop);
            float3 tailLow = Point(TailFold, crease.Start.y, crease.Start.z), tailTop = Point(TailFold, LightsHigh, TailTop);

            for (int side = 0; side < 2; side++)
            {
                model.Mirrored = side == 1;

                // Both fenders, and their tops. The pillars on them belong to the same
                // panels, so the glow of the belt line does not end at their feet.
                model.AddQuad(sill.Start, crease.Start, crease.At(TailSide), sill.At(RearCorner), Full, Bend, None, Frame);
                AddArch(ref model, crease, RearAxle, 1f, TailSide);
                model.AddBand(crease, belt, Rear, RearDoor, Bend, Full, Full, Full);
                model.AddPanel(new WireOutline
                {
                    { feet[0], Full }, { heads[0], None }, { heads[1], Frame },
                    { feet[1], Ridge }, { belt.Start, Frame }, { trunkEnd, None }
                });

                model.AddQuad(sill.At(FrontCorner), OnSide(ArchFoot, FrontCorner), crease.End, sill.End, Frame, None, Full, Frame);
                AddArch(ref model, crease, FrontAxle, -1f, Front);
                model.AddBand(crease, belt, FrontDoor, Front, Bend, Full, Full, Full);
                model.AddPanel(new WireOutline
                {
                    { feet[4], Frame }, { heads[4], None }, { heads[5], Frame },
                    { feet[5], None }, { hoodEnd, Full }, { belt.End, Ridge }
                });

                // The pillar between the doors, and all of them from inside
                model.AddQuad(feet[2], heads[2], heads[3], feet[3], Frame, None, Frame, None);
                AddPillarsInside(ref model, feet, heads);
                AddWindowEdge(ref model, feet[0], heads[0]);

                // Housings of the lamps, with the corners of the hood and the trunk lid. The
                // one in the tail stays dark: its lines belong to the panels around it.
                model.AddPanel(new WireOutline
                {
                    { crease.End, Full }, { belt.End, Full }, { hoodEnd, Full }, { grilleTop, Full }, { grilleLow, Full }
                });
                model.AddPanel(new WireOutline
                {
                    { tailLow, None }, { tailTop, None }, { trunkEnd, None }, { belt.Start, Full }, { crease.Start, None }
                });

                // The housings of the wheels end where the body does. The rear door goes further
                // down than the fender behind the wheel: a wall of its own closes its end.
                AddWheel(ref model, Point(0.88f, WheelRadius, RearAxle), WheelRadius, 0.24f, ArchFar, ArchFoot);
                model.AddQuad(
                    Point(0.76f, SillY, RearDoor), Point(0.76f, ArchFoot, RearDoor),
                    Point(0.88f, ArchFoot, RearDoor), Point(0.88f, SillY, RearDoor), None);
                AddWheel(ref model, Point(0.88f, WheelRadius, FrontAxle), WheelRadius, 0.22f, ArchFar, SillY);
                AddMirror(ref model, Point(0.95f, 0.89f, 0.74f), 0.17f, 0.11f);

                // The tops of the doors, inside the windows
                model.AddBand(belt, Ledge(belt), RearDoor, FrontDoor, Full, None, None, None);

                model.Color = doorColor;
                AddDoor(ref model, sill, crease, belt, RearDoor, DoorSplit, Full, None);
                AddDoor(ref model, sill, crease, belt, DoorSplit, FrontDoor, None, Full);
                AddHandle(ref model, Point(0.89f, 0.845f, -0.88f));
                AddHandle(ref model, Point(0.887f, 0.83f, 0.09f));
                model.Color = color;
            }

            // The roof and its lining are split at the pillars between the doors
            model.Mirrored = false;
            model.Color = doorColor;
            model.AddAcross(roof, roof.Start.z, heads[2].z, Frame, Frame, None);
            model.AddAcross(roof, heads[2].z, roof.End.z, Frame, None, Frame);
            model.AddAcross(lining, lining.Start.z, heads[2].z, Frame, Frame, None);
            model.AddAcross(lining, heads[2].z, lining.End.z, Frame, None, Frame);
            model.Color = color;

            // Tail with the license plate. Above it, between the tail lights, is dark too.
            AddFolded(ref model, sill.Start, crease.Start, TailFold, TailFold, Full, Frame, Frame);
            model.AddQuad(Opposite(tailLow), Opposite(tailTop), tailTop, tailLow, None);
            float3 plateLow = Point(0.19f, 0.58f, -2.207f), plateHigh = Point(0.19f, 0.70f, -2.24f);
            model.AddQuad(Opposite(plateLow), Opposite(plateHigh), plateHigh, plateLow, Seam);

            // Trunk lid, hood, grille and front bumper
            AddFolded(ref model, trunkEnd, feet[0], TailFold, TailFold, Seam, Frame, Frame);
            AddFolded(ref model, feet[5], hoodEnd, HoodFold, GrilleSide, Full, Frame, Full, Bend);
            model.AddQuad(grilleLow, grilleTop, Opposite(grilleTop), Opposite(grilleLow));
            AddFolded(ref model, crease.End, sill.End, GrilleSide, GrilleSide, Full, Full, Frame);

            // Underside
            AddJoint(ref model, Opposite(sill.Start), Opposite(sill.At(RearCorner)), -TailFold, None);
            model.AddAcross(sill.Opposite(), RearCorner, FrontCorner, None, None, None);
            AddJoint(ref model, sill.End, sill.At(FrontCorner), GrilleSide, None);
        }

        // The body between a wheel and the crease. Its parts meet where the glow of the
        // arch's edges is the same on both sides. "ahead" is 1 where the door is in front
        // of the wheel and -1 where it is behind it; "end" is the other end.
        private static void AddArch(ref WireModel model, in WirePath crease, float axle, float ahead, float end)
        {
            // From the foot next to the door over the wheel
            float3 foot = OnSide(ArchFoot, axle + ahead * ArchFar);
            float3 corner = OnSide(WheelRadius + ArchMiddle, axle + ahead * ArchMiddle);
            float3 top = OnSide(WheelRadius + ArchFar, axle + ahead * ArchNear);
            float3 farTop = OnSide(WheelRadius + ArchFar, axle - ahead * ArchNear);
            float3 farCorner = OnSide(WheelRadius + ArchMiddle, axle - ahead * ArchMiddle);
            float3 farFoot = OnSide(ArchFoot, axle - ahead * ArchFar);

            float3 door = crease.At(axle + ahead * ArchFar), over = crease.At(axle + ahead * ArchTop);
            float3 farOver = crease.At(axle - ahead * ArchTop), shoulder = crease.At(axle - ahead * ArchShoulder);

            // The door is so close that the arch's corner is within the glow of its line:
            // there one panel has both
            bool isTurned = ahead < 0f;
            AddArchPart(ref model, new WireOutline { { door, Full }, { foot, Frame }, { corner, Frame }, { top, None }, { over, Bend } }, isTurned);
            AddArchPart(ref model, new WireOutline { { over, None }, { top, Frame }, { farTop, None }, { farOver, Bend } }, isTurned);
            AddArchPart(ref model, new WireOutline { { farOver, None }, { farTop, Frame }, { farCorner, None }, { shoulder, Bend } }, isTurned);
            AddArchPart(ref model, new WireOutline { { shoulder, None }, { farCorner, Frame }, { farFoot, None }, { crease.At(end), Bend } }, isTurned);
        }

        // A door with the sill below it
        private static void AddDoor(
            ref WireModel model, in WirePath sill, in WirePath crease, in WirePath belt,
            float rear, float front, float fadeSillRear, float fadeSillFront)
        {
            WirePath skirt = Skirt();
            model.AddBand(sill, skirt, rear, front, Frame, Seam, fadeSillRear, fadeSillFront);
            model.AddBand(skirt, crease, rear, front, Seam, Bend, Full, Full);
            model.AddBand(crease, belt, rear, front, Bend, Frame, Full, Full);
        }

        // A panel from one side of the car to the other, in three parts. "from" and "to"
        // are its corners on the right, in the order up the tail, over the car and down
        // the nose. The folds are this far from the middle there.
        private static void AddFolded(
            ref WireModel model, float3 from, float3 to, float foldFrom, float foldTo,
            float fadeSides, float fadeFrom, float fadeTo, float fadeFolds = None)
        {
            float3 innerFrom = Point(foldFrom, from.y, from.z), innerTo = Point(foldTo, to.y, to.z);
            model.AddQuad(innerFrom, innerTo, to, from, fadeFolds, fadeTo, fadeSides, fadeFrom);
            model.AddQuad(Opposite(innerFrom), Opposite(innerTo), innerTo, innerFrom, fadeFolds, fadeTo, fadeFolds, fadeFrom);
            model.AddQuad(
                Opposite(from), Opposite(to), Opposite(innerTo), Opposite(innerFrom),
                fadeSides, fadeTo, fadeFolds, fadeFrom);
        }

        // Joins the edge of such a panel to a straight edge in front of it, which has no
        // corners at the folds. Faces up, or down with the points on the left side. With
        // the straight edge behind the other one it is the other way around.
        private static void AddJoint(ref WireModel model, float3 folded, float3 straight, float fold, float fadeStraight)
        {
            float3 inner = Point(fold, folded.y, folded.z);
            model.AddQuad(Opposite(inner), Opposite(straight), straight, inner, None, fadeStraight, None, None);
            model.AddTriangle(inner, straight, folded, None, None, None);
            model.AddTriangle(Opposite(folded), Opposite(straight), Opposite(inner), None, None, None);
        }

        /// <summary>
        /// Adds what can be seen through the windows.
        /// </summary>
        public static void AddInterior(ref WireModel model)
        {
            WirePath belt = Belt(), feet = PillarFeet(belt);
            var floor = new WirePath
            {
                // It rises over the rear axle, like the underside of the body
                { 0.80f, 0.42f, feet.Start.z }, { 0.80f, FloorY, RearDoor }, { 0.80f, FloorY, DoorSplit },
                { 0.80f, FloorY, FrontDoor }, { 0.80f, FloorY, feet.End.z }
            };

            for (int side = 0; side < 2; side++)
            {
                model.Mirrored = side == 1;
                model.AddBand(Ledge(belt), floor, floor.Start.z, floor.End.z, None, None, None, None);
                AddSeat(ref model, Point(0.37f, FloorY, 0.10f), 0.17f);
                AddHeadrest(ref model, Point(0.38f, 0.93f, -1.09f));
            }

            model.Mirrored = false;
            model.AddAcross(floor, floor.Start.z, floor.End.z, None, None, None);

            // The shelf under the rear window, the back of the bench and its cushion
            var bench = new WirePath
            {
                { 0.86f, 0.922f, -1.04f }, { 0.81f, 0.50f, -0.92f }, { 0.81f, 0.47f, -0.45f }, { 0.80f, FloorY, -0.42f }
            };
            AddJoint(ref model, feet[0], bench.Start, TailFold, Full);
            model.AddAcross(bench, bench[0].z, bench[1].z, Seam, Full, Seam);
            model.AddAcross(bench, bench[1].z, bench[2].z, Seam, Seam, Seam);
            model.AddAcross(bench, bench[2].z, bench[3].z, None, Seam, None);

            // The dashboard, up to the foot of the windshield
            var dashboard = new WirePath { { 0.80f, FloorY, 0.76f }, { 0.83f, 0.72f, 0.78f }, feet[4] };
            model.AddAcross(dashboard, dashboard[0].z, dashboard[1].z, None, None, Full);
            model.AddAcross(dashboard, dashboard[1].z, dashboard[2].z, None, Full, None);
            AddJoint(ref model, Opposite(feet[5]), Opposite(feet[4]), -HoodFold, None);
            AddSteeringWheel(ref model, Point(-0.37f, 0.84f, 0.55f));

            var mirror = new float2(0.11f, 0.01f);
            model.AddBlock(Point(0f, 1.25f, 0.1f), mirror, Point(0f, 1.31f, 0.1f), mirror, Seam);
        }

        /// <summary>
        /// Adds the lamps, for the light shader.
        /// </summary>
        public static void AddLamps(ref WireModel model, float4 headlight, float4 taillight)
        {
            const int lampsPerSide = 3;

            for (int side = 0; side < 2; side++)
            {
                model.Mirrored = side == 1;
                model.Color = Dimmed(taillight, 0.75f);
                for (int i = 0; i < lampsPerSide; i++)
                {
                    // They lean like the sides of the tail
                    float left = 0.34f + 0.16f * i, right = left + 0.115f;
                    model.AddLamp(
                        OnTail(left, 0.18f), OnTail(left - 0.02f, 0.82f),
                        OnTail(right - 0.02f, 0.82f), OnTail(right, 0.18f), 0.5f);
                }

                model.Color = headlight;
                model.AddLamp(
                    Point(0.76f, 0.575f, 2.245f), Point(0.745f, 0.64f, 2.165f),
                    Point(0.42f, 0.64f, 2.165f), Point(0.42f, 0.575f, 2.245f), 0.5f);
            }

            // A thin light joins both sides
            model.Mirrored = false;
            model.Color = Dimmed(taillight, 0.45f);
            model.AddLamp(OnTail(-0.30f, 0.3f), OnTail(-0.30f, 0.7f), OnTail(0.30f, 0.7f), OnTail(0.30f, 0.3f), new float2(0f, 0.8f));
        }

        private static float4 Dimmed(float4 color, float share) => new float4(color.xyz * share, color.w);

        // A point just in front of the housing of the tail lights. "share" goes from 0 at
        // its lower edge to 1 at the upper one.
        private static float3 OnTail(float x, float share)
        {
            return math.lerp(Point(x, LightsLow, Rear), Point(x, LightsHigh, TailTop), share) + Point(0f, 0.004f, -0.007f);
        }
    }
}

// ============================================================================
// Nightflow - SUV Model
// A tall, boxy off-roader from the eighties, for traffic
// ============================================================================

using Unity.Mathematics;
using static Nightflow.Utilities.CarParts;

namespace Nightflow.Utilities
{
    /// <summary>
    /// 4.8 m long, 2 m wide, 1.8 m high. See <see cref="CarParts"/>.
    /// </summary>
    public static class SuvModel
    {
        private const float Rear = -2.40f;          // Ends of the bumpers
        private const float Front = 2.40f;
        private const float Tail = -2.24f;          // Ends of the body between them
        private const float Nose = 2.25f;
        private const float HoodEnd = 2.22f;
        private const float RearAxle = -1.40f;
        private const float FrontAxle = 1.54f;
        private const float WheelRadius = 0.37f;
        private const float DoorSplit = 0f;         // Between the front and the rear door
        private const float FrontDoorEnd = 0.96f;
        private const float BenchBack = -0.86f;     // Where the luggage floor ends

        private const float SillY = 0.33f;
        private const float WaistY = 0.55f;         // Top of the bumpers
        private const float ArchY = 0.82f;
        private const float BeltY = 1.09f;          // Lower edge of the windows
        private const float FloorY = 0.42f;
        private const float RailY = 1.82f;

        // The wheel arches are trapezoids. Half their length at the sill, the waist and the top:
        private const float ArchFoot = 0.50f;
        private const float ArchWaist = 0.41f;
        private const float ArchTop = 0.30f;

        // The lines that halve the corners of an arch lean this much between the arch's
        // top and the belt, and twice as much from the waist, which is twice as far down
        private const float ArchMiter = 0.18f;

        // Lines along the right side, from the rear to the front

        // The lower edge of the body, up the wheel arches to the waist
        private static WirePath Sill() => new WirePath
        {
            { 0.91f, 0.36f, Rear }, { 0.96f, SillY, RearAxle - ArchFoot }, { 1f, WaistY, RearAxle - ArchWaist },
            { 1f, WaistY, RearAxle + ArchWaist }, { 0.96f, SillY, RearAxle + ArchFoot },
            { 0.96f, SillY, FrontAxle - ArchFoot }, { 1f, WaistY, FrontAxle - ArchWaist },
            { 1f, WaistY, FrontAxle + ArchWaist }, { 0.96f, SillY, FrontAxle + ArchFoot }, { 0.91f, 0.36f, Front }
        };

        // Around the car in the height of the bumpers, and over the wheels
        private static WirePath Waist() => new WirePath
        {
            { 0.94f, WaistY, Rear }, { 1f, WaistY, Tail }, { 1f, WaistY, RearAxle - ArchWaist },
            { 0.98f, ArchY, RearAxle - ArchTop }, { 0.98f, ArchY, RearAxle + ArchTop },
            { 1f, WaistY, RearAxle + ArchWaist }, { 1f, WaistY, FrontAxle - ArchWaist },
            { 0.98f, ArchY, FrontAxle - ArchTop }, { 0.98f, ArchY, FrontAxle + ArchTop },
            { 1f, WaistY, FrontAxle + ArchWaist }, { 1f, WaistY, Nose }, { 0.94f, WaistY, Front }
        };

        // The lower edge of the side windows and what continues it
        private static WirePath Belt() => new WirePath
        {
            { 0.95f, BeltY, Tail }, { 0.95f, 1.08f, FrontDoorEnd }, { 0.92f, 1.00f, HoodEnd }
        };

        // The upper edge of the side windows
        private static WirePath WindowTops() => new WirePath
        {
            { 0.835f, 1.645f, -1.94f }, { 0.835f, 1.635f, 0.43f }
        };

        private static WirePath RoofEdge() => new WirePath
        {
            { 0.8125f, 1.75f, -2.09f }, { 0.81f, 1.77f, -0.90f }, { 0.81f, 1.74f, 0.50f }
        };

        private static WirePath PillarFeet(in WirePath belt) => new WirePath
        {
            { 0.78f, BeltY, Tail }, belt.At(-2.05f),    // Rear window to luggage room
            belt.At(-1.18f), belt.At(-1.05f),           // Luggage room to rear door
            belt.At(-0.04f), belt.At(0.05f),            // Between the doors
            belt.At(0.84f), { 0.88f, 1.10f, 1.00f }     // Front door to windshield
        };

        private static WirePath PillarHeads(in WirePath tops, in WirePath roof) => new WirePath
        {
            { 0.69f, 1.645f, -2.113f }, tops.Start,
            tops.At(-1.18f), tops.At(-1.05f),
            tops.At(-0.04f), tops.At(0.05f),
            tops.End, roof.End
        };

        /// <summary>
        /// Adds the body: everything but the windows.
        /// </summary>
        public static void AddBody(ref WireModel model)
        {
            WirePath sill = Sill(), waist = Waist(), belt = Belt(), tops = WindowTops(), roof = RoofEdge();
            WirePath feet = PillarFeet(belt), heads = PillarHeads(tops, roof);
            var lining = new WirePath { heads.Start, tops.Start, tops.End, roof.End };
            var hood = new WirePath { feet.End, { 0.72f, 1.00f, HoodEnd } };
            var tailgate = new WirePath { { 0.78f, WaistY, Tail }, feet.Start };
            float3 grille = Point(0.46f, WaistY, Nose), grilleTop = Point(0.46f, 1.00f, HoodEnd);

            // Where the lines that halve the upper rear corners of the windows meet the roof
            float3 rearMiter = Point(0.78f, roof.Start.y, roof.Start.z), sideMiter = roof.At(-2.02f);

            for (int side = 0; side < 2; side++)
            {
                model.Mirrored = side == 1;

                AddLowerSide(ref model, sill, waist);
                AddUpperSide(ref model, waist, belt);

                // Around the windows: rear corner, frame above them, pillars
                model.AddPanel(new WireOutline { { feet[0], Frame }, { heads[0], None }, { rearMiter, Full }, { roof.Start, Full }, { belt.Start, Full } });
                model.AddPanel(new WireOutline { { belt.Start, Full }, { roof.Start, Full }, { sideMiter, None }, { heads[1], Frame }, { feet[1], None } });
                model.AddBand(tops, new WirePath { sideMiter, roof[1], roof.End }, sideMiter.z, roof.End.z, Frame, Full, None, None);
                for (int i = 2; i < feet.Length; i += 2)
                    model.AddQuad(feet[i], heads[i], heads[i + 1], feet[i + 1], Frame, None, Frame, None);
                AddPillarsInside(ref model, feet, heads);

                // Top of the front fender, from the foot of the pillar on
                model.AddTriangle(feet[6], feet[7], belt.At(FrontDoorEnd), None, None, None);
                model.AddBand(belt, new WirePath { belt.At(FrontDoorEnd), feet.End, hood.End }, FrontDoorEnd, HoodEnd, Full, Seam, None, Full);

                // Housings of the lights, with the turn signal below the headlight
                model.AddQuad(tailgate.Start, tailgate.End, belt.Start, waist.At(Tail));
                model.AddQuad(waist.At(Nose), belt.End, grilleTop, grille);
                model.AddQuad(Point(0.92f, 0.60f, 2.253f), Point(0.905f, 0.68f, 2.248f), Point(0.54f, 0.68f, 2.248f), Point(0.54f, 0.60f, 2.253f), Seam);

                AddWheel(ref model, Point(0.95f, WheelRadius, RearAxle), WheelRadius, 0.26f, ArchFoot, SillY);
                AddWheel(ref model, Point(0.95f, WheelRadius, FrontAxle), WheelRadius, 0.26f, ArchFoot, SillY);
                AddMirror(ref model, Point(1.04f, 1.10f, 0.72f), 0.19f, 0.16f);
                AddHandle(ref model, Point(0.985f, 0.97f, 0.07f));
                AddHandle(ref model, Point(0.985f, 0.97f, -1.00f));

                // Roof rail. Its feet end in the roof.
                float3 railRear = Point(0.64f, RailY, -1.85f), railFront = Point(0.64f, RailY, 0.05f);
                AddRod(ref model, Point(0.64f, 1.73f, -1.97f), railRear);
                AddRod(ref model, railRear, railFront);
                AddRod(ref model, railFront, Point(0.64f, 1.73f, 0.17f));
            }

            model.Mirrored = false;

            // Underside, roof with two bars between the rails, hood
            model.AddAcross(sill.Opposite(), Rear, Front, None, None, None);
            model.AddAcross(roof, roof.Start.z, roof.End.z, Full, Full, Frame);
            model.AddAcross(lining.Opposite(), lining.Start.z, lining.End.z, Frame, Frame, Frame);
            AddRod(ref model, Point(-0.64f, RailY, -1.45f), Point(0.64f, RailY, -1.45f));
            AddRod(ref model, Point(-0.64f, RailY, -0.50f), Point(0.64f, RailY, -0.50f));
            model.AddAcross(hood, hood.Start.z, HoodEnd, Seam, Frame, Full);
            model.AddAcross(new WirePath { { 0.44f, 1.10f, 1.06f }, { 0.40f, 1.01f, 2.18f } }, 1.06f, 2.18f, Bend, None, None);

            // Tail: bumper, tailgate with license plate and spare wheel, frame above its window
            AddUpright(ref model, Opposite(sill.Start), Opposite(waist.Start), Frame);
            model.AddAcross(waist, Rear, Tail);
            AddUpright(ref model, Opposite(tailgate.Start), Opposite(tailgate.End), Full, Frame);
            AddUpright(ref model, Opposite(heads.Start), Opposite(rearMiter), Frame, Full, None);
            model.AddQuad(Point(-0.67f, 0.63f, -2.247f), Point(-0.67f, 0.76f, -2.247f), Point(-0.25f, 0.76f, -2.247f), Point(-0.25f, 0.63f, -2.247f), Seam);
            AddTireOutside(ref model, Point(0.20f, 0.80f, Rear + 0.005f), Point(0f, 0f, -1f), 0.25f, 0.15f);

            // Nose: bumper, grille with two bars
            AddUpright(ref model, sill.End, waist.End, Frame);
            model.AddAcross(waist, Nose, Front);
            float3 bar = math.lerp(grille, grilleTop, 0.33f), upperBar = math.lerp(grille, grilleTop, 0.67f);
            AddUpright(ref model, grille, bar, Full, Detail);
            AddUpright(ref model, bar, upperBar, Detail, Detail);
            AddUpright(ref model, upperBar, grilleTop, Detail);
        }

        // Below the waist: the ends of the bumpers and the lower parts of the doors
        private static void AddLowerSide(ref WireModel model, in WirePath sill, in WirePath waist)
        {
            model.AddBand(sill, waist, Rear, RearAxle - ArchWaist, Frame, Full, Full, None);
            model.AddBand(sill, waist, RearAxle + ArchWaist, DoorSplit, Frame, Bend, None, Full);
            model.AddBand(sill, waist, DoorSplit, FrontDoorEnd, Frame, Bend, Full, Full);
            model.AddBand(sill, waist, FrontDoorEnd, FrontAxle - ArchWaist, Frame, Bend, Full, None);
            model.AddBand(sill, waist, FrontAxle + ArchWaist, Front, Frame, Full, None, Full);
        }

        // Between the waist and the belt. Around the wheel arches the panels meet on
        // lines that halve the arch's corners: there the glow of both sides is the same.
        private static void AddUpperSide(ref WireModel model, in WirePath waist, in WirePath belt)
        {
            // The rear arch cuts into the door
            const float rearDoorEnd = RearAxle + ArchTop;

            float3 foot = waist.At(RearAxle - ArchWaist), top = waist.At(RearAxle - ArchTop);
            float3 over = belt.At(RearAxle - ArchTop - ArchMiter), doorTop = belt.At(rearDoorEnd);
            model.AddTriangle(waist.At(Tail), belt.Start, foot, Full, None, Full);
            model.AddQuad(foot, belt.Start, over, top, None, Frame, None, Frame);
            model.AddQuad(top, over, doorTop, waist.At(rearDoorEnd), None, Frame, Full, Frame);

            foot = waist.At(RearAxle + ArchWaist);
            over = belt.At(RearAxle + ArchWaist + 2f * ArchMiter);
            model.AddQuad(waist.At(rearDoorEnd), doorTop, over, foot, Full, Frame, None, Frame);
            model.AddQuad(foot, over, belt.At(DoorSplit), waist.At(DoorSplit), None, Frame, Full, Bend);
            model.AddBand(waist, belt, DoorSplit, FrontDoorEnd, Bend, Frame, Full, Full);

            foot = waist.At(FrontAxle - ArchWaist);
            top = waist.At(FrontAxle - ArchTop);
            doorTop = belt.At(FrontDoorEnd);
            model.AddQuad(waist.At(FrontDoorEnd), doorTop, top, foot, Full, None, Frame, Bend);

            over = belt.At(FrontAxle + ArchTop + ArchMiter);
            model.AddQuad(top, doorTop, over, waist.At(FrontAxle + ArchTop), None, Full, None, Frame);
            foot = waist.At(FrontAxle + ArchWaist);
            model.AddQuad(waist.At(FrontAxle + ArchTop), over, belt.End, foot, None, Full, None, Frame);
            model.AddTriangle(foot, belt.End, waist.At(Nose), None, Full, Full);
        }

        // A rod so thin that its outlines melt into one line
        private static void AddRod(ref WireModel model, float3 from, float3 to)
        {
            const float thickness = 0.01f;
            float3 up = Point(0f, thickness, 0f);
            float3 side = math.normalize(math.cross(up, to - from)) * (thickness * 0.5f);
            model.AddQuad(from - side + up, to - side + up, to + side + up, from + side + up, Seam);
            model.AddQuad(from + side, from + side + up, to + side + up, to + side, Seam);
            model.AddQuad(to - side, to - side + up, from - side + up, from - side, Seam);
        }

        /// <summary>
        /// Adds what can be seen through the windows.
        /// </summary>
        public static void AddInterior(ref WireModel model)
        {
            WirePath belt = Belt(), feet = PillarFeet(belt);

            // The panels below the windows share their corners: through any slit between
            // them, the road would show. The luggage floor lies above the rear wheels.
            float3 benchTop = belt.At(BenchBack);
            var doorTops = new WirePath { benchTop, feet[6], feet.End };
            var floor = new WirePath { { 0.90f, FloorY, BenchBack }, { 0.90f, FloorY, feet.End.z } };
            float3 step = math.lerp(floor.Start, benchTop, 0.73f);
            var luggageFloor = new WirePath { { step.x, step.y, Tail }, step };

            for (int side = 0; side < 2; side++)
            {
                model.Mirrored = side == 1;
                model.AddBand(belt, luggageFloor, Tail, BenchBack, Full, Detail, None, None);
                model.AddBand(doorTops, floor, BenchBack, floor.End.z, Full, None, None, None);
                AddSeat(ref model, Point(0.42f, FloorY, 0.28f), 0.28f);
                AddHeadrest(ref model, Point(0.42f, 1.08f, -0.90f));
            }

            model.Mirrored = false;
            model.AddAcross(luggageFloor, Tail, BenchBack, Detail, None, Seam);
            model.AddAcross(floor, BenchBack, floor.End.z, None, None, None);

            // Inside of the tailgate, step down to the bench, wall to the engine
            AddUpright(ref model, luggageFloor.Start, belt.Start, None, None, None);
            AddUpright(ref model, floor.Start, step, None, None, None);
            AddUpright(ref model, Opposite(floor.End), Opposite(feet.End), None, None, None);

            // A suitcase and a bag
            float3 suitcase = Point(-0.36f, step.y, -1.72f), bag = Point(0.42f, step.y, -1.58f);
            model.AddBlock(suitcase, new float2(0.34f, 0.22f), suitcase + Point(0f, 0.24f, 0f), new float2(0.34f, 0.22f), Seam);
            model.AddBlock(bag, new float2(0.27f, 0.17f), bag + Point(0f, 0.33f, 0f), new float2(0.21f, 0.12f), Seam);

            AddBench(ref model, Point(0f, FloorY, -0.54f), 0.80f, 0.28f, 0.64f);
            AddDashboard(ref model, Point(0f, FloorY, 0.82f), 0.86f, 0.66f, 0.42f);
            model.AddBlock(Point(0f, 1.56f, 0.38f), new float2(0.12f, 0.01f), Point(0f, 1.63f, 0.38f), new float2(0.12f, 0.01f), Seam); // Mirror
        }

        /// <summary>
        /// Adds the lamps, for the light shader.
        /// </summary>
        public static void AddLamps(ref WireModel model, float4 headlight, float4 taillight)
        {
            for (int side = 0; side < 2; side++)
            {
                model.Mirrored = side == 1;
                model.Color = taillight;
                model.AddLamp(Point(0.81f, 0.60f, -2.248f), Point(0.81f, 1.05f, -2.248f), Point(0.925f, 1.05f, -2.248f), Point(0.965f, 0.60f, -2.248f), 0.5f);
                model.Color = headlight;
                model.AddLamp(Point(0.885f, 0.735f, 2.246f), Point(0.875f, 0.925f, 2.233f), Point(0.54f, 0.925f, 2.233f), Point(0.54f, 0.735f, 2.246f), 0.5f);
            }

            model.Mirrored = false;
        }
    }
}

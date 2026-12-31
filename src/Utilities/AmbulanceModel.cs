// ============================================================================
// Nightflow - Ambulance Model
// A van cab with a tall box for the patient behind it
// ============================================================================

using Unity.Mathematics;
using static Nightflow.Utilities.CarParts;
using static Nightflow.Utilities.EmergencyParts;

namespace Nightflow.Utilities
{
    /// <summary>
    /// 5.5 m long, 2.1 m wide, 2.2 m high and 2.4 m with the light bar.
    /// See <see cref="CarParts"/>.
    /// </summary>
    public static class AmbulanceModel
    {
        private const float Rear = -2.75f;
        private const float Front = 2.75f;
        private const float RearAxle = -1.85f;
        private const float FrontAxle = 2.07f;
        private const float WheelRadius = 0.37f;
        private const float WheelWidth = 0.26f;
        private const float ArchRadius = 0.44f;
        private const float FloorY = 0.56f;

        // Rear wall and front lean a little: by so much for every meter up
        private const float TailLean = 0.037f;
        private const float NoseLean = 0.095f;

        // The red stripe hides the joints between the lower and the upper panels
        private const float StripeY = 1.02f;        // Its middle
        private const float StripeHalfHeight = 0.04f;

        // The box
        private const float BoxFront = 0.62f;
        private const float BoxX = 1.05f;           // Half its width
        private const float SillY = 0.30f;
        private const float TailSillY = 0.40f;      // Behind the rear wheels the sill rises
        private const float BumperY = 0.56f;
        private const float EaveY = 2.04f;
        private const float RoofY = 2.20f;
        private const float RearDoorX = 0.80f;
        private const float WindowMargin = 0.13f;   // Width of a door around its window
        private const float SideDoorRear = -0.36f;
        private const float SideDoorFront = 0.494f; // Where the roof starts to slope down

        // The cab
        private const float CabDoorFront = 1.52f;
        private const float HoodRear = 1.64f;
        private const float FenderFront = 2.30f;    // From here on the cab gets narrower
        private const float NoseX = 0.85f;
        private const float NoseSillY = 0.36f;
        private const float NoseBumperY = 0.70f;
        private const float HoodY = 0.99f;          // At the front
        private const float GrilleX = 0.46f;        // The grille is between the headlights

        // Walls of the room inside the box. Further to the front it would stick out of the
        // slope.
        private const float RoomRear = -2.66f;
        private const float RoomFront = SideDoorFront;
        private const float RoomX = 1.02f;
        private const float RoomTop = 2.02f;

        // How far stripe, stars and lamps are in front of the panel behind them
        private const float Proud = 0.006f;

        private static readonly float4 StripeColor = new float4(1.2f, 0.12f, 0.12f, 1f);
        private static readonly float4 StarColor = new float4(0.12f, 0.5f, 1.3f, 1f);

        private static LightBar RoofLights => new LightBar
        {
            Foot = Point(0f, RoofY + 0.01f, 0.08f), HalfWidth = 0.80f, HalfLength = 0.20f, Height = 0.18f,
            Left = RedLamp, Right = WhiteLamp
        };

        // Points on the rear wall and on the front
        private static float3 Tail(float x, float y) => Point(x, y, Rear + TailLean * (y - TailSillY));
        private static float3 Nose(float x, float y) => Point(x, y, Front - NoseLean * (y - NoseSillY));

        // Lines along the right side, from the rear to the front

        private static WirePath BoxSill() => new WirePath
        {
            Tail(BoxX, TailSillY), { BoxX, SillY, RearAxle - ArchRadius }, { BoxX, SillY, BoxFront }
        };

        private static WirePath BoxStripe() => new WirePath { Tail(BoxX, StripeY), { BoxX, StripeY, BoxFront } };

        // Along the roof and down the slope over the cab
        private static WirePath Eave() => new WirePath
        {
            Tail(BoxX, EaveY), { BoxX, EaveY, SideDoorFront }, { BoxX, 1.90f, BoxFront }
        };

        private static WirePath RoofEdge() => new WirePath { Tail(0.95f, RoofY), { 0.95f, RoofY, 0.35f } };

        private static WirePath CabSill() => new WirePath
        {
            { 0.93f, 0.32f, BoxFront }, { 0.93f, 0.32f, FenderFront }, Nose(NoseX, NoseSillY)
        };

        private static WirePath CabStripe() => new WirePath
        {
            { 0.96f, StripeY, BoxFront }, { 0.96f, 1.01f, CabDoorFront }, { 0.96f, 0.94f, FenderFront }, Nose(NoseX, 0.86f)
        };

        // The lower edge of the side window and the edge of the hood
        private static WirePath CabBelt() => new WirePath
        {
            { 0.94f, 1.19f, BoxFront }, { 0.94f, 1.17f, CabDoorFront }, { 0.945f, 1.05f, FenderFront }, Nose(NoseX, HoodY)
        };

        private static WirePath PillarFeet(in WirePath belt) => new WirePath
        {
            belt.Start, belt.At(0.72f),              // Box to side window
            belt.At(CabDoorFront), belt.At(HoodRear) // Side window to windshield
        };

        private static WirePath PillarHeads() => new WirePath
        {
            { 0.80f, 1.92f, BoxFront }, { 0.80f, 1.92f, 0.72f },
            { 0.80f, 1.92f, 1.18f }, { 0.74f, 1.94f, 1.26f }
        };

        /// <summary>
        /// Adds the body: everything but the windows.
        /// </summary>
        public static void AddBody(ref WireModel model)
        {
            AddBox(ref model);
            AddCab(ref model);

            float4 color = model.Color;
            AddStripeAndHousings(ref model);
            AddStars(ref model);
            AddLightBar(ref model, RoofLights);
            model.Color = color;
        }

        private static void AddBox(ref WireModel model)
        {
            WirePath sill = BoxSill(), joint = BoxStripe();
            WirePath eave = Eave(), roof = RoofEdge();
            float3 back = Point(0f, 0f, -Proud);

            for (int side = 0; side < 2; side++)
            {
                model.Mirrored = side == 1;

                // Side wall, door, corner post
                AddWallWithArch(ref model, sill, joint, RearAxle, Rear, SideDoorRear);
                model.AddQuad(
                    joint.Start, eave.Start, eave.At(SideDoorRear), joint.At(SideDoorRear), Full, Full, Full, None);
                model.AddBand(sill, joint, SideDoorRear, SideDoorFront, Frame, None, Full, Full);
                model.AddPanelWithWindow(
                    joint.At(SideDoorRear), eave.At(SideDoorRear),
                    eave.At(SideDoorFront), joint.At(SideDoorFront),
                    WindowMargin, Full, Full, Full, None);
                model.AddPanelWithWindow( // From inside
                    Point(RoomX, StripeY, RoomFront), Point(RoomX, RoomTop, RoomFront),
                    Point(RoomX, RoomTop, SideDoorRear), Point(RoomX, StripeY, SideDoorRear),
                    WindowMargin, None, None, None, None);
                AddHandle(ref model, Point(BoxX + Proud, 0.89f, SideDoorRear + 0.06f));
                model.AddBand(sill, eave, SideDoorFront, BoxFront, Frame, Full, Full, Full);
                model.AddQuad(eave.Start, roof.Start, roof.End, eave.At(SideDoorFront));

                // Rear door and corner post
                model.AddQuad(
                    Tail(0f, BumperY), Tail(0f, StripeY), Tail(RearDoorX, StripeY), Tail(RearDoorX, BumperY),
                    Full, None, Full, Full);
                model.AddPanelWithWindow(
                    Tail(0f, StripeY), Tail(0f, EaveY),
                    Tail(RearDoorX, EaveY), Tail(RearDoorX, StripeY),
                    WindowMargin, Full, Full, Full, None);
                model.AddQuad(
                    Tail(0.05f, 0.87f) + back, Tail(0.05f, 0.90f) + back,
                    Tail(0.21f, 0.90f) + back, Tail(0.21f, 0.87f) + back); // Handle
                model.AddQuad(Tail(RearDoorX, BumperY), Tail(RearDoorX, EaveY), Tail(BoxX, EaveY), Tail(BoxX, BumperY));

                AddWheel(ref model, Point(1.02f, WheelRadius, RearAxle), WheelRadius, WheelWidth, ArchRadius, SillY);
            }

            model.Mirrored = false;

            // Bumper with the license plate, the edge over the doors, roof, underside
            model.AddQuad(
                Opposite(sill.Start), Tail(-BoxX, BumperY), Tail(BoxX, BumperY), sill.Start, Full, Full, Full, Frame);
            model.AddQuad(
                Tail(-0.18f, 0.43f) + back, Tail(-0.18f, 0.53f) + back,
                Tail(0.18f, 0.53f) + back, Tail(0.18f, 0.43f) + back, Seam);
            model.AddQuad(Opposite(eave.Start), Opposite(roof.Start), roof.Start, eave.Start);
            model.AddAcross(roof, roof.Start.z, roof.End.z);
            model.AddAcross(sill.Opposite(), Rear, BoxFront, None, None, None);

            // The slope over the cab and the wall below it
            float3 bend = eave[1];
            model.AddQuad(bend, roof.End, Opposite(roof.End), Opposite(bend), Full, Full, Full, None);
            model.AddQuad(eave.End, bend, Opposite(bend), Opposite(eave.End), Full, None, Full, Bend);
            model.AddQuad(sill.End, eave.End, Opposite(eave.End), Opposite(sill.End), Full, Bend, Full, Frame);
        }

        private static void AddCab(ref WireModel model)
        {
            WirePath sill = CabSill(), joint = CabStripe(), belt = CabBelt();
            WirePath feet = PillarFeet(belt), heads = PillarHeads();

            for (int side = 0; side < 2; side++)
            {
                model.Mirrored = side == 1;

                // Door, fender, nose, below the stripe and above it
                model.AddQuad(sill[0], joint[0], joint[1], sill.At(CabDoorFront), Frame, None, Full, Frame);
                AddWallWithArch(ref model, sill, joint, FrontAxle, CabDoorFront, Front);
                model.AddQuad(joint[0], belt[0], belt[1], joint[1], Frame, Frame, Full, None);
                model.AddQuad(joint[1], belt[1], belt[2], joint[2], Full, Full, None, None);
                model.AddQuad(joint[2], belt[2], belt[3], joint[3], None, Full, Full, None);

                AddPillars(ref model, feet, heads);

                // Housing of the headlight
                model.AddQuad(Nose(NoseX, NoseBumperY), belt.End, Nose(GrilleX, HoodY), Nose(GrilleX, NoseBumperY));

                AddWheel(ref model, Point(0.89f, WheelRadius, FrontAxle), WheelRadius, WheelWidth, ArchRadius, sill.Start.y);
                AddMirror(ref model, Point(1.06f, 1.24f, 1.40f), 0.20f, 0.26f);
                AddHandle(ref model, Point(0.955f, 1.10f, 0.70f));
            }

            model.Mirrored = false;

            // Underside, roof, hood, bumper, grille
            model.AddAcross(sill.Opposite(), BoxFront, Front, None, None, None);
            model.AddAcross(heads, BoxFront, heads.End.z, Frame, Frame, Frame);
            model.AddAcross(heads.Opposite(), BoxFront, heads.End.z, Frame, Frame, Frame);
            model.AddAcross(belt, HoodRear, belt.End.z, Full, Frame, Full);
            model.AddQuad(
                sill.End, Nose(NoseX, NoseBumperY), Nose(-NoseX, NoseBumperY), Opposite(sill.End), Full, Full, Full, Frame);
            model.AddQuad(
                Nose(GrilleX, NoseBumperY), Nose(GrilleX, HoodY), Nose(-GrilleX, HoodY), Nose(-GrilleX, NoseBumperY));
        }

        // The stripe goes from the middle of the rear doors along the box and the cab to
        // the headlights
        private static void AddStripeAndHousings(ref WireModel model)
        {
            WirePath box = BoxStripe(), cab = CabStripe();
            float3 outward = Point(Proud, 0f, 0f), forward = Point(0f, 0f, Proud);
            var stripe = new WirePath
            {
                Tail(0f, StripeY) - forward, box.Start + outward - forward,
                box.End + outward + forward, cab[0] + outward + forward,
                cab[1] + outward, cab[2] + outward, cab[3] + outward
            };

            model.Color = StripeColor;
            for (int side = 0; side < 2; side++)
            {
                model.Mirrored = side == 1;
                AddStripe(ref model, stripe, StripeHalfHeight);

                // Housing of the upper tail lamp: on a white panel its red would be pale
                WirePath lamp = UpperLamp(0f);
                model.AddQuad(lamp[0], lamp[1], lamp[2], lamp[3], Seam);
            }

            model.Mirrored = false;
        }

        // The corners of the upper tail lamp. Its right side leans in just like the edge of
        // the roof beside it.
        private static WirePath UpperLamp(float margin)
        {
            const float left = 0.60f, right = 0.93f, low = 2.065f, high = 2.175f, lean = 0.07f;
            float3 back = Point(0f, 0f, -Proud);
            return new WirePath
            {
                Tail(left + margin, low + margin) + back, Tail(left + margin, high - margin) + back,
                Tail(right - lean - margin, high - margin) + back, Tail(right - margin, low + margin) + back
            };
        }

        private static void AddStars(ref WireModel model)
        {
            const int arms = 6;
            float3 onSide = Point(BoxX + Proud, 1.57f, -1.53f);
            float3 onDoor = Tail(0.46f, 0.77f) + Point(0f, 0f, -Proud);
            model.Color = StarColor;
            for (int side = 0; side < 2; side++)
            {
                model.Mirrored = side == 1;
                AddStar(ref model, onSide, Point(1f, 0f, 0f), Point(0f, 1f, 0f), arms, 0.12f, 0.31f, 0.06f);
                AddStar(
                    ref model, onDoor, Point(0f, TailLean, -1f), Point(0f, 1f, TailLean), arms, 0.068f, 0.165f, 0.034f);
            }

            model.Mirrored = false;
        }

        // The side between the sill and the stripe with a wheel arch in it. Its parts meet
        // on the lines that halve the corners of the arch: there the glow of both edges is
        // the same.
        private static void AddWallWithArch(
            ref WireModel model, in WirePath sill, in WirePath joint, float axle, float from, float to)
        {
            WirePath arch = Arch(sill, Point(0f, WheelRadius, axle), 0f, ArchRadius);
            float3 rearTop = OnWall(sill, joint, arch[2]), frontTop = OnWall(sill, joint, arch[3]);
            float overTop = frontTop.z - axle + 0.45f * (joint.At(axle).y - frontTop.y);

            var middle = new WireOutline { { joint.At(axle - overTop), None } };
            for (float z = joint.NextAfter(axle - overTop); z < axle + overTop; z = joint.NextAfter(z))
                middle.Add(joint.At(z), None);
            middle.Add(joint.At(axle + overTop), None);
            middle.Add(frontTop, Frame);
            middle.Add(rearTop, None);
            model.AddPanel(middle);

            AddBesideArch(ref model, sill, joint, arch[0], arch[1], rearTop, joint.At(axle - overTop), from);
            AddBesideArch(ref model, sill, joint, arch[5], arch[4], frontTop, joint.At(axle + overTop), to);
        }

        // From the foot of the arch over its corner to its top, and on to the end of the wall (z)
        private static void AddBesideArch(
            ref WireModel model, in WirePath sill, in WirePath joint,
            float3 foot, float3 corner, float3 top, float3 overTop, float end)
        {
            // Where the wall goes on, its other lines are too far away to be missed here
            const float reach = 0.25f;
            float ahead = math.sign(end - foot.z), between = foot.z + ahead * math.min(reach, math.abs(end - foot.z));
            bool isLast = between == end, isTurned = ahead < 0f;

            float3 low = sill.At(between), high = joint.At(between);
            float3 beside = OnWall(sill, joint, Point(0f, corner.y + 0.476f * math.abs(between - corner.z), between));
            corner = OnWall(sill, joint, corner);
            float fadeEnd = isLast ? Full : None;

            AddArchPart(ref model, new WireOutline { { beside, None }, { corner, Frame }, { top, None }, { overTop, None }, { high, fadeEnd } }, isTurned);
            AddArchPart(ref model, new WireOutline { { beside, fadeEnd }, { low, Frame }, { foot, Frame }, { corner, None } }, isTurned);
            if (!isLast)
                AddArchPart(ref model, new WireOutline { { low, None }, { high, None }, { joint.At(end), Full }, { sill.At(end), Frame } }, isTurned);
        }

        // Moves a point sideways to the panel between two lines
        private static float3 OnWall(in WirePath lower, in WirePath upper, float3 point)
        {
            float3 low = lower.At(point.z), high = upper.At(point.z);
            return math.lerp(low, high, (point.y - low.y) / (high.y - low.y));
        }

        /// <summary>
        /// Adds what can be seen through the windows.
        /// </summary>
        public static void AddInterior(ref WireModel model)
        {
            AddCabInterior(ref model);
            AddRoom(ref model);
        }

        private static void AddCabInterior(ref WireModel model)
        {
            WirePath belt = CabBelt(), feet = PillarFeet(belt);
            var floor = new WirePath { { 0.88f, FloorY, BoxFront }, { 0.88f, FloorY, 1.60f } };

            for (int side = 0; side < 2; side++)
            {
                model.Mirrored = side == 1;
                model.AddBand(belt, floor, floor.Start.z, floor.End.z, Full, None, None, None);
                AddSeat(ref model, Point(0.45f, FloorY, 1.08f), 0.30f);
            }

            model.Mirrored = false;
            model.AddAcross(floor, floor.Start.z, floor.End.z, None, None, None);

            // The dashboard, and the wall to the engine behind it
            model.AddQuad(Opposite(floor.End), Opposite(feet.End), feet.End, floor.End, None);
            AddDashboard(ref model, Point(0f, 0.85f, 1.46f), 0.86f, 0.25f, 0.45f);
        }

        // The room for the patient, seen through the doors
        private static void AddRoom(ref WireModel model)
        {
            var floor = new WirePath { { RoomX, FloorY, RoomRear }, { RoomX, FloorY, RoomFront } };

            float3 rearLow = Point(RoomX, FloorY, RoomRear), rearTop = Point(RoomX, RoomTop, RoomRear);
            float3 frontLow = Point(RoomX, FloorY, RoomFront), frontTop = Point(RoomX, RoomTop, RoomFront);

            for (int side = 0; side < 2; side++)
            {
                model.Mirrored = side == 1;
                AddLining(ref model, SideDoorRear, RoomRear, FloorY, RoomTop);
                AddLining(ref model, RoomFront, SideDoorRear, FloorY, StripeY);
                AddWheelBox(ref model);
            }

            model.Mirrored = false;

            // Floor, ceiling, wall to the cab, inside of the rear doors
            model.AddAcross(floor, RoomRear, RoomFront, None, None, None);
            model.AddQuad(rearTop, frontTop, Opposite(frontTop), Opposite(rearTop), None);
            model.AddQuad(Opposite(frontLow), Opposite(frontTop), frontTop, frontLow, Seam, Seam, Seam, None);
            model.AddQuad(rearLow, rearTop, Opposite(rearTop), Opposite(rearLow), None);

            // The stretcher on the left, on the right a case and the seat of the paramedic
            AddStretcher(ref model, Point(-0.42f, FloorY, -1.80f));
            float3 chest = Point(0.42f, FloorY, -2.15f);
            var chestHalf = new float2(0.25f, 0.38f);
            model.AddBlock(chest, chestHalf, chest + Point(0f, 0.74f, 0f), chestHalf);
            AddSeat(ref model, Point(0.40f, FloorY, -0.10f), 0.30f);
        }

        // A part of the right wall
        private static void AddLining(ref WireModel model, float front, float rear, float low, float high)
        {
            model.AddQuad(
                Point(RoomX, low, front), Point(RoomX, high, front),
                Point(RoomX, high, rear), Point(RoomX, low, rear), None);
        }

        // The box over the right rear wheel. It has no outer side: that one could be seen
        // from outside, in the wheel arch.
        private static void AddWheelBox(ref WireModel model)
        {
            const float x = 0.70f, y = 0.86f, front = RearAxle + ArchRadius + 0.06f;
            float3 rearTop = Point(x, y, RoomRear), frontTop = Point(x, y, front);
            float3 outward = Point(RoomX - x, 0f, 0f), down = Point(0f, FloorY - y, 0f);
            model.AddQuad(rearTop, frontTop, frontTop + outward, rearTop + outward, Detail, Detail, None, None);
            model.AddQuad(frontTop + down, frontTop, rearTop, rearTop + down, Detail, Detail, None, None);
            model.AddQuad(frontTop + outward + down, frontTop + outward, frontTop, frontTop + down, None, Detail, Detail, None);
        }

        // One block up to the mattress, the raised end for the head, a pillow on it
        private static void AddStretcher(ref WireModel model, float3 foot)
        {
            const float halfWidth = 0.27f;
            float3 mattress = foot + Point(0f, 0.54f, 0f);
            var half = new float2(halfWidth, 0.75f);
            model.AddBlock(foot, half, mattress, half);

            // The slope the head lies on
            float3 low = mattress + Point(0f, 0f, 0.50f), high = low + Point(0f, 0.38f, 0.40f);
            model.AddBlock(
                low + Point(0f, 0f, 0.12f), new float2(halfWidth, 0.12f),
                high + Point(0f, 0f, 0.04f), new float2(halfWidth, 0.04f));

            float3 above = Point(0f, 0.02f, -0.02f), side = Point(0.18f, 0f, 0f);
            float3 from = math.lerp(low, high, 0.42f) + above, to = math.lerp(low, high, 0.86f) + above;
            model.AddQuad(from - side, to - side, to + side, from + side);
        }

        /// <summary>
        /// Adds the lamps, for the light shader.
        /// </summary>
        public static void AddLamps(ref WireModel model, float4 headlight, float4 taillight)
        {
            WirePath upper = UpperLamp(0.01f);
            float3 back = Point(0f, 0f, -Proud);
            for (int side = 0; side < 2; side++)
            {
                model.Mirrored = side == 1;
                model.Color = taillight;
                model.AddLamp(
                    Tail(0.84f, 0.61f) + back, Tail(0.84f, 0.93f) + back,
                    Tail(1.01f, 0.93f) + back, Tail(1.01f, 0.61f) + back, 0.5f);
                model.AddLamp(upper[0] + back, upper[1] + back, upper[2] + back, upper[3] + back, 0.5f);

                model.Color = headlight;
                model.AddLamp(
                    Nose(0.80f, 0.75f) - back, Nose(0.80f, 0.94f) - back,
                    Nose(0.51f, 0.94f) - back, Nose(0.51f, 0.75f) - back, 0.5f);
            }

            model.Mirrored = false;
            AddLightBarLamps(ref model, RoofLights);
        }
    }
}

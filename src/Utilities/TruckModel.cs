// ============================================================================
// Nightflow - Truck Model
// A parcel truck: a cab with a short hood and a higher cargo box behind it
// ============================================================================

using Unity.Mathematics;
using static Nightflow.Utilities.CarParts;

namespace Nightflow.Utilities
{
    /// <summary>
    /// 5.5 m long, 2.1 m wide, 2.2 m high. The player mostly sees it from behind,
    /// so the rear doors of the box have windows: behind them are parcels and the
    /// backs of the seats. The <see cref="FireEngineModel"/> is built on it.
    /// See <see cref="CarParts"/>.
    /// </summary>
    public static class TruckModel
    {
        private const float Rear = -2.75f;
        private const float Front = 2.75f;
        private const float RearAxle = -1.75f;
        private const float FrontAxle = 2.05f;
        private const float WheelRadius = 0.38f;
        internal const float Raised = 0.007f;       // How far flat parts stand out from the panel below them

        // Heights that run through the whole truck
        private const float SillY = 0.34f;
        private const float BeamY = 0.56f;          // Between the bumpers and the lights
        internal const float FloorY = 0.86f;        // The box and the cab stand on this line
        private const float BeltY = 1.16f;
        private const float EavesY = 2.08f;
        internal const float RoofY = 2.20f;

        // Half the length of the wheel arches, which get wider toward the sill
        private const float ArchTop = 0.39f;
        private const float ArchFoot = 0.48f;
        private const float ArchBeam = ArchFoot - (ArchFoot - ArchTop) * (BeamY - SillY) / (FloorY - SillY);

        // The box. Its upper and rear edges are cut off at an angle.
        internal const float DoorsZ = -2.66f;
        internal const float BoxRear = -2.56f;
        internal const float BoxFront = 0.56f;
        private const float RoofFront = 0.44f;
        internal const float BoxX = 1.05f;
        private const float RoofX = 0.93f;
        internal const float DoorX = 0.95f;         // Outer edge of a rear door
        internal const int BoxPanels = 4;           // Between the ribs; the one in front is a sliding door
        internal const float PanelLength = (BoxFront - BoxRear) / BoxPanels;

        // The cab, and the lower body under both
        internal const float BodyX = 0.97f;
        private const float LightsX = 0.52f;        // Inner edge of the housings
        private const float CabDoor = FrontAxle - ArchTop; // Front edge of its door
        internal const float FenderFront = FrontAxle + ArchTop;
        private const float NoseTop = 2.60f;        // The nose leans back
        private const float CabFloorY = 0.50f;
        private const float CabWallX = 0.96f;       // The part of the box's front wall behind the cab

        // The right corners of the tail and the nose, from the bumper up

        private static WirePath Tail() => new WirePath
        {
            { DoorX, 0.42f, -2.72f }, { DoorX, BeamY, Rear }, { DoorX, FloorY, DoorsZ }, { DoorX, EavesY, DoorsZ }
        };

        internal static WirePath Nose() => new WirePath
        {
            { 0.86f, SillY, 2.72f }, { 0.88f, BeamY, Front }, { 0.89f, FloorY, 2.68f }, { 0.915f, 1.09f, NoseTop }
        };

        // Lines along the right side, from the rear to the front

        private static WirePath BoxFloor() => new WirePath { { BoxX, FloorY, BoxRear }, { BoxX, FloorY, BoxFront } };
        private static WirePath Eaves() => new WirePath { { BoxX, EavesY, BoxRear }, { BoxX, EavesY, BoxFront } };
        private static WirePath Roof() => new WirePath { { RoofX, RoofY, BoxRear }, { RoofX, RoofY, RoofFront } };

        private static WirePath CabFoot(in WirePath nose) => new WirePath
        {
            { BodyX, FloorY, BoxFront }, { BodyX, FloorY, FenderFront }, nose[2]
        };

        // The lower edge of the side window and what continues it
        private static WirePath CabBelt(in WirePath nose) => new WirePath
        {
            { BodyX, BeltY, BoxFront }, { BodyX, BeltY, CabDoor }, { BodyX, 1.10f, FenderFront }, nose[3]
        };

        private static WirePath Hood() => new WirePath { { 0.85f, 1.17f, 1.82f }, { 0.80f, 1.09f, NoseTop } };
        private static WirePath CabRoof() => new WirePath { { 0.76f, 1.94f, BoxFront }, { 0.76f, 1.94f, 1.10f } };

        private static WirePath PillarFeet(in WirePath hood) => new WirePath
        {
            { BodyX, BeltY, BoxFront }, { BodyX, BeltY, 0.66f }, // Box to door
            { BodyX, BeltY, CabDoor }, hood.Start                // Door to windshield
        };

        private static WirePath PillarHeads() => new WirePath
        {
            { 0.86f, 1.86f, BoxFront }, { 0.86f, 1.86f, 0.66f },
            { 0.86f, 1.86f, 1.16f }, { 0.77f, 1.86f, 1.26f }
        };

        /// <summary>
        /// Adds the body: everything but the windows.
        /// </summary>
        public static void AddBody(ref WireModel model)
        {
            for (int side = 0; side < 2; side++)
            {
                model.Mirrored = side == 1;
                AddLowerBody(ref model);
                AddBoxSide(ref model);
                AddRearDoor(ref model);
                AddCabSide(ref model);
            }

            model.Mirrored = false;
            AddBoxMiddle(ref model);
            AddCabMiddle(ref model);
        }

        // From the bumper to the wheel, between the wheels, and on to the nose
        private static void AddLowerBody(ref WireModel model)
        {
            WirePath tail = Tail(), nose = Nose();

            float3 beam = Side(BeamY, RearAxle - ArchBeam);
            model.AddQuad(tail[0], tail[1], beam, Side(SillY, RearAxle - ArchFoot), Full, Seam, Frame, Frame);
            model.AddQuad(tail[1], tail[2], Side(FloorY, RearAxle - ArchTop), beam, Full, None, Frame, Seam);

            float3 jointLow = Side(SillY, BoxFront), jointHigh = Side(FloorY, BoxFront); // Of box and cab
            model.AddQuad(Side(SillY, RearAxle + ArchFoot), Side(FloorY, RearAxle + ArchTop), jointHigh, jointLow, Frame, None, Full, Frame);
            model.AddQuad(jointLow, jointHigh, Side(FloorY, CabDoor), Side(SillY, FrontAxle - ArchFoot), Full, Seam, Frame, Frame);

            beam = Side(BeamY, FrontAxle + ArchBeam);
            model.AddQuad(Side(SillY, FrontAxle + ArchFoot), beam, nose[1], nose[0], Frame, Seam, Full, Frame);
            model.AddQuad(beam, Side(FloorY, FenderFront), nose[2], nose[1], Frame, None, Full, Seam);

            // A locker under the box
            const float x = BodyX + Raised;
            model.AddQuad(Point(x, 0.44f, -1.12f), Point(x, 0.76f, -1.18f), Point(x, 0.76f, 0.44f), Point(x, 0.44f, 0.44f), Bend);

            AddWheel(ref model, Point(0.965f, WheelRadius, RearAxle), WheelRadius, 0.32f, ArchFoot, SillY);
            AddWheel(ref model, Point(0.94f, WheelRadius, FrontAxle), WheelRadius, 0.26f, ArchFoot, SillY);
        }

        private static void AddBoxSide(ref WireModel model)
        {
            WirePath floor = BoxFloor(), eaves = Eaves(), roof = Roof();
            const float slidingDoor = BoxFront - PanelLength; // Its rear edge

            for (int i = 0; i < BoxPanels; i++)
            {
                float from = BoxRear + i * PanelLength, to = from + PanelLength;
                model.AddBand(floor, eaves, from, to, Frame, Full, WallRib(i), WallRib(i + 1));
                model.AddBand(eaves, roof, from, to, Full, Full, RoofRib(i), RoofRib(i + 1));
            }

            // What sticks out of the front wall beside the cab
            model.AddQuad(floor.End, eaves.End, Point(CabWallX, EavesY, BoxFront), Point(CabWallX, FloorY, BoxFront), Full, Full, None, Frame);

            // A panel pressed into the sliding door, its handle, and the rail it runs on
            AddSidePart(ref model, new float2(slidingDoor + 0.12f, 1.30f), new float2(BoxFront - 0.12f, 1.95f), Bend);
            AddHandle(ref model, Point(BoxX + Raised, 1.12f, BoxFront - 0.24f));
            AddSidePart(ref model, new float2(-2.44f, BeltY - 0.02f), new float2(slidingDoor, BeltY + 0.02f), Detail);
        }

        // A flat part on the side of the box, between two opposite corners (z, y)
        internal static void AddSidePart(ref WireModel model, float2 low, float2 high, float fade)
        {
            const float x = BoxX + Raised;
            model.AddQuad(Point(x, low.y, low.x), Point(x, high.y, low.x), Point(x, high.y, high.x), Point(x, low.y, high.x), fade);
        }

        // The ribs run up the walls and over the roof. The first and the last one are
        // the edges of the box; on the walls, the one before is the edge of the door.
        private static float RoofRib(int rib) => rib == 0 || rib == BoxPanels ? Full : Bend;
        private static float WallRib(int rib) => rib == BoxPanels - 1 ? Full : RoofRib(rib);

        // One of the two rear doors, the cut corner beside it and the housing of
        // the lights under it
        private static void AddRearDoor(ref WireModel model)
        {
            WirePath tail = Tail();
            float3 floor = Point(BoxX, FloorY, BoxRear), eaves = Point(BoxX, EavesY, BoxRear), roof = Point(RoofX, RoofY, BoxRear);

            model.AddQuad(Point(LightsX, BeamY, Rear), Point(LightsX, FloorY, DoorsZ), tail[2], tail[1]);
            model.AddQuad(tail[2], tail[3], eaves, floor, Full, Full, Full, Frame);
            model.AddTriangle(tail[3], roof, eaves, Full, Full, Full);

            float3 middle = Point(0f, BeltY, DoorsZ), outside = Point(DoorX, BeltY, DoorsZ);
            model.AddQuad(Point(0f, FloorY, DoorsZ), middle, outside, tail[2], Full, Seam, Full, Full);
            model.AddPanelWithWindow(middle, Point(0f, EavesY, DoorsZ), tail[3], outside, 0.13f, Full, Full, Full, Seam);

            // Housing of the upper lamp
            model.AddQuad(OnCutEdge(0.69f, 0.2f, Raised), OnCutEdge(0.69f, 0.8f, Raised), OnCutEdge(0.87f, 0.8f, Raised), OnCutEdge(0.87f, 0.2f, Raised), Seam);

            for (int i = 0; i < 3; i++) // Hinges
                AddDoorPart(ref model, new float2(0.87f, 0.98f + 0.46f * i), new float2(0.08f, 0.05f), Detail);
            AddDoorPart(ref model, new float2(0.05f, 1.00f), new float2(0.20f, 0.03f), Full); // Handle
        }

        // A small flat part on a rear door
        private static void AddDoorPart(ref WireModel model, float2 low, float2 size, float fade)
        {
            const float z = DoorsZ - Raised;
            float2 high = low + size;
            model.AddQuad(Point(low.x, low.y, z), Point(low.x, high.y, z), Point(high.x, high.y, z), Point(high.x, low.y, z), fade);
        }

        // A point above the rear doors, where the edge of the roof is cut off. "share" goes
        // from 0 at the doors to 1 at the roof.
        private static float3 OnCutEdge(float x, float share, float raised)
        {
            float3 low = Point(x, EavesY, DoorsZ), up = Point(0f, RoofY - EavesY, BoxRear - DoorsZ);
            return low + up * share + math.normalize(math.cross(up, Point(1f, 0f, 0f))) * raised;
        }

        // What reaches from side to side at the box: underside, roof, front wall
        // and the tail below the doors
        private static void AddBoxMiddle(ref WireModel model)
        {
            WirePath floor = BoxFloor(), eaves = Eaves(), roof = Roof(), tail = Tail();
            var underside = new WirePath { tail[2], floor.Start, floor.End };
            model.AddAcross(underside.Opposite(), DoorsZ, BoxFront, None, None, None);

            for (int i = 0; i < BoxPanels; i++)
            {
                float from = BoxRear + i * PanelLength;
                model.AddAcross(roof, from, math.min(from + PanelLength, RoofFront), Full, RoofRib(i), RoofRib(i + 1));
            }

            AddUpright(ref model, Opposite(tail[3]), Opposite(roof.Start));
            AddUpright(ref model, eaves.End, roof.End);

            // Front wall: behind the seats it goes on down to the floor of the cab
            AddUpright(ref model, Point(CabWallX, CabFloorY, BoxFront), Point(CabWallX, EavesY, BoxFront), None, Full, None);

            // Bumper, panel between the lights, license plate
            AddUpright(ref model, Opposite(tail[0]), Opposite(tail[1]), Frame);
            AddUpright(ref model, Point(-LightsX, BeamY, Rear), Point(-LightsX, FloorY, DoorsZ));
            model.AddQuad(Point(-0.20f, 0.64f, -2.731f), Point(-0.20f, 0.78f, -2.689f), Point(0.20f, 0.78f, -2.689f), Point(0.20f, 0.64f, -2.731f), Seam);
        }

        // Door, fender and pillars of the cab
        private static void AddCabSide(ref WireModel model)
        {
            WirePath nose = Nose(), foot = CabFoot(nose), belt = CabBelt(nose), hood = Hood(), roof = CabRoof();
            WirePath feet = PillarFeet(hood), heads = PillarHeads();

            // Door, fender, cut corner of the nose
            model.AddBand(foot, belt, BoxFront, CabDoor, Seam, Frame, Frame, Full);
            model.AddBand(foot, belt, CabDoor, FenderFront, Frame, Full, Full, None);
            model.AddQuad(foot.At(FenderFront), belt.At(FenderFront), nose[3], nose[2], None, Full, Full, Frame);

            // Top of the fender, up to the pillar and the hood. It ends at the bend as
            // well: within one panel, a bend in a line leaves a step in its glow.
            var top = new WirePath { feet[2], hood.Start, hood.End };
            model.AddBand(belt, top, CabDoor, FenderFront, Full, None, None, None);
            model.AddBand(belt, top, FenderFront, NoseTop, Full, None, None, Full);
            AddPillars(ref model, feet, heads);

            // Cut edge of the roof
            model.AddBand(new WirePath { heads[0], heads[2] }, roof, BoxFront, heads[2].z, Frame, Full, Frame, Full);
            model.AddTriangle(heads[2], roof.End, heads[3], Full, Full, None);

            model.AddQuad(nose[1], nose[2], Point(LightsX, FloorY, nose[2].z), Point(LightsX, BeamY, Front)); // Housing of the light
            AddMirror(ref model, Point(1.09f, 1.14f, 1.46f), 0.18f, 0.30f);
            AddHandle(ref model, Point(BodyX + Raised, 1.03f, 0.66f));
        }

        // What reaches from side to side at the cab: underside, roof, hood and front
        private static void AddCabMiddle(ref WireModel model)
        {
            WirePath nose = Nose(), foot = CabFoot(nose), hood = Hood(), roof = CabRoof(), heads = PillarHeads();
            model.AddAcross(foot.Opposite(), BoxFront, foot.End.z, None, None, None);

            model.AddAcross(roof, BoxFront, roof.End.z, Full, Frame, Full);
            model.AddAcross(heads.Opposite(), BoxFront, heads.End.z, Frame, Frame, Frame);
            AddUpright(ref model, heads.End, roof.End, Frame);
            model.AddAcross(hood, hood.Start.z, NoseTop, Frame, Frame, Full);
            AddUpright(ref model, nose[2], nose[3]);

            // Two creases on the hood
            model.AddAcross(new WirePath { { 0.46f, 1.168f, 1.90f }, { 0.40f, 1.102f, 2.54f } }, 1.90f, 2.54f, Bend, None, None);

            // Grille and bumper
            float3 low = Point(LightsX, BeamY, Front), high = Point(LightsX, FloorY, nose[2].z);
            float3 lowBar = math.lerp(low, high, 0.36f), highBar = math.lerp(low, high, 0.64f);
            AddUpright(ref model, low, lowBar, Full, Bend);
            AddUpright(ref model, lowBar, highBar, Bend, Bend);
            AddUpright(ref model, highBar, high, Bend, Full);
            AddUpright(ref model, nose[0], nose[1], Frame);
        }

        // A point on the side of the lower body
        private static float3 Side(float y, float z) => Point(BodyX, y, z);

        /// <summary>
        /// Adds what can be seen through the windows.
        /// </summary>
        public static void AddInterior(ref WireModel model)
        {
            AddRooms(ref model);
            AddParcels(ref model);
        }

        // The empty cargo room and the cab
        internal static void AddRooms(ref WireModel model)
        {
            AddCargoRoom(ref model);
            AddCabInterior(ref model);
        }

        private static void AddCargoRoom(ref WireModel model)
        {
            // Just inside the box
            const float floorY = FloorY + 0.01f, ceilingY = EavesY - 0.02f, wallX = BoxX - 0.02f, cornerX = DoorX - 0.01f;
            const float rear = DoorsZ + 0.01f, corner = BoxRear + 0.02f, front = BoxFront - 0.02f;
            const float passageX = 0.82f, passageY = 1.84f; // To the cab

            var floor = new WirePath { { cornerX, floorY, rear }, { wallX, floorY, corner }, { wallX, floorY, front } };
            var ceiling = new WirePath { { cornerX, ceilingY, rear }, { wallX, ceilingY, corner }, { wallX, ceilingY, front } };

            for (int side = 0; side < 2; side++)
            {
                model.Mirrored = side == 1;
                model.AddBand(ceiling, floor, rear, front, None, None, None, None);
                model.AddQuad(Point(passageX, floorY, front), Point(passageX, passageY, front), Point(wallX, ceilingY, front), Point(wallX, floorY, front), Frame, None, None, None);
            }

            model.Mirrored = false;
            model.AddAcross(floor, rear, front, None, None, None);
            model.AddAcross(ceiling.Opposite(), rear, front, None, None, None);

            // Above the passage, and the low wall in it
            AddUpright(ref model, Point(-passageX, passageY, front), Point(-wallX, ceilingY, front), Frame, None, None);
            AddUpright(ref model, Point(-passageX, floorY, front), Point(-passageX, 1.12f, front), None, Frame, None);
        }

        // On both sides of the cargo room: between them one can see the cab
        private static void AddParcels(ref WireModel model)
        {
            const float floorY = FloorY + 0.01f;
            AddParcel(ref model, Point(0.58f, floorY, -1.95f), new float2(0.34f, 0.34f), 0.36f);
            AddParcel(ref model, Point(0.62f, floorY, -1.02f), new float2(0.30f, 0.32f), 0.54f);
            model.Mirrored = true;
            AddParcel(ref model, Point(0.60f, floorY, -1.95f), new float2(0.34f, 0.34f), 0.48f);
            AddParcel(ref model, Point(0.64f, floorY + 0.48f, -1.95f), new float2(0.24f, 0.24f), 0.25f);
            model.Mirrored = false;
        }

        // A parcel with a strip of tape over its back and top. It stands on the
        // right side of the cargo room, where nobody sees its outer side.
        private static void AddParcel(ref WireModel model, float3 foot, float2 half, float height)
        {
            float3 up = Point(0f, height, 0f), right = Point(half.x, 0f, 0f), ahead = Point(0f, 0f, half.y);
            float3 rear = foot - ahead, front = foot + ahead;
            model.AddQuad(rear - right, rear - right + up, rear + up, rear, Seam, Seam, Bend, Seam);
            model.AddQuad(rear, rear + up, rear + right + up, rear + right, Bend, Seam, Seam, Seam);
            model.AddQuad(rear - right + up, front - right + up, front + up, rear + up, Seam, Seam, Bend, Seam);
            model.AddQuad(rear + up, front + up, front + right + up, rear + right + up, Bend, Seam, Seam, Seam);
            model.AddQuad(front - right, front - right + up, rear - right + up, rear - right, Seam);
        }

        private static void AddCabInterior(ref WireModel model)
        {
            WirePath belt = CabBelt(Nose()), feet = PillarFeet(Hood());
            const float insideX = BodyX - 0.03f;
            const float wall = FrontAxle - ArchFoot - 0.01f, wallY = FloorY + 0.01f; // Keeps clear of the front wheels
            var floor = new WirePath { { insideX, CabFloorY, BoxFront }, { insideX, CabFloorY, wall } };
            float3 wallTop = Point(insideX, wallY, wall), cowl = feet.End;

            for (int side = 0; side < 2; side++)
            {
                model.Mirrored = side == 1;
                model.AddBand(belt, floor, BoxFront, wall, Full, None, None, None);
                model.AddQuad(wallTop, cowl, feet[2], belt.At(wall), None, None, Full, None); // Beside the dashboard
                AddSeat(ref model, Point(0.44f, CabFloorY, 1.10f), 0.46f);
            }

            model.Mirrored = false;
            model.AddAcross(floor, BoxFront, wall, None, None, None);

            // The wall to the engine, the ledge from there up to the windshield, and
            // the dashboard on it
            AddUpright(ref model, Opposite(floor.End), Opposite(wallTop), None, None, None);
            AddUpright(ref model, Opposite(wallTop), Opposite(cowl), None, None, None);
            AddDashboard(ref model, Point(0f, wallY, 1.62f), 0.90f, 0.24f, 0.44f);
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
                model.AddLamp(Point(0.56f, 0.60f, -2.746f), Point(0.56f, 0.82f, -2.680f), Point(0.91f, 0.82f, -2.680f), Point(0.91f, 0.60f, -2.746f), 0.5f);
                model.AddLamp(OnCutEdge(0.70f, 0.28f, 2f * Raised), OnCutEdge(0.70f, 0.72f, 2f * Raised), OnCutEdge(0.86f, 0.72f, 2f * Raised), OnCutEdge(0.86f, 0.28f, 2f * Raised), 0.5f);
                model.Color = headlight;
                model.AddLamp(Point(0.84f, 0.60f, 2.746f), Point(0.85f, 0.82f, 2.694f), Point(0.56f, 0.82f, 2.694f), Point(0.56f, 0.60f, 2.746f), 0.5f);
            }

            model.Mirrored = false;
        }
    }
}

// ============================================================================
// Nightflow - Road Plan
// Pure, Burst-friendly rules for how the road winds: which bends and hills come
// next, how sharp, how steep and how long. Used by TrackGenerationSystem and
// the EditMode tests. No ECS access in here.
//
// The road alternates between straight stretches and winding ones:
//
//   straight -> 1 to 5 bends and/or hills -> straight -> ...
//
//   level = progress of the run (DifficultyCurve) / FullProgress, 0 to 1
//
//   With the level the bends get sharper and turn further, the hills steeper,
//   more of them follow each other, and the straights in between get shorter.
//   A run starts calm and has the whole range after ~2.5 minutes.
//
//   Tunnels, overpasses and forks stand on straight stretches only.
//
// What the plan never does, whatever the level:
//
//   - turn further than MaxHeading away from +Z. World Z tells every system how
//     far along the road something is, so the road must keep moving that way
//   - build a bend that costs more than BendGripShare of the grip the car has
//     left, at the speed it will have there: a lane change must still fit in
//   - build a crest that hides what stands behind it until less than
//     CrestSightTime before the car gets there
//   - climb or sink further than about MaxHeight
//
// Along a segment the curvature and the slope change evenly, and each segment
// takes up where the one before it stopped. So steering starts and ends gently
// and there is no kink where two segments meet. Lengths are counted in dashes
// of the lane markings, so the pattern on the road carries on unbroken.
// ============================================================================

using Unity.Mathematics;
using Nightflow.Components;
using Nightflow.Utilities;

namespace Nightflow.Systems
{
    /// <summary>
    /// Where the road ends so far, and what the plan is in the middle of.
    /// Everything the plan needs to go on: the same state gives the same road.
    /// Lengths of what is still to come are in dashes (RoadPlan.Dash).
    /// </summary>
    public struct RoadPlanState
    {
        /// <summary>End of the road so far.</summary>
        public float3 Position;

        /// <summary>Its direction there (rad from +Z, + = right).</summary>
        public float Heading;

        /// <summary>Its slope there (rad, + = uphill).</summary>
        public float Slope;

        /// <summary>Its curvature there (1/m, + = right).</summary>
        public float Curvature;

        // Straight stretch: some open road, maybe a structure, open road again
        internal int LeadLeft;
        internal TrackSegmentType Structure;
        internal int StructureLeft;     // segments
        internal int StructureLength;   // segments
        internal int StraightLeft;

        // Road since the last structure of each kind was planned, itself included (m)
        internal float SinceTunnel;
        internal float SinceOverpass;
        internal float SinceFork;

        // Bends: into the bend, along its peak, out of it
        internal int BendsLeft;
        internal int BendStep;
        internal float BendSide;
        internal int BendEntry;
        internal int BendHold;
        internal float CurvatureTarget;
        internal int CurvatureLeft;

        // Hills: over to the next slope, along it
        internal int HillsLeft;
        internal bool HillsLast;
        internal bool OnSlope;
        internal float SlopeTarget;
        internal int SlopeLeft;

        internal uint Seed;
        internal uint Rolls;
    }

    /// <summary>
    /// One segment of the road: a Hermite spline that meets its neighbours in
    /// direction, slope and curvature.
    /// </summary>
    public struct RoadPiece
    {
        public float3 P0;
        public float3 T0;
        public float3 P1;
        public float3 T1;

        /// <summary>Along the road (m).</summary>
        public float Length;

        public TrackSegmentType Type;

        /// <summary>Whether it lies in a straight, level stretch.</summary>
        public bool IsStraight;

        /// <summary>Whether a tunnel starts or ends with this segment.</summary>
        public bool IsEntry;
        public bool IsExit;
    }

    public static class RoadPlan
    {
        // =====================================================================
        // Build-up
        // =====================================================================

        /// <summary>Run progress at which the road winds as much as it ever will.</summary>
        public const float FullProgress = 0.6f;

        /// <summary>Shortest and longest straight stretch at level 0 and at level 1 (s).</summary>
        public const float CalmStraightMin = 4f;
        public const float CalmStraightMax = 7f;
        public const float BusyStraightMin = 3f;
        public const float BusyStraightMax = 5.5f;

        // Chance that a winding stretch at level 0 has bends and hills at once.
        // It grows with the level, until every one of them has both
        private const float CalmMixChance = 0.6f;

        // =====================================================================
        // Bends
        // =====================================================================

        /// <summary>Peak curvature of a bend at level 0 and at level 1 (1/m).</summary>
        public const float GentleCurvature = 1f / 350f;
        public const float SharpCurvature = 1f / 150f;

        /// <summary>How far a bend turns at level 0 and at level 1 (rad).</summary>
        public const float GentleTurn = 0.45f;
        public const float SharpTurn = 1f;

        /// <summary>The road never points further than this away from +Z (rad, ~32 degrees).</summary>
        public const float MaxHeading = 0.56f;

        /// <summary>Most bends in a row at level 1.</summary>
        public const int MaxBends = 5;

        /// <summary>
        /// Share of the grip a bend may take at the speed it is planned for. Past
        /// BendGripSpeed it shrinks: there a lane change needs more and more itself.
        /// </summary>
        public const float BendGripShare = 0.5f;
        public const float MinBendGripShare = 0.3f;
        private const float BendGripSpeed = 80f;          // m/s
        private const float BendGripFalloff = 0.005f;     // per m/s

        // Share of the speed that the throttle can still add until the car gets
        // there. All of it would make the road dull for those who do without
        private const float ThrottleShare = 0.5f;
        private const int ThrottleSteps = 8;

        // Steering into a bend and out of it takes at least this long
        private const float BendEntryTime = 1.1f;         // s
        private const float MinBendEntry = 60f;           // m
        private const float MaxBendHoldTime = 3f;         // s

        // =====================================================================
        // Hills
        // =====================================================================

        /// <summary>Steepest slope at level 0 and at level 1 (rad, ~5 % and ~11 %).</summary>
        public const float GentleSlope = 0.05f;
        public const float SteepSlope = 0.11f;

        /// <summary>The road stays about this close to y = 0 (m).</summary>
        public const float MaxHeight = 40f;

        /// <summary>
        /// Over a crest, a car or a hazard comes into view at least this long
        /// before the player gets there (s).
        /// </summary>
        public const float CrestSightTime = 2.2f;

        // sqrt(height of the camera above the road) + sqrt(height of a tyre lying
        // on it), squared and doubled: a crest of radius r is seen over as far as
        // sqrt(this * r). Seen from the camera, which follows this far behind
        private const float CrestSightFactor = 14.4f;     // m
        private const float CameraDistance = 12f;         // m

        // In a bend the barrier on its inner side stands in the way as well
        private const float BendCrestScale = 1.5f;
        private const float MinCrestRadius = 500f;        // m
        private const float MinDipRadius = 400f;          // m
        private const float MaxDipAcceleration = 9f;      // m/s^2
        private const float MinSlopeChangeTime = 2f;      // s
        private const float MaxSlopeChangeTime = 4f;      // s
        private const float MaxSlopeHoldTime = 2f;        // s

        // =====================================================================
        // Segments
        // =====================================================================

        /// <summary>A dash of the lane markings with its gap (m).</summary>
        public const float Dash = RoadGrid.DashSpacing;

        /// <summary>Longest and shortest segment (dashes, 194 m and 43 m).</summary>
        public const int LongestPiece = 18;
        public const int ShortestPiece = 4;

        private const float MinStraight = 120f;           // m
        private const int PathSteps = 24;

        // Without it, two seeds next to each other would give the same random
        // numbers in another order
        private const uint SeedSalt = 0x9E3779B9u;

        // =====================================================================
        // Structures
        // =====================================================================

        // How often a straight stretch carries which of them, or nothing. A kind
        // has to wait until the last one is about this far back, its length included.
        // Meanwhile the others have its share, and the stretch stays empty if all
        // three have to wait. In the end about every seventh does
        private const float TunnelShare = 0.4f;
        private const float OverpassShare = 0.33f;
        private const float ForkShare = 0.22f;
        private const float NothingShare = 0.05f;
        private const float MinTunnelGap = 1000f;         // m
        private const float MinOverpassGap = 1600f;       // m
        private const float MinForkGap = 2400f;           // m

        // A tunnel has as many segments as the car passes in this time, or down
        // to half as many. The others are one segment long
        private const float MaxTunnelTime = 8f;           // s
        private const int MaxTunnelPieces = 4;

        // Open road before and after it
        private const float StructureLeadTime = 1f;       // s
        private const float MinStructureLead = 60f;       // m

        /// <summary>
        /// How much the road may wind at this point of a run: 0 at its start,
        /// 1 from FullProgress on.
        /// </summary>
        /// <param name="distance">Metres driven this run.</param>
        /// <param name="time">Seconds driven this run.</param>
        public static float Level(float distance, float time)
        {
            return math.saturate(DifficultyCurve.Progress(distance, time) / FullProgress);
        }

        /// <summary>
        /// What the run will be like when the car gets to the road being built:
        /// how much the road may wind there, and the speed to build it for. That
        /// is the pace of the run by then, or more for a car that is already
        /// faster: it may get faster still on the way.
        /// </summary>
        /// <param name="distance">Metres driven this run.</param>
        /// <param name="time">Seconds driven this run.</param>
        /// <param name="speed">Current speed (m/s).</param>
        /// <param name="ahead">How far ahead the road is being built (m).</param>
        /// <param name="mode">Decides how fast the car can get.</param>
        /// <param name="level">How much the road may wind there.</param>
        /// <param name="speedThere">Speed to build it for (m/s).</param>
        public static void Outlook(float distance, float time, float speed, float ahead, GameMode mode,
            out float level, out float speedThere)
        {
            ahead = math.max(ahead, 0f);
            speed = math.max(speed, VehicleDynamics.PaceStart);
            float arrival = ahead / speed;

            // With the throttle down all the way there
            float flatOut = speed;
            for (int i = 0; i < ThrottleSteps; i++)
            {
                flatOut += VehicleDynamics.BoostAcceleration(flatOut) * VehicleDynamics.BoostScale(mode)
                    * ahead / (ThrottleSteps * flatOut);
            }

            level = Level(distance + ahead, time + arrival);
            speedThere = math.max(math.lerp(speed, flatOut, ThrottleShare),
                VehicleDynamics.PaceSpeed(time + arrival, distance + ahead, VehicleDynamics.PaceGrowth(mode)));
        }

        /// <summary>Sharpest bend at this level and speed (1/m).</summary>
        /// <param name="level">How much the road may wind.</param>
        /// <param name="speed">Speed the bend is taken at (m/s).</param>
        /// <param name="gripShare">Share of its grip that wear has left the car, see VehicleDynamics.GripShare.</param>
        public static float MaxCurvature(float level, float speed, float gripShare = 1f)
        {
            float v = math.max(speed, VehicleDynamics.PaceStart);
            float share = math.clamp(BendGripShare - (v - BendGripSpeed) * BendGripFalloff,
                MinBendGripShare, BendGripShare);
            float grip = VehicleDynamics.GripLimit(v, 1f, false, 1f, false, false, false);
            float held = share * grip * gripShare / VehicleDynamics.CurveAcceleration(v, 1f);

            return math.min(held, math.lerp(GentleCurvature, SharpCurvature, math.saturate(level)));
        }

        /// <summary>Tightest crest that still shows what lies behind it in time (m).</summary>
        public static float CrestRadius(float speed)
        {
            float sight = math.max(speed, 0f) * CrestSightTime + CameraDistance;
            return math.max(MinCrestRadius, sight * sight / CrestSightFactor);
        }

        /// <summary>Tightest dip that does not slam the car into the road (m).</summary>
        public static float DipRadius(float speed)
        {
            return math.max(MinDipRadius, speed * speed / MaxDipAcceleration);
        }

        /// <summary>
        /// A road that goes on from here, straight for a while.
        /// </summary>
        public static RoadPlanState Start(float3 position, float heading, float straight, uint seed)
        {
            return new RoadPlanState
            {
                Position = position,
                Heading = heading,
                StraightLeft = Dashes(math.max(straight, MinStraight)),
                HillsLast = true,
                Seed = SplineUtilities.Hash(seed, SeedSalt)
            };
        }

        /// <summary>
        /// Next segment of the road.
        /// </summary>
        /// <param name="state">Where the road ends and what the plan is in the middle of.</param>
        /// <param name="level">How much the road may wind, see <see cref="Level"/>.</param>
        /// <param name="speed">How fast the car will be there (m/s).</param>
        /// <param name="gripShare">Share of its grip that wear has left the car: at speed, bends get wider for a worn one.</param>
        public static RoadPiece Next(ref RoadPlanState state, float level, float speed, float gripShare = 1f)
        {
            level = math.saturate(level);
            speed = math.max(speed, VehicleDynamics.PaceStart);

            if (!IsOnStraight(state))
            {
                if (state.CurvatureLeft == 0)
                    PlanBend(ref state, level, speed, gripShare);
                if (state.SlopeLeft == 0)
                    PlanSlope(ref state, level, speed);

                // Neither bends nor hills left: time for a rest
                if (state.CurvatureLeft == 0 && state.SlopeLeft == 0)
                    PlanStraight(ref state, level, speed);
            }

            return IsOnStraight(state)
                ? NextStraight(ref state, level)
                : NextWinding(ref state);
        }

        private static bool IsOnStraight(in RoadPlanState state)
        {
            return state.LeadLeft + state.StructureLeft + state.StraightLeft > 0;
        }

        /// <summary>
        /// Next segment of a straight stretch: open road, then the structure if
        /// there is one, then open road again.
        /// </summary>
        private static RoadPiece NextStraight(ref RoadPlanState state, float level)
        {
            RoadPiece piece;

            if (state.LeadLeft > 0)
            {
                int length = FirstPart(state.LeadLeft);
                state.LeadLeft -= length;
                piece = Build(ref state, length, 0f, 0f);
            }
            else if (state.StructureLeft > 0)
            {
                piece = Build(ref state, LongestPiece, 0f, 0f);
                piece.Type = state.Structure;
                piece.IsEntry = state.StructureLeft == state.StructureLength;
                state.StructureLeft--;
                piece.IsExit = state.StructureLeft == 0;
            }
            else
            {
                int length = FirstPart(state.StraightLeft);
                state.StraightLeft -= length;
                piece = Build(ref state, length, 0f, 0f);
            }

            piece.IsStraight = true;

            if (!IsOnStraight(state))
                PlanWinding(ref state, level);

            return piece;
        }

        /// <summary>
        /// Next segment of a winding stretch: up to where the bend or the hill
        /// under way comes to the end of its present part, whichever is first.
        /// </summary>
        private static RoadPiece NextWinding(ref RoadPlanState state)
        {
            int bend = state.CurvatureLeft;
            int hill = state.SlopeLeft;

            // Two ends close together would leave a sliver of road between them.
            // The hill gives way, and only ever gets gentler by it
            if (bend > 0 && hill > 0 && bend != hill && math.abs(bend - hill) < ShortestPiece)
                hill = hill < bend ? bend : bend + ShortestPiece;

            int length = FirstPart(bend > 0 && hill > 0 ? math.min(bend, hill) : math.max(bend, hill));

            float curvature = StepToward(state.Curvature, state.CurvatureTarget, ref bend, length);
            float slope = StepToward(state.Slope, state.SlopeTarget, ref hill, length);

            state.CurvatureLeft = bend;
            state.SlopeLeft = hill;
            return Build(ref state, length, curvature, slope);
        }

        /// <summary>Whole dashes that come closest to a length, at least one.</summary>
        private static int Dashes(float length)
        {
            return math.max(1, (int)math.round(length / Dash));
        }

        /// <summary>Whole dashes that are no shorter than a length.</summary>
        private static int DashesFor(float length)
        {
            return math.max(1, (int)math.ceil(length / Dash));
        }

        /// <summary>The first of the segments a stretch is cut into (dashes).</summary>
        private static int FirstPart(int length)
        {
            int parts = (length + LongestPiece - 1) / LongestPiece;
            return (length + parts - 1) / parts;
        }

        /// <summary>Value after a step on the way to a target, and the way left.</summary>
        private static float StepToward(float value, float target, ref int left, int step)
        {
            if (left == 0)
                return value;

            if (step < left)
                target = math.lerp(value, target, step / (float)left);

            left = math.max(left - step, 0);
            return target;
        }

        // =====================================================================
        // What comes next
        // =====================================================================

        private static void PlanStraight(ref RoadPlanState state, float level, float speed)
        {
            float shortest = math.lerp(CalmStraightMin, BusyStraightMin, level);
            float longest = math.lerp(CalmStraightMax, BusyStraightMax, level);
            float straight = math.lerp(shortest, longest, Roll(ref state)) * speed;

            state.StructureLength = PlanStructure(ref state, speed);
            state.StructureLeft = state.StructureLength;

            if (state.StructureLeft == 0)
            {
                state.StraightLeft = Dashes(math.max(straight, MinStraight));
                return;
            }

            // The structure takes its place out of the middle of the stretch
            float lead = math.max(0.5f * (straight - state.StructureLeft * LongestPiece * Dash),
                math.max(MinStructureLead, StructureLeadTime * speed));
            state.LeadLeft = state.StraightLeft = Dashes(lead);
        }

        /// <summary>
        /// Picks the structure that stands on the next straight stretch, if any,
        /// and returns how many segments it is long.
        /// </summary>
        private static int PlanStructure(ref RoadPlanState state, float speed)
        {
            float tunnels = state.SinceTunnel < MinTunnelGap ? 0f : TunnelShare;
            float overpasses = state.SinceOverpass < MinOverpassGap ? 0f : OverpassShare;
            float forks = state.SinceFork < MinForkGap ? 0f : ForkShare;
            float roll = Roll(ref state) * (tunnels + overpasses + forks + NothingShare);

            if (roll < tunnels)
            {
                state.SinceTunnel = 0f;
                state.Structure = TrackSegmentType.Tunnel;

                int longest = math.clamp((int)(MaxTunnelTime * speed / (LongestPiece * Dash)), 1, MaxTunnelPieces);
                int shortest = (longest + 1) / 2;
                return math.min(shortest + (int)(Roll(ref state) * (longest - shortest + 1)), longest);
            }

            if (roll < tunnels + overpasses)
            {
                state.SinceOverpass = 0f;
                state.Structure = TrackSegmentType.Overpass;
                return 1;
            }

            if (roll < tunnels + overpasses + forks)
            {
                state.SinceFork = 0f;
                state.Structure = TrackSegmentType.Fork;
                return 1;
            }

            return 0;
        }

        /// <summary>
        /// Decides what a winding stretch is made of. Early on it is one bend, with
        /// a hill or in turn with one, later several bends in a row over hills.
        /// </summary>
        private static void PlanWinding(ref RoadPlanState state, float level)
        {
            bool both = Roll(ref state) < CalmMixChance + level;
            bool bends = both || state.HillsLast;
            if (!both)
                state.HillsLast = !bends;

            state.BendsLeft = bends
                ? 1 + (int)math.min(MaxBends - 1f, Roll(ref state) * (1f + (MaxBends - 1f) * level))
                : 0;

            // Next to bends the hills go on until the last bend is done
            state.HillsLeft = both ? int.MaxValue
                : bends ? 0
                : 1 + (int)(Roll(ref state) * (1f + 2f * level));

            state.BendStep = 0;
            state.BendSide = 0f;
            state.OnSlope = true;
        }

        private static void PlanBend(ref RoadPlanState state, float level, float speed, float gripShare)
        {
            switch (state.BendStep)
            {
                case 1: // Into the bend: now along it
                    state.BendStep = 2;
                    if (state.BendHold > 0)
                    {
                        state.CurvatureTarget = state.Curvature;
                        state.CurvatureLeft = state.BendHold;
                        return;
                    }
                    goto case 2;

                case 2: // Along the bend: now out of it
                    state.BendStep = 0;
                    state.CurvatureTarget = 0f;
                    state.CurvatureLeft = state.BendEntry;
                    return;
            }

            if (state.BendsLeft <= 0)
            {
                // The last bend is done: let the hills come to an end too
                if (state.HillsLeft == int.MaxValue)
                    state.HillsLeft = 0;
                return;
            }

            state.BendsLeft--;

            // Left and right in turn. The first one turns back toward +Z and x = 0
            float astray = state.Heading + math.clamp(state.Position.x / 3000f, -0.3f, 0.3f);
            float side = state.BendSide != 0f ? -state.BendSide
                : math.abs(astray) > 0.2f ? -math.sign(astray)
                : Roll(ref state) < 0.5f ? -1f : 1f;

            float turn = math.lerp(GentleTurn, SharpTurn, level) * math.lerp(0.6f, 1f, Roll(ref state));
            if (MaxHeading - side * state.Heading < 0.4f * turn)
                side = -side;
            turn = math.min(turn, MaxHeading - side * state.Heading);

            float curvature = MaxCurvature(level, speed, gripShare) * math.lerp(0.7f, 1f, Roll(ref state));
            int entry = DashesFor(math.max(MinBendEntry, BendEntryTime * speed));
            int longestHold = DashesFor(MaxBendHoldTime * speed);

            // Into a bend and out of it together turn as far as a peak as long as
            // one of them. What is missing is turned along the peak
            int hold = (int)math.ceil(turn / (curvature * Dash)) - entry;
            hold = hold < ShortestPiece / 2 ? 0 : math.clamp(hold, ShortestPiece, longestHold);
            curvature = math.min(curvature, turn / ((entry + hold) * Dash));

            state.BendStep = 1;
            state.BendSide = side;
            state.BendEntry = entry;
            state.BendHold = hold;
            state.CurvatureTarget = side * curvature;
            state.CurvatureLeft = entry;
        }

        private static void PlanSlope(ref RoadPlanState state, float level, float speed)
        {
            // Along the slope for a moment before it changes again
            if (!state.OnSlope)
            {
                state.OnSlope = true;
                int hold = Dashes(Roll(ref state) * MaxSlopeHoldTime * speed);
                if (hold >= ShortestPiece)
                {
                    state.SlopeTarget = state.Slope;
                    state.SlopeLeft = hold;
                    return;
                }
            }

            float target = 0f;
            if (state.HillsLeft > 0)
            {
                if (state.HillsLeft != int.MaxValue)
                    state.HillsLeft--;

                // Up and down in turn, unless there is no room left that way
                float side = state.Slope != 0f ? -math.sign(state.Slope)
                    : Roll(ref state) < 0.5f ? -1f : 1f;
                if (side * state.Position.y > 0.5f * MaxHeight)
                    side = -side;

                float slope = math.lerp(GentleSlope, SteepSlope, level) * math.lerp(0.55f, 1f, Roll(ref state));
                target = side * math.min(slope, SlopeWithin(MaxHeight - side * state.Position.y, speed));
            }
            else if (state.Slope == 0f)
            {
                return;
            }

            bool bending = state.CurvatureLeft > 0 || state.BendsLeft > 0;
            float crest = CrestRadius(speed) * (bending ? BendCrestScale : 1f);
            float radius = target < state.Slope ? crest : DipRadius(speed);
            float longest = MaxSlopeChangeTime * speed;
            float length = math.max(math.abs(target - state.Slope) * radius, MinSlopeChangeTime * speed);

            // A slope that cannot be reached in time gets less steep; level ground
            // always is, however long it takes
            if (length > longest && target != 0f)
            {
                target = state.Slope + math.sign(target - state.Slope) * longest / radius;
                length = longest;
            }

            state.OnSlope = target == 0f;
            state.SlopeTarget = target;
            state.SlopeLeft = DashesFor(length);
        }

        /// <summary>
        /// Slope of a hill that is no higher than this (rad): over to the slope,
        /// along it for as long as that may last, and back to level.
        /// </summary>
        private static float SlopeWithin(float height, float speed)
        {
            // height = radius * slope^2 + hold * slope
            float radius = 0.5f * (BendCrestScale * CrestRadius(speed) + DipRadius(speed));
            float hold = MaxSlopeHoldTime * speed;
            return (math.sqrt(hold * hold + 4f * radius * math.max(height, 0f)) - hold) / (2f * radius);
        }

        /// <summary>Next number of the plan's own random sequence, 0 to 1.</summary>
        private static float Roll(ref RoadPlanState state)
        {
            return SplineUtilities.HashToFloat(SplineUtilities.Hash(state.Seed, state.Rolls++));
        }

        // =====================================================================
        // Shape
        // =====================================================================

        /// <summary>
        /// Continues the road by a segment along which curvature and slope
        /// change evenly to the given values.
        /// </summary>
        private static RoadPiece Build(ref RoadPlanState state, int dashes, float curvature, float slope)
        {
            float length = dashes * Dash;
            float3 start = Direction(state.Heading, state.Slope);
            float turn = (curvature - state.Curvature) / (2f * length);

            // There is no formula for where such a curve ends: walk along it
            float3 way = float3.zero;
            float step = length / PathSteps;
            for (int i = 0; i < PathSteps; i++)
            {
                float s = (i + 0.5f) * step;
                way += step * Direction(
                    state.Heading + (state.Curvature + turn * s) * s,
                    math.lerp(state.Slope, slope, s / length));
            }

            float heading = state.Heading + 0.5f * (state.Curvature + curvature) * length;

            // Tangents as long as the segment make the spline cover it evenly. In a
            // round bend they must be a touch longer to give the same curvature
            float angle = length * length * math.max(0f, state.Curvature * curvature);
            float reach = length * (1f + angle / 48f);

            var piece = new RoadPiece
            {
                P0 = state.Position,
                T0 = start * reach,
                P1 = state.Position + way,
                T1 = Direction(heading, slope) * reach,
                Length = length,
                Type = state.Curvature == 0f && curvature == 0f
                    ? TrackSegmentType.Straight
                    : TrackSegmentType.Curve
            };

            state.SinceTunnel += length;
            state.SinceOverpass += length;
            state.SinceFork += length;

            state.Position = piece.P1;
            state.Heading = heading;
            state.Slope = slope;
            state.Curvature = curvature;
            return piece;
        }

        private static float3 Direction(float heading, float slope)
        {
            math.sincos(heading, out float sinHeading, out float cosHeading);
            math.sincos(slope, out float sinSlope, out float cosSlope);
            return new float3(sinHeading * cosSlope, sinSlope, cosHeading * cosSlope);
        }
    }
}

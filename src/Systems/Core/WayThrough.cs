// ============================================================================
// Nightflow - Way Through Traffic
// Pure helper that checks whether the player, or an emergency vehicle, can
// still get past the cars and hazards ahead, which car should make room if
// not, and which lane to take. No engine dependencies beyond native
// containers; unit tested in WayThroughTests.
// ============================================================================

using Unity.Collections;
using Unity.Mathematics;

namespace Nightflow.Systems
{
    /// <summary>Something on the road that somebody has to get past.</summary>
    public struct RoadUser
    {
        /// <summary>Position along the road (m).</summary>
        public float Z;

        /// <summary>Forward speed (m/s); 0 for a hazard.</summary>
        public float Speed;

        /// <summary>Half its length (m).</summary>
        public float HalfLength;

        /// <summary>Lane it is in, and the one it is changing to (the same if it is not).</summary>
        public int Lane;
        public int TargetLane;

        /// <summary>True for traffic, which can make room; false for hazards.</summary>
        public bool CanGiveWay;

        /// <summary>True if it takes up this lane: its own, the one it changes to and any in between.</summary>
        public bool Takes(int lane)
        {
            return (lane - Lane) * (lane - TargetLane) <= 0;
        }
    }

    /// <summary>Whoever is looking for a way: the player or an emergency vehicle.</summary>
    public struct Traveller
    {
        /// <summary>Position along the road (m).</summary>
        public float Z;

        /// <summary>Speed it wants to hold (m/s).</summary>
        public float Speed;

        /// <summary>Lane it is in, or changing to.</summary>
        public int Lane;

        /// <summary>Half its length plus some air (m).</summary>
        public float Reach;

        /// <summary>Time a lane change takes it (s).</summary>
        public float ChangeSeconds;

        /// <summary>Its own entry among the road users, -1 if it has none.</summary>
        public int Self;

        /// <summary>
        /// It counts on traffic it meets later than this to have made room by
        /// then, and on cars that are changing lanes to finish that (s); 0 if it
        /// cannot count on either.
        /// </summary>
        public float TrafficClearsIn;
    }

    /// <summary>
    /// Traffic moves at its own speeds, so now and then cars line up across all
    /// lanes. HazardPlacement keeps rows of hazards passable when it places
    /// them; for moving cars it takes a look ahead: hold the player's speed,
    /// assume everybody else holds theirs, and try every sequence of timed lane
    /// changes there is room for. A driver steering by hand needs no more time
    /// and less room (PlayerSteering). Emergency vehicles find their way through
    /// traffic by the same look ahead.
    /// </summary>
    public static class WayThrough
    {
        /// <summary>How far ahead to look: Steps x StepSeconds = 6 s.</summary>
        public const int Steps = 40;
        public const float StepSeconds = 0.15f;

        /// <summary>Half the player car's length plus some air (m).</summary>
        public const float PlayerReach = 2.7f;

        // Room a lane change needs in the new lane (m, and s at the speed
        // somebody closes from behind)
        public const float ChangeRoomAhead = 12f;
        public const float ChangeRoomBehind = 10f;
        public const float ChangeBehindSeconds = 1.5f;

        // Share of a lane change after which the car is out of its old lane,
        // and before which it is not in the new one yet
        public const float LeavesOldLane = 0.9f;
        private const float EntersNewLane = 0.15f;

        // Traffic that is changing lanes now is out of its old lane by then (s)
        private const float TrafficHasChangedIn = 1f;

        // A lane change has to get a vehicle at least this much further (steps)
        private const int WorthChanging = 4;

        private const int Lanes = 4;

        /// <summary>
        /// True if somebody in the new lane leaves too little room for a lane
        /// change: the window ahead is the road closed on them while the change
        /// is under way. SteeringSystem refuses the autopilot such a change.
        /// </summary>
        /// <param name="dz">Their position ahead of the car changing lanes (m).</param>
        /// <param name="closing">Speed at which it closes on them (m/s); negative if they are faster.</param>
        /// <param name="seconds">Time the lane change takes.</param>
        public static bool BlocksChange(float dz, float closing, float seconds)
        {
            return dz < ChangeRoomAhead + math.max(0f, closing) * seconds &&
                   dz > -ChangeRoomBehind - math.max(0f, -closing) * ChangeBehindSeconds;
        }

        /// <summary>The player, for a look ahead from this position, speed and lane.</summary>
        public static Traveller Player(float z, float speed, int lane)
        {
            return new Traveller
            {
                Z = z,
                Speed = speed,
                Lane = lane,
                Reach = PlayerReach,
                ChangeSeconds = HazardPlacement.LaneChangeDuration(speed),
                Self = -1
            };
        }

        /// <summary>
        /// Index of the car that has to make room for the traveller to get
        /// through, or -1 if there is a way (or no car whose absence would open
        /// one).
        /// </summary>
        /// <param name="users">Everything on the road near the traveller.</param>
        public static int FindBlocker(NativeArray<RoadUser> users, in Traveller traveller)
        {
            int reached = Survival(users, traveller, -1);
            if (reached >= Steps)
                return -1;

            int blocker = -1;
            int best = reached;
            float reach = Steps * StepSeconds;

            for (int i = 0; i < users.Length; i++)
            {
                RoadUser user = users[i];
                float dz = user.Z - traveller.Z;
                if (i == traveller.Self || !user.CanGiveWay || dz < -ChangeRoomBehind - traveller.Reach ||
                    dz > (traveller.Speed - user.Speed) * reach + ChangeRoomAhead * 2f)
                    continue;

                // Between equals the one furthest ahead has the shortest way out
                int without = Survival(users, traveller, i);
                if (without > best || (without == best && blocker >= 0 && user.Z > users[blocker].Z))
                {
                    best = without;
                    blocker = i;
                }
            }

            return blocker;
        }

        /// <summary>
        /// Steps the traveller can keep going without touching anything, up to
        /// <see cref="Steps"/>, as if user <paramref name="ignore"/> were not there.
        /// </summary>
        public static int Survival(NativeArray<RoadUser> users, in Traveller traveller, int ignore)
        {
            LookAhead(users, traveller, ignore, out var free, out var room, out var best);
            int result = math.max(best[math.clamp(traveller.Lane, 0, Lanes - 1)], 0);

            best.Dispose();
            room.Dispose();
            free.Dispose();
            return result;
        }

        /// <summary>
        /// Lane change that gets the traveller further than its own lane does:
        /// -1 left, 1 right, 0 to stay. It stays as long as its lane is clear
        /// for the whole look ahead, and it waits when a later change gets it
        /// further than one now, or as far with its own lane clear for longer.
        /// It is taken to slow down behind somebody ahead in its own lane, so
        /// the change itself may start right behind them.
        /// </summary>
        /// <param name="patience">Stays in its lane if that is clear for this long (s).</param>
        /// <param name="open">How long (s) it can keep going, changing lanes as it needs to.</param>
        public static int SideToTake(NativeArray<RoadUser> users, in Traveller traveller, float patience, out float open)
        {
            LookAhead(users, traveller, -1, out var free, out var room, out var best);

            int lane = math.clamp(traveller.Lane, 0, Lanes - 1);
            open = math.max(best[lane], 0) * StepSeconds;
            int straight = StraightOn(free, 0, lane);
            int side = 0;

            if (straight < math.min(patience / StepSeconds, Steps))
            {
                int changeSteps = ChangeSteps(traveller.ChangeSeconds);
                int furthest = math.max(straight + WorthChanging, best[lane]);
                int furthestStraight = -1;

                for (int direction = -1; direction <= 1; direction += 2)
                {
                    int to = lane + direction;
                    if (to < 0 || to >= Lanes)
                        continue;

                    int reached = AfterChange(free, room, best, 0, lane, to, changeSteps, false);
                    int reachedStraight = StraightOn(free, math.min(changeSteps, Steps), to);

                    // Its own lane stays clear longer, and from there it still
                    // gets as far later
                    if (reachedStraight < straight && straight > 1 && best[Lanes + lane] >= reached)
                        continue;

                    if (reached > furthest || (reached == furthest && reachedStraight > furthestStraight))
                    {
                        furthest = reached;
                        furthestStraight = reachedStraight;
                        side = direction;
                    }
                }
            }

            best.Dispose();
            room.Dispose();
            free.Dispose();
            return side;
        }

        /// <summary>Last step up to which a lane stays free from this step on; one less than the step if it is not.</summary>
        private static int StraightOn(NativeArray<bool> free, int step, int lane)
        {
            while (step <= Steps && free[step * Lanes + lane])
                step++;
            return step - 1;
        }

        private static int ChangeSteps(float changeSeconds)
        {
            return (int)math.ceil(changeSeconds / StepSeconds);
        }

        /// <summary>
        /// Where and when each lane is free to drive in (free) and to change
        /// into (room), and the furthest step that can be reached from each
        /// step and lane (best).
        /// </summary>
        private static void LookAhead(NativeArray<RoadUser> users, in Traveller traveller, int ignore,
            out NativeArray<bool> free, out NativeArray<bool> room, out NativeArray<int> best)
        {
            free = new NativeArray<bool>((Steps + 1) * Lanes, Allocator.Temp);
            room = new NativeArray<bool>((Steps + 1) * Lanes, Allocator.Temp);
            for (int i = 0; i < free.Length; i++)
            {
                free[i] = true;
                room[i] = true;
            }

            for (int u = 0; u < users.Length; u++)
            {
                if (u == ignore || u == traveller.Self)
                    continue;

                RoadUser user = users[u];
                float closing = traveller.Speed - user.Speed;
                float reach = traveller.Reach + user.HalfLength + math.abs(closing) * StepSeconds * 0.5f;
                bool givesWay = user.CanGiveWay && traveller.TrafficClearsIn > 0f;
                int last = givesWay
                    ? math.min((int)(traveller.TrafficClearsIn / StepSeconds), Steps)
                    : Steps;

                for (int step = 0; step <= last; step++)
                {
                    float dz = user.Z - traveller.Z - closing * step * StepSeconds;
                    bool touches = math.abs(dz) < reach;
                    bool blocks = BlocksChange(dz, closing, traveller.ChangeSeconds);
                    if (!touches && !blocks)
                        continue;

                    int leaving = givesWay && step * StepSeconds > TrafficHasChangedIn ? user.TargetLane : user.Lane;
                    for (int l = math.min(leaving, user.TargetLane); l <= math.max(leaving, user.TargetLane); l++)
                        Mark(ref free, ref room, step, l, touches, blocks);
                }
            }

            // Backwards from the end of the look-ahead
            int changeSteps = ChangeSteps(traveller.ChangeSeconds);
            best = new NativeArray<int>((Steps + 1) * Lanes, Allocator.Temp);

            for (int step = Steps; step >= 0; step--)
            {
                for (int l = 0; l < Lanes; l++)
                {
                    if (!free[step * Lanes + l])
                    {
                        best[step * Lanes + l] = step - 1;
                        continue;
                    }

                    int furthest = step == Steps ? Steps : math.max(step, best[(step + 1) * Lanes + l]);

                    for (int to = l - 1; to <= l + 1 && furthest < Steps; to += 2)
                    {
                        if (to >= 0 && to < Lanes)
                            furthest = math.max(furthest, AfterChange(free, room, best, step, l, to, changeSteps, true));
                    }

                    best[step * Lanes + l] = furthest;
                }
            }
        }

        /// <summary>
        /// Furthest step that can be reached by changing lanes at this step, -1
        /// if there is no room for it.
        /// </summary>
        /// <param name="keepsSpeed">
        /// False for a change behind somebody in the old lane that the traveller
        /// slows down for until it is out of there.
        /// </param>
        private static int AfterChange(NativeArray<bool> free, NativeArray<bool> room, NativeArray<int> best,
            int step, int from, int to, int changeSteps, bool keepsSpeed)
        {
            if (!room[step * Lanes + to])
                return -1;

            int leaves = keepsSpeed ? (int)math.ceil(changeSteps * LeavesOldLane) : 0;
            int enters = (int)math.floor(changeSteps * EntersNewLane);
            int end = math.min(Steps, step + changeSteps);
            int s = step;
            while (s <= end &&
                   (s - step >= leaves || free[s * Lanes + from]) &&
                   (s - step <= enters || free[s * Lanes + to]))
            {
                s++;
            }

            return s > end ? best[end * Lanes + to] : s - 1;
        }

        private static void Mark(ref NativeArray<bool> free, ref NativeArray<bool> room,
            int step, int lane, bool touches, bool blocks)
        {
            if (lane < 0 || lane >= Lanes)
                return;

            if (touches)
                free[step * Lanes + lane] = false;
            if (blocks)
                room[step * Lanes + lane] = false;
        }
    }
}

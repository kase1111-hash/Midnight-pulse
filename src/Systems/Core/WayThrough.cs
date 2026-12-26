// ============================================================================
// Nightflow - Way Through Traffic
// Pure helper that checks whether the player can still get past the cars and
// hazards ahead, and which car should make room if not. No engine
// dependencies beyond native containers; unit tested in WayThroughTests.
// ============================================================================

using Unity.Collections;
using Unity.Mathematics;

namespace Nightflow.Systems
{
    /// <summary>Something on the road that the player has to get past.</summary>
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
    }

    /// <summary>
    /// Traffic moves at its own speeds, so now and then cars line up across all
    /// lanes. HazardPlacement keeps rows of hazards passable when it places
    /// them; for moving cars it takes a look ahead: hold the player's speed,
    /// assume everybody else holds theirs, and try every sequence of lane
    /// changes that SteeringSystem would allow.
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
        private const float LeavesOldLane = 0.9f;
        private const float EntersNewLane = 0.15f;

        private const int Lanes = 4;

        /// <summary>
        /// True if somebody in the new lane leaves too little room for a lane
        /// change: the window ahead is the road closed on them while the change
        /// is under way. SteeringSystem refuses such a change.
        /// </summary>
        /// <param name="dz">Their position ahead of the car changing lanes (m).</param>
        /// <param name="closing">Speed at which it closes on them (m/s); negative if they are faster.</param>
        /// <param name="seconds">Time the lane change takes.</param>
        public static bool BlocksChange(float dz, float closing, float seconds)
        {
            return dz < ChangeRoomAhead + math.max(0f, closing) * seconds &&
                   dz > -ChangeRoomBehind - math.max(0f, -closing) * ChangeBehindSeconds;
        }

        /// <summary>
        /// Index of the car that has to make room for the player to get through,
        /// or -1 if there is a way (or no car whose absence would open one).
        /// </summary>
        /// <param name="users">Everything on the road near the player.</param>
        /// <param name="z">Player position along the road (m).</param>
        /// <param name="speed">Player speed (m/s).</param>
        /// <param name="lane">Lane the player is in, or changing to.</param>
        public static int FindBlocker(NativeArray<RoadUser> users, float z, float speed, int lane)
        {
            int reached = Survival(users, z, speed, lane, -1);
            if (reached >= Steps)
                return -1;

            int blocker = -1;
            int best = reached;
            float reach = Steps * StepSeconds;

            for (int i = 0; i < users.Length; i++)
            {
                RoadUser user = users[i];
                float dz = user.Z - z;
                if (!user.CanGiveWay || dz < -ChangeRoomBehind - PlayerReach ||
                    dz > (speed - user.Speed) * reach + ChangeRoomAhead * 2f)
                    continue;

                // Between equals the one furthest ahead has the shortest way out
                int without = Survival(users, z, speed, lane, i);
                if (without > best || (without == best && blocker >= 0 && user.Z > users[blocker].Z))
                {
                    best = without;
                    blocker = i;
                }
            }

            return blocker;
        }

        /// <summary>
        /// Steps the player can keep going without touching anything, up to
        /// <see cref="Steps"/>, as if user <paramref name="ignore"/> were not there.
        /// </summary>
        public static int Survival(NativeArray<RoadUser> users, float z, float speed, int lane, int ignore)
        {
            var free = new NativeArray<bool>((Steps + 1) * Lanes, Allocator.Temp);
            var room = new NativeArray<bool>((Steps + 1) * Lanes, Allocator.Temp);
            for (int i = 0; i < free.Length; i++)
            {
                free[i] = true;
                room[i] = true;
            }

            float changeSeconds = HazardPlacement.LaneChangeDuration(speed);

            for (int u = 0; u < users.Length; u++)
            {
                if (u == ignore)
                    continue;

                RoadUser user = users[u];
                float closing = speed - user.Speed;
                float reach = PlayerReach + user.HalfLength + math.abs(closing) * StepSeconds * 0.5f;

                for (int step = 0; step <= Steps; step++)
                {
                    float dz = user.Z - z - closing * step * StepSeconds;
                    bool touches = math.abs(dz) < reach;
                    bool blocks = BlocksChange(dz, closing, changeSeconds);
                    if (!touches && !blocks)
                        continue;

                    Mark(ref free, ref room, step, user.Lane, touches, blocks);
                    Mark(ref free, ref room, step, user.TargetLane, touches, blocks);
                }
            }

            // Backwards from the end of the look-ahead: the furthest step that can
            // be reached from each step and lane
            int changeSteps = (int)math.ceil(changeSeconds / StepSeconds);
            int leaves = (int)math.ceil(changeSteps * LeavesOldLane);
            int enters = (int)math.floor(changeSteps * EntersNewLane);
            var best = new NativeArray<int>((Steps + 1) * Lanes, Allocator.Temp);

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
                        if (to < 0 || to >= Lanes || !room[step * Lanes + to])
                            continue;

                        int end = math.min(Steps, step + changeSteps);
                        int s = step;
                        while (s <= end &&
                               (s - step >= leaves || free[s * Lanes + l]) &&
                               (s - step <= enters || free[s * Lanes + to]))
                        {
                            s++;
                        }

                        furthest = math.max(furthest, s > end ? best[end * Lanes + to] : s - 1);
                    }

                    best[step * Lanes + l] = furthest;
                }
            }

            int result = math.max(best[math.clamp(lane, 0, Lanes - 1)], 0);

            best.Dispose();
            room.Dispose();
            free.Dispose();
            return result;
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

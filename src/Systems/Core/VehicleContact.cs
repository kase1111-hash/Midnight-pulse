// ============================================================================
// Nightflow - Vehicle Contact Logic
// Pure helpers for the player touching traffic and emergency vehicles: who hit
// whom, how hard, and how far apart following cars keep. No engine
// dependencies; unit tested in VehicleContactTests.
// ============================================================================

using Unity.Mathematics;

namespace Nightflow.Systems
{
    /// <summary>One car in the road frame: x = across the road, y = along it.</summary>
    public struct ContactBody
    {
        /// <summary>Half width (x) and half length (y) in metres.</summary>
        public float2 HalfSize;

        /// <summary>Sideways (x) and forward (y) speed in m/s.</summary>
        public float2 Velocity;
    }

    /// <summary>How the player and another car touch this frame.</summary>
    public struct Contact
    {
        /// <summary>True if the two cars overlap.</summary>
        public bool Touching;

        /// <summary>
        /// Which side of the player the other car is on, as a unit axis:
        /// (0, 1) ahead, (0, -1) behind, (1, 0) right, (-1, 0) left.
        /// </summary>
        public float2 Side;

        /// <summary>How far the cars overlap along that axis (m).</summary>
        public float Depth;

        /// <summary>Speed at which they close along that axis (m/s); negative = parting.</summary>
        public float ClosingSpeed;

        /// <summary>True for a bumper hit, false for a door-to-door one.</summary>
        public bool EndOn => Side.y != 0f;
    }

    /// <summary>
    /// Rules for car-to-car contact and for keeping a distance.
    /// </summary>
    public static class VehicleContact
    {
        /// <summary>Contacts closing slower than this only push the cars apart (m/s).</summary>
        public const float MinImpactSpeed = 2f;

        /// <summary>Seconds before the same car can hurt the player again (spec 10).</summary>
        public const float RepeatDelay = 0.5f;

        /// <summary>
        /// A hit on a moving car closing faster than this wrecks the player
        /// (m/s; v_crash of spec 05). Crashable.CrashSpeed is the limit for
        /// barriers and is higher, because those are hit at full road speed.
        /// </summary>
        public const float TrafficCrashSpeed = 25f;

        /// <summary>Severity of hitting a moving car: as bad as a barrier.</summary>
        public const float TrafficSeverity = 0.9f;

        /// <summary>Severity of a brush with an emergency vehicle: a shove, not a wreck.</summary>
        public const float EmergencySeverity = 0.3f;

        /// <summary>Mass factor of any car.</summary>
        public const float VehicleMassFactor = 1f;

        /// <summary>Share of the sideways closing speed the cars part with again.</summary>
        public const float SideBounce = 0.3f;

        /// <summary>An emergency vehicle wrecks a player it rams below this speed (m/s).</summary>
        public const float EmergencyCrashSpeed = 20f;

        /// <summary>...or one already damaged beyond this share of the crash threshold.</summary>
        public const float EmergencyCrashDamage = 0.6f;

        /// <summary>Collision box of the player's car, half width and half length (m).</summary>
        public const float PlayerHalfWidth = 0.9f;
        public const float PlayerHalfLength = 2.2f;

        /// <summary>Collision box of an emergency vehicle, half width and half length (m).</summary>
        public const float EmergencyHalfWidth = 1f;
        public const float EmergencyHalfLength = 2.5f;

        // How far a vehicle still counts as right behind the player's bumper:
        // overlapping, with air between them after the hit pushed the player
        // on, and with air beside them before it drives past (m)
        private const float BumperOverlap = 0.3f;
        private const float BumperGap = 2f;
        private const float BumperSideGap = 0.1f;

        /// <summary>
        /// Free road a shove leaves the player with: on top of the lane change
        /// itself, this long (s) to react to what is ahead in the new lane.
        /// </summary>
        public const float ShoveReactionSeconds = 1.25f;

        /// <summary>
        /// Overlap (m) that can still be a touch that began this frame, on top
        /// of what the cars closed in it.
        /// </summary>
        private const float FreshOverlap = 0.3f;

        /// <summary>Bumper-to-centre reach of two cars in line, plus a car door of air (m).</summary>
        public const float FollowReach = 6.5f;

        /// <summary>
        /// Half width and half length of a car turned by <paramref name="yaw"/>
        /// against the road: a car sliding sideways takes up more of it.
        /// </summary>
        public static float2 YawedHalfSize(float2 halfSize, float yaw)
        {
            float s = math.abs(math.sin(yaw));
            float c = math.abs(math.cos(yaw));
            return new float2(halfSize.x * c + halfSize.y * s, halfSize.y * c + halfSize.x * s);
        }

        /// <summary>
        /// True if two boxes standing on the road touch, each turned the way
        /// its rotation points.
        /// </summary>
        /// <param name="offset">Centre of b minus centre of a (world, m).</param>
        /// <param name="halfA">Half width, height and length of a (m).</param>
        /// <param name="halfB">Half width, height and length of b (m).</param>
        public static bool BoxesTouch(float3 offset, quaternion rotationA, float3 halfA,
            quaternion rotationB, float3 halfB)
        {
            if (math.abs(offset.y) > halfA.y + halfB.y)
                return false;

            float2 forwardA = math.normalizesafe(math.forward(rotationA).xz, new float2(0f, 1f));
            float2 forwardB = math.normalizesafe(math.forward(rotationB).xz, new float2(0f, 1f));

            // They are apart if there is a gap across any of their sides
            return !GapAlong(forwardA) && !GapAlong(Across(forwardA)) &&
                   !GapAlong(forwardB) && !GapAlong(Across(forwardB));

            bool GapAlong(float2 axis)
            {
                return math.abs(math.dot(offset.xz, axis)) >
                       Reach(forwardA, halfA.xz, axis) + Reach(forwardB, halfB.xz, axis);
            }
        }

        private static float2 Across(float2 forward) => new float2(forward.y, -forward.x);

        private static float Reach(float2 forward, float2 half, float2 axis)
        {
            return half.x * math.abs(math.dot(Across(forward), axis)) + half.y * math.abs(math.dot(forward, axis));
        }

        /// <summary>
        /// Tests two cars for contact. The side they met on is the axis that
        /// closed last (they already overlapped on the other one), so a fast
        /// hit at a low frame rate is still a rear-end hit and not a scrape,
        /// and cars rubbing doors never turn into a bumper hit.
        /// </summary>
        /// <param name="offset">Other car's centre minus the player's (road frame, m).</param>
        /// <param name="deltaTime">Frame time (s).</param>
        public static Contact Detect(float2 offset, in ContactBody player, in ContactBody other, float deltaTime)
        {
            float2 depth = player.HalfSize + other.HalfSize - math.abs(offset);
            if (!(depth.x > 0f) || !(depth.y > 0f))
                return default;

            var direction = new float2(offset.x < 0f ? -1f : 1f, offset.y < 0f ? -1f : 1f);
            float2 closing = (player.Velocity - other.Velocity) * direction;

            // An overlap deeper than one frame of closing was there before
            bool freshAcross = depth.x <= math.max(closing.x, 0f) * deltaTime + FreshOverlap;
            bool freshAlong = depth.y <= math.max(closing.y, 0f) * deltaTime + FreshOverlap;

            // If that does not settle it: seconds since each axis began to
            // overlap. Resting contacts (no axis closing) fall back to the
            // shallower overlap
            float sinceAcross = closing.x > 0.01f ? depth.x / closing.x : float.MaxValue;
            float sinceAlong = closing.y > 0.01f ? depth.y / closing.y : float.MaxValue;
            bool endOn = freshAlong != freshAcross ? freshAlong
                : sinceAcross == sinceAlong ? depth.y <= depth.x
                : sinceAlong < sinceAcross;

            return new Contact
            {
                Touching = true,
                Side = endOn ? new float2(0f, direction.y) : new float2(direction.x, 0f),
                Depth = endOn ? depth.y : depth.x,
                ClosingSpeed = endOn ? closing.y : closing.x
            };
        }

        /// <summary>
        /// Spec 04 "Collision Rules (Fairness)": an emergency vehicle that rams
        /// the player only wrecks one who is braking, slow or already damaged.
        /// </summary>
        public static bool EmergencyRamWrecks(bool braking, float speed, float totalDamage, float crashThreshold)
        {
            return braking || speed < EmergencyCrashSpeed || totalDamage > crashThreshold * EmergencyCrashDamage;
        }

        /// <summary>
        /// Neighbouring lane to go to: -1 left, 1 right, 0 when neither has
        /// room. Away from a vehicle that hit from the side, else toward the
        /// middle of the road; the other way if that lane has no room.
        /// </summary>
        /// <param name="lane">Lane to leave.</param>
        /// <param name="laneCount">Number of lanes.</param>
        /// <param name="hitSide">Contact.Side.x of the hit.</param>
        /// <param name="busyLanes">Lanes without room (bit per lane).</param>
        public static int SideWithRoom(int lane, int laneCount, float hitSide, int busyLanes)
        {
            int direction = hitSide != 0f
                ? (hitSide > 0f ? -1 : 1)
                : (lane < laneCount / 2 ? 1 : -1);

            if (HasLane(lane + direction, laneCount, busyLanes))
                return direction;

            return HasLane(lane - direction, laneCount, busyLanes) ? -direction : 0;
        }

        /// <summary>
        /// Side on which an emergency vehicle goes around the player: -1 left,
        /// 1 right, 0 to stay behind. Never into the lane the player is making
        /// for, and into the one it is still leaving only when there is no
        /// other way round.
        /// </summary>
        public static int PassingSide(int lane, int laneCount, int playerLane, int playerTargetLane)
        {
            int target = 1 << playerTargetLane;
            int side = SideWithRoom(lane, laneCount, 0f, target | (1 << playerLane));

            return side != 0 ? side : SideWithRoom(lane, laneCount, 0f, target);
        }

        /// <summary>
        /// True while a vehicle that rammed the player is still right behind it.
        /// Not when their doors touch: it would stay pinned alongside.
        /// </summary>
        /// <param name="offset">From the vehicle to the player: across, along (m).</param>
        /// <param name="reach">Centre-to-centre distance at which they touch (m).</param>
        public static bool OnBumper(float2 offset, float2 reach)
        {
            return math.abs(offset.x) < reach.x + BumperSideGap &&
                   offset.y > reach.y - BumperOverlap &&
                   offset.y < reach.y + BumperGap;
        }

        private static bool HasLane(int lane, int laneCount, int busyLanes)
        {
            return lane >= 0 && lane < laneCount && (busyLanes & (1 << lane)) == 0;
        }

        /// <summary>
        /// Fastest speed (m/s) from which a car can still settle in behind the
        /// one ahead by braking at <paramref name="decel"/>. Inside the gap it
        /// drops back.
        /// </summary>
        /// <param name="distance">Centre-to-centre distance to the car ahead (m).</param>
        /// <param name="leadSpeed">Speed of the car ahead (m/s).</param>
        public static float FollowSpeed(float distance, float leadSpeed, float decel)
        {
            float gap = distance - FollowReach;
            if (gap <= 0f)
                return math.max(leadSpeed + gap, 0f);

            return math.sqrt(leadSpeed * leadSpeed + 2f * decel * gap);
        }
    }
}

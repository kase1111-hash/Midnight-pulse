// ============================================================================
// Nightflow - Player Steering
// How the driver's wheel moves the car across the road. No engine dependencies;
// unit tested in PlayerSteeringTests.
//
// The lanes hold the car loosely. A press moves it at once, whatever is on the
// road, and a tap is enough for a whole lane. The wheel held on takes the car
// further, and each lane it comes to catches it a little. Let go, and it
// settles in the lane it is making for.
//
// Nothing refuses a press. Where somebody is in the way the car goes as far
// over as it can without touching them, waits there, and goes on as soon as
// there is room: for as long as the wheel is held, or for a moment after a
// tap. With something right ahead and no time to wait it pushes past a traffic
// car instead, doors rubbing. What stands in the car's own path is the
// driver's business: the steering never keeps the car away from it.
//
// SteeringSystem turns the wheel into lane changes (SteeringState) and works
// out the room; LaneMagnetismSystem moves the car (Plan, Acceleration).
// ============================================================================

using Unity.Mathematics;
using Nightflow.Components;
using Nightflow.Config;

namespace Nightflow.Systems
{
    /// <summary>Another car, or a hazard, as the player's car meets it.</summary>
    public struct SideObstacle
    {
        /// <summary>How far ahead of the player its middle is (m, negative = behind).</summary>
        public float Along;

        /// <summary>How much faster than it the player drives (m/s).</summary>
        public float Closing;

        /// <summary>Where it is across the road (m from the centre line, + = right).</summary>
        public float Offset;

        /// <summary>Where it is going across the road: the middle of its target lane (m).</summary>
        public float GoalOffset;

        /// <summary>Half the room it takes up across and along the road (m).</summary>
        public float2 HalfSize;

        /// <summary>A traffic car: rubbing doors does little harm, and it moves over.</summary>
        public bool Traffic;
    }

    /// <summary>How far the car can go across the road without touching anybody (m, + = right).</summary>
    public struct SideRoom
    {
        public float Left;
        public float Right;

        /// <summary>How long until whoever shuts the next lane on that side is gone (s), 0 = it is open.</summary>
        public float LeftOpens;
        public float RightOpens;

        /// <summary>How far it can go if it rubs doors with the traffic beside it.</summary>
        public float LeftRubbing;
        public float RightRubbing;

        /// <summary>How long until the car runs into something in its own path (s).</summary>
        public float Impact;
    }

    /// <summary>Hardest the car accelerates to the left and to the right (m/s^2).</summary>
    public struct SideGrip
    {
        public float Left;
        public float Right;

        /// <summary>What stops the car when it moves this way (+ = right).</summary>
        public float Against(float direction) => direction > 0f ? Left : Right;
    }

    /// <summary>What the driver's hands do with the car, see PlayerSteering.Acceleration.</summary>
    public struct SideMotion
    {
        /// <summary>Sideways speed the held wheel asks for (m/s, + = right). 0: the car settles in its lane.</summary>
        public float HeldSpeed;

        /// <summary>Whether a lane catches the car on its way, and the middle of that lane (m).</summary>
        public bool Catches;
        public float CatchOffset;

        /// <summary>Fastest it goes while it settles (m/s).</summary>
        public float SettleSpeed;

        /// <summary>How quick the player has set the steering (0 to 1), see VehicleDynamics.SteerQuickness.</summary>
        public float Quickness;

        public SideGrip Grip;

        /// <summary>Furthest the car may go to either side (m from the centre line).</summary>
        public float Left;
        public float Right;
    }

    /// <summary>
    /// The player's steering: what the wheel means, how a lane change goes, how
    /// much room there is, and how the car moves.
    /// </summary>
    public static class PlayerSteering
    {
        // =====================================================================
        // Constants
        // =====================================================================

        /// <summary>
        /// A press past VehicleDynamics.LaneChangeSteerThreshold lasts until the
        /// wheel is back below this: a stick trembling there is one press.
        /// </summary>
        public const float ReleaseThreshold = 0.28f;

        // A press is fresh this long (s): it moves the car whatever else it is doing
        private const float FreshSeconds = 0.3f;

        // A tap waits this long for room (s), and up to PressSeconds if it can
        // see that the gap opens by then
        private const float PatienceSeconds = 0.6f;
        private const float PressSeconds = 1.5f;

        // Held longer than this (s) against somebody and let go again: that was
        // leaning on them, not a lane change
        private const float LeanSeconds = 0.4f;

        // Furthest a lane change goes on from the lane the car is in (lanes)
        private const int MaxLanesAhead = 2;

        /// <summary>Fastest the car goes sideways (m/s), and as a share of its speed.</summary>
        public const float SideSpeed = 8f;
        private const float SideSpeedShare = 0.25f;

        // How much quicker the highest steering sensitivity makes all that, and
        // how much harder the car then stops in its lane
        private const float QuickShare = 0.25f;
        private const float QuickBrakeShare = 0.5f;

        // Speed at which the car goes home to its lane after a lean (m/s)
        private const float HomeSpeed = 4f;

        // How it settles in a lane: braking gently (m/s^2), then easing in (1/s)
        private const float SettleBrake = 16f;
        private const float SettleRate = 5f;

        // How quickly the car takes up the sideways speed asked for (1/s)
        private const float Response = 20f;

        // Sideways acceleration (m/s^2). It uses this much of the grip the road
        // leaves, but never less than the smaller limit: at a very high speed a
        // lane change has to slide, not to fail
        private const float MaxSideAccel = 40f;
        private const float MinSideAccel = 18.4f;
        private const float GripShare = 0.7f;

        // Share of it the car plans to stop with, so that there is some left
        private const float BrakeShare = 0.8f;

        // Share of it left with the lane magnetism gone (side damage)
        private const float DamagedShare = 0.7f;

        // The held wheel never moves the car faster than it can stop within this (m)
        private const float StopWithin = 1.5f;

        // How it eases up to somebody beside it (1/s)
        private const float WallRate = 6f;

        // A lane the car crosses with the wheel held slows it to this share of
        // its speed, for so long after its middle (m), and lets go here (m)
        private const float CatchShare = 0.5f;
        private const float CatchHold = 0.6f;
        private const float CatchEnd = 1.5f;

        /// <summary>A lane change is over this close to the middle of its lane (m) ...</summary>
        public const float ArrivedWithin = 0.35f;

        /// <summary>... and this slow (m/s).</summary>
        public const float ArrivedSpeed = 1.5f;

        // A press counts from the lane the car is about to leave behind: it has
        // done so when it is this far past the middle (share of a lane)
        private const float PressDeadBand = 0.25f;

        /// <summary>Furthest the car steers off the centre line (m): short of the road's soft edge.</summary>
        public const float MaxRoadOffset = 6f;

        /// <summary>
        /// The driver's hands take a lane change through a pulled handbrake until
        /// the car points this far out of the lane (rad). Then it slides.
        /// </summary>
        public const float SlideYaw = 0.3f;

        // Air left to others: beside them, and in front of and behind them (m)
        private const float SideAir = 0.25f;
        private const float AlongAir = 0.5f;

        // Time the car takes to get going when it crosses somebody's path (s)
        private const float CrossStart = 0.15f;

        // How far ahead (s) it looks out for those the driver is not steering at
        private const float LookAheadSeconds = 1.2f;

        // Cars that overlap by less (m) only rub doors: neither is in the other's way
        private const float RubDepth = 0.4f;

        // Pushing past: only when the car runs into something within this time (s),
        // the lane beside it opens less than this (s) before, and it closes in
        // fast enough (m/s) for the hit to be worse than rubbing doors
        private const float PushPastSeconds = 1f;
        private const float PushPastMargin = 0.35f;
        private const float HarmlessClosing = 8f;

        // How much two cars side by side overlap at least (m), or it would be a
        // corner that hits and not the doors
        private const float DoorOverlap = 0.3f;

        // Room between the car and the edge of its lane (m)
        private const float BodyInLane = GameConstants.LaneWidth * 0.5f - VehicleContact.PlayerHalfWidth;

        // =====================================================================
        // Lanes
        // =====================================================================

        /// <summary>Middle of a lane (m from the centre line, + = right).</summary>
        public static float LaneCentre(int lane) => (lane - 1.5f) * GameConstants.LaneWidth;

        // The same the other way round: 1 = the middle of lane 1, 1.5 = the
        // marking between lanes 1 and 2
        private static float LanePosition(float offset) => offset / GameConstants.LaneWidth + 1.5f;

        /// <summary>Where the car would come to rest if it braked its sideways speed now (m).</summary>
        public static float RestOffset(float offset, float sideSpeed, in SideGrip grip)
        {
            return offset + sideSpeed * math.abs(sideSpeed) / (2f * BrakeShare * math.max(grip.Against(sideSpeed), 1f));
        }

        // =====================================================================
        // The wheel
        // =====================================================================

        /// <summary>
        /// Reads the wheel for this frame. True on the frame it is turned past
        /// the lane-change threshold, or straight over to the other side.
        /// </summary>
        /// <param name="steer">PlayerInput.Steer (-1 to 1).</param>
        public static bool TurnWheel(ref SteeringState steering, float steer, float deltaTime)
        {
            int was = steering.WheelDirection;
            float threshold = steer * was > 0f ? ReleaseThreshold : VehicleDynamics.LaneChangeSteerThreshold;
            int now = math.abs(steer) > threshold ? (steer > 0f ? 1 : -1) : 0;
            steering.WheelDirection = now;

            bool pressed = now != 0 && now != was;
            if (pressed)
            {
                steering.PressLeft = PressSeconds;
                steering.PressStrength = 0f;
            }
            else
            {
                steering.PressLeft = math.max(0f, steering.PressLeft - deltaTime);
            }

            if (now != 0)
                steering.PressStrength = math.max(steering.PressStrength, math.saturate(math.abs(steer)));
            else if (was != 0 && steering.PressLeft < PressSeconds - LeanSeconds)
                steering.PressLeft = 0f;

            return pressed;
        }

        /// <summary>
        /// The autopilot has taken the wheel: nothing the driver wanted is left,
        /// except that a lane change under way goes on to the next lane.
        /// </summary>
        public static void LetGo(ref SteeringState steering, in LaneFollower lanes)
        {
            steering.WheelDirection = 0;
            steering.WishDirection = 0;
            steering.PressLeft = 0f;
            if (steering.ChangingLanes && steering.Steered)
                steering.GoalLane = steering.LaneChangeAborting ? lanes.CurrentLane : lanes.TargetLane;
        }

        private static bool JustPressed(in SteeringState steering)
        {
            return steering.PressLeft > PressSeconds - FreshSeconds;
        }

        // =====================================================================
        // Lane changes
        // =====================================================================

        /// <summary>
        /// One frame of the driver's lane changes: starts them, takes them on to
        /// the next lane or back, and ends them.
        ///
        /// While a change is under way CurrentLane is the lane the car leaves and
        /// TargetLane the one next to it, whatever GoalLane is: they move on
        /// together as the car crosses the middle of a lane. While the car waits
        /// for room there is no lane change, only a WishDirection.
        /// </summary>
        /// <param name="pressed">What TurnWheel said this frame.</param>
        /// <param name="sideSpeed">Sideways speed (m/s, + = right).</param>
        public static void Steer(ref SteeringState steering, ref LaneFollower lanes, bool pressed,
            float sideSpeed, in SideGrip grip, in SideRoom room, int numLanes)
        {
            int held = steering.WheelDirection;
            float rest = RestOffset(lanes.LateralOffset, sideSpeed, grip);

            if (pressed && steering.ChangingLanes)
            {
                // A change that is not the driver's own is taken over from where
                // the car is
                int goal = steering.Steered
                    ? GoalAfterPress(steering.GoalLane, rest, held)
                    : LaneBehind(LanePosition(rest), held) + held;
                goal = math.clamp(goal, lanes.CurrentLane - MaxLanesAhead, lanes.CurrentLane + MaxLanesAhead);
                Start(ref steering, ref lanes, math.clamp(goal, 0, numLanes - 1));
            }
            else if (pressed)
            {
                int goal = GoalAfterPress(lanes.CurrentLane + steering.WishDirection, rest, held);
                steering.WishDirection = goal == lanes.CurrentLane ? 0 : held;
            }

            if (steering.ChangingLanes && steering.Steered)
                CarryOn(ref steering, ref lanes, sideSpeed, room);

            if (!steering.ChangingLanes)
                Wish(ref steering, ref lanes, rest, room, numLanes);
        }

        /// <summary>Something shoves the car into the next lane (-1 = left, +1 = right).</summary>
        public static void Push(ref SteeringState steering, ref LaneFollower lanes, int direction)
        {
            steering.PressStrength = 1f;
            Start(ref steering, ref lanes, lanes.CurrentLane + direction);
        }

        // A press is worth one lane: on from the goal the car already has that
        // way, or from the last lane it has left behind. So a press the other
        // way takes the car back to the lane it came from, however far it has
        // got; or to the lane beyond while it has hardly left the middle
        private static int GoalAfterPress(int goal, float rest, int direction)
        {
            float position = LanePosition(rest);
            int from = (goal - position) * direction > 0f ? goal : LaneBehind(position, direction);
            return from + direction;
        }

        // The last lane whose middle a car going this way has left behind
        private static int LaneBehind(float position, int direction)
        {
            return direction < 0
                ? (int)math.floor(position - PressDeadBand) + 1
                : (int)math.ceil(position + PressDeadBand) - 1;
        }

        // Whether the car fits into this lane, on this side of it
        private static bool HasRoom(int lane, int side, in SideRoom room)
        {
            return side > 0
                ? room.Right >= LaneCentre(lane) - BodyInLane
                : room.Left <= LaneCentre(lane) + BodyInLane;
        }

        private static void Start(ref SteeringState steering, ref LaneFollower lanes, int goal)
        {
            steering.ChangingLanes = true;
            steering.Steered = true;
            steering.LaneChangeTimer = 0f;
            steering.WishDirection = 0;
            steering.PressLeft = 0f;
            if (lanes.TargetLane == lanes.CurrentLane && goal != lanes.CurrentLane)
                lanes.TargetLane = lanes.CurrentLane + (goal > lanes.CurrentLane ? 1 : -1);
            steering.GoalLane = goal;
            steering.LaneChangeDir = lanes.TargetLane - lanes.CurrentLane;
            steering.LaneChangeAborting = (goal - lanes.CurrentLane) * steering.LaneChangeDir <= 0;
        }

        private static void Stop(ref SteeringState steering, ref LaneFollower lanes, int lane)
        {
            lanes.CurrentLane = lane;
            lanes.TargetLane = lane;
            steering.ChangingLanes = false;
            steering.Steered = false;
            steering.LaneChangeAborting = false;
        }

        private static void CarryOn(ref SteeringState steering, ref LaneFollower lanes, float sideSpeed, in SideRoom room)
        {
            float offset = lanes.LateralOffset;
            int side = lanes.TargetLane - lanes.CurrentLane;

            if (steering.LaneChangeAborting)
            {
                // Back past the lane it started from, and on to the other side
                if (steering.GoalLane != lanes.CurrentLane && (offset - LaneCentre(lanes.CurrentLane)) * side <= 0f)
                {
                    side = -side;
                    lanes.TargetLane = lanes.CurrentLane + side;
                    steering.LaneChangeAborting = false;
                    steering.LaneChangeDir = side;
                }
            }
            else if (steering.GoalLane != lanes.TargetLane && (offset - LaneCentre(lanes.TargetLane)) * side >= 0f)
            {
                lanes.CurrentLane = lanes.TargetLane;
                lanes.TargetLane += side;
            }

            // Somebody got into the lane ahead of the car: it waits beside them
            if (!steering.LaneChangeAborting && !HasRoom(lanes.TargetLane, side, room))
            {
                Stop(ref steering, ref lanes, lanes.CurrentLane);
                steering.WishDirection = side;
                steering.PressLeft = PressSeconds;
                return;
            }

            // Over at the middle of its lane: at once with the wheel still held
            // (Wish takes the car on from there), or once it has settled
            float toGo = LaneCentre(steering.GoalLane) - offset;
            int heading = steering.LaneChangeAborting ? -side : side;
            bool arrived = steering.WheelDirection == heading
                ? toGo * heading <= 0f
                : math.abs(toGo) < ArrivedWithin && math.abs(sideSpeed) < ArrivedSpeed;
            if (arrived)
                Stop(ref steering, ref lanes, steering.GoalLane);
        }

        private static void Wish(ref SteeringState steering, ref LaneFollower lanes, float rest, in SideRoom room, int numLanes)
        {
            int held = steering.WheelDirection;
            bool fresh = JustPressed(steering);

            if (held != 0)
            {
                // A press that only takes the car back into its lane goes on
                // from there if the wheel stays turned
                if (!fresh)
                    steering.WishDirection = held;
            }
            else if (steering.WishDirection != 0)
            {
                float opens = steering.WishDirection < 0 ? room.LeftOpens : room.RightOpens;
                bool waits = steering.PressLeft > PressSeconds - PatienceSeconds || steering.PressLeft > opens;
                if (!waits)
                    steering.WishDirection = 0;
            }

            int direction = steering.WishDirection;
            if (direction == 0)
                return;

            int next = lanes.CurrentLane + direction;
            if (next < 0 || next >= numLanes)
            {
                // The road ends there: the car leans over while the wheel is held
                if (held == 0)
                    steering.WishDirection = 0;
                return;
            }

            if (!HasRoom(next, direction, room))
                return;

            // Held on after the last lane change the car is still in its lane,
            // until it would no longer come to rest in it
            bool leaving = (LanePosition(rest) - lanes.CurrentLane) * direction > 0.5f;
            if (held == 0 || fresh || leaving)
                Start(ref steering, ref lanes, next);
        }

        // =====================================================================
        // Room
        // =====================================================================

        /// <summary>The road with nobody on it: free from edge to edge.</summary>
        /// <param name="offset">Where the car is (m from the centre line); it is never pushed back.</param>
        public static SideRoom OpenRoad(float offset)
        {
            float left = math.min(-MaxRoadOffset, offset);
            float right = math.max(MaxRoadOffset, offset);
            return new SideRoom
            {
                Left = left,
                Right = right,
                LeftRubbing = left,
                RightRubbing = right,
                Impact = float.MaxValue
            };
        }

        /// <summary>
        /// The side the driver is steering to, by the press, the held wheel or
        /// the lane change under way: -1, 0 or +1. What comes up there is for the
        /// driver to judge (see KeepClear).
        /// </summary>
        public static int DriversSide(in SteeringState steering, in LaneFollower lanes)
        {
            if (steering.ChangingLanes)
            {
                int side = lanes.TargetLane - lanes.CurrentLane;
                return steering.LaneChangeAborting ? -side : side;
            }
            return steering.WheelDirection == 0 && JustPressed(steering)
                ? steering.WishDirection
                : steering.WheelDirection;
        }

        /// <summary>
        /// Takes away the room somebody on the road leaves: as far as the car
        /// would touch them on its way there.
        ///
        /// On the driver's side only while it crosses their path: a gap that is
        /// open now can be used, even if it is short and the car then has to
        /// brake or go on. On the other side, and for whoever comes from behind,
        /// for the whole LookAheadSeconds. What is in the car's own path already
        /// takes nothing away, or the driver could not steer out of it.
        /// </summary>
        /// <param name="offset">Where the car is (m from the centre line, + = right).</param>
        /// <param name="halfSize">Half the room the car takes up across and along the road (m).</param>
        /// <param name="lane">Lane the car is in.</param>
        /// <param name="sideSpeed">How fast it goes sideways (m/s), see FullSideSpeed.</param>
        /// <param name="driversSide">See DriversSide.</param>
        public static void KeepClear(ref SideRoom room, in SideObstacle other, float offset, float2 halfSize,
            int lane, float sideSpeed, int driversSide)
        {
            float touching = other.HalfSize.x + halfSize.x;
            float lengths = other.HalfSize.y + halfSize.y;

            float overlap = touching - math.abs(other.Offset - offset);
            bool besideIt = math.abs(other.Along) <= lengths;
            if (overlap > 0f && !(overlap <= RubDepth && besideIt))
            {
                if (other.Along > 0f && other.Closing > HarmlessClosing)
                    room.Impact = math.min(room.Impact, math.max(0f, other.Along - lengths) / other.Closing);
                return;
            }

            // Where it is or where it is going, whichever is nearer
            int side = other.Offset > offset ? 1 : -1;
            float at = side * math.max(math.min(other.Offset * side, other.GoalOffset * side), offset * side + touching);
            float gap = (at - offset) * side;

            // From when to when the car would be level with it (s)
            float enter = (gap - touching) / sideSpeed;
            bool fromBehind = other.Along < 0f && other.Closing < 0f;
            float leave = side == driversSide && !fromBehind
                ? (gap + touching) / sideSpeed + CrossStart
                : math.max(LookAheadSeconds, enter);

            float reach = lengths + AlongAir;
            float first = other.Along - other.Closing * enter;
            float last = other.Along - other.Closing * leave;
            if (math.min(first, last) > reach || math.max(first, last) < -reach)
                return;

            float limit = at - side * (touching + SideAir);

            float opens = 0f;
            if ((LaneCentre(lane + side) - limit) * side > BodyInLane)
            {
                float closing = math.abs(other.Closing);
                opens = closing > 0.1f
                    ? math.max(0f, (other.Along * math.sign(other.Closing) + reach) / closing - enter)
                    : float.MaxValue;
            }

            bool rubs = other.Traffic && math.abs(first) < lengths - DoorOverlap;

            // Never further than the car already is: that would push it away
            if (side > 0)
            {
                limit = math.max(limit, offset);
                room.Right = math.min(room.Right, limit);
                room.RightOpens = math.max(room.RightOpens, opens);
                if (!rubs)
                    room.RightRubbing = math.min(room.RightRubbing, limit);
            }
            else
            {
                limit = math.min(limit, offset);
                room.Left = math.max(room.Left, limit);
                room.LeftOpens = math.max(room.LeftOpens, opens);
                if (!rubs)
                    room.LeftRubbing = math.max(room.LeftRubbing, limit);
            }
        }

        /// <summary>
        /// Call once after everybody's KeepClear. With something right ahead and
        /// a traffic car beside it, waiting for that one to go means being hit:
        /// steered at it, the car pushes past and they rub doors.
        /// </summary>
        public static void PushPast(ref SideRoom room, int driversSide)
        {
            if (room.Impact > PushPastSeconds)
                return;

            if (driversSide < 0 && room.Impact < room.LeftOpens + PushPastMargin)
            {
                room.Left = room.LeftRubbing;
                room.LeftOpens = 0f;
            }
            else if (driversSide > 0 && room.Impact < room.RightOpens + PushPastMargin)
            {
                room.Right = room.RightRubbing;
                room.RightOpens = 0f;
            }
        }

        // =====================================================================
        // Motion
        // =====================================================================

        /// <summary>
        /// Hardest the car accelerates sideways. The curve takes its share of the
        /// grip first, so on the way to its outside there is more left.
        /// </summary>
        /// <param name="speed">Forward speed (m/s).</param>
        /// <param name="grip">TractionState.Grip (m/s^2).</param>
        /// <param name="curveAccel">TractionState.CurveAccel (m/s^2, + = right).</param>
        /// <param name="quickness">VehicleDynamics.SteerQuickness (0 to 1).</param>
        /// <param name="magnetStrength">LaneFollower.MagnetStrength (0 to 1).</param>
        public static SideGrip Grip(float speed, float grip, float curveAccel, float quickness, float magnetStrength)
        {
            float load = math.max(VehicleDynamics.LaneLoadFactor(speed), 0.02f);
            float most = MaxSideAccel * (1f + QuickShare * quickness);
            float strength = math.lerp(DamagedShare, 1f, magnetStrength);
            return new SideGrip
            {
                Left = strength * math.clamp((GripShare * grip + curveAccel) / load, MinSideAccel, most),
                Right = strength * math.clamp((GripShare * grip - curveAccel) / load, MinSideAccel, most)
            };
        }

        // Fastest the car goes sideways at this speed (m/s)
        private static float TopSideSpeed(float speed, float quickness)
        {
            return math.min(SideSpeed, SideSpeedShare * math.max(speed, 1f)) * (1f + QuickShare * quickness);
        }

        /// <summary>
        /// Sideways speed with the wheel held over this way (m/s): one the car
        /// can still stop from in time for the lane it comes to.
        /// </summary>
        public static float FullSideSpeed(float speed, in SideGrip grip, float direction, float quickness)
        {
            return math.min(TopSideSpeed(speed, quickness),
                math.sqrt(2f * BrakeShare * grip.Against(direction) * StopWithin));
        }

        /// <summary>
        /// Fastest the car may go (m/s) to come to rest after this distance (m):
        /// braking evenly (m/s^2), and easing out at this rate (1/s) at the end.
        /// </summary>
        private static float ApproachSpeed(float distance, float brake, float rate)
        {
            if (!(distance > 0f))
                return 0f;
            float last = brake / (rate * rate);
            return distance <= last ? rate * distance : math.sqrt(2f * brake * (distance - 0.5f * last));
        }

        /// <summary>
        /// Where the driver's hands take the car (m from the centre line) and how
        /// it goes there. The caller sets the room (SideMotion.Left and Right).
        /// </summary>
        public static float Plan(in SteeringState steering, in LaneFollower lanes, float steer, float speed,
            in SideGrip grip, float quickness, out SideMotion motion)
        {
            // A gentle press takes the car over gently, also after the wheel is back
            float strength = math.max(steering.PressStrength, VehicleDynamics.LaneChangeSteerThreshold);
            float pressedSpeed = TopSideSpeed(speed, quickness) * strength;
            float heldSpeed = FullSideSpeed(speed, grip, steer, quickness) * math.clamp(steer, -1f, 1f);

            motion = new SideMotion { Grip = grip, Quickness = quickness, SettleSpeed = pressedSpeed };

            if (steering.ChangingLanes)
            {
                int heading = steering.LaneChangeAborting ? -steering.LaneChangeDir : steering.LaneChangeDir;
                motion.HeldSpeed = steering.WheelDirection == heading ? heldSpeed : 0f;
                motion.Catches = true;
                motion.CatchOffset = LaneCentre(steering.GoalLane);
                return motion.CatchOffset;
            }

            float home = LaneCentre(lanes.CurrentLane);
            if (steering.WishDirection != 0)
            {
                motion.HeldSpeed = steering.WheelDirection == steering.WishDirection ? heldSpeed : 0f;
                motion.Catches = !JustPressed(steering);
                motion.CatchOffset = home;
                return LaneCentre(lanes.CurrentLane + steering.WishDirection);
            }

            if (steering.PressLeft <= 0f)
                motion.SettleSpeed = HomeSpeed;
            return home;
        }

        /// <summary>
        /// Sideways acceleration that moves the car as planned (m/s^2, + = right).
        /// </summary>
        /// <param name="goal">Where it is going (m), see Plan.</param>
        /// <param name="laneSpeed">Sideways speed that keeps the car in its lane (m/s), see LateralInputs.TargetVelocity.</param>
        public static float Acceleration(in LateralState state, float goal, float laneSpeed, in SideMotion motion)
        {
            float wanted;
            if (motion.HeldSpeed != 0f)
            {
                float direction = math.sign(motion.HeldSpeed);
                float speed = math.abs(motion.HeldSpeed);
                if (motion.Catches)
                {
                    float caught = CatchShare * speed;
                    float before = (motion.CatchOffset - state.Offset) * direction;
                    speed = math.min(speed, before > 0f
                        ? math.sqrt(caught * caught + 2f * BrakeShare * motion.Grip.Against(direction) * before)
                        : math.lerp(caught, speed, math.smoothstep(CatchHold, CatchEnd, -before)));
                }
                wanted = direction * speed;
            }
            else
            {
                float toGo = goal - state.Offset;
                float brake = math.min(BrakeShare * motion.Grip.Against(toGo),
                    SettleBrake * (1f + QuickBrakeShare * motion.Quickness));
                float rate = SettleRate * (1f + QuickShare * motion.Quickness);
                wanted = math.sign(toGo) * math.min(motion.SettleSpeed, ApproachSpeed(math.abs(toGo), brake, rate));
            }

            wanted = math.clamp(wanted,
                -ApproachSpeed(state.Offset - motion.Left, BrakeShare * motion.Grip.Against(-1f), WallRate),
                ApproachSpeed(motion.Right - state.Offset, BrakeShare * motion.Grip.Against(1f), WallRate));

            return math.clamp(Response * (wanted + laneSpeed - state.Velocity), -motion.Grip.Left, motion.Grip.Right);
        }
    }
}

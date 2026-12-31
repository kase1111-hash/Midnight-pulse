// Nightflow - Steered Car
// The player's car for tests of the steering, without a world around it

using System;
using System.Collections.Generic;
using Unity.Mathematics;
using Nightflow.Components;
using Nightflow.Config;
using Nightflow.Systems;

namespace Nightflow.Tests
{
    /// <summary>
    /// The player's car at a constant speed: what SteeringSystem,
    /// LaneMagnetismSystem and VehicleMovementSystem do with it while the player
    /// drives. SteeringSystemTests checks that they still do the same.
    /// </summary>
    internal sealed class SteeredCar
    {
        public const float Dt = 1f / 60f;
        private const int NumLanes = 4;

        public readonly float Speed;

        public SteeringState Steering;
        public LaneFollower Lanes;
        public LateralState Lateral;
        public DriftState Drift;

        /// <summary>Bend of the road (1/m, + = to the right).</summary>
        public float Curvature;

        /// <summary>How fast the lanes slip away under the car there (m/s), see SplineUtilities.SidewaysDrift.</summary>
        public float RoadDrift;

        /// <summary>See VehicleDynamics.GripShare.</summary>
        public float GripShare = 1f;

        /// <summary>See VehicleDynamics.SteerQuickness.</summary>
        public float Quickness;

        /// <summary>See EmergencyDetection.AvoidanceOffset.</summary>
        public float YieldRequest;

        /// <summary>Everybody else on the road. They keep their speed and their place in the lane.</summary>
        public readonly List<SideObstacle> Others = new List<SideObstacle>();

        // What came of it so far
        public float Time;
        public float MaxUsage;
        public float MinOffset;
        public float MaxOffset;
        public bool LostControl;

        /// <summary>Least air between the car's sides and those of anybody beside it (m).</summary>
        public float LeastGap = float.MaxValue;

        /// <summary>Whether it has run into something that stands on the road (see CollisionSystem).</summary>
        public bool HitHazard;

        private float _lean;
        private float _yield;
        private quaternion _rotation = quaternion.identity;

        public SteeredCar(float speed, int lane = 1)
        {
            Speed = speed;
            float offset = PlayerSteering.LaneCentre(lane);
            Lanes = new LaneFollower { CurrentLane = lane, TargetLane = lane, MagnetStrength = 1f, LateralOffset = offset };
            Lateral.Offset = MinOffset = MaxOffset = offset;
        }

        /// <summary>How far the car has come from the middle of a lane (m, + = right).</summary>
        public float From(int lane) => Lateral.Offset - PlayerSteering.LaneCentre(lane);

        /// <summary>Turns the wheel for a while and lets go of it again.</summary>
        public SteeredCar Hold(float steer, float seconds, float frame = Dt)
        {
            for (int i = Frames(seconds, frame); i > 0; i--)
                Step(steer, frame);
            return this;
        }

        public SteeredCar Wait(float seconds, float frame = Dt) => Hold(0f, seconds, frame);

        /// <summary>As long as somebody taps a key.</summary>
        public SteeredCar Tap(int direction, float frame = Dt) => Hold(direction, 0.1f, frame);

        /// <summary>Seconds with this wheel until something has happened; 9 = it never did.</summary>
        public float Until(Func<SteeredCar, bool> happened, Func<float, float> wheel, float frame = Dt)
        {
            for (float t = 0f; t < 9f; t += frame)
            {
                if (happened(this))
                    return t;
                Step(wheel(t), frame);
            }
            return 9f;
        }

        /// <summary>The wheel of somebody who taps a key.</summary>
        public static Func<float, float> TapOf(int direction) => t => t < 0.1f ? direction : 0f;

        public static int Frames(float seconds, float frame) => (int)math.round(seconds / frame);

        public void Step(float steer, float frame = Dt)
        {
            float grip = VehicleDynamics.GripLimit(Speed, 1f, false, 1f, false, false, false) * GripShare;
            float curveAccel = VehicleDynamics.CurveAcceleration(Speed, Curvature);
            SideGrip sideGrip = PlayerSteering.Grip(Speed, grip, curveAccel, Quickness, Lanes.MagnetStrength);
            float2 size = VehicleContact.YawedHalfSize(
                new float2(VehicleContact.PlayerHalfWidth, VehicleContact.PlayerHalfLength), Drift.YawOffset);

            // SteeringSystem
            bool pressed = PlayerSteering.TurnWheel(ref Steering, steer, frame);
            int driversSide = PlayerSteering.DriversSide(Steering, Lanes);
            float sideSpeed = PlayerSteering.FullSideSpeed(Speed, sideGrip, driversSide, Quickness);
            float startTime = PlayerSteering.StartTime(sideSpeed, Lateral.Velocity, sideGrip, driversSide);
            SideRoom room = PlayerSteering.OpenRoad(Lanes.LateralOffset);
            foreach (SideObstacle other in Others)
                PlayerSteering.KeepClear(ref room, other, Lanes.LateralOffset, size, Lanes.CurrentLane, sideSpeed, startTime, driversSide);
            PlayerSteering.PushPast(ref room, Lanes.LateralOffset, size, driversSide);
            PlayerSteering.Steer(ref Steering, ref Lanes, pressed, Lateral.Velocity, sideGrip, room, NumLanes);

            // LaneMagnetismSystem
            bool leans = !Steering.ChangingLanes && Steering.WishDirection == 0;
            float desiredLean = leans ? VehicleDynamics.InLaneOffset(steer) : 0f;
            float leanBefore = _lean, yieldBefore = _yield;
            _lean = VehicleDynamics.LeanAt(leanBefore, desiredLean, frame);
            float lane = PlayerSteering.LaneCentre(Steering.ChangingLanes ? Steering.GoalLane : Lanes.CurrentLane);
            _yield = VehicleDynamics.StepAvoidance(_yield, YieldRequest, lane + _lean, GameConstants.RoadWidth * 0.5f, frame);
            Steering.Yield = _yield;

            float goal = PlayerSteering.Plan(Steering, Lanes, steer, Speed, sideGrip, Quickness, out SideMotion motion);
            motion.Left = room.Left;
            motion.Right = room.Right;
            var input = new LateralInputs
            {
                TargetVelocity = -RoadDrift,
                CurveAccel = curveAccel,
                Grip = grip,
                ForwardSpeed = Speed,
                HalfRoadWidth = GameConstants.RoadWidth * 0.5f,
                Yaw = Drift.YawOffset,
                Driven = true,
                Side = motion
            };

            int steps = VehicleDynamics.SubSteps(frame, out float h);
            for (int i = 1; i <= steps; i++)
            {
                input.TargetOffset = goal + VehicleDynamics.LeanAt(leanBefore, desiredLean, i * h)
                    + math.lerp(yieldBefore, _yield, i / (float)steps);
                VehicleDynamics.StepLateral(ref Lateral, input, h);
            }
            Lanes.LateralOffset = Lateral.Offset;

            // VehicleMovementSystem: for a frame the car goes straight on where
            // the road bends away
            Lateral.Offset += (RoadDrift - 0.5f * curveAccel * frame) * frame;
            var yaw = new YawInputs
            {
                ForwardSpeed = Speed,
                LateralSpeed = Lateral.Velocity,
                Steer = steer,
                Usage = Lateral.Usage,
                LoadDirection = Lateral.LoadDirection,
                SteerResponse = 1f,
                RecoveryResponse = 1f
            };
            float slip = 0f;
            for (int i = 0; i < steps; i++)
                slip = VehicleDynamics.StepYaw(ref Drift, yaw, h);

            _rotation = math.slerp(_rotation, quaternion.RotateY(Drift.YawOffset), VehicleDynamics.Damp(20f, frame));

            for (int i = 0; i < Others.Count; i++)
            {
                SideObstacle other = Others[i];
                other.Along -= other.Closing * frame;
                Others[i] = other;

                bool stands = other.Closing >= Speed;
                if (stands)
                {
                    HitHazard |= VehicleContact.BoxesTouch(
                        new float3(other.Offset - Lateral.Offset, 0f, other.Along), _rotation,
                        new float3(VehicleContact.PlayerHalfWidth, 0.6f, VehicleContact.PlayerHalfLength),
                        quaternion.identity, new float3(other.HalfSize.x, 0.5f, other.HalfSize.y));
                }
                else if (math.abs(other.Along) < other.HalfSize.y + size.y)
                {
                    LeastGap = math.min(LeastGap, math.abs(other.Offset - Lateral.Offset) - other.HalfSize.x - size.x);
                }
            }

            Time += frame;
            MaxUsage = math.max(MaxUsage, Lateral.Usage);
            MinOffset = math.min(MinOffset, Lateral.Offset);
            MaxOffset = math.max(MaxOffset, Lateral.Offset);
            LostControl |= VehicleDynamics.IsLostControl(slip, Speed);
        }
    }
}

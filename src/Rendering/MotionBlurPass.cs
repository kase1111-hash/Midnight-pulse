// ============================================================================
// Nightflow - Motion Blur Pass
// Full-screen pass that streaks the road past the player's car
// ============================================================================

using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Nightflow.Utilities;

namespace Nightflow.Rendering
{
    /// <summary>What moves how fast in front of the camera, for one frame of motion blur.</summary>
    public struct MotionBlurFrame
    {
        /// <summary>The car's velocity (m/s, world space).</summary>
        public Vector3 Velocity;

        /// <summary>The car, on the road (world space).</summary>
        public Vector3 CarPosition;
        public Quaternion CarRotation;

        /// <summary>How far right of the middle of the road the car is (m).</summary>
        public float LateralOffset;

        /// <summary>How much of a tunnel is around the camera: 0 outside, 1 inside.</summary>
        public float Tunnel;

        /// <summary>How long the shutter stays open (s).</summary>
        public float Shutter;

        /// <summary>Samples along each streak.</summary>
        public int Samples;
    }

    /// <summary>
    /// Motion blur of the road rushing past. URP's own reads depth, where the
    /// wireframe road and cars are missing because they are drawn as
    /// transparent, so it would blur next to nothing; this one works the
    /// distances out from the shape of the road (see MotionBlur.shader).
    ///
    /// PostProcessingController queues it each frame that needs it. It runs
    /// before bloom, so bright lines streak and then glow.
    /// </summary>
    public sealed class MotionBlurPass : ScriptableRenderPass
    {
        public const string ShaderName = "Nightflow/PostProcess/MotionBlur";

        /// <summary>Longest streak, as a share of the screen's height.</summary>
        private const float MaxStreak = 0.12f;

        /// <summary>How softly the sharp car blends into the blur (share of the screen's height).</summary>
        private const float CarEdge = 0.05f;

        // The grain of the blur changes from frame to frame, which the eye
        // averages into a smooth streak
        private const int GrainFrames = 8;

        // Barriers and tunnel walls stand at the edge of the road; what is
        // above the barriers is too far away to move (m)
        private const float WallDistance = RoadGrid.Width / 2f; // from the middle of the road
        private const float BarrierHeight = 1.2f;
        private const float TunnelHeight = 6f;

        // The player's car (m)
        private const float CarHalfWidth = 1f;
        private const float CarHeight = 1.3f;
        private const float CarHalfLength = 2.3f;

        private static readonly int TravelId = Shader.PropertyToID("_BlurTravel");
        private static readonly int UpId = Shader.PropertyToID("_BlurUp");
        private static readonly int SideId = Shader.PropertyToID("_BlurSide");
        private static readonly int WallsId = Shader.PropertyToID("_BlurWalls");
        private static readonly int LensId = Shader.PropertyToID("_BlurLens");
        private static readonly int CarId = Shader.PropertyToID("_BlurCar");
        private static readonly int LimitsId = Shader.PropertyToID("_BlurLimits");

        private readonly Material _material;

        /// <param name="shader">The blur shader (ShaderName).</param>
        public MotionBlurPass(Shader shader)
        {
            _material = CoreUtils.CreateEngineMaterial(shader);
            renderPassEvent = RenderPassEvent.BeforeRenderingPostProcessing;
        }

        public void Dispose()
        {
            CoreUtils.Destroy(_material);
        }

        /// <summary>Work out the frame's motion as this camera sees it.</summary>
        /// <returns>False if nothing would be blurred.</returns>
        public bool Setup(Camera camera, in MotionBlurFrame frame)
        {
            Vector3 travel = frame.Velocity * frame.Shutter;
            if (travel.sqrMagnitude < 0.0001f)
                return false;

            Transform view = camera.transform;
            Vector3 ahead = new Vector3(frame.Velocity.x, 0f, frame.Velocity.z).normalized;
            Vector3 side = Vector3.Cross(Vector3.up, ahead);

            float height = Mathf.Max(view.position.y - frame.CarPosition.y, 0.5f);
            float offset = frame.LateralOffset + Vector3.Dot(view.position - frame.CarPosition, side);
            float ceiling = frame.Tunnel / Mathf.Max(TunnelHeight - height, 1f);
            float barrierTop = height / Mathf.Max(height - BarrierHeight, 0.3f);

            Matrix4x4 projection = camera.projectionMatrix;
            Vector4 up = view.InverseTransformDirection(Vector3.up);
            up.w = 1f / height;

            Vector4 seenTravel = view.InverseTransformDirection(travel);
            seenTravel.w = Time.frameCount % GrainFrames;
            _material.SetVector(TravelId, seenTravel);
            _material.SetVector(UpId, up);
            Vector4 seenSide = view.InverseTransformDirection(side);
            seenSide.w = frame.Tunnel;
            _material.SetVector(SideId, seenSide);
            _material.SetVector(WallsId, new Vector4(
                1f / Mathf.Max(WallDistance + offset, 1f), 1f / Mathf.Max(WallDistance - offset, 1f), ceiling, barrierTop));
            _material.SetVector(LensId, new Vector4(projection.m00, projection.m11, camera.aspect, 0f));
            _material.SetVector(CarId, CarOnScreen(camera, frame));
            _material.SetVector(LimitsId, new Vector4(
                frame.Samples, MaxStreak, CarEdge, 1f / Mathf.Max(camera.pixelHeight, 1)));
            return true;
        }

        /// <summary>The box the car covers on screen: centre and half size (0 to 1).</summary>
        private static Vector4 CarOnScreen(Camera camera, in MotionBlurFrame frame)
        {
            var min = new Vector2(float.MaxValue, float.MaxValue);
            var max = new Vector2(float.MinValue, float.MinValue);
            for (int corner = 0; corner < 8; corner++)
            {
                var local = new Vector3(
                    (corner & 1) == 0 ? -CarHalfWidth : CarHalfWidth,
                    (corner & 2) == 0 ? 0f : CarHeight,
                    (corner & 4) == 0 ? -CarHalfLength : CarHalfLength);
                Vector3 seen = camera.WorldToViewportPoint(frame.CarPosition + frame.CarRotation * local);
                if (seen.z <= camera.nearClipPlane)
                    continue;   // behind the camera
                min = Vector2.Min(min, seen);
                max = Vector2.Max(max, seen);
            }

            if (min.x > max.x)
                return new Vector4(-10f, -10f, 0f, 0f);   // not in the picture
            Vector2 centre = (min + max) * 0.5f;
            Vector2 half = (max - min) * 0.5f;
            return new Vector4(centre.x, centre.y, half.x, half.y);
        }

        public override void Execute(ScriptableRenderContext context, ref RenderingData renderingData)
        {
            RTHandle target = renderingData.cameraData.renderer.cameraColorTargetHandle;
            if (_material == null || target == null || target.rt == null)
                return;   // drawn straight to the screen: nothing to read from

            CommandBuffer cmd = CommandBufferPool.Get("Nightflow Motion Blur");
            Blit(cmd, ref renderingData, _material);
            context.ExecuteCommandBuffer(cmd);
            CommandBufferPool.Release(cmd);
        }
    }
}

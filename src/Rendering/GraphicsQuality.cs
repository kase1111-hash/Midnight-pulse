// ============================================================================
// Nightflow - Graphics Quality
// What the Low, Medium, High and Ultra settings switch
// ============================================================================

using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Nightflow.Rendering
{
    /// <summary>One quality level.</summary>
    public readonly struct QualityPreset
    {
        /// <summary>Pixels drawn per screen pixel, along each side.</summary>
        public readonly float RenderScale;

        /// <summary>Samples per pixel that smooth the edges of the lines (1, 2 or 4).</summary>
        public readonly int Msaa;

        /// <summary>Samples along each motion blur streak.</summary>
        public readonly int BlurSamples;

        /// <summary>Film grain and colour fringes.</summary>
        public readonly bool FilmEffects;

        /// <summary>Smoother glow (bicubic filtering).</summary>
        public readonly bool SmoothBloom;

        public QualityPreset(float renderScale, int msaa, int blurSamples, bool filmEffects, bool smoothBloom)
        {
            RenderScale = renderScale;
            Msaa = msaa;
            BlurSamples = blurSamples;
            FilmEffects = filmEffects;
            SmoothBloom = smoothBloom;
        }
    }

    /// <summary>
    /// Applies the quality setting. Every surface in the game is unlit, so
    /// Unity's own quality levels (shadows, lights, textures) change next to
    /// nothing; what costs time is the number of pixels, the smoothing of the
    /// thousands of lines, and the effects over the whole picture.
    /// </summary>
    public static class GraphicsQuality
    {
        public const int LevelCount = 4;
        public const int DefaultLevel = 2;

        private static readonly QualityPreset[] Presets =
        {
            new QualityPreset(0.7f, 1, 6, false, false),    // Low
            new QualityPreset(0.85f, 2, 8, true, false),    // Medium
            new QualityPreset(1f, 4, 12, true, false),      // High
            new QualityPreset(1.4f, 4, 16, true, true),     // Ultra
        };

        /// <summary>
        /// Lines of the wireframe have a width in meters, but a full line never gets
        /// thinner than a pixel and a half. The shaders multiply that least width by
        /// this, so that distant lines look as thick at any render scale.
        /// </summary>
        private static readonly int LineScaleId = Shader.PropertyToID("_NightflowLineScale");

        // The render pipeline asset as it was before the game changed it
        private static UniversalRenderPipelineAsset _asset;
        private static float _assetScale;
        private static int _assetMsaa;

        /// <summary>The level in use.</summary>
        public static QualityPreset Current { get; private set; } = Presets[DefaultLevel];

        /// <summary>Settings of a level (0 = Low to 3 = Ultra).</summary>
        public static QualityPreset Of(int level)
        {
            return Presets[Mathf.Clamp(level, 0, LevelCount - 1)];
        }

        /// <summary>The project's own quality level that goes with a level of the game.</summary>
        public static int ProjectLevel(int level, int projectLevels)
        {
            float share = Mathf.Clamp(level, 0, LevelCount - 1) / (float)(LevelCount - 1);
            return Mathf.RoundToInt(share * Mathf.Max(projectLevels - 1, 0));
        }

        /// <summary>Switch to a level (0 = Low to 3 = Ultra).</summary>
        public static void Apply(int level)
        {
            Current = Of(level);

            int projectLevel = ProjectLevel(level, QualitySettings.names.Length);
            if (QualitySettings.GetQualityLevel() != projectLevel)
                QualitySettings.SetQualityLevel(projectLevel);

            Shader.SetGlobalFloat(LineScaleId, 1f);
            var asset = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            if (asset == null)
                return;

            if (asset != _asset)
            {
                Restore();
                _asset = asset;
                _assetScale = asset.renderScale;
                _assetMsaa = asset.msaaSampleCount;
                Application.quitting += Restore;
            }

            asset.renderScale = Current.RenderScale;
            asset.msaaSampleCount = Current.Msaa;
            Shader.SetGlobalFloat(LineScaleId, asset.renderScale);
        }

        /// <summary>
        /// Leave the asset as it was: in the Editor it is a file of the project,
        /// and changes made while playing would stay in it.
        /// </summary>
        private static void Restore()
        {
            Application.quitting -= Restore;
            if (_asset != null)
            {
                _asset.renderScale = _assetScale;
                _asset.msaaSampleCount = _assetMsaa;
            }

            _asset = null;
        }
    }
}

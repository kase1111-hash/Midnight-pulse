// ============================================================================
// Nightflow - WebGL Build
// Builds the browser version from the command line, starting from source only
// ============================================================================

using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Nightflow.Utilities;

namespace Nightflow.Editor
{
    /// <summary>
    /// Batch-mode entry point for the WebGL 2 player. Creates everything the
    /// repository does not store (scene, configs, URP asset), so it
    /// works in a freshly generated project. build/build-webgl.sh and
    /// build/build-webgl.ps1 generate that project and call <see cref="Build"/>.
    /// </summary>
    public static class NightflowWebGLBuild
    {
        private const string SettingsFolder = "Assets/WebGLSettings";
        private const string RendererPath = SettingsFolder + "/NightflowWebGLRenderer.asset";
        private const string PipelinePath = SettingsFolder + "/NightflowWebGLPipeline.asset";
        private const string PostProcessDataPath =
            "Packages/com.unity.render-pipelines.universal/Runtime/Data/PostProcessData.asset";

        private const string ScenePath = "Assets/Scenes/NightflowMain.unity";
        private const string TemplateName = "PROJECT:Nightflow";

        // WebAssembly heap: starts small for a quick load, grows on demand
        private const int InitialMemoryMb = 128;
        private const int MaximumMemoryMb = 2048;

        private const string OutputArgument = "-nightflowOutput";
        private const string VersionArgument = "-nightflowVersion";
        private const string DevelopmentArgument = "-nightflowDevelopment";

        /// <summary>
        /// Command-line entry point (-executeMethod). Exits with a non-zero
        /// code when the build fails.
        /// </summary>
        public static void Build()
        {
            try
            {
                string output = GetArgument(OutputArgument)
                    ?? throw new ArgumentException($"Missing {OutputArgument} <folder>");
                bool development = Array.IndexOf(Environment.GetCommandLineArgs(), DevelopmentArgument) >= 0;

                PrepareProject(GetArgument(VersionArgument), development);
                BuildReport report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
                {
                    scenes = new[] { ScenePath },
                    locationPathName = output,
                    target = BuildTarget.WebGL,
                    options = development ? BuildOptions.Development : BuildOptions.None
                });

                BuildSummary summary = report.summary;
                Debug.Log($"[NightflowWebGLBuild] {summary.result}: {summary.totalErrors} errors, " +
                    $"{summary.totalSize / (1024 * 1024)} MB in {summary.totalTime.TotalMinutes:F1} min");

                if (summary.result != BuildResult.Succeeded)
                    EditorApplication.Exit(1);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                EditorApplication.Exit(1);
            }
        }

        /// <summary>
        /// Creates the settings, assets and scene the player needs.
        /// </summary>
        [MenuItem("Nightflow/Prepare WebGL Project", false, 300)]
        public static void PrepareProject()
        {
            PrepareProject(null, false);
        }

        private static void PrepareProject(string version, bool development)
        {
            if (!AssetDatabase.IsValidFolder(SettingsFolder))
                AssetDatabase.CreateFolder("Assets", Path.GetFileName(SettingsFolder));

            ConfigurePlayer(version, development);
            ConfigurePipeline();
            KeepInstancingVariants();

            NightflowSetupWizard.CreateMainScene();
            EditorSceneManager.SaveOpenScenes();
            AssetDatabase.SaveAssets();

            // An incomplete scene still builds, but shows a black page
            var validation = NightflowAutoSetup.ValidateScene();
            if (!validation.IsValid)
            {
                throw new BuildFailedException(
                    "Scene is incomplete: " + string.Join(", ", validation.MissingItems));
            }
        }

        private static void ConfigurePlayer(string version, bool development)
        {
            PlayerSettings.companyName = "Nightflow";
            PlayerSettings.productName = "Midnight Pulse";
            if (!string.IsNullOrEmpty(version))
                PlayerSettings.bundleVersion = version;

            // HDR neon needs linear blending; WebGL 2 is the only target
            PlayerSettings.colorSpace = ColorSpace.Linear;
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.WebGL, false);
            PlayerSettings.SetGraphicsAPIs(BuildTarget.WebGL, new[] { GraphicsDeviceType.OpenGLES3 });
            PlayerSettings.runInBackground = true;

            // Entities finds systems by reflection, so strip conservatively
            PlayerSettings.SetManagedStrippingLevel(NamedBuildTarget.WebGL, ManagedStrippingLevel.Low);
            PlayerSettings.SetIl2CppCodeGeneration(NamedBuildTarget.WebGL, Il2CppCodeGeneration.OptimizeSpeed);

            PlayerSettings.WebGL.template = TemplateName;
            PlayerSettings.WebGL.threadsSupport = false;
            PlayerSettings.WebGL.linkerTarget = WebGLLinkerTarget.Wasm;
            PlayerSettings.WebGL.initialMemorySize = InitialMemoryMb;
            PlayerSettings.WebGL.maximumMemorySize = MaximumMemoryMb;
            PlayerSettings.WebGL.memoryGrowthMode = WebGLMemoryGrowthMode.Geometric;
            PlayerSettings.WebGL.dataCaching = true;
            PlayerSettings.WebGL.powerPreference = WebGLPowerPreference.HighPerformance;

            // Input falls back through try/catch, so catches have to work
            PlayerSettings.WebGL.exceptionSupport = development
                ? WebGLExceptionSupport.FullWithStacktrace
                : WebGLExceptionSupport.ExplicitlyThrownExceptionsOnly;

            // The loader unpacks the files itself when the host does not send
            // Content-Encoding, so any static file host works
            PlayerSettings.WebGL.compressionFormat = development
                ? WebGLCompressionFormat.Disabled
                : WebGLCompressionFormat.Gzip;
            PlayerSettings.WebGL.decompressionFallback = !development;
        }

        private static void ConfigurePipeline()
        {
            var renderer = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(RendererPath);
            if (renderer == null)
            {
                renderer = ScriptableObject.CreateInstance<UniversalRendererData>();
                AssetDatabase.CreateAsset(renderer, RendererPath);
                ResourceReloader.ReloadAllNullIn(renderer, UniversalRenderPipelineAsset.packagePath);
            }
            renderer.postProcessData = AssetDatabase.LoadAssetAtPath<PostProcessData>(PostProcessDataPath);
            EditorUtility.SetDirty(renderer);

            var pipeline = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(PipelinePath);
            if (pipeline == null)
            {
                pipeline = UniversalRenderPipelineAsset.Create(renderer);
                AssetDatabase.CreateAsset(pipeline, PipelinePath);
            }

            // Bloom reads the HDR neon. Every surface is unlit, so shadow and
            // light passes would only cost time.
            pipeline.supportsHDR = true;
            pipeline.msaaSampleCount = (int)MsaaQuality._4x;
            pipeline.supportsCameraDepthTexture = false;
            pipeline.supportsCameraOpaqueTexture = false;
            var serialized = new SerializedObject(pipeline);
            SetBool(serialized, "m_MainLightShadowsSupported", false);
            SetBool(serialized, "m_AdditionalLightShadowsSupported", false);
            serialized.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(pipeline);

            GraphicsSettings.defaultRenderPipeline = pipeline;
            int current = QualitySettings.GetQualityLevel();
            for (int level = 0; level < QualitySettings.names.Length; level++)
            {
                QualitySettings.SetQualityLevel(level, false);
                QualitySettings.renderPipeline = pipeline;
            }
            QualitySettings.SetQualityLevel(current, false);
        }

        /// <summary>
        /// Particles turn instancing on from code. Unity sees no material that
        /// uses it, so by default it strips those shader variants.
        /// </summary>
        private static void KeepInstancingVariants()
        {
            const int KeepAll = 2;

            var settings = new SerializedObject(GraphicsSettings.GetGraphicsSettings());
            SerializedProperty stripping = settings.FindProperty("m_InstancingStripping");
            if (stripping == null)
            {
                Log.SystemWarn("NightflowWebGLBuild", "Graphics settings have no instancing variant option");
                return;
            }

            stripping.intValue = KeepAll;
            settings.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void SetBool(SerializedObject target, string property, bool value)
        {
            SerializedProperty found = target.FindProperty(property);
            if (found != null)
                found.boolValue = value;
            else
                Log.SystemWarn("NightflowWebGLBuild", $"URP asset has no property {property}");
        }

        private static string GetArgument(string name)
        {
            string[] arguments = Environment.GetCommandLineArgs();
            int index = Array.IndexOf(arguments, name);
            return index >= 0 && index + 1 < arguments.Length ? arguments[index + 1] : null;
        }
    }
}

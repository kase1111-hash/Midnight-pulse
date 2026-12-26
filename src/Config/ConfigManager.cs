// ============================================================================
// Nightflow - Configuration Manager
// Runtime access to the config assets. Unity saves a component in a scene by
// its file, so this class needs a file of its own name.
// ============================================================================

using UnityEngine;
using Unity.Entities;
using System.IO;
using Nightflow.Utilities;

namespace Nightflow.Config
{
    /// <summary>
    /// Runtime configuration manager that loads and provides access to configs.
    /// </summary>
    public class ConfigManager : MonoBehaviour
    {
        private static ConfigManager instance;
        public static ConfigManager Instance => instance;

        [SerializeField]
        private NightflowConfig masterConfig;

        // Cached references
        public static GameplayConfig Gameplay => Instance?.masterConfig?.gameplay;
        public static AudioConfigAsset Audio => Instance?.masterConfig?.audio;
        public static VisualConfig Visual => Instance?.masterConfig?.visual;

        // Events
        public delegate void ConfigChangedHandler();
        public static event ConfigChangedHandler OnConfigChanged;

        private void Awake()
        {
            if (instance != null && instance != this)
            {
                Destroy(gameObject);
                return;
            }

            instance = this;
            if (transform.parent == null)
                DontDestroyOnLoad(gameObject);

            if (masterConfig == null)
            {
                Log.SystemError("ConfigManager",
                    "Master config not assigned!\n" +
                    "→ FIX: Assign a NightflowConfig asset to this ConfigManager in the Inspector.\n" +
                    "→ Create one via: Assets > Create > Nightflow > Master Config\n" +
                    "→ Or use: Nightflow > Auto-Setup > Force Setup Now");
                return;
            }

            if (!masterConfig.Validate())
            {
                Log.SystemError("ConfigManager",
                    "Config validation failed - some sub-configs are missing.\n" +
                    "→ FIX: Check the Console for specific missing configs.\n" +
                    "→ Or use: Nightflow > Auto-Setup > Create Missing Configs");
            }

            ApplyConfigs();
        }

        /// <summary>
        /// Applies all configurations to the game systems.
        /// </summary>
        public void ApplyConfigs()
        {
            if (masterConfig == null) return;

            ApplyGameplayConfig();
            ApplyAudioConfig();
            ApplyVisualConfig();

            OnConfigChanged?.Invoke();

            if (masterConfig.verboseLogging)
            {
                Log.System("ConfigManager", "All configs applied successfully.");
            }
        }

        private void ApplyGameplayConfig()
        {
            if (Gameplay == null) return;

            // Apply to ECS singletons if they exist
            var world = World.DefaultGameObjectInjectionWorld;
            if (world == null) return;

            // Gameplay config would be applied to relevant systems
            // This is a hook for systems to read from
        }

        private void ApplyAudioConfig()
        {
            if (Audio == null) return;

            // Apply audio mixer volumes
            // This would set AudioMixer parameters
        }

        private void ApplyVisualConfig()
        {
            if (Visual == null) return;

            // Apply shader globals
            ApplyShaderGlobals();
        }

        private void ApplyShaderGlobals()
        {
            var v = Visual;
            if (v == null) return;

            // Set global shader properties
            Shader.SetGlobalColor("_PlayerColor", v.colorPalette.playerCyan);
            Shader.SetGlobalColor("_TrafficColor", v.colorPalette.trafficMagenta);
            Shader.SetGlobalColor("_HazardColor", v.colorPalette.hazardOrange);
            Shader.SetGlobalColor("_LaneColor", v.colorPalette.laneBlue);

            Shader.SetGlobalFloat("_WireThickness", v.wireframe.lineThickness);
            Shader.SetGlobalFloat("_GlowIntensity", v.wireframe.glowIntensity);
            Shader.SetGlobalFloat("_GlowFalloff", v.wireframe.glowFalloff);
            Shader.SetGlobalFloat("_FillAlpha", v.wireframe.fillAlpha);

            Shader.SetGlobalFloat("_BloomThreshold", v.postProcess.bloomThreshold);
            Shader.SetGlobalFloat("_BloomIntensity", v.postProcess.bloomIntensity);
        }

        /// <summary>
        /// Exports current config to JSON for external editing.
        /// </summary>
        public void ExportToJson(string path)
        {
            var exportData = new ConfigExportData
            {
                gameplay = Gameplay,
                audio = Audio,
                visual = Visual
            };

            string json = JsonUtility.ToJson(exportData, true);
            File.WriteAllText(path, json);

            Log.System("ConfigManager", $"Exported config to {path}");
        }

        /// <summary>
        /// Reloads config (for hot-reload in editor).
        /// </summary>
        public void ReloadConfig()
        {
            ApplyConfigs();
        }

        #if UNITY_EDITOR
        private void OnValidate()
        {
            if (masterConfig != null && masterConfig.enableHotReload)
            {
                ApplyConfigs();
            }
        }
        #endif
    }
}

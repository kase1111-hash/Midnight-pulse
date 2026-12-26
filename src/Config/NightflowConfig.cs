// ============================================================================
// Nightflow - Master Configuration
// Central config asset and its sync to ECS
// ============================================================================

using UnityEngine;
using Unity.Entities;
using Nightflow.Utilities;

namespace Nightflow.Config
{
    /// <summary>
    /// Master configuration asset that references all config categories.
    /// </summary>
    [CreateAssetMenu(fileName = "NightflowConfig", menuName = "Nightflow/Master Config")]
    public class NightflowConfig : ScriptableObject
    {
        [Header("Configuration Assets")]
        public GameplayConfig gameplay;
        public AudioConfigAsset audio;
        public VisualConfig visual;

        [Header("Debug")]
        [Tooltip("Enable config hot-reloading in editor")]
        public bool enableHotReload = true;

        [Tooltip("Log config loading")]
        public bool verboseLogging = false;

        /// <summary>
        /// Validates all config references are assigned.
        /// </summary>
        public bool Validate()
        {
            bool valid = true;

            if (gameplay == null)
            {
                Log.SystemError("NightflowConfig",
                    "GameplayConfig is not assigned!\n" +
                    "→ FIX: Open NightflowConfig asset in Inspector and assign a GameplayConfig.\n" +
                    "→ Create one via: Assets > Create > Nightflow > Gameplay Config");
                valid = false;
            }

            if (audio == null)
            {
                Log.SystemWarning("NightflowConfig",
                    "AudioConfig is not assigned (audio settings will use defaults).\n" +
                    "→ FIX: Open NightflowConfig asset and assign an AudioConfig.\n" +
                    "→ Create one via: Assets > Create > Nightflow > Audio Config");
                // Audio is optional, don't fail validation
            }

            if (visual == null)
            {
                Log.SystemError("NightflowConfig",
                    "VisualConfig is not assigned!\n" +
                    "→ FIX: Open NightflowConfig asset in Inspector and assign a VisualConfig.\n" +
                    "→ Create one via: Assets > Create > Nightflow > Visual Config");
                valid = false;
            }

            return valid;
        }
    }

    /// <summary>
    /// Data structure for JSON export.
    /// </summary>
    [System.Serializable]
    public class ConfigExportData
    {
        public GameplayConfig gameplay;
        public AudioConfigAsset audio;
        public VisualConfig visual;
    }

    /// <summary>
    /// ECS component for accessing config from systems.
    /// </summary>
    public struct GameplayConfigData : IComponentData
    {
        // Vehicle
        public float MaxSpeed;
        public float Acceleration;
        public float LaneWidth;
        public float LaneChangeTime;

        // Scoring
        public float PointsPerMeter;
        public float MaxMultiplier;
        public float NearMissDistance;
        public float NearMissPoints;

        // Traffic
        public float BaseDensity;
        public float BaseTrafficSpeed;

        // Hazards
        public float BaseHazardRate;
    }

    /// <summary>
    /// System to sync ScriptableObject config to ECS.
    /// </summary>
    [UpdateInGroup(typeof(InitializationSystemGroup))]
    public partial class ConfigSyncSystem : SystemBase
    {
        protected override void OnCreate()
        {
            // Create config singleton
            var configEntity = EntityManager.CreateEntity(typeof(GameplayConfigData));
            EntityManager.SetName(configEntity, "GameplayConfig");
        }

        protected override void OnUpdate()
        {
            // Sync from ScriptableObject to ECS each frame (or on change)
            var gameplay = ConfigManager.Gameplay;
            if (gameplay == null) return;

            var configData = new GameplayConfigData
            {
                MaxSpeed = gameplay.vehiclePhysics.maxSpeed,
                Acceleration = gameplay.vehiclePhysics.acceleration,
                LaneWidth = gameplay.vehiclePhysics.laneWidth,
                LaneChangeTime = gameplay.vehiclePhysics.laneChangeTime,
                PointsPerMeter = gameplay.scoring.pointsPerMeter,
                MaxMultiplier = gameplay.scoring.maxMultiplier,
                NearMissDistance = gameplay.scoring.nearMissDistance,
                NearMissPoints = gameplay.scoring.nearMissPoints,
                BaseDensity = gameplay.trafficAI.baseDensity,
                BaseTrafficSpeed = gameplay.trafficAI.baseSpeed,
                BaseHazardRate = gameplay.hazardSpawn.baseSpawnRate
            };

            // Update singleton
            if (SystemAPI.TryGetSingletonRW<GameplayConfigData>(out var existing))
            {
                existing.ValueRW = configData;
            }
        }
    }
}

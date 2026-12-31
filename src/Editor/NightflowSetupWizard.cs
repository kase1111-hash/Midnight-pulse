// ============================================================================
// Nightflow - Project Setup Wizard
// Editor tool for initializing scene hierarchy and config assets
// ============================================================================

using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using System.IO;
using Nightflow.Config;
using Nightflow.Rendering;
using Nightflow.Save;
using Nightflow.UI;
using Nightflow.Audio;
using Nightflow.Utilities;

namespace Nightflow.Editor
{
    /// <summary>
    /// Setup wizard for creating scene hierarchy and config assets.
    /// Access via menu: Nightflow > Setup Wizard
    /// </summary>
    public class NightflowSetupWizard : EditorWindow
    {
        private const string ConfigPath = "Assets/Config";
        private const string ScenesPath = "Assets/Scenes";
        // Screen the HUD style sheet's pixels are meant for. A browser window
        // on a laptop is about 700 pixels high and still has to show the
        // smallest text (12 px here) readably.
        private static readonly Vector2Int PanelReferenceResolution = new Vector2Int(1529, 860);

        private bool _createConfigs = true;
        private bool _createScene = true;
        private bool _setupRendering = true;
        private bool _setupUI = true;
        private bool _setupAudio = true;

        private Vector2 _scrollPos;

        [MenuItem("Nightflow/Setup Wizard", false, 0)]
        public static void ShowWindow()
        {
            var window = GetWindow<NightflowSetupWizard>("Nightflow Setup");
            window.minSize = new Vector2(400, 500);
        }

        [MenuItem("Nightflow/Quick Setup (All)", false, 1)]
        public static void QuickSetupAll()
        {
            if (EditorUtility.DisplayDialog("Nightflow Quick Setup",
                "This will create:\n" +
                "- Config ScriptableObjects\n" +
                "- Main game scene with hierarchy\n" +
                "- All required GameObjects\n\n" +
                "Continue?", "Setup", "Cancel"))
            {
                CreateAllConfigs();
                CreateMainScene();
                EditorUtility.DisplayDialog("Setup Complete",
                    "Nightflow project has been set up!\n\n" +
                    "Next steps:\n" +
                    "1. Configure game settings in Config assets\n" +
                    "2. Press Play to test!\n\n" +
                    "The game synthesizes its sounds. To use recordings instead,\n" +
                    "assign them in the AudioClipCollection asset.", "OK");
            }
        }

        private void OnGUI()
        {
            _scrollPos = EditorGUILayout.BeginScrollView(_scrollPos);

            GUILayout.Space(10);
            EditorGUILayout.LabelField("Nightflow Project Setup", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox(
                "This wizard will create all required assets and scene hierarchy for Nightflow.",
                MessageType.Info);

            GUILayout.Space(20);

            // Config section
            EditorGUILayout.LabelField("Configuration Assets", EditorStyles.boldLabel);
            _createConfigs = EditorGUILayout.Toggle("Create Config Assets", _createConfigs);
            if (_createConfigs)
            {
                EditorGUI.indentLevel++;
                EditorGUILayout.LabelField("Will create:", EditorStyles.miniLabel);
                EditorGUILayout.LabelField("  - NightflowConfig (master)", EditorStyles.miniLabel);
                EditorGUILayout.LabelField("  - GameplayConfig", EditorStyles.miniLabel);
                EditorGUILayout.LabelField("  - VisualConfig", EditorStyles.miniLabel);
                EditorGUILayout.LabelField("  - AudioConfig", EditorStyles.miniLabel);
                EditorGUI.indentLevel--;
            }

            GUILayout.Space(10);

            // Scene section
            EditorGUILayout.LabelField("Scene Setup", EditorStyles.boldLabel);
            _createScene = EditorGUILayout.Toggle("Create Main Scene", _createScene);
            if (_createScene)
            {
                EditorGUI.indentLevel++;
                _setupRendering = EditorGUILayout.Toggle("Setup Rendering", _setupRendering);
                _setupUI = EditorGUILayout.Toggle("Setup UI", _setupUI);
                _setupAudio = EditorGUILayout.Toggle("Setup Audio", _setupAudio);
                EditorGUI.indentLevel--;
            }

            GUILayout.Space(20);

            // Action buttons
            EditorGUILayout.BeginHorizontal();

            if (GUILayout.Button("Create Configs Only", GUILayout.Height(30)))
            {
                CreateAllConfigs();
            }

            if (GUILayout.Button("Create Scene Only", GUILayout.Height(30)))
            {
                CreateMainScene();
            }

            EditorGUILayout.EndHorizontal();

            GUILayout.Space(10);

            GUI.backgroundColor = new Color(0.4f, 0.8f, 0.4f);
            if (GUILayout.Button("Setup Everything", GUILayout.Height(40)))
            {
                if (_createConfigs) CreateAllConfigs();
                if (_createScene) CreateMainScene();

                EditorUtility.DisplayDialog("Setup Complete",
                    "Nightflow project setup complete!", "OK");
            }
            GUI.backgroundColor = Color.white;

            GUILayout.Space(20);

            // Status section
            EditorGUILayout.LabelField("Current Status", EditorStyles.boldLabel);
            DrawStatusLine("NightflowConfig", AssetExists($"{ConfigPath}/NightflowConfig.asset"));
            DrawStatusLine("GameplayConfig", AssetExists($"{ConfigPath}/GameplayConfig.asset"));
            DrawStatusLine("VisualConfig", AssetExists($"{ConfigPath}/VisualConfig.asset"));
            DrawStatusLine("AudioConfig", AssetExists($"{ConfigPath}/AudioConfig.asset"));
            DrawStatusLine("AudioClipCollection", AssetExists($"{ConfigPath}/AudioClipCollection.asset"));
            DrawStatusLine("Main Scene", AssetExists($"{ScenesPath}/NightflowMain.unity"));

            EditorGUILayout.EndScrollView();
        }

        private void DrawStatusLine(string name, bool exists)
        {
            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.LabelField(name, GUILayout.Width(150));

            if (exists)
            {
                GUI.color = Color.green;
                EditorGUILayout.LabelField("OK", EditorStyles.boldLabel);
            }
            else
            {
                GUI.color = Color.yellow;
                EditorGUILayout.LabelField("Missing", EditorStyles.boldLabel);
            }
            GUI.color = Color.white;

            EditorGUILayout.EndHorizontal();
        }

        private static bool AssetExists(string path)
        {
            return !string.IsNullOrEmpty(AssetDatabase.AssetPathToGUID(path));
        }

        [MenuItem("Nightflow/Create/All Config Assets", false, 100)]
        public static void CreateAllConfigs()
        {
            EnsureDirectory(ConfigPath);

            // Create individual configs first
            var gameplayConfig = CreateAssetIfNotExists<GameplayConfig>(
                $"{ConfigPath}/GameplayConfig.asset");
            var visualConfig = CreateAssetIfNotExists<VisualConfig>(
                $"{ConfigPath}/VisualConfig.asset");
            var audioConfig = CreateAssetIfNotExists<AudioConfigAsset>(
                $"{ConfigPath}/AudioConfig.asset");

            // Create audio clip collection for centralized clip management
            CreateAssetIfNotExists<AudioClipCollection>(
                $"{ConfigPath}/AudioClipCollection.asset");

            // Create master config and link them
            var masterConfig = CreateAssetIfNotExists<NightflowConfig>(
                $"{ConfigPath}/NightflowConfig.asset");

            if (masterConfig != null)
            {
                masterConfig.gameplay = gameplayConfig;
                masterConfig.visual = visualConfig;
                masterConfig.audio = audioConfig;
                EditorUtility.SetDirty(masterConfig);
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            Log.System("NightflowSetup", "Config assets created successfully!");
        }

        [MenuItem("Nightflow/Create/Main Scene", false, 101)]
        public static void CreateMainScene()
        {
            CreateNewNightflowScene("NightflowMain");
        }

        /// <summary>
        /// Creates a new fully-configured Nightflow scene. This is the one-click solution.
        /// </summary>
        [MenuItem("Nightflow/New Nightflow Scene", false, -100)]
        public static void NewNightflowSceneMenu()
        {
            // Show dialog to get scene name
            string sceneName = EditorInputDialog.Show(
                "New Nightflow Scene",
                "Enter a name for your new scene:",
                "NewNightflowScene");

            if (string.IsNullOrEmpty(sceneName))
                return;

            // Sanitize the name
            sceneName = SanitizeSceneName(sceneName);

            CreateNewNightflowScene(sceneName);

            EditorUtility.DisplayDialog("Scene Created",
                $"Created new Nightflow scene: {sceneName}\n\n" +
                "Your scene is now ready to play!\n\n" +
                "Everything has been configured:\n" +
                "✓ All managers (Save, Config, Audio)\n" +
                "✓ Camera with sync bridge\n" +
                "✓ Rendering components\n" +
                "✓ UI controller\n" +
                "✓ Lighting\n\n" +
                "Press Play to test!",
                "OK");
        }

        /// <summary>
        /// Creates a new fully-configured Nightflow scene with all required components.
        /// </summary>
        public static void CreateNewNightflowScene(string sceneName)
        {
            EnsureDirectory(ScenesPath);

            // Ensure configs exist first
            CreateAllConfigs();

            // Create new scene
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // Load configs
            var masterConfig = AssetDatabase.LoadAssetAtPath<NightflowConfig>(
                $"{ConfigPath}/NightflowConfig.asset");
            var visualConfig = AssetDatabase.LoadAssetAtPath<VisualConfig>(
                $"{ConfigPath}/VisualConfig.asset");
            var audioClipCollection = AssetDatabase.LoadAssetAtPath<AudioClipCollection>(
                $"{ConfigPath}/AudioClipCollection.asset");

            // Create hierarchy with all assignments
            CreateManagersHierarchy(masterConfig, audioClipCollection);
            CreateCameraHierarchy(visualConfig);
            CreateUIHierarchy();
            CreateRenderingHierarchy();
            CreateLightingHierarchy();

            // Keep runtime-only shaders from being stripped out of builds
            EnsureAlwaysIncludedShaders();

            // Save scene
            string scenePath = $"{ScenesPath}/{sceneName}.unity";
            EditorSceneManager.SaveScene(scene, scenePath);

            // Add to build settings
            AddSceneToBuildSettings(scenePath);

            // Mark scene as dirty so it saves
            EditorSceneManager.MarkSceneDirty(scene);

            Log.System("NightflowSetup", $"Scene '{sceneName}' created successfully with all components!");
        }

        /// <summary>
        /// Shaders that are only referenced via Shader.Find at runtime.
        /// Without a serialized reference Unity strips them from player
        /// builds, so they must be registered as Always Included Shaders.
        /// </summary>
        private static readonly string[] RuntimeShaderNames =
        {
            "Nightflow/NeonWireframe",
            "Nightflow/VehicleWireframe",
            "Nightflow/NeonEmitter",
            "Nightflow/NeonParticle",
            "Nightflow/SmokeParticle",
            "Nightflow/SpeedLines",
            "Nightflow/RoadSurface",
            "Nightflow/GroundFog",
            "Nightflow/NeonVertexGlow",
            "Nightflow/NightSkybox",
            MotionBlurPass.ShaderName,
            "Unlit/Color",
            "Unlit/Transparent",
        };

        /// <summary>
        /// Adds every runtime-found Nightflow shader to the project's
        /// Always Included Shaders list (GraphicsSettings) if missing.
        /// </summary>
        public static void EnsureAlwaysIncludedShaders()
        {
            var graphicsSettings = AssetDatabase.LoadAssetAtPath<Object>(
                "ProjectSettings/GraphicsSettings.asset");
            if (graphicsSettings == null)
            {
                Log.SystemWarn("NightflowSetup", "Could not load GraphicsSettings.asset; " +
                    "add Nightflow shaders to Always Included Shaders manually.");
                return;
            }

            var serializedSettings = new SerializedObject(graphicsSettings);
            var alwaysIncluded = serializedSettings.FindProperty("m_AlwaysIncludedShaders");
            if (alwaysIncluded == null)
            {
                return;
            }

            bool modified = false;

            foreach (string shaderName in RuntimeShaderNames)
            {
                var shader = Shader.Find(shaderName);
                if (shader == null)
                {
                    Log.SystemError("NightflowSetup", $"Shader not found: {shaderName}. It will be missing from builds.");
                    continue;
                }

                bool alreadyIncluded = false;
                for (int i = 0; i < alwaysIncluded.arraySize; i++)
                {
                    if (alwaysIncluded.GetArrayElementAtIndex(i).objectReferenceValue == shader)
                    {
                        alreadyIncluded = true;
                        break;
                    }
                }

                if (!alreadyIncluded)
                {
                    int index = alwaysIncluded.arraySize;
                    alwaysIncluded.InsertArrayElementAtIndex(index);
                    alwaysIncluded.GetArrayElementAtIndex(index).objectReferenceValue = shader;
                    modified = true;
                }
            }

            if (modified)
            {
                serializedSettings.ApplyModifiedProperties();
                AssetDatabase.SaveAssets();
                Log.System("NightflowSetup", "Registered Nightflow shaders in Always Included Shaders.");
            }
        }

        private static string SanitizeSceneName(string name)
        {
            // Remove invalid characters
            foreach (char c in Path.GetInvalidFileNameChars())
            {
                name = name.Replace(c.ToString(), "");
            }
            // Remove spaces and special chars
            name = name.Replace(" ", "");
            return string.IsNullOrEmpty(name) ? "NewNightflowScene" : name;
        }

        private static void CreateManagersHierarchy(NightflowConfig masterConfig, AudioClipCollection audioClipCollection = null)
        {
            // Managers root
            var managersRoot = new GameObject("[Managers]");

            // SaveManager
            var saveManagerGO = new GameObject("SaveManager");
            saveManagerGO.transform.SetParent(managersRoot.transform);
            saveManagerGO.AddComponent<SaveManager>();

            // ConfigManager
            var configManagerGO = new GameObject("ConfigManager");
            configManagerGO.transform.SetParent(managersRoot.transform);
            var configManager = configManagerGO.AddComponent<ConfigManager>();

            // Assign master config if available
            if (masterConfig != null)
            {
                var serializedObject = new SerializedObject(configManager);
                var configProp = serializedObject.FindProperty("masterConfig");
                if (configProp != null)
                {
                    configProp.objectReferenceValue = masterConfig;
                    serializedObject.ApplyModifiedPropertiesWithoutUndo();
                }
            }

            // AudioManager
            var audioManagerGO = new GameObject("AudioManager");
            audioManagerGO.transform.SetParent(managersRoot.transform);
            var audioManager = audioManagerGO.AddComponent<AudioManager>();

            // Assign audio clip collection if available
            if (audioClipCollection != null)
            {
                var serializedObject = new SerializedObject(audioManager);
                var collectionProp = serializedObject.FindProperty("clipCollection");
                if (collectionProp != null)
                {
                    collectionProp.objectReferenceValue = audioClipCollection;
                    serializedObject.ApplyModifiedPropertiesWithoutUndo();
                }
            }
        }

        private static void CreateCameraHierarchy(VisualConfig visualConfig)
        {
            // Camera root
            var cameraRoot = new GameObject("[Camera]");

            // Main Camera
            var cameraGO = new GameObject("Main Camera");
            cameraGO.transform.SetParent(cameraRoot.transform);
            cameraGO.tag = "MainCamera";

            var camera = cameraGO.AddComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.02f, 0.02f, 0.03f);
            camera.fieldOfView = 75f;
            camera.nearClipPlane = 0.3f;
            camera.farClipPlane = 1000f;
            camera.allowHDR = true; // Required for bloom to pick up HDR neon

            // Add URP camera data
            var cameraData = cameraGO.AddComponent<UniversalAdditionalCameraData>();
            cameraData.renderPostProcessing = true;

            // Audio Listener
            cameraGO.AddComponent<AudioListener>();

            // Camera Sync Bridge - syncs ECS CameraState to Unity Camera transform
            // This is essential for the game to render correctly!
            cameraGO.AddComponent<CameraSyncBridge>();

            // Post Processing
            var postProcessGO = new GameObject("PostProcessing");
            postProcessGO.transform.SetParent(cameraGO.transform);

            var volume = postProcessGO.AddComponent<Volume>();
            volume.isGlobal = true;
            volume.priority = 0;

            var ppController = postProcessGO.AddComponent<PostProcessingController>();

            // Assign visual config if available
            if (visualConfig != null)
            {
                var serializedObject = new SerializedObject(ppController);
                var configProp = serializedObject.FindProperty("visualConfig");
                if (configProp != null)
                {
                    configProp.objectReferenceValue = visualConfig;
                    serializedObject.ApplyModifiedPropertiesWithoutUndo();
                }
            }
        }

        private static void CreateUIHierarchy()
        {
            // UI root
            var uiRoot = new GameObject("[UI]");

            // UI Document
            var uiDocGO = new GameObject("HUD");
            uiDocGO.transform.SetParent(uiRoot.transform);

            var uiDocument = uiDocGO.AddComponent<UIDocument>();

            // Try to find and assign the UXML
            var uxmlAsset = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(
                "Assets/src/UI/NightflowHUD.uxml");
            if (uxmlAsset == null)
            {
                // Try alternative path
                string[] guids = AssetDatabase.FindAssets("NightflowHUD t:VisualTreeAsset");
                if (guids.Length > 0)
                {
                    string path = AssetDatabase.GUIDToAssetPath(guids[0]);
                    uxmlAsset = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(path);
                }
            }

            if (uxmlAsset != null)
            {
                uiDocument.visualTreeAsset = uxmlAsset;
            }

            // Without panel settings UI Toolkit draws nothing
            uiDocument.panelSettings = EnsurePanelSettings();

            // UI Controller, and the settings screen its menus open
            uiDocGO.AddComponent<UIController>();
            uiDocGO.AddComponent<SettingsUIController>();
        }

        /// <summary>
        /// Loads or creates the panel settings and theme every UIDocument in
        /// the game needs. It scales with the height of the window.
        /// </summary>
        public static PanelSettings EnsurePanelSettings()
        {
            EnsureDirectory(ConfigPath);

            string themePath = $"{ConfigPath}/NightflowTheme.tss";
            if (AssetDatabase.LoadAssetAtPath<ThemeStyleSheet>(themePath) == null)
            {
                File.WriteAllText(themePath, "@import url(\"unity-theme://default\");\n");
                AssetDatabase.ImportAsset(themePath);
            }

            var panel = CreateAssetIfNotExists<PanelSettings>($"{ConfigPath}/NightflowPanel.asset");
            panel.themeStyleSheet = AssetDatabase.LoadAssetAtPath<ThemeStyleSheet>(themePath);
            panel.scaleMode = PanelScaleMode.ScaleWithScreenSize;
            panel.screenMatchMode = PanelScreenMatchMode.MatchWidthOrHeight;
            panel.referenceResolution = PanelReferenceResolution;
            panel.match = 1f;
            EditorUtility.SetDirty(panel);
            return panel;
        }

        private static void CreateRenderingHierarchy()
        {
            // Rendering root
            var renderingRoot = new GameObject("[Rendering]");

            // Procedural Mesh Renderer - CRITICAL for rendering ECS-generated geometry
            // This bridges ECS mesh buffers to Unity rendering
            var proceduralMeshGO = new GameObject("ProceduralMeshRenderer");
            proceduralMeshGO.transform.SetParent(renderingRoot.transform);
            proceduralMeshGO.AddComponent<ProceduralMeshRenderer>();

            // Star Field
            var starFieldGO = new GameObject("StarField");
            starFieldGO.transform.SetParent(renderingRoot.transform);
            starFieldGO.AddComponent<StarFieldRenderer>();

            // City Skyline
            var skylineGO = new GameObject("CitySkyline");
            skylineGO.transform.SetParent(renderingRoot.transform);
            skylineGO.AddComponent<CitySkylineRenderer>();

            // Moon
            var moonGO = new GameObject("Moon");
            moonGO.transform.SetParent(renderingRoot.transform);
            moonGO.AddComponent<MoonRenderer>();

            // Ground Fog
            var fogGO = new GameObject("GroundFog");
            fogGO.transform.SetParent(renderingRoot.transform);
            fogGO.AddComponent<GroundFogRenderer>();

            // Atmosphere - owns global distance fog and the night skybox
            var atmosphereGO = new GameObject("Atmosphere");
            atmosphereGO.transform.SetParent(renderingRoot.transform);
            atmosphereGO.AddComponent<AtmosphereController>();

            // Particle materials - feeds spark/smoke/speed-line materials to ECS
            var particleGO = new GameObject("ParticleMaterials");
            particleGO.transform.SetParent(renderingRoot.transform);
            particleGO.AddComponent<ParticleMaterialProvider>();
        }

        private static void CreateLightingHierarchy()
        {
            // Lighting root
            var lightingRoot = new GameObject("[Lighting]");

            // Directional Light (moon light)
            var moonLightGO = new GameObject("Moon Light");
            moonLightGO.transform.SetParent(lightingRoot.transform);
            moonLightGO.transform.rotation = Quaternion.Euler(50f, -30f, 0f);

            var moonLight = moonLightGO.AddComponent<Light>();
            moonLight.type = LightType.Directional;
            moonLight.color = new Color(0.6f, 0.7f, 0.9f);
            moonLight.intensity = 0.1f;
            moonLight.shadows = LightShadows.Soft;

            // Ambient light settings via RenderSettings
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.02f, 0.02f, 0.04f);

            // Baseline fog; AtmosphereController re-applies (and animates)
            // these every frame at runtime
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = new Color(0.055f, 0.05f, 0.12f);
            RenderSettings.fogDensity = 0.008f;
        }

        private static T CreateAssetIfNotExists<T>(string path) where T : ScriptableObject
        {
            var existing = AssetDatabase.LoadAssetAtPath<T>(path);
            if (existing != null)
            {
                Log.System("NightflowSetup", $"Asset already exists: {path}");
                return existing;
            }

            var asset = ScriptableObject.CreateInstance<T>();
            AssetDatabase.CreateAsset(asset, path);
            Log.System("NightflowSetup", $"Created: {path}");
            return asset;
        }

        private static void EnsureDirectory(string path)
        {
            if (!AssetDatabase.IsValidFolder(path))
            {
                string[] parts = path.Split('/');
                string currentPath = parts[0];

                for (int i = 1; i < parts.Length; i++)
                {
                    string newPath = $"{currentPath}/{parts[i]}";
                    if (!AssetDatabase.IsValidFolder(newPath))
                    {
                        AssetDatabase.CreateFolder(currentPath, parts[i]);
                    }
                    currentPath = newPath;
                }
            }
        }

        private static void AddSceneToBuildSettings(string scenePath)
        {
            var scenes = EditorBuildSettings.scenes;

            // Check if already added
            foreach (var scene in scenes)
            {
                if (scene.path == scenePath)
                    return;
            }

            // Add to build settings
            var newScenes = new EditorBuildSettingsScene[scenes.Length + 1];
            scenes.CopyTo(newScenes, 0);
            newScenes[scenes.Length] = new EditorBuildSettingsScene(scenePath, true);
            EditorBuildSettings.scenes = newScenes;

            Log.System("NightflowSetup", $"Added {scenePath} to build settings");
        }
    }
}

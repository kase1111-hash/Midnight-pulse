// ============================================================================
// Nightflow - City Skyline Renderer
// MonoBehaviour that renders the procedural city skyline backdrop
// The meshes are built once around the origin and drawn around the camera;
// windows switch on and off in the shader (Nightflow/NeonVertexGlow)
// ============================================================================

using UnityEngine;
using UnityEngine.Rendering;
using System.Collections.Generic;

namespace Nightflow.Rendering
{
    /// <summary>
    /// Renders the city skyline as a procedural backdrop.
    /// Creates mesh geometry for building silhouettes and renders lit windows.
    /// Attach to a GameObject in the scene to enable skyline rendering.
    /// </summary>
    [ExecuteAlways]
    [DefaultExecutionOrder(100)] // After CameraSyncBridge has moved the camera
    public class CitySkylineRenderer : MonoBehaviour
    {
        [Header("Rendering")]
        [SerializeField] private Material silhouetteMaterial;
        [SerializeField] private Material windowMaterial;
        [SerializeField] private Camera targetCamera;

        [Header("Skyline Settings")]
        [Tooltip("Must stay nearer than the moon and the stars, which it hides")]
        [SerializeField] private float skylineDistance = 800f;
        [SerializeField] private float minBuildingHeight = 40f;
        [SerializeField] private float maxBuildingHeight = 280f;
        [SerializeField] private int buildingCount = 120;

        [Tooltip("Height of the city's streets relative to the camera, about where the road is")]
        [SerializeField] private float streetLevel = -3f;

        [Tooltip("How far the buildings reach below street level, dissolving into the glow there, so a road running downhill never shows their feet")]
        [SerializeField] private float foundationDepth = 60f;

        [Header("Window Colors")]
        [SerializeField] private Color windowYellow = new Color(1f, 0.85f, 0.4f, 1f);
        [SerializeField] private Color windowWhite = new Color(0.95f, 0.95f, 1f, 1f);
        [SerializeField] private Color windowOrange = new Color(1f, 0.6f, 0.2f, 1f);
        [SerializeField] private Color windowCyan = new Color(0.4f, 0.9f, 1f, 1f);
        [SerializeField] private Color silhouetteColor = new Color(0.02f, 0.02f, 0.05f, 1f);

        [Tooltip("Horizon haze the lower floors dissolve into; close to the sky just above the horizon")]
        [SerializeField] private Color hazeColor = new Color(0.09f, 0.055f, 0.14f, 1f);

        [Tooltip("What the foundations dissolve into; close to the sky just below the horizon")]
        [SerializeField] private Color groundGlowColor = new Color(0.165f, 0.082f, 0.22f, 1f);

        [Header("Animation")]
        // TODO: Window toggle should synchronize with music beat when BPM detection is available
        [Tooltip("Seconds between two chances for a window to switch")]
        [SerializeField] private float windowToggleInterval = 8f;
        [SerializeField] private float windowLitRatio = 0.65f;

        private const float WindowSize = 2.5f;

        // Windows level with the wall would fight it for depth: at this
        // distance a 24-bit WebGL depth buffer resolves about 0.13 m
        private const float WindowInset = 4f;

        // Drawn after the skybox and before the road, which covers what is behind it
        private const int WindowQueue = (int)RenderQueue.GeometryLast + 30;

        // Procedural mesh data
        private Mesh _silhouetteMesh;
        private Mesh _windowMesh;
        private BuildingData[] _buildings;
        private bool _needsRebuild = true;

        private struct BuildingData
        {
            public float Angle;
            public float WidthAngle;
            public float Height;
            public int WindowColumns;
            public int WindowRows;
        }

        private void Awake()
        {
            if (targetCamera == null)
            {
                targetCamera = Camera.main;
            }

            CreateDefaultMaterials();
        }

#if UNITY_EDITOR
        private void OnValidate()
        {
            _needsRebuild = true;
        }
#endif

        private void CreateDefaultMaterials()
        {
            var shader = Shader.Find("Nightflow/NeonVertexGlow");

            // Create silhouette material if not assigned
            if (silhouetteMaterial == null)
            {
                if (shader != null)
                {
                    // Opaque and without distance fog, which would paint the
                    // whole city in the flat fog color at this distance
                    silhouetteMaterial = new Material(shader);
                    silhouetteMaterial.SetFloat("_Intensity", 1f);
                    silhouetteMaterial.SetFloat("_FogInfluence", 0f);
                    silhouetteMaterial.SetFloat("_SrcBlend", (float)BlendMode.One);
                    silhouetteMaterial.SetFloat("_DstBlend", (float)BlendMode.Zero);
                    silhouetteMaterial.SetFloat("_ZWrite", 1f);
                }
                else
                {
                    silhouetteMaterial = new Material(Shader.Find("Unlit/Color"));
                    silhouetteMaterial.color = silhouetteColor;
                }

                // Opaque queue: its depth hides the stars and the moon behind it
                silhouetteMaterial.renderQueue = (int)RenderQueue.Background;
            }

            // Create window material if not assigned (additive for glow effect)
            if (windowMaterial == null)
            {
                // Prefer the vertex glow shader: additive HDR, partially
                // fogged so distant windows read as soft halos in the haze
                if (shader != null)
                {
                    windowMaterial = new Material(shader);
                    windowMaterial.SetFloat("_Intensity", 2f);
                    windowMaterial.SetFloat("_FogInfluence", 0.35f);
                    windowMaterial.SetFloat("_BlinkInterval", windowToggleInterval);
                    windowMaterial.SetFloat("_LitRatio", windowLitRatio);
                }
                else
                {
                    // Fallback: any additive-capable shader
                    shader = Shader.Find("Particles/Standard Unlit");
                    if (shader == null) shader = Shader.Find("Unlit/Color");

                    windowMaterial = new Material(shader);
                    windowMaterial.SetFloat("_Mode", 2); // Additive
                }

                windowMaterial.renderQueue = WindowQueue;
            }
        }

        private void GenerateBuildings()
        {
            _buildings = new BuildingData[buildingCount];

            var random = new System.Random(54321);
            float currentAngle = 0f;

            for (int i = 0; i < buildingCount; i++)
            {
                // Building dimensions
                float widthAngle = Mathf.Lerp(0.015f, 0.045f, (float)random.NextDouble());

                // Height with distribution favoring medium heights
                float heightRoll = (float)random.NextDouble();
                float height;
                if (heightRoll < 0.5f)
                    height = 0.2f + heightRoll * 0.6f;
                else if (heightRoll < 0.85f)
                    height = 0.5f + (heightRoll - 0.5f) * 0.86f;
                else
                    height = 0.8f + (heightRoll - 0.85f) * 1.33f;

                _buildings[i] = new BuildingData
                {
                    Angle = currentAngle,
                    WidthAngle = widthAngle,
                    Height = height,
                    WindowColumns = Mathf.RoundToInt(Mathf.Lerp(4, 12, widthAngle / 0.045f)),
                    WindowRows = Mathf.RoundToInt(Mathf.Lerp(8, 40, height))
                };

                currentAngle += widthAngle + Mathf.Lerp(0.005f, 0.015f, (float)random.NextDouble());
            }

            // Share out what is left of the circle, so the city closes behind
            // the player instead of ending in one wide hole
            float extraGap = (Mathf.PI * 2f - currentAngle) / buildingCount;
            for (int i = 0; i < buildingCount; i++)
            {
                _buildings[i].Angle += extraGap * i;
            }
        }

        private void LateUpdate()
        {
            // The camera may be created after this renderer (auto-setup order);
            // keep retrying so the effect follows the player instead of the origin
            if (targetCamera == null)
            {
                targetCamera = Camera.main;
            }

            if (_needsRebuild)
            {
                GenerateBuildings();
                BuildSilhouettes();
                BuildWindows();
                _needsRebuild = false;
            }

            RenderSkyline();
        }

        /// <summary>
        /// Position on the skyline ring around the origin, with the height
        /// measured from street level.
        /// </summary>
        private Vector3 GetRingPosition(float angle, float distance, float height)
        {
            return new Vector3(Mathf.Cos(angle) * distance, streetLevel + height, Mathf.Sin(angle) * distance);
        }

        private float GetBuildingHeight(in BuildingData building)
        {
            return minBuildingHeight + building.Height * (maxBuildingHeight - minBuildingHeight);
        }

        private void BuildSilhouettes()
        {
            var vertices = new List<Vector3>(_buildings.Length * 8);
            var colors = new List<Color>(_buildings.Length * 8);
            var triangles = new List<int>(_buildings.Length * 12);

            // Unity converts material colors to linear space, but not vertex colors
            bool linear = QualitySettings.activeColorSpace == ColorSpace.Linear;
            Color wall = linear ? silhouetteColor.linear : silhouetteColor;
            Color haze = linear ? hazeColor.linear : hazeColor;
            Color ground = linear ? groundGlowColor.linear : groundGlowColor;

            for (int b = 0; b < _buildings.Length; b++)
            {
                ref var building = ref _buildings[b];
                float startAngle = building.Angle;
                float endAngle = building.Angle + building.WidthAngle;
                float height = GetBuildingHeight(building);

                // The haze lies low: taller buildings rise further out of it
                Color top = Color.Lerp(haze, wall, height / maxBuildingHeight + 0.5f);
                AddWall(-foundationDepth, 0f, ground, haze);
                AddWall(0f, height, haze, top);

                void AddWall(float from, float to, Color fromColor, Color toColor)
                {
                    int baseVert = vertices.Count;
                    vertices.Add(GetRingPosition(startAngle, skylineDistance, from));
                    vertices.Add(GetRingPosition(endAngle, skylineDistance, from));
                    vertices.Add(GetRingPosition(endAngle, skylineDistance, to));
                    vertices.Add(GetRingPosition(startAngle, skylineDistance, to));

                    colors.Add(fromColor);
                    colors.Add(fromColor);
                    colors.Add(toColor);
                    colors.Add(toColor);

                    AddQuad(triangles, baseVert);
                }
            }

            PrepareMesh(ref _silhouetteMesh, "SkylineSilhouette");
            _silhouetteMesh.SetVertices(vertices);
            _silhouetteMesh.SetColors(colors);
            _silhouetteMesh.SetTriangles(triangles, 0);
            _silhouetteMesh.UploadMeshData(true);
        }

        private void BuildWindows()
        {
            int windowCount = 0;
            for (int b = 0; b < _buildings.Length; b++)
            {
                windowCount += _buildings[b].WindowColumns * _buildings[b].WindowRows;
            }

            var vertices = new List<Vector3>(windowCount * 4);
            var colors = new List<Color32>(windowCount * 4);
            var animation = new List<Vector2>(windowCount * 4);
            var triangles = new List<int>(windowCount * 6);

            var random = new System.Random(98765);
            float distance = skylineDistance - WindowInset;

            for (int b = 0; b < _buildings.Length; b++)
            {
                ref var building = ref _buildings[b];
                float height = GetBuildingHeight(building);

                Vector3 start = GetRingPosition(building.Angle, distance, 0f);
                Vector3 end = GetRingPosition(building.Angle + building.WidthAngle, distance, 0f);
                Vector3 along = (end - start).normalized * (WindowSize * 0.5f);
                Vector3 up = Vector3.up * (WindowSize * 0.5f);

                for (int row = 0; row < building.WindowRows; row++)
                {
                    float v = (row + 0.5f) / building.WindowRows;

                    // Fade based on height (lower windows dimmer due to "fog")
                    float fade = Mathf.Lerp(0.3f, 1f, v);

                    for (int col = 0; col < building.WindowColumns; col++)
                    {
                        float u = (col + 0.5f) / building.WindowColumns;
                        Vector3 center = Vector3.Lerp(start, end, u) + Vector3.up * (v * height);

                        Color color = PickWindowColor((float)random.NextDouble()) * fade;
                        color.a = 1f;

                        // Every window is in the mesh, dark ones too: the shader
                        // decides from this phase when each of them is lit
                        var phase = new Vector2((float)random.NextDouble(), 0f);

                        int baseVert = vertices.Count;
                        vertices.Add(center - along - up);
                        vertices.Add(center + along - up);
                        vertices.Add(center + along + up);
                        vertices.Add(center - along + up);

                        for (int corner = 0; corner < 4; corner++)
                        {
                            colors.Add(color);
                            animation.Add(phase);
                        }

                        AddQuad(triangles, baseVert);
                    }
                }
            }

            PrepareMesh(ref _windowMesh, "SkylineWindows");
            _windowMesh.indexFormat = IndexFormat.UInt32; // About 117,000 vertices
            _windowMesh.SetVertices(vertices);
            _windowMesh.SetColors(colors);
            _windowMesh.SetUVs(0, animation);
            _windowMesh.SetTriangles(triangles, 0);
            _windowMesh.UploadMeshData(true);
        }

        /// <summary>
        /// Adds a quad that faces the center of the ring. Its corners run along
        /// the bottom edge by increasing angle, then back along the top edge.
        /// </summary>
        private static void AddQuad(List<int> triangles, int baseVert)
        {
            triangles.Add(baseVert);
            triangles.Add(baseVert + 1);
            triangles.Add(baseVert + 2);
            triangles.Add(baseVert);
            triangles.Add(baseVert + 2);
            triangles.Add(baseVert + 3);
        }

        private Color PickWindowColor(float roll)
        {
            // 75% yellow, 10% white, 10% orange, 5% cyan
            if (roll < 0.75f) return windowYellow;
            if (roll < 0.85f) return windowWhite;
            if (roll < 0.95f) return windowOrange;
            return windowCyan;
        }

        /// <summary>
        /// Replaces the mesh with an empty one. The finished meshes give up
        /// their CPU copy (UploadMeshData), so they cannot be written again.
        /// </summary>
        private static void PrepareMesh(ref Mesh mesh, string name)
        {
            DestroyMesh(ref mesh);
            mesh = new Mesh();
            mesh.name = name;
        }

        private void RenderSkyline()
        {
            if (_silhouetteMesh == null || _windowMesh == null) return;
            if (silhouetteMaterial == null || windowMaterial == null) return;

            // The backdrop travels with the camera, height included: the road
            // climbs and sinks by hundreds of meters over a long run
            Matrix4x4 placement = targetCamera != null
                ? Matrix4x4.Translate(targetCamera.transform.position)
                : Matrix4x4.identity;

            // Draw silhouettes (background layer)
            Graphics.DrawMesh(_silhouetteMesh, placement, silhouetteMaterial, 0);

            // Draw windows (transparent/additive layer)
            Graphics.DrawMesh(_windowMesh, placement, windowMaterial, 0);
        }

        private void OnDestroy()
        {
            DestroyMesh(ref _silhouetteMesh);
            DestroyMesh(ref _windowMesh);
        }

        private static void DestroyMesh(ref Mesh mesh)
        {
            if (mesh != null)
            {
                if (Application.isPlaying)
                    Destroy(mesh);
                else
                    DestroyImmediate(mesh);
                mesh = null;
            }
        }

        // Editor visualization
        private void OnDrawGizmosSelected()
        {
            Gizmos.color = Color.cyan;
            Vector3 center = transform.position;

            // Draw skyline circle
            int segments = 64;
            for (int i = 0; i < segments; i++)
            {
                float a1 = (i / (float)segments) * Mathf.PI * 2f;
                float a2 = ((i + 1) / (float)segments) * Mathf.PI * 2f;

                Vector3 p1 = center + new Vector3(Mathf.Cos(a1), 0, Mathf.Sin(a1)) * skylineDistance;
                Vector3 p2 = center + new Vector3(Mathf.Cos(a2), 0, Mathf.Sin(a2)) * skylineDistance;

                Gizmos.DrawLine(p1, p2);
            }
        }
    }
}

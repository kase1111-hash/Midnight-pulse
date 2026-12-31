// ============================================================================
// Nightflow - Ground Fog Renderer
// Creates a low fog bank that the track dips through
// A few flat layers around the camera, built once; the drifting smoke in them
// is animated by the shader (Nightflow/GroundFog)
// ============================================================================

using UnityEngine;
using UnityEngine.Rendering;
using System.Collections.Generic;
using Nightflow.Utilities;

namespace Nightflow.Rendering
{
    /// <summary>
    /// Renders ground-level fog as layered planes with animated drift.
    /// Track dips into and climbs out of the fog for atmospheric depth.
    /// </summary>
    [ExecuteAlways]
    [DefaultExecutionOrder(100)] // After CameraSyncBridge has moved the camera
    public class GroundFogRenderer : MonoBehaviour
    {
        [Header("Rendering")]
        [SerializeField] private Material fogMaterial;
        [SerializeField] private Camera targetCamera;

        [Header("Fog Layer Settings")]
        [Tooltip("Bottom of the fog relative to the camera (meters). The road runs 3 to 4.5 m below the camera; " +
            "a layer level with it would flicker through the surface")]
        [SerializeField] private float baseHeight = -2.8f;

        [Tooltip("Total thickness of fog layer (meters)")]
        [SerializeField] private float thickness = 1.4f;

        [Tooltip("Number of fog planes for volumetric effect. Each one fills most of the screen below the horizon")]
        [Range(1, 4)]
        [SerializeField] private int layerCount = 3;

        [Header("Fog Density")]
        [Tooltip("Opacity of a layer at the bottom of the fog, where the smoke is thickest")]
        [Range(0.1f, 1f)]
        [SerializeField] private float maxDensity = 0.45f;

        [Tooltip("How quickly the fog thins out towards the top")]
        [Range(0f, 5f)]
        [SerializeField] private float falloffSharpness = 0.8f;

        [Tooltip("The fog starts at this distance, clear of the camera (meters)")]
        [SerializeField] private float nearDistance = 5f;

        [Tooltip("Distance where the fog has its full density; the car in between stays readable")]
        [SerializeField] private float fullDistance = 40f;

        [Tooltip("Distance where fog starts to fade")]
        [SerializeField] private float fadeStartDistance = 160f;

        [Tooltip("Distance where fog is fully faded")]
        [SerializeField] private float fadeEndDistance = 400f;

        [Header("Fog Colors")]
        [SerializeField] private Color fogColor = new Color(0.14f, 0.14f, 0.25f, 1f);
        [SerializeField] private Color fogColorAlt = new Color(0.09f, 0.12f, 0.22f, 1f);

        [Header("Surface Glow")]
        [Tooltip("Add subtle glow at fog surface")]
        [SerializeField] private bool enableSurfaceGlow = true;

        [SerializeField] private Color glowColor = new Color(0.2f, 0.4f, 0.5f, 1f);

        [Range(0f, 0.5f)]
        [SerializeField] private float glowIntensity = 0.2f;

        private const int RingSegments = 32;

        // Smoke texture: the shader's noise scale counts these cells
        private const int NoiseSize = 128;
        private const int NoiseCells = 4;
        private const int NoiseOctaves = 4;

        private static readonly int NoiseTexId = Shader.PropertyToID("_NoiseTex");

        private Mesh _fogMesh;
        private Texture2D _noiseTexture;
        private bool _needsRebuild = true;

        private float CameraHeight => targetCamera != null ? targetCamera.transform.position.y : 0f;

        private void Awake()
        {
            if (targetCamera == null)
            {
                targetCamera = Camera.main;
            }

            CreateDefaultMaterial();
        }

#if UNITY_EDITOR
        private void OnValidate()
        {
            _needsRebuild = true;
        }
#endif

        private void CreateDefaultMaterial()
        {
            if (fogMaterial == null)
            {
                // Prefer the dedicated fog shader: animated smoke noise,
                // vertex-color density, and global-fog blending built in
                var shader = Shader.Find("Nightflow/GroundFog");
                if (shader != null)
                {
                    fogMaterial = new Material(shader);
                    return;
                }

                // Fallback: generic transparent shader for fog
                shader = Shader.Find("Particles/Standard Unlit");
                if (shader == null) shader = Shader.Find("Unlit/Transparent");
                if (shader == null) shader = Shader.Find("Unlit/Color");

                // Final fallback - should never happen in a properly configured project
                if (shader == null)
                {
                    Log.SystemError("GroundFogRenderer", "No suitable shader found for fog material. Check that shaders are included in build.");
                    shader = Shader.Find("Hidden/InternalErrorShader");
                }

                fogMaterial = new Material(shader);

                // Configure for alpha blending
                fogMaterial.SetFloat("_Mode", 2); // Fade
                fogMaterial.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
                fogMaterial.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
                fogMaterial.SetInt("_ZWrite", 0);
                fogMaterial.DisableKeyword("_ALPHATEST_ON");
                fogMaterial.EnableKeyword("_ALPHABLEND_ON");
                fogMaterial.renderQueue = (int)RenderQueue.Transparent + 10; // Over the road
            }
        }

        private void LateUpdate()
        {
            // The camera may be created after this renderer (auto-setup order);
            // without it the fog would sit at the origin and fall behind the car
            if (targetCamera == null)
            {
                targetCamera = Camera.main;
            }

            if (_needsRebuild)
            {
                CreateNoiseTexture();
                BuildMesh();
                _needsRebuild = false;
            }

            RenderFog();
        }

        /// <summary>
        /// Bakes the smoke pattern into a small tiling texture. Its mipmaps keep
        /// the fog from shimmering in the distance, which noise computed per
        /// pixel does, and sampling it costs far less.
        /// </summary>
        private void CreateNoiseTexture()
        {
            if (fogMaterial == null || !fogMaterial.HasProperty(NoiseTexId)) return;

            if (_noiseTexture == null)
            {
                var values = new float[NoiseSize * NoiseSize];
                float min = float.MaxValue;
                float max = float.MinValue;

                for (int y = 0; y < NoiseSize; y++)
                {
                    for (int x = 0; x < NoiseSize; x++)
                    {
                        float value = 0f;
                        float amplitude = 0.5f;
                        int cells = NoiseCells;

                        for (int octave = 0; octave < NoiseOctaves; octave++)
                        {
                            value += amplitude * TilingNoise(
                                x * cells / (float)NoiseSize, y * cells / (float)NoiseSize, cells, octave);
                            amplitude *= 0.5f;
                            cells *= 2;
                        }

                        values[y * NoiseSize + x] = value;
                        min = Mathf.Min(min, value);
                        max = Mathf.Max(max, value);
                    }
                }

                var pixels = new Color32[values.Length];
                for (int i = 0; i < values.Length; i++)
                {
                    byte level = (byte)Mathf.RoundToInt(Mathf.InverseLerp(min, max, values[i]) * 255f);
                    pixels[i] = new Color32(level, level, level, 255);
                }

                _noiseTexture = new Texture2D(NoiseSize, NoiseSize, TextureFormat.RGBA32, true, true)
                {
                    name = "GroundFogNoise",
                    wrapMode = TextureWrapMode.Repeat,
                    filterMode = FilterMode.Trilinear,
                    hideFlags = HideFlags.DontSave
                };
                _noiseTexture.SetPixels32(pixels);
                _noiseTexture.Apply(true, true);
            }

            // The material can come from the saved scene, the texture never does
            fogMaterial.SetTexture(NoiseTexId, _noiseTexture);
        }

        /// <summary>
        /// Smooth value noise that repeats after the given number of cells.
        /// </summary>
        private static float TilingNoise(float x, float y, int cells, int seed)
        {
            int cellX = (int)x;
            int cellY = (int)y;
            float fx = x - cellX;
            float fy = y - cellY;
            fx = fx * fx * (3f - 2f * fx);
            fy = fy * fy * (3f - 2f * fy);

            int nextX = (cellX + 1) % cells;
            int nextY = (cellY + 1) % cells;

            float bottom = Mathf.Lerp(HashCell(cellX, cellY, seed), HashCell(nextX, cellY, seed), fx);
            float top = Mathf.Lerp(HashCell(cellX, nextY, seed), HashCell(nextX, nextY, seed), fx);
            return Mathf.Lerp(bottom, top, fy);
        }

        private static float HashCell(int x, int y, int seed)
        {
            unchecked
            {
                uint hash = (uint)(x * 374761393 + y * 668265263 + seed * 1274126177);
                hash = (hash ^ (hash >> 13)) * 1274126177u;
                hash ^= hash >> 16;
                return (hash & 0xFFFF) / 65535f;
            }
        }

        /// <summary>
        /// Builds every layer as rings around the camera, whose vertex alpha
        /// carries the density and the distance fades.
        /// </summary>
        private void BuildMesh()
        {
            // Rings at the points where the fade changes slope, and one more in
            // each long stretch because the fades are smoothed
            float[] radii =
            {
                nearDistance,
                Mathf.Lerp(nearDistance, fullDistance, 0.5f),
                fullDistance,
                fadeStartDistance,
                Mathf.Lerp(fadeStartDistance, fadeEndDistance, 0.5f),
                fadeEndDistance
            };

            int vertexCount = layerCount * radii.Length * (RingSegments + 1);
            var vertices = new List<Vector3>(vertexCount);
            var colors = new List<Color>(vertexCount);
            var triangles = new List<int>(layerCount * (radii.Length - 1) * RingSegments * 6);

            // Unity converts material colors to linear space, but not vertex colors
            bool linear = QualitySettings.activeColorSpace == ColorSpace.Linear;

            // From the bottom up: seen from above, that is back to front
            for (int layer = 0; layer < layerCount; layer++)
            {
                float t = (layer + 0.5f) / layerCount;
                float height = baseHeight + t * thickness;

                Color layerColor = Color.Lerp(fogColor, fogColorAlt, t);
                if (enableSurfaceGlow && layer == layerCount - 1)
                {
                    layerColor += glowColor * glowIntensity;
                }
                if (linear)
                {
                    layerColor = layerColor.linear;
                }

                for (int ring = 0; ring < radii.Length; ring++)
                {
                    layerColor.a = GetLayerOpacity(t) * GetDistanceFade(radii[ring]);

                    for (int segment = 0; segment <= RingSegments; segment++)
                    {
                        float angle = segment / (float)RingSegments * Mathf.PI * 2f;
                        vertices.Add(new Vector3(
                            Mathf.Cos(angle) * radii[ring],
                            height,
                            Mathf.Sin(angle) * radii[ring]
                        ));
                        colors.Add(layerColor);
                    }
                }

                int layerStart = layer * radii.Length * (RingSegments + 1);
                for (int ring = 0; ring < radii.Length - 1; ring++)
                {
                    for (int segment = 0; segment < RingSegments; segment++)
                    {
                        int inner = layerStart + ring * (RingSegments + 1) + segment;
                        int outer = inner + RingSegments + 1;

                        // Facing up; the shader draws both sides
                        triangles.Add(inner);
                        triangles.Add(inner + 1);
                        triangles.Add(outer);
                        triangles.Add(outer);
                        triangles.Add(inner + 1);
                        triangles.Add(outer + 1);
                    }
                }
            }

            // Create or update mesh
            if (_fogMesh == null)
            {
                _fogMesh = new Mesh();
                _fogMesh.name = "GroundFog";
            }

            _fogMesh.Clear();
            _fogMesh.SetVertices(vertices);
            _fogMesh.SetColors(colors);
            _fogMesh.SetTriangles(triangles, 0);
        }

        /// <summary>
        /// Opacity at a height within the fog (0 = bottom, 1 = top).
        /// </summary>
        private float GetLayerOpacity(float t)
        {
            return maxDensity * Mathf.Exp(-t * falloffSharpness);
        }

        private float GetDistanceFade(float distance)
        {
            float rise = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(nearDistance, fullDistance, distance));
            float fall = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(fadeEndDistance, fadeStartDistance, distance));
            return rise * fall;
        }

        private void RenderFog()
        {
            if (_fogMesh == null || fogMaterial == null) return;

            // The fog keeps its height below the camera, because the road climbs
            // and sinks by hundreds of meters over a long run
            Matrix4x4 placement = targetCamera != null
                ? Matrix4x4.Translate(targetCamera.transform.position)
                : Matrix4x4.identity;

            Graphics.DrawMesh(_fogMesh, placement, fogMaterial, 0);
        }

        private void OnDestroy()
        {
            DestroyGenerated(_fogMesh);
            DestroyGenerated(_noiseTexture);
        }

        private static void DestroyGenerated(Object generated)
        {
            if (generated != null)
            {
                if (Application.isPlaying)
                    Destroy(generated);
                else
                    DestroyImmediate(generated);
            }
        }

        /// <summary>
        /// Get fog density at a specific world position.
        /// Useful for gameplay effects (headlight scattering, etc).
        /// </summary>
        public float GetFogDensityAt(Vector3 worldPosition)
        {
            // Check if within fog layer
            if (!IsInFog(worldPosition))
            {
                return 0f;
            }

            return GetLayerOpacity((worldPosition.y - GetFogBottomHeight()) / thickness);
        }

        /// <summary>
        /// Check if a position is inside the fog layer.
        /// </summary>
        public bool IsInFog(Vector3 worldPosition)
        {
            return worldPosition.y >= GetFogBottomHeight() && worldPosition.y <= GetFogTopHeight();
        }

        /// <summary>
        /// Get the top of the fog layer.
        /// </summary>
        public float GetFogTopHeight()
        {
            return GetFogBottomHeight() + thickness;
        }

        /// <summary>
        /// Get the bottom of the fog layer.
        /// </summary>
        public float GetFogBottomHeight()
        {
            return CameraHeight + baseHeight;
        }

        // Editor visualization
        private void OnDrawGizmosSelected()
        {
            // Draw fog volume bounds
            Vector3 center = targetCamera != null ? targetCamera.transform.position : transform.position;
            center.y = GetFogBottomHeight() + thickness * 0.5f;
            Vector3 size = new Vector3(fadeEndDistance * 2f, thickness, fadeEndDistance * 2f);

            Gizmos.color = new Color(0.3f, 0.5f, 0.6f, 0.3f);
            Gizmos.DrawCube(center, size);

            Gizmos.color = new Color(0.3f, 0.5f, 0.6f, 0.8f);
            Gizmos.DrawWireCube(center, size);
        }
    }
}

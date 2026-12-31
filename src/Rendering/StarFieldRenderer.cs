// ============================================================================
// Nightflow - Star Field Renderer
// MonoBehaviour that renders a subtle star field for visual rotation tracking
// Stars are deliberately dim to provide reference without distraction
// The dome is built once around the origin and drawn around the camera; the
// twinkle runs in the shader (Nightflow/NeonVertexGlow)
// ============================================================================

using UnityEngine;
using UnityEngine.Rendering;
using System.Collections.Generic;

namespace Nightflow.Rendering
{
    /// <summary>
    /// Renders a subtle star field on the sky dome.
    /// Stars provide visual reference points for tracking vehicle rotation.
    /// Attach to a GameObject in the scene to enable star rendering.
    /// </summary>
    [ExecuteAlways]
    [DefaultExecutionOrder(100)] // After CameraSyncBridge has moved the camera
    public class StarFieldRenderer : MonoBehaviour
    {
        [Header("Rendering")]
        [SerializeField] private Material starMaterial;
        [SerializeField] private Camera targetCamera;

        [Header("Star Field Settings")]
        [Tooltip("Total number of stars")]
        [SerializeField] private int starCount = 200;

        [Tooltip("Distance to star dome; must lie behind the moon and inside the camera's far clip plane (1000 m)")]
        [SerializeField] private float domeRadius = 900f;

        [Tooltip("Minimum angle above horizon (degrees)")]
        [SerializeField] private float minElevation = 10f;

        [Tooltip("Maximum angle above horizon (degrees)")]
        [SerializeField] private float maxElevation = 80f;

        [Header("Star Appearance")]
        [Tooltip("Base opacity - keep low for subtle effect")]
        [Range(0.02f, 0.3f)]
        [SerializeField] private float baseOpacity = 0.08f;

        [Tooltip("How much stars twinkle")]
        [Range(0f, 0.5f)]
        [SerializeField] private float twinkleIntensity = 0.15f;

        [Tooltip("Base star size in degrees across")]
        [SerializeField] private float baseStarSize = 0.23f;

        [Header("Star Colors")]
        [SerializeField] private Color warmStarColor = new Color(1f, 0.9f, 0.8f, 1f);
        [SerializeField] private Color coolStarColor = new Color(0.85f, 0.9f, 1f, 1f);
        [SerializeField] private Color neutralStarColor = new Color(0.95f, 0.95f, 0.95f, 1f);

        // First thing over the skybox: everything else is nearer
        private const int StarQueue = (int)RenderQueue.GeometryLast + 10;

        // Mesh data
        private Mesh _starMesh;
        private bool _needsRebuild = true;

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
            if (starMaterial == null)
            {
                // Prefer the vertex glow shader; stars sit above the haze so
                // they barely take fog
                var glowShader = Shader.Find("Nightflow/NeonVertexGlow");
                if (glowShader != null)
                {
                    starMaterial = new Material(glowShader);
                    starMaterial.SetFloat("_Intensity", 1.2f);
                    starMaterial.SetFloat("_FogInfluence", 0.1f);
                    starMaterial.SetFloat("_TwinkleAmount", twinkleIntensity);
                    starMaterial.renderQueue = StarQueue;
                    return;
                }

                // Fallback: additive shader for stars
                var shader = Shader.Find("Particles/Standard Unlit");
                if (shader == null) shader = Shader.Find("Unlit/Transparent");
                if (shader == null) shader = Shader.Find("Unlit/Color");

                starMaterial = new Material(shader);

                // Configure for additive blending
                starMaterial.SetFloat("_Mode", 4); // Additive
                starMaterial.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
                starMaterial.SetInt("_DstBlend", (int)BlendMode.One);
                starMaterial.SetInt("_ZWrite", 0);
                starMaterial.DisableKeyword("_ALPHATEST_ON");
                starMaterial.EnableKeyword("_ALPHABLEND_ON");
                starMaterial.EnableKeyword("_ALPHAPREMULTIPLY_ON");
                starMaterial.renderQueue = StarQueue;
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
                BuildMesh();
                _needsRebuild = false;
            }

            RenderStars();
        }

        private void BuildMesh()
        {
            var vertices = new List<Vector3>(starCount * 4);
            var colors = new List<Color>(starCount * 4);
            var animation = new List<Vector2>(starCount * 4);
            var triangles = new List<int>(starCount * 6);

            // Use fixed seed for consistent star positions
            var random = new System.Random(98765);

            float minElev = minElevation * Mathf.Deg2Rad;
            float maxElev = maxElevation * Mathf.Deg2Rad;
            float baseWorldSize = 2f * domeRadius * Mathf.Tan(baseStarSize * 0.5f * Mathf.Deg2Rad);

            for (int i = 0; i < starCount; i++)
            {
                // Random position on sky dome
                float azimuth = (float)random.NextDouble() * Mathf.PI * 2f;

                // Distribute elevation with slight bias away from the horizon
                float elevRoll = (float)random.NextDouble();
                float elevation = Mathf.Lerp(minElev, maxElev, Mathf.Sqrt(elevRoll));

                // Brightness variation - most stars dim, few brighter
                float brightnessRoll = (float)random.NextDouble();
                float brightness;
                if (brightnessRoll < 0.7f)
                    brightness = 0.3f + brightnessRoll * 0.5f;
                else if (brightnessRoll < 0.9f)
                    brightness = 0.6f + (brightnessRoll - 0.7f) * 1.5f;
                else
                    brightness = 0.9f + (brightnessRoll - 0.9f);

                // Size variation - correlate with brightness
                float size = 0.5f + brightness * 0.8f + (float)random.NextDouble() * 0.3f;

                // Twinkle parameters: phase (0-1) and speed (radians per second)
                var twinkle = new Vector2(
                    (float)random.NextDouble(),
                    0.5f + (float)random.NextDouble() * 2f
                );

                // Color temperature - slight variation
                Color starColor = GetStarColor((float)random.NextDouble());
                starColor.a = brightness * baseOpacity;

                // Quad tangent to the dome, so it always faces the camera at its center
                Vector3 direction = new Vector3(
                    Mathf.Cos(elevation) * Mathf.Sin(azimuth),
                    Mathf.Sin(elevation),
                    Mathf.Cos(elevation) * Mathf.Cos(azimuth)
                );
                Vector3 right = new Vector3(Mathf.Cos(azimuth), 0f, -Mathf.Sin(azimuth));
                Vector3 up = Vector3.Cross(direction, right);

                Vector3 center = direction * domeRadius;
                float halfSize = baseWorldSize * size * 0.5f;
                right *= halfSize;
                up *= halfSize;

                int baseVert = vertices.Count;

                vertices.Add(center - right - up);
                vertices.Add(center + right - up);
                vertices.Add(center + right + up);
                vertices.Add(center - right + up);

                for (int corner = 0; corner < 4; corner++)
                {
                    colors.Add(starColor);
                    animation.Add(twinkle);
                }

                triangles.Add(baseVert);
                triangles.Add(baseVert + 2);
                triangles.Add(baseVert + 1);
                triangles.Add(baseVert);
                triangles.Add(baseVert + 3);
                triangles.Add(baseVert + 2);
            }

            if (_starMesh == null)
            {
                _starMesh = new Mesh();
                _starMesh.name = "StarField";
            }

            _starMesh.Clear();
            _starMesh.SetVertices(vertices);
            _starMesh.SetColors(colors);
            _starMesh.SetUVs(0, animation);
            _starMesh.SetTriangles(triangles, 0);
        }

        private Color GetStarColor(float temperature)
        {
            // Blend between warm, neutral, and cool
            if (temperature < 0.4f)
            {
                // Warm to neutral
                float t = temperature / 0.4f;
                return Color.Lerp(warmStarColor, neutralStarColor, t);
            }
            else if (temperature > 0.6f)
            {
                // Neutral to cool
                float t = (temperature - 0.6f) / 0.4f;
                return Color.Lerp(neutralStarColor, coolStarColor, t);
            }
            else
            {
                // Neutral zone
                return neutralStarColor;
            }
        }

        private void RenderStars()
        {
            if (_starMesh == null || starMaterial == null) return;

            Matrix4x4 placement = targetCamera != null
                ? Matrix4x4.Translate(targetCamera.transform.position)
                : Matrix4x4.identity;

            // Draw stars (transparent additive layer, behind skyline)
            Graphics.DrawMesh(_starMesh, placement, starMaterial, 0);
        }

        private void OnDestroy()
        {
            if (_starMesh != null)
            {
                if (Application.isPlaying)
                    Destroy(_starMesh);
                else
                    DestroyImmediate(_starMesh);
            }

            // Clean up material if we created it
            if (starMaterial != null && starMaterial.name.Contains("Instance"))
            {
                if (Application.isPlaying)
                    Destroy(starMaterial);
                else
                    DestroyImmediate(starMaterial);
            }
        }

        // Editor visualization
        private void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(1f, 1f, 1f, 0.2f);
            Vector3 center = transform.position;

            // Draw dome outline
            int segments = 32;
            for (int i = 0; i < segments; i++)
            {
                float a1 = (i / (float)segments) * Mathf.PI * 2f;
                float a2 = ((i + 1) / (float)segments) * Mathf.PI * 2f;

                // Horizon ring
                Vector3 p1 = center + new Vector3(Mathf.Cos(a1), 0, Mathf.Sin(a1)) * domeRadius;
                Vector3 p2 = center + new Vector3(Mathf.Cos(a2), 0, Mathf.Sin(a2)) * domeRadius;
                Gizmos.DrawLine(p1, p2);

                // Elevation arc at 45 degrees
                float elev = 45f * Mathf.Deg2Rad;
                float r = domeRadius * Mathf.Cos(elev);
                float h = domeRadius * Mathf.Sin(elev);
                p1 = center + new Vector3(Mathf.Cos(a1) * r, h, Mathf.Sin(a1) * r);
                p2 = center + new Vector3(Mathf.Cos(a2) * r, h, Mathf.Sin(a2) * r);
                Gizmos.DrawLine(p1, p2);
            }
        }
    }
}

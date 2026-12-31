// ============================================================================
// Nightflow - Moon Renderer
// Renders the moon with accurate phase based on real system date/time
// Low-res stylized appearance with glow, full moon gets subtle halo ring
// The meshes are built once around the origin and drawn around the camera
// ============================================================================

using UnityEngine;
using UnityEngine.Rendering;
using System;
using System.Collections.Generic;
using Nightflow.Components;

namespace Nightflow.Rendering
{
    /// <summary>
    /// Renders the moon with accurate lunar phase calculation.
    /// Uses system date/time to determine current moon phase.
    /// Features low-res stylized look with glow effect.
    /// </summary>
    [ExecuteAlways]
    [DefaultExecutionOrder(100)] // After CameraSyncBridge has moved the camera
    public class MoonRenderer : MonoBehaviour
    {
        [Header("Rendering")]
        [SerializeField] private Material moonMaterial;
        [SerializeField] private Material glowMaterial;
        [SerializeField] private Camera targetCamera;

        [Header("Moon Position")]
        [Tooltip("Fixed azimuth angle (degrees from north, +Z). The road always comes back to +Z, so a small " +
            "angle keeps the moon ahead of the driver; at 11 it stands over a dip in the skyline")]
        [SerializeField] private float moonAzimuth = 11f;

        [Tooltip("Fixed elevation angle (degrees above horizon). The view ends about 17 degrees up at low speed " +
            "and 27 at 30 m/s; the skyline near this azimuth reaches 10.6")]
        [SerializeField] private float moonElevation = 15f;

        [Tooltip("Distance to moon billboard; must lie behind the skyline (800 m) and in front of the stars (900 m)")]
        [SerializeField] private float renderDistance = 850f;

        [Header("Moon Appearance")]
        [Tooltip("Angular size in degrees (real moon is ~0.5)")]
        [SerializeField] private float angularSize = 3f;

        [Tooltip("Resolution of moon disc (vertex count on edge)")]
        [Range(16, 128)]
        [SerializeField] private int moonResolution = 96;

        [SerializeField] private Color moonColor = new Color(0.9f, 0.9f, 0.85f, 1f);

        [Header("Glow Effect")]
        [Tooltip("Glow radius as multiplier of moon size")]
        [SerializeField] private float glowRadius = 2.5f;

        [Tooltip("Glow opacity")]
        [Range(0f, 1f)]
        [SerializeField] private float glowIntensity = 0.15f;

        [SerializeField] private Color glowColor = new Color(0.8f, 0.85f, 0.9f, 1f);

        [Header("Full Moon Halo")]
        [Tooltip("Halo ring radius as multiplier of moon size")]
        [SerializeField] private float haloRadius = 4f;

        [Tooltip("Halo ring thickness as fraction of radius")]
        [SerializeField] private float haloThickness = 0.15f;

        [Tooltip("Halo opacity at full moon")]
        [Range(0f, 0.5f)]
        [SerializeField] private float haloIntensity = 0.08f;

        [SerializeField] private Color haloColor = new Color(0.7f, 0.75f, 0.85f, 1f);

        // Over the stars, behind the city: the silhouettes hide it by depth
        private const int MoonQueue = (int)RenderQueue.GeometryLast + 20;

        // Brightness of the shadowed part of the disc, lit by the earth
        private const float Earthshine = 0.03f;

        // Lunar calculation constants
        private const double SynodicMonth = 29.530588853; // Days
        private static readonly DateTime ReferenceNewMoon = new DateTime(2000, 1, 6, 18, 14, 0, DateTimeKind.Utc);

        // Current moon state
        private float _phaseProgress;
        private float _illumination;
        private MoonPhase _currentPhase;

        // Meshes
        private Mesh _moonMesh;
        private Mesh _glowMesh;
        private Mesh _haloMesh;

        // Mesh data
        private List<Vector3> _vertices = new List<Vector3>();
        private List<Color> _colors = new List<Color>();
        private List<int> _triangles = new List<int>();
        private bool _needsRebuild = true;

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
            // Moon surface material. The phase is in the vertex alpha, which the
            // stock Unlit shaders ignore; their fog would also turn the disc
            // into the flat fog color at this distance
            if (moonMaterial == null)
            {
                moonMaterial = CreateGlowMaterial(1f);
            }

            // Glow material, for the halo around the disc
            if (glowMaterial == null)
            {
                glowMaterial = CreateGlowMaterial(1.5f);
            }
        }

        /// <summary>
        /// Creates an additive vertex color material for the moon.
        /// </summary>
        private static Material CreateGlowMaterial(float intensity)
        {
            Material material;

            // Prefer the vertex glow shader; the moon rides above the
            // haze, so it ignores distance fog
            var glowShader = Shader.Find("Nightflow/NeonVertexGlow");
            if (glowShader != null)
            {
                material = new Material(glowShader);
                material.SetFloat("_Intensity", intensity);
                material.SetFloat("_FogInfluence", 0f);
            }
            else
            {
                var shader = Shader.Find("Particles/Standard Unlit");
                if (shader == null) shader = Shader.Find("Unlit/Transparent");

                material = new Material(shader);
                material.SetFloat("_Mode", 4);
                material.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
                material.SetInt("_DstBlend", (int)BlendMode.One);
                material.SetInt("_ZWrite", 0);
            }

            material.renderQueue = MoonQueue;
            return material;
        }

        private void CalculateMoonPhase()
        {
            // Get current UTC time
            DateTime now = DateTime.UtcNow;

            // Calculate days since reference new moon
            double daysSinceReference = (now - ReferenceNewMoon).TotalDays;

            // Calculate phase progress (0-1 through the lunar cycle)
            double lunarCycles = daysSinceReference / SynodicMonth;
            _phaseProgress = (float)(lunarCycles - Math.Floor(lunarCycles));

            // Calculate illumination (0 at new moon, 1 at full moon, 0 at new moon again)
            // Uses cosine curve: 0.5 - 0.5 * cos(2 * PI * phase)
            _illumination = 0.5f - 0.5f * Mathf.Cos(_phaseProgress * Mathf.PI * 2f);

            // Determine discrete phase
            int phaseIndex = Mathf.FloorToInt(_phaseProgress * 8f) % 8;
            _currentPhase = (MoonPhase)phaseIndex;
        }

        private void LateUpdate()
        {
            // The camera may be created after this renderer (auto-setup order);
            // keep retrying so the effect follows the player instead of the origin
            if (targetCamera == null)
            {
                targetCamera = Camera.main;
            }

            // The phase moves by about 3% a day, so once per session is enough
            if (_needsRebuild)
            {
                CalculateMoonPhase();
                BuildMeshes();
                _needsRebuild = false;
            }

            // Render
            RenderMoon();
        }

        private void BuildMeshes()
        {
            // Calculate moon position relative to the camera
            float aziRad = moonAzimuth * Mathf.Deg2Rad;
            float elevRad = moonElevation * Mathf.Deg2Rad;

            float cosElev = Mathf.Cos(elevRad);
            float sinElev = Mathf.Sin(elevRad);
            float cosAzi = Mathf.Cos(aziRad);
            float sinAzi = Mathf.Sin(aziRad);

            Vector3 moonPos = new Vector3(
                cosElev * sinAzi * renderDistance,
                sinElev * renderDistance,
                cosElev * cosAzi * renderDistance
            );

            // Calculate moon size in world units
            float moonWorldSize = renderDistance * Mathf.Tan(angularSize * Mathf.Deg2Rad * 0.5f) * 2f;

            // Get billboard vectors, as the viewer sees them
            Vector3 toCamera = -moonPos.normalized;
            Vector3 right = Vector3.Cross(toCamera, Vector3.up).normalized;
            Vector3 up = Vector3.Cross(right, toCamera);

            // Build moon disc mesh with phase shadow
            BuildMoonDisc(moonPos, right, up, moonWorldSize);

            // Build glow mesh
            BuildGlowDisc(moonPos, right, up, moonWorldSize);

            // Build halo ring (only visible near full moon)
            BuildHaloRing(moonPos, right, up, moonWorldSize);
        }

        /// <summary>
        /// Builds the disc as horizontal slices, each split into a lit and a
        /// dark part at the terminator (the edge of the shadow).
        /// </summary>
        private void BuildMoonDisc(Vector3 center, Vector3 right, Vector3 up, float size)
        {
            _vertices.Clear();
            _colors.Clear();
            _triangles.Clear();

            float radius = size * 0.5f;
            int slices = moonResolution / 2;

            // The terminator is half an ellipse whose width follows the phase:
            // on the lit edge at new moon (1), through the center at the
            // quarters (0), on the far edge at full moon (-1).
            // Seen from the northern hemisphere the waxing moon is lit from the
            // right and the waning moon from the left.
            float terminator = Mathf.Cos(_phaseProgress * Mathf.PI * 2f);
            Vector3 litSide = _phaseProgress < 0.5f ? right : -right;

            Color dark = moonColor;
            dark.a = Earthshine;

            for (int i = 0; i <= slices; i++)
            {
                float angle = i / (float)slices * Mathf.PI;
                Vector3 middle = center + up * (Mathf.Cos(angle) * radius);
                Vector3 edge = litSide * (Mathf.Sin(angle) * radius);

                _vertices.Add(middle + edge);
                _colors.Add(moonColor);
                _vertices.Add(middle + edge * terminator);
                _colors.Add(moonColor);
                _vertices.Add(middle + edge * terminator);
                _colors.Add(dark);
                _vertices.Add(middle - edge);
                _colors.Add(dark);
            }

            for (int i = 0; i < slices; i++)
            {
                AddSlice(i * 4);        // Lit part
                AddSlice(i * 4 + 2);    // Dark part
            }

            // Create or update mesh
            if (_moonMesh == null)
            {
                _moonMesh = new Mesh();
                _moonMesh.name = "MoonDisc";
            }

            _moonMesh.Clear();
            _moonMesh.SetVertices(_vertices);
            _moonMesh.SetColors(_colors);
            _moonMesh.SetTriangles(_triangles, 0);
        }

        /// <summary>
        /// Joins two neighboring vertices of one slice to the same two of the next.
        /// The mirrored waning disc winds the other way; the shader draws both sides.
        /// </summary>
        private void AddSlice(int baseIdx)
        {
            _triangles.Add(baseIdx);
            _triangles.Add(baseIdx + 4);
            _triangles.Add(baseIdx + 1);

            _triangles.Add(baseIdx + 1);
            _triangles.Add(baseIdx + 4);
            _triangles.Add(baseIdx + 5);
        }

        private void BuildGlowDisc(Vector3 center, Vector3 right, Vector3 up, float moonSize)
        {
            _vertices.Clear();
            _colors.Clear();
            _triangles.Clear();

            float innerRadius = moonSize * 0.5f;
            float outerRadius = moonSize * 0.5f * glowRadius;
            int segments = 24;

            // Scale glow based on illumination
            float glowScale = glowIntensity * (0.3f + _illumination * 0.7f);

            for (int i = 0; i <= segments; i++)
            {
                float angle = (i / (float)segments) * Mathf.PI * 2f;
                float x = Mathf.Cos(angle);
                float y = Mathf.Sin(angle);

                Vector3 innerPos = center + (right * x + up * y) * innerRadius;
                Vector3 outerPos = center + (right * x + up * y) * outerRadius;

                // Inner edge: brighter
                Color innerColor = glowColor;
                innerColor.a = glowScale;
                _vertices.Add(innerPos);
                _colors.Add(innerColor);

                // Outer edge: fades to transparent
                Color outerColor = glowColor;
                outerColor.a = 0f;
                _vertices.Add(outerPos);
                _colors.Add(outerColor);
            }

            // Triangles (ring)
            for (int i = 0; i < segments; i++)
            {
                int baseIdx = i * 2;
                _triangles.Add(baseIdx);
                _triangles.Add(baseIdx + 2);
                _triangles.Add(baseIdx + 1);

                _triangles.Add(baseIdx + 1);
                _triangles.Add(baseIdx + 2);
                _triangles.Add(baseIdx + 3);
            }

            if (_glowMesh == null)
            {
                _glowMesh = new Mesh();
                _glowMesh.name = "MoonGlow";
            }

            _glowMesh.Clear();
            _glowMesh.SetVertices(_vertices);
            _glowMesh.SetColors(_colors);
            _glowMesh.SetTriangles(_triangles, 0);
        }

        private void BuildHaloRing(Vector3 center, Vector3 right, Vector3 up, float moonSize)
        {
            _vertices.Clear();
            _colors.Clear();
            _triangles.Clear();

            // Halo only appears near full moon
            // Calculate how close we are to full moon (phase 0.5)
            float distanceToFull = Mathf.Abs(_phaseProgress - 0.5f);
            float haloStrength = 1f - Mathf.Clamp01(distanceToFull * 5f); // Visible within ~0.2 of full

            if (haloStrength < 0.01f)
            {
                // No halo needed
                if (_haloMesh != null)
                {
                    _haloMesh.Clear();
                }
                return;
            }

            float innerRadius = moonSize * 0.5f * haloRadius * (1f - haloThickness);
            float outerRadius = moonSize * 0.5f * haloRadius;
            int segments = 32;

            float haloAlpha = haloIntensity * haloStrength;

            for (int i = 0; i <= segments; i++)
            {
                float angle = (i / (float)segments) * Mathf.PI * 2f;
                float x = Mathf.Cos(angle);
                float y = Mathf.Sin(angle);

                Vector3 innerPos = center + (right * x + up * y) * innerRadius;
                Vector3 midPos = center + (right * x + up * y) * ((innerRadius + outerRadius) * 0.5f);
                Vector3 outerPos = center + (right * x + up * y) * outerRadius;

                // Inner edge: fade in
                Color innerColor = haloColor;
                innerColor.a = 0f;
                _vertices.Add(innerPos);
                _colors.Add(innerColor);

                // Middle: peak brightness
                Color midColor = haloColor;
                midColor.a = haloAlpha;
                _vertices.Add(midPos);
                _colors.Add(midColor);

                // Outer edge: fade out
                Color outerColor = haloColor;
                outerColor.a = 0f;
                _vertices.Add(outerPos);
                _colors.Add(outerColor);
            }

            // Triangles (double ring: inner-mid and mid-outer)
            for (int i = 0; i < segments; i++)
            {
                int baseIdx = i * 3;

                // Inner to mid ring
                _triangles.Add(baseIdx);
                _triangles.Add(baseIdx + 3);
                _triangles.Add(baseIdx + 1);

                _triangles.Add(baseIdx + 1);
                _triangles.Add(baseIdx + 3);
                _triangles.Add(baseIdx + 4);

                // Mid to outer ring
                _triangles.Add(baseIdx + 1);
                _triangles.Add(baseIdx + 4);
                _triangles.Add(baseIdx + 2);

                _triangles.Add(baseIdx + 2);
                _triangles.Add(baseIdx + 4);
                _triangles.Add(baseIdx + 5);
            }

            if (_haloMesh == null)
            {
                _haloMesh = new Mesh();
                _haloMesh.name = "MoonHalo";
            }

            _haloMesh.Clear();
            _haloMesh.SetVertices(_vertices);
            _haloMesh.SetColors(_colors);
            _haloMesh.SetTriangles(_triangles, 0);
        }

        private void RenderMoon()
        {
            Matrix4x4 placement = targetCamera != null
                ? Matrix4x4.Translate(targetCamera.transform.position)
                : Matrix4x4.identity;

            // Draw glow first (behind moon)
            if (_glowMesh != null && glowMaterial != null)
            {
                Graphics.DrawMesh(_glowMesh, placement, glowMaterial, 0);
            }

            // Draw moon disc
            if (_moonMesh != null && moonMaterial != null)
            {
                Graphics.DrawMesh(_moonMesh, placement, moonMaterial, 0);
            }

            // Draw halo (in front, additive)
            if (_haloMesh != null && _haloMesh.vertexCount > 0 && glowMaterial != null)
            {
                Graphics.DrawMesh(_haloMesh, placement, glowMaterial, 0);
            }
        }

        private void OnDestroy()
        {
            DestroyMesh(ref _moonMesh);
            DestroyMesh(ref _glowMesh);
            DestroyMesh(ref _haloMesh);
        }

        private void DestroyMesh(ref Mesh mesh)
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

        // Editor visualization and debug info
        private void OnDrawGizmosSelected()
        {
            Gizmos.color = Color.yellow;
            Vector3 center = transform.position;

            float aziRad = moonAzimuth * Mathf.Deg2Rad;
            float elevRad = moonElevation * Mathf.Deg2Rad;

            Vector3 moonDir = new Vector3(
                Mathf.Cos(elevRad) * Mathf.Sin(aziRad),
                Mathf.Sin(elevRad),
                Mathf.Cos(elevRad) * Mathf.Cos(aziRad)
            );

            Gizmos.DrawLine(center, center + moonDir * 100f);
            Gizmos.DrawWireSphere(center + moonDir * renderDistance, renderDistance * Mathf.Tan(angularSize * Mathf.Deg2Rad * 0.5f));
        }

        /// <summary>
        /// Debug: Get current moon phase info for UI display.
        /// </summary>
        public string GetPhaseInfo()
        {
            string phaseName = _currentPhase switch
            {
                MoonPhase.NewMoon => "New Moon",
                MoonPhase.WaxingCrescent => "Waxing Crescent",
                MoonPhase.FirstQuarter => "First Quarter",
                MoonPhase.WaxingGibbous => "Waxing Gibbous",
                MoonPhase.FullMoon => "Full Moon",
                MoonPhase.WaningGibbous => "Waning Gibbous",
                MoonPhase.LastQuarter => "Last Quarter",
                MoonPhase.WaningCrescent => "Waning Crescent",
                _ => "Unknown"
            };

            return $"{phaseName} ({_illumination * 100f:F0}% illuminated)";
        }
    }
}

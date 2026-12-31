// ============================================================================
// Nightflow - Procedural Mesh Renderer
// Bridges ECS mesh buffers to Unity rendering via Graphics.DrawMesh
// This is the CRITICAL missing link for rendering procedural geometry
// ============================================================================

using UnityEngine;
using UnityEngine.Rendering;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Collections;
using System.Collections.Generic;
using Nightflow.Components;
using Nightflow.Buffers;
using Nightflow.Tags;
using Nightflow.Systems;
using Nightflow.Utilities;

namespace Nightflow.Rendering
{
    /// <summary>
    /// Renders procedurally generated meshes from ECS buffers.
    /// Queries entities with ProceduralMeshData and converts their mesh buffers
    /// to Unity Mesh objects for rendering with Graphics.DrawMesh.
    ///
    /// This MonoBehaviour bridges the gap between ECS mesh generation and Unity rendering.
    /// </summary>
    [ExecuteAlways]
    public class ProceduralMeshRenderer : MonoBehaviour
    {
        // Empty slots are filled at start, and so are those whose material is
        // called "..._Generated" (see NeedsMaterial)
        [Header("Materials (those called ..._Generated are made anew at every start)")]
        [SerializeField] private Material roadMaterial;
        [SerializeField] private Material barrierMaterial;
        [SerializeField] private Material laneMarkingMaterial;
        [SerializeField] private Material tunnelMaterial;
        [SerializeField] private Material overpassMaterial;
        [SerializeField] private Material hazardMaterial;
        [SerializeField] private Material vehicleMaterial;
        [SerializeField] private Material lightEmitterMaterial;

        [Header("Rendering Settings")]
        [SerializeField] private int renderLayer = 0;
        [SerializeField] private bool castShadows = false;
        [SerializeField] private bool receiveShadows = false;

        [Header("Debug")]
        [SerializeField] private bool showDebugInfo = false;
        [SerializeField] private bool forceRefreshMeshes = false;

        // Cached Unity meshes. Keyed by the whole Entity (index and version):
        // the road spawns and destroys entities all the time, and a new entity
        // often gets the index of a destroyed one.
        private readonly Dictionary<Entity, CachedMesh> _roadMeshes = new Dictionary<Entity, CachedMesh>();
        private readonly Dictionary<Entity, CachedMesh> _hazardMeshes = new Dictionary<Entity, CachedMesh>();
        private readonly Dictionary<Entity, CachedMesh> _vehicleMeshes = new Dictionary<Entity, CachedMesh>();
        private readonly Dictionary<Entity, CachedMesh> _lightMeshes = new Dictionary<Entity, CachedMesh>();
        private readonly List<Entity> _staleEntities = new List<Entity>();

        // ECS world reference
        private World _world;
        private EntityManager _entityManager;
        private EntityQuery _roadQuery;
        private EntityQuery _hazardQuery;
        private EntityQuery _vehicleQuery;
        private EntityQuery _lightQuery;
        private bool _isInitialized;

        private int _renderedMeshCount;

        // The simulation keeps a vehicle's origin half a meter above the road,
        // while its mesh stands on y = 0
        public const float VehicleRideHeight = 0.5f;
        private static readonly Matrix4x4 VehicleMeshOffset = Matrix4x4.Translate(new Vector3(0f, -VehicleRideHeight, 0f));

        // Where the picture is taken from, and how deep into it there is
        // anything to see (see HazeDepth)
        private Vector3 _viewPosition;
        private Vector3 _viewDirection;
        private float _viewDepth;

        private sealed class CachedMesh
        {
            /// <summary>Null when the entity has nothing to draw.</summary>
            public Mesh Mesh;

            /// <summary>Middle and radius of the ball around the mesh.</summary>
            public Vector3 Centre;
            public float Radius;

            /// <summary>One material per sub-mesh.</summary>
            public Material[] Materials;

            /// <summary>Revision of the vertex data the mesh was built from.</summary>
            public int Revision;

            /// <summary>Last frame the entity existed.</summary>
            public int LastSeenFrame;
        }

        private void Awake()
        {
            CreateDefaultMaterials();
        }

        private void OnEnable()
        {
            TryInitialize();
        }

        private void Update()
        {
            TryInitialize();

            if (!_isInitialized)
                return;

            if (forceRefreshMeshes)
            {
                ClearAllCachedMeshes();
                forceRefreshMeshes = false;
            }

            _renderedMeshCount = 0;
            FindView();

            // Road segments, tunnels and overpasses
            RenderRoadGeometry();

            // Cones, debris, barriers, crashed cars
            RenderHazards();

            // Player, traffic, emergency and ghost vehicles
            RenderVehicles();

            // Streetlights and tunnel lights
            RenderLightFixtures();
        }

        private void TryInitialize()
        {
            if (_isInitialized && _world != null && _world.IsCreated)
                return;

            _isInitialized = false;
            _world = World.DefaultGameObjectInjectionWorld;
            if (_world == null || !_world.IsCreated)
                return;

            _entityManager = _world.EntityManager;

            // A new world hands out the same entity ids again
            ClearAllCachedMeshes();

            // Created once: the world keeps every query until it is disposed
            _roadQuery = _entityManager.CreateEntityQuery(
                ComponentType.ReadOnly<ProceduralMeshData>(),
                ComponentType.ReadOnly<MeshVertex>(),
                ComponentType.ReadOnly<MeshTriangle>());

            _hazardQuery = _entityManager.CreateEntityQuery(
                ComponentType.ReadOnly<HazardTag>(),
                ComponentType.ReadOnly<HazardMeshData>(),
                ComponentType.ReadOnly<WorldTransform>(),
                ComponentType.ReadOnly<MeshVertex>(),
                ComponentType.ReadOnly<MeshTriangle>());

            _vehicleQuery = _entityManager.CreateEntityQuery(
                ComponentType.ReadOnly<VehicleMeshData>(),
                ComponentType.ReadOnly<WorldTransform>(),
                ComponentType.ReadOnly<MeshVertex>(),
                ComponentType.ReadOnly<MeshTriangle>());

            _lightQuery = _entityManager.CreateEntityQuery(
                ComponentType.ReadOnly<LightSourceTag>(),
                ComponentType.ReadOnly<LightFixtureMeshData>(),
                ComponentType.ReadOnly<WorldTransform>(),
                ComponentType.ReadOnly<MeshVertex>(),
                ComponentType.ReadOnly<MeshTriangle>());

            _isInitialized = true;

            if (showDebugInfo)
            {
                Log.System("ProceduralMeshRenderer", "Initialized with ECS world");
            }
        }

        private void ReleaseQueries()
        {
            // A destroyed world has already disposed its queries
            if (_isInitialized && _world != null && _world.IsCreated)
            {
                _roadQuery.Dispose();
                _hazardQuery.Dispose();
                _vehicleQuery.Dispose();
                _lightQuery.Dispose();
            }

            _isInitialized = false;
        }

        private void CreateDefaultMaterials()
        {
            // Road surface: a violet grid on dark asphalt. Its lines are the
            // widest, because the grid is seen at the flattest angle.
            if (NeedsMaterial(roadMaterial, "Road_Generated"))
            {
                roadMaterial = CreateWireframeMaterial("Road_Generated", new WireLook
                {
                    PanelColor = new Color(0.086f, 0.078f, 0.138f),
                    LineThickness = 0.044f,
                    LineBrightness = 1.6f,
                    GlowReach = 0.16f,
                    FadeSize = 0.06f
                });
            }

            // Barriers and light poles: gray metal
            if (NeedsMaterial(barrierMaterial, "Barrier_Generated"))
            {
                barrierMaterial = CreateWireframeMaterial("Barrier_Generated", new WireLook
                {
                    PanelColor = new Color(0.2f, 0.2f, 0.25f),
                    LineThickness = 0.028f,
                    LineBrightness = 3f,
                    GlowReach = 0.09f,
                    FadeSize = 0.06f
                });
            }

            // Lane markings: solid neon bars (vertex colors carry blue/orange per line)
            if (NeedsMaterial(laneMarkingMaterial, "LaneMarking_Generated"))
            {
                laneMarkingMaterial = CreateWireframeMaterial("LaneMarking_Generated", new WireLook
                {
                    PanelColor = Color.black,
                    PanelTint = 0.55f,
                    LineThickness = 0.04f,
                    LineBrightness = 1.7f,
                    GlowReach = 0.08f,
                    FadeSize = 0.06f
                });
            }

            // Tunnel walls and ceiling
            if (NeedsMaterial(tunnelMaterial, "Tunnel_Generated"))
            {
                tunnelMaterial = CreateWireframeMaterial("Tunnel_Generated", new WireLook
                {
                    PanelColor = new Color(0.12f, 0.15f, 0.19f),
                    LineThickness = 0.04f,
                    LineBrightness = 6f,
                    GlowReach = 0.2f,
                    FadeSize = 0.06f
                });
            }

            // Overpass pillars and barriers
            if (NeedsMaterial(overpassMaterial, "Overpass_Generated"))
            {
                overpassMaterial = CreateWireframeMaterial("Overpass_Generated", new WireLook
                {
                    PanelColor = new Color(0.17f, 0.17f, 0.21f),
                    LineThickness = 0.036f,
                    LineBrightness = 5f,
                    GlowReach = 0.14f,
                    FadeSize = 0.06f
                });
            }

            // Hazards: thin lines, they are small, but bright ones, also from afar
            if (NeedsMaterial(hazardMaterial, "Hazard_Generated"))
            {
                hazardMaterial = CreateWireframeMaterial("Hazard_Generated", new WireLook
                {
                    PanelColor = new Color(0.14f, 0.14f, 0.18f),
                    PanelTint = 0.05f,
                    LineThickness = 0.014f,
                    LineBrightness = 2.4f,
                    GlowReach = 0.05f,
                    FadeSize = 0.5f
                });
            }

            // Vehicles: dark bodies, the seats only show through the windows
            // (vertex colors carry cyan for player, magenta for traffic).
            // Their lines are close together: with a wider glow than this, bloom
            // turns each car into a featureless ball.
            if (NeedsMaterial(vehicleMaterial, "Vehicle_Generated"))
            {
                vehicleMaterial = CreateWireframeMaterial("Vehicle_Generated", new WireLook
                {
                    PanelColor = new Color(0.12f, 0.12f, 0.17f),
                    PanelTint = 0.015f,
                    LineThickness = 0.013f,
                    LineBrightness = 1f,
                    GlowReach = 0.04f,
                    FadeSize = 0.12f
                });
            }

            // Light emitters: additive glow quads on streetlights/tunnel
            // lights (vertex colors carry sodium/fluorescent hues)
            if (NeedsMaterial(lightEmitterMaterial, "LightEmitter_Generated"))
            {
                lightEmitterMaterial = CreateEmissiveMaterial(Color.white, 3.0f);
                lightEmitterMaterial.name = "LightEmitter_Generated";
            }
        }

        /// <summary>
        /// How a wireframe material looks. The colors of its lines come from
        /// the mesh.
        /// </summary>
        private struct WireLook
        {
            /// <summary>Color of the panels between the lines, where they face the sky.</summary>
            public Color PanelColor;

            /// <summary>How much of the lines' color the panels take on [0, 1].</summary>
            public float PanelTint;

            /// <summary>Width of a line (m).</summary>
            public float LineThickness;

            /// <summary>Brightness of a line. The brighter, the more bloom around it.</summary>
            public float LineBrightness;

            /// <summary>How far the glow of a line spreads over the panels (m).</summary>
            public float GlowReach;

            /// <summary>
            /// Lines dim where one pixel covers more than this (m). Small for the
            /// grid, which sinks into the haze, large for what the player must see
            /// from afar.
            /// </summary>
            public float FadeSize;
        }

        /// <summary>
        /// Scenes keep the materials made here, so one saved by an older version
        /// of the game would show its old look. Those are made anew, which also
        /// drops changes made to them in the Inspector. A material with any other
        /// name stays.
        /// </summary>
        private static bool NeedsMaterial(Material material, string generatedName)
        {
            return material == null || material.name == generatedName;
        }

        private Material CreateWireframeMaterial(string materialName, in WireLook look)
        {
            // Prefer the neon wireframe shader: glowing outlines on dark panels,
            // HDR output for bloom, and global-fog blending
            Shader neonShader = Shader.Find("Nightflow/NeonWireframe");
            if (neonShader != null)
            {
                Material neonMat = new Material(neonShader) { name = materialName };
                neonMat.SetColor("_WireColor", Color.white);
                neonMat.SetColor("_PanelColor", look.PanelColor);
                neonMat.SetFloat("_PanelTint", look.PanelTint);
                neonMat.SetFloat("_FillAlpha", 1f); // Nothing shines through; a ghost's colors carry their own alpha
                neonMat.SetFloat("_WireThickness", look.LineThickness);
                neonMat.SetFloat("_GlowIntensity", look.LineBrightness);
                neonMat.SetFloat("_GlowFalloff", 1f / look.GlowReach);
                neonMat.SetFloat("_FadeSize", look.FadeSize);
                neonMat.SetFloat("_PulseSpeed", 0.4f);
                neonMat.SetFloat("_PulseAmount", 0.08f);
                return neonMat;
            }

            // Fallback: a stock shader that shows the colors of the mesh (no lines, no glow)
            Shader particleShader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            if (particleShader != null)
                return new Material(particleShader) { name = materialName };

            Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null)
                shader = Shader.Find("Unlit/Color");
            if (shader == null)
                shader = Shader.Find("Standard");

            // Final fallback - should never happen in a properly configured project
            if (shader == null)
            {
                Log.SystemError("ProceduralMeshRenderer", "No suitable shader found for wireframe material. Check that URP or Standard shaders are included in build.");
                // Create a default material that will at least render something
                return new Material(Shader.Find("Hidden/InternalErrorShader"));
            }

            Material mat = new Material(shader) { name = materialName };
            mat.color = look.PanelColor;
            mat.SetColor("_EmissionColor", Color.white * look.LineBrightness);

            // Enable emission if using Standard shader
            if (shader.name.Contains("Standard"))
            {
                mat.EnableKeyword("_EMISSION");
                mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            }

            return mat;
        }

        private Material CreateEmissiveMaterial(Color emissionColor, float intensity)
        {
            // Prefer the neon emitter shader: additive HDR glow with soft
            // radial falloff, feeds bloom, and dims into the global fog
            Shader emitterShader = Shader.Find("Nightflow/NeonEmitter");
            if (emitterShader != null)
            {
                Material emitterMat = new Material(emitterShader);
                emitterMat.SetColor("_EmissionColor", emissionColor);
                emitterMat.SetFloat("_EmissionIntensity", intensity);
                emitterMat.SetFloat("_GlowRadius", 1.2f);
                return emitterMat;
            }

            // Fallback: URP particle shader first (built-in particle shaders
            // render broken under URP), then legacy options
            Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            if (shader == null)
                shader = Shader.Find("Particles/Standard Unlit");
            if (shader == null)
                shader = Shader.Find("Unlit/Color");

            // Final fallback - should never happen in a properly configured project
            if (shader == null)
            {
                Log.SystemError("ProceduralMeshRenderer", "No suitable shader found for emissive material. Check that particle shaders are included in build.");
                return new Material(Shader.Find("Hidden/InternalErrorShader"));
            }

            Material mat = new Material(shader);
            mat.color = emissionColor;

            // Configure for additive blending
            if (mat.HasProperty("_Mode"))
            {
                mat.SetFloat("_Mode", 4); // Additive
            }

            mat.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
            mat.SetInt("_DstBlend", (int)BlendMode.One);
            mat.SetInt("_ZWrite", 0);
            mat.renderQueue = (int)RenderQueue.Transparent;

            return mat;
        }

        /// <summary>
        /// Draws track segments, tunnels, pillars and overpass barriers. Their
        /// vertices are already in world space.
        /// </summary>
        private void RenderRoadGeometry()
        {
            var entities = _roadQuery.ToEntityArray(Allocator.Temp);

            foreach (var entity in entities)
            {
                if (!_entityManager.GetComponentData<ProceduralMeshData>(entity).IsGenerated)
                    continue;

                CachedMesh cached = GetOrBuildMesh(_roadMeshes, entity, 0);
                DrawCachedMesh(cached, Matrix4x4.identity);
            }

            entities.Dispose();
            EvictUnseen(_roadMeshes);
        }

        private void RenderHazards()
        {
            var entities = _hazardQuery.ToEntityArray(Allocator.Temp);

            foreach (var entity in entities)
            {
                if (!_entityManager.GetComponentData<HazardMeshData>(entity).IsGenerated)
                    continue;

                CachedMesh cached = GetOrBuildMesh(_hazardMeshes, entity, 0);
                DrawCachedMesh(cached, GetLocalToWorld(entity));
            }

            entities.Dispose();
            EvictUnseen(_hazardMeshes);
        }

        private void RenderVehicles()
        {
            var entities = _vehicleQuery.ToEntityArray(Allocator.Temp);

            foreach (var entity in entities)
            {
                var meshData = _entityManager.GetComponentData<VehicleMeshData>(entity);
                if (!meshData.IsGenerated)
                    continue;

                // Crash damage bends the vertices, which raises the revision
                CachedMesh cached = GetOrBuildMesh(_vehicleMeshes, entity, meshData.Revision);
                DrawCachedMesh(cached, GetLocalToWorld(entity) * VehicleMeshOffset);
            }

            entities.Dispose();
            EvictUnseen(_vehicleMeshes);
        }

        private void RenderLightFixtures()
        {
            var entities = _lightQuery.ToEntityArray(Allocator.Temp);

            foreach (var entity in entities)
            {
                if (!_entityManager.GetComponentData<LightFixtureMeshData>(entity).IsGenerated)
                    continue;

                CachedMesh cached = GetOrBuildMesh(_lightMeshes, entity, 0);
                DrawCachedMesh(cached, GetLocalToWorld(entity));
            }

            entities.Dispose();
            EvictUnseen(_lightMeshes);
        }

        private void FindView()
        {
            Camera view = Camera.main;
            _viewDepth = float.MaxValue;

            if (view != null && RenderSettings.fog && RenderSettings.fogMode == FogMode.ExponentialSquared)
            {
                _viewPosition = view.transform.position;
                _viewDirection = view.transform.forward;
                _viewDepth = HazeDepth(RenderSettings.fogDensity);
            }
        }

        /// <summary>
        /// Depth (m) from which the haze leaves nothing of a thing: the shaders
        /// fade out what is that far away (the strength of the fog times 50 in
        /// NeonWireframe). The road reaches more than twice as far, so about
        /// half of what is on it need not be drawn.
        /// </summary>
        public static float HazeDepth(float fogDensity)
        {
            return 3.3f / math.max(fogDensity, 1e-4f);
        }

        private Matrix4x4 GetLocalToWorld(Entity entity)
        {
            var transform = _entityManager.GetComponentData<WorldTransform>(entity);
            return Matrix4x4.TRS(transform.Position, transform.Rotation, Vector3.one);
        }

        /// <summary>
        /// Returns the entity's mesh, building it when it is new or when its
        /// vertex data has a different revision.
        /// </summary>
        private CachedMesh GetOrBuildMesh(
            Dictionary<Entity, CachedMesh> cache,
            Entity entity,
            int revision)
        {
            if (!cache.TryGetValue(entity, out CachedMesh cached))
            {
                cached = new CachedMesh();
                cache.Add(entity, cached);
                BuildMesh(cached, entity);
            }
            else if (cached.Revision != revision)
            {
                DestroyMesh(cached);
                BuildMesh(cached, entity);
            }

            cached.Revision = revision;
            cached.LastSeenFrame = Time.frameCount;
            return cached;
        }

        private void BuildMesh(CachedMesh cached, Entity entity)
        {
            var vertices = _entityManager.GetBuffer<MeshVertex>(entity, true);
            var triangles = _entityManager.GetBuffer<MeshTriangle>(entity, true);

            if (vertices.Length == 0 || triangles.Length == 0)
            {
                if (showDebugInfo)
                    Log.SystemWarn("ProceduralMeshRenderer", $"Entity {entity.Index} has empty mesh buffers");
                return;
            }

            NativeArray<SubMeshRange> ranges = default;
            if (_entityManager.HasBuffer<SubMeshRange>(entity))
                ranges = _entityManager.GetBuffer<SubMeshRange>(entity, true).AsNativeArray();

            cached.Mesh = WireframeMeshBuilder.Build(
                $"ProceduralMesh_{entity.Index}",
                vertices.AsNativeArray(),
                triangles.AsNativeArray(),
                ranges);
            cached.Centre = cached.Mesh.bounds.center;
            cached.Radius = cached.Mesh.bounds.extents.magnitude;

            if (ranges.IsCreated && ranges.Length > 0)
            {
                cached.Materials = new Material[ranges.Length];
                for (int s = 0; s < ranges.Length; s++)
                    cached.Materials[s] = GetMaterialForType(ranges[s].MaterialType);
            }
            else
            {
                cached.Materials = new[] { roadMaterial };
            }
        }

        private Material GetMaterialForType(int materialType)
        {
            return materialType switch
            {
                0 => roadMaterial,      // Road surface
                1 => barrierMaterial,   // Barriers
                2 => laneMarkingMaterial, // Lane markings
                3 => tunnelMaterial,    // Tunnel walls
                4 => overpassMaterial,  // Overpass
                5 => hazardMaterial,    // Hazards
                6 => vehicleMaterial,   // Vehicle body
                7 => lightEmitterMaterial, // Vehicle lamps
                8 => vehicleMaterial,   // Emergency vehicle body
                9 => barrierMaterial,   // Light structure (poles/arms)
                10 => lightEmitterMaterial, // Light emitter (glowing head)
                _ => roadMaterial
            };
        }

        private void DrawCachedMesh(CachedMesh cached, Matrix4x4 matrix)
        {
            if (cached.Mesh == null || cached.Mesh.vertexCount == 0)
                return;

            float depth = Vector3.Dot(matrix.MultiplyPoint3x4(cached.Centre) - _viewPosition, _viewDirection);
            if (depth - cached.Radius > _viewDepth)
                return;

            for (int s = 0; s < cached.Materials.Length; s++)
            {
                Graphics.DrawMesh(
                    cached.Mesh,
                    matrix,
                    cached.Materials[s],
                    renderLayer,
                    null,
                    s,
                    null,
                    castShadows ? ShadowCastingMode.On : ShadowCastingMode.Off,
                    receiveShadows
                );
            }

            _renderedMeshCount++;
        }

        /// <summary>
        /// Frees meshes whose entity was not drawn this frame. The road is
        /// endless, so keeping them would fill the browser's memory.
        /// </summary>
        private void EvictUnseen(Dictionary<Entity, CachedMesh> cache)
        {
            _staleEntities.Clear();
            foreach (var pair in cache)
            {
                if (pair.Value.LastSeenFrame != Time.frameCount)
                    _staleEntities.Add(pair.Key);
            }

            foreach (Entity entity in _staleEntities)
            {
                DestroyMesh(cache[entity]);
                cache.Remove(entity);
            }
        }

        private static void DestroyMesh(CachedMesh cached)
        {
            if (cached.Mesh == null)
                return;

            if (Application.isPlaying)
                Destroy(cached.Mesh);
            else
                DestroyImmediate(cached.Mesh);

            cached.Mesh = null;
        }

        private void ClearAllCachedMeshes()
        {
            ClearCache(_roadMeshes);
            ClearCache(_hazardMeshes);
            ClearCache(_vehicleMeshes);
            ClearCache(_lightMeshes);

            if (showDebugInfo)
            {
                Log.System("ProceduralMeshRenderer", "Cleared all cached meshes");
            }
        }

        private static void ClearCache(Dictionary<Entity, CachedMesh> cache)
        {
            foreach (var pair in cache)
                DestroyMesh(pair.Value);

            cache.Clear();
        }

        private void OnDisable()
        {
            ClearAllCachedMeshes();
            ReleaseQueries();
        }

        private void OnGUI()
        {
            if (!showDebugInfo)
                return;

            GUILayout.BeginArea(new Rect(10, 10, 300, 170));
            GUILayout.Label($"ProceduralMeshRenderer");
            GUILayout.Label($"  Initialized: {_isInitialized}");
            GUILayout.Label($"  Road meshes cached: {_roadMeshes.Count}");
            GUILayout.Label($"  Hazard meshes cached: {_hazardMeshes.Count}");
            GUILayout.Label($"  Vehicle meshes cached: {_vehicleMeshes.Count}");
            GUILayout.Label($"  Light meshes cached: {_lightMeshes.Count}");
            GUILayout.Label($"  Last frame rendered: {_renderedMeshCount}");
            GUILayout.EndArea();
        }
    }
}

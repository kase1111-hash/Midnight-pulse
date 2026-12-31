// ============================================================================
// Nightflow - Procedural Vehicle Mesh Generation System
// Generates wireframe vehicles with headlights and taillights
// ============================================================================

using Unity.Entities;
using Unity.Burst;
using Unity.Mathematics;
using Unity.Collections;
using Nightflow.Components;
using Nightflow.Buffers;
using Nightflow.Tags;
using Nightflow.Utilities;

namespace Nightflow.Systems
{
    /// <summary>
    /// Component for vehicle mesh generation state.
    /// </summary>
    public struct VehicleMeshData : IComponentData
    {
        /// <summary>Whether mesh has been generated.</summary>
        public bool IsGenerated;

        /// <summary>Vehicle body style: 0=sedan, 1=SUV, 2=truck, 3=police, 4=ambulance, 5=fire engine.</summary>
        public int BodyStyle;

        /// <summary>Base wireframe color.</summary>
        public float4 WireframeColor;

        /// <summary>Glow intensity multiplier.</summary>
        public float GlowIntensity;

        /// <summary>Front dent depth in the current mesh [0, 1] (for change detection).</summary>
        public float LastFrontDamage;

        /// <summary>Rear dent depth in the current mesh.</summary>
        public float LastRearDamage;

        /// <summary>Left dent depth in the current mesh.</summary>
        public float LastLeftDamage;

        /// <summary>Right dent depth in the current mesh.</summary>
        public float LastRightDamage;

        /// <summary>World time of the last damage rebuild (limits how often the mesh is uploaded).</summary>
        public float LastRebuildTime;

        /// <summary>Vehicle length for damage zone calculation.</summary>
        public float VehicleLength;

        /// <summary>Vehicle width for damage zone calculation.</summary>
        public float VehicleWidth;

        /// <summary>
        /// Increases whenever the vertex buffer changes. The renderer rebuilds
        /// its cached mesh when this differs from the revision it was built from.
        /// </summary>
        public int Revision;
    }

    /// <summary>
    /// Generates procedural wireframe vehicle meshes: a body with outlined windows
    /// and doors, an interior behind the windows, and glowing lights. The shapes are
    /// in SedanModel, SuvModel, TruckModel, PoliceModel, AmbulanceModel and FireEngineModel.
    /// </summary>
    [BurstCompile]
    [UpdateInGroup(typeof(PresentationSystemGroup))]
    [UpdateAfter(typeof(ProceduralHazardMeshSystem))]
    public partial struct ProceduralVehicleMeshSystem : ISystem
    {
        // =====================================================================
        // Vehicle Color Palette
        // =====================================================================

        // Player: Neon Cyan
        private static readonly float4 PlayerColor = new float4(0f, 1f, 1f, 1f);              // #00FFFF

        // Traffic: Neon Magenta
        private static readonly float4 TrafficColor = new float4(1f, 0f, 1f, 1f);             // #FF00FF

        // Emergency vehicles. Their light bars have colors of their own (EmergencyParts).
        private static readonly float4 PoliceColor = new float4(0f, 0.4f, 1f, 1f);            // #0066FF
        private static readonly float4 AmbulanceColor = new float4(1f, 1f, 1f, 1f);
        private static readonly float4 FireEngineColor = new float4(1f, 0.12f, 0.06f, 1f);

        // Ghost: Dim cyan with transparency
        private static readonly float4 GhostColor = new float4(0f, 0.8f, 0.8f, 0.5f);

        // What is seen through the windows, the same in every vehicle and in a crashed car
        internal static readonly float3 InteriorColor = new float3(0.64f, 0.52f, 0.8f);

        // Lights
        private static readonly float4 HeadlightColor = new float4(1f, 1f, 0.95f, 1f);        // Warm white
        private static readonly float4 TaillightColor = new float4(1.5f, 0f, 0f, 1f);         // Red

        // =====================================================================
        // Body Styles (see VehicleMeshData.BodyStyle)
        // =====================================================================

        // Internal: ProceduralMeshInitSystem gives the player and emergency vehicles theirs
        internal const int SedanStyle = 0;
        private const int SUVStyle = 1;
        private const int TruckStyle = 2;
        internal const int PoliceStyle = 3;
        internal const int AmbulanceStyle = 4;
        internal const int FireEngineStyle = 5;

        [BurstCompile]
        public void OnCreate(ref SystemState state)
        {
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            // Player vehicles
            foreach (var (meshData, entity) in
                SystemAPI.Query<RefRW<VehicleMeshData>>()
                    .WithAll<PlayerVehicleTag>()
                    .WithEntityAccess())
            {
                if (!meshData.ValueRO.IsGenerated)
                {
                    var vertices = SystemAPI.GetBuffer<MeshVertex>(entity);
                    var triangles = SystemAPI.GetBuffer<MeshTriangle>(entity);
                    var subMeshes = SystemAPI.GetBuffer<SubMeshRange>(entity);

                    // Always the sedan, as the init system asks for
                    InitializeMesh(ref meshData.ValueRW, vertices, triangles, subMeshes,
                                   SedanStyle, PlayerColor, 1.5f);
                }
            }

            // Traffic vehicles
            foreach (var (meshData, trafficAI, entity) in
                SystemAPI.Query<RefRW<VehicleMeshData>, RefRO<TrafficAI>>()
                    .WithAll<TrafficVehicleTag>()
                    .WithEntityAccess())
            {
                if (!meshData.ValueRO.IsGenerated)
                {
                    var vertices = SystemAPI.GetBuffer<MeshVertex>(entity);
                    var triangles = SystemAPI.GetBuffer<MeshTriangle>(entity);
                    var subMeshes = SystemAPI.GetBuffer<SubMeshRange>(entity);

                    // Sedan, SUV or truck, as picked at spawn
                    InitializeMesh(ref meshData.ValueRW, vertices, triangles, subMeshes,
                                   meshData.ValueRO.BodyStyle, TrafficColor, 1.0f);
                }
            }

            // Emergency vehicles
            foreach (var (meshData, emergencyAI, entity) in
                SystemAPI.Query<RefRW<VehicleMeshData>, RefRO<EmergencyAI>>()
                    .WithAll<EmergencyVehicleTag>()
                    .WithEntityAccess())
            {
                if (!meshData.ValueRO.IsGenerated)
                {
                    var vertices = SystemAPI.GetBuffer<MeshVertex>(entity);
                    var triangles = SystemAPI.GetBuffer<MeshTriangle>(entity);
                    var subMeshes = SystemAPI.GetBuffer<SubMeshRange>(entity);

                    // As picked by its siren (ProceduralMeshInitSystem). The traffic styles
                    // have no light bar.
                    int bodyStyle = math.max(meshData.ValueRO.BodyStyle, PoliceStyle);
                    float4 color = bodyStyle == AmbulanceStyle ? AmbulanceColor
                        : bodyStyle == FireEngineStyle ? FireEngineColor
                        : PoliceColor;
                    InitializeMesh(ref meshData.ValueRW, vertices, triangles, subMeshes,
                                   bodyStyle, color, 1.2f);
                }
            }

            // Ghost vehicles
            foreach (var (meshData, entity) in
                SystemAPI.Query<RefRW<VehicleMeshData>>()
                    .WithAll<GhostVehicleTag>()
                    .WithEntityAccess())
            {
                if (!meshData.ValueRO.IsGenerated)
                {
                    var vertices = SystemAPI.GetBuffer<MeshVertex>(entity);
                    var triangles = SystemAPI.GetBuffer<MeshTriangle>(entity);
                    var subMeshes = SystemAPI.GetBuffer<SubMeshRange>(entity);

                    InitializeMesh(ref meshData.ValueRW, vertices, triangles, subMeshes,
                                   SedanStyle, GhostColor, 0.6f, generateLights: false);
                }
            }
        }

        /// <summary>
        /// Records the vehicle's look and generates its first, undamaged mesh.
        /// </summary>
        private static void InitializeMesh(
            ref VehicleMeshData meshData,
            DynamicBuffer<MeshVertex> vertices,
            DynamicBuffer<MeshTriangle> triangles,
            DynamicBuffer<SubMeshRange> subMeshes,
            int bodyStyle,
            float4 color,
            float glowIntensity,
            bool generateLights = true)
        {
            meshData.BodyStyle = bodyStyle;
            meshData.WireframeColor = color;
            meshData.GlowIntensity = glowIntensity;
            GetVehicleSize(bodyStyle, out meshData.VehicleLength, out meshData.VehicleWidth);

            GenerateUndamagedMesh(meshData, vertices, triangles, subMeshes, generateLights);

            // The new mesh has no dents, so any damage must be applied again
            meshData.LastFrontDamage = 0f;
            meshData.LastRearDamage = 0f;
            meshData.LastLeftDamage = 0f;
            meshData.LastRightDamage = 0f;

            meshData.IsGenerated = true;
            meshData.Revision++;
        }

        /// <summary>
        /// Replaces the buffers with the undamaged shape of an initialized vehicle.
        /// VehicleDamageVisualsSystem dents this shape instead of the current one,
        /// so dents never pile up and a repaired car gets its exact shape back.
        /// The caller must raise VehicleMeshData.Revision.
        /// </summary>
        public static void GenerateUndamagedMesh(
            in VehicleMeshData meshData,
            DynamicBuffer<MeshVertex> vertices,
            DynamicBuffer<MeshTriangle> triangles,
            DynamicBuffer<SubMeshRange> subMeshes,
            bool generateLights = true)
        {
            vertices.Clear();
            triangles.Clear();
            subMeshes.Clear();

            int style = meshData.BodyStyle;
            float4 color = new float4(meshData.WireframeColor.xyz * meshData.GlowIntensity, meshData.WireframeColor.w);
            var model = new WireModel(vertices, triangles, color);

            // The interior is part of the same draw call but comes after the body,
            // which hides it wherever it is not behind a window
            AddBody(ref model, style);
            model.Color = new float4(InteriorColor, color.w);
            AddInterior(ref model, style);

            subMeshes.Add(new SubMeshRange
            {
                StartIndex = 0,
                IndexCount = model.IndexCount,
                MaterialType = style >= PoliceStyle ? 8 : 6 // Emergency vehicle, vehicle body
            });

            if (!generateLights)
                return;

            int lampsStart = model.IndexCount;
            AddLamps(ref model, style);

            subMeshes.Add(new SubMeshRange
            {
                StartIndex = lampsStart,
                IndexCount = model.IndexCount - lampsStart,
                MaterialType = 7 // Vehicle lights
            });
        }

        private static void AddBody(ref WireModel model, int style)
        {
            switch (style)
            {
                case SUVStyle: SuvModel.AddBody(ref model); break;
                case TruckStyle: TruckModel.AddBody(ref model); break;
                case PoliceStyle: PoliceModel.AddBody(ref model); break;
                case AmbulanceStyle: AmbulanceModel.AddBody(ref model); break;
                case FireEngineStyle: FireEngineModel.AddBody(ref model); break;
                default: SedanModel.AddBody(ref model); break;
            }
        }

        private static void AddInterior(ref WireModel model, int style)
        {
            switch (style)
            {
                case SUVStyle: SuvModel.AddInterior(ref model); break;
                case TruckStyle: TruckModel.AddInterior(ref model); break;
                case PoliceStyle: PoliceModel.AddInterior(ref model); break;
                case AmbulanceStyle: AmbulanceModel.AddInterior(ref model); break;
                case FireEngineStyle: FireEngineModel.AddInterior(ref model); break;
                default: SedanModel.AddInterior(ref model); break;
            }
        }

        private static void AddLamps(ref WireModel model, int style)
        {
            switch (style)
            {
                case SUVStyle: SuvModel.AddLamps(ref model, HeadlightColor, TaillightColor); break;
                case TruckStyle: TruckModel.AddLamps(ref model, HeadlightColor, TaillightColor); break;
                case PoliceStyle: PoliceModel.AddLamps(ref model, HeadlightColor, TaillightColor); break;
                case AmbulanceStyle: AmbulanceModel.AddLamps(ref model, HeadlightColor, TaillightColor); break;
                case FireEngineStyle: FireEngineModel.AddLamps(ref model, HeadlightColor, TaillightColor); break;
                default: SedanModel.AddLamps(ref model, HeadlightColor, TaillightColor); break;
            }
        }

        // Where the damage zones are. The mirrors stick out further.
        private static void GetVehicleSize(int style, out float length, out float width)
        {
            switch (style)
            {
                case SUVStyle:
                    length = 4.8f;
                    width = 2.0f;
                    break;
                case TruckStyle:
                case AmbulanceStyle:
                case FireEngineStyle:
                    length = 5.5f;
                    width = 2.1f;
                    break;
                default: // Sedan, police
                    length = 4.5f;
                    width = 1.8f;
                    break;
            }
        }
    }
}

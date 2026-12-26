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

namespace Nightflow.Systems
{
    /// <summary>
    /// Component for vehicle mesh generation state.
    /// </summary>
    public struct VehicleMeshData : IComponentData
    {
        /// <summary>Whether mesh has been generated.</summary>
        public bool IsGenerated;

        /// <summary>Vehicle body style: 0=sedan, 1=SUV, 2=truck, 3=police, 4=ambulance.</summary>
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
    /// Generates procedural wireframe vehicle meshes with lights.
    /// All vehicles rendered as neon wireframe with glowing headlights/taillights.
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

        // Emergency Police: Red/Blue alternating
        private static readonly float4 PoliceRed = new float4(1f, 0f, 0f, 1f);                // #FF0000
        private static readonly float4 PoliceBlue = new float4(0f, 0.4f, 1f, 1f);             // #0066FF

        // Emergency Ambulance: Red/White
        private static readonly float4 AmbulanceRed = new float4(1f, 0.2f, 0.2f, 1f);
        private static readonly float4 AmbulanceWhite = new float4(1f, 1f, 1f, 0.9f);

        // Ghost: Dim cyan with transparency
        private static readonly float4 GhostColor = new float4(0f, 0.8f, 0.8f, 0.5f);

        // Lights
        private static readonly float4 HeadlightColor = new float4(1f, 1f, 0.95f, 1f);        // Warm white
        private static readonly float4 TaillightColor = new float4(1f, 0f, 0f, 1f);           // Red
        private static readonly float4 BrakeLightColor = new float4(1f, 0.1f, 0.1f, 1f);      // Bright red

        // =====================================================================
        // Body Styles (see VehicleMeshData.BodyStyle)
        // =====================================================================

        // Internal: ProceduralMeshInitSystem gives the player and emergency vehicles theirs
        internal const int SedanStyle = 0;
        private const int SUVStyle = 1;
        private const int TruckStyle = 2;
        internal const int PoliceStyle = 3;
        private const int AmbulanceStyle = 4;

        // =====================================================================
        // Vehicle Dimensions (meters)
        // =====================================================================

        // Sedan (default traffic/player)
        private const float SedanLength = 4.5f;
        private const float SedanWidth = 1.8f;
        private const float SedanHeight = 1.4f;
        private const float SedanHoodHeight = 0.9f;
        private const float SedanRoofStart = 1.2f;      // Distance from front where roof starts
        private const float SedanRoofEnd = 3.5f;        // Distance from front where roof ends

        // SUV (traffic variant)
        private const float SUVLength = 4.8f;
        private const float SUVWidth = 2.0f;
        private const float SUVHeight = 1.8f;

        // Truck/Van (traffic variant)
        private const float TruckLength = 5.5f;
        private const float TruckWidth = 2.1f;
        private const float TruckHeight = 2.2f;

        // Light dimensions
        private const float HeadlightRadius = 0.12f;
        private const float TaillightWidth = 0.2f;
        private const float TaillightHeight = 0.08f;
        private const float LightProudness = 0.02f;     // Lights sit this far outside the body, or it hides them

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

                    // Police unless spawned as an ambulance: the traffic styles have no light bar
                    int bodyStyle = meshData.ValueRO.BodyStyle == AmbulanceStyle ? AmbulanceStyle : PoliceStyle;
                    float4 color = bodyStyle == PoliceStyle ? PoliceBlue : AmbulanceRed;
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
            GetVehicleDimensions(bodyStyle, out meshData.VehicleLength, out meshData.VehicleWidth,
                                 out _, out _, out _, out _);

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
        internal static void GenerateUndamagedMesh(
            in VehicleMeshData meshData,
            DynamicBuffer<MeshVertex> vertices,
            DynamicBuffer<MeshTriangle> triangles,
            DynamicBuffer<SubMeshRange> subMeshes,
            bool generateLights = true)
        {
            vertices.Clear();
            triangles.Clear();
            subMeshes.Clear();

            if (meshData.BodyStyle == PoliceStyle || meshData.BodyStyle == AmbulanceStyle)
            {
                GenerateEmergencyVehicleMesh(vertices, triangles, subMeshes,
                                             meshData.BodyStyle, meshData.GlowIntensity);
            }
            else
            {
                GenerateVehicleMesh(vertices, triangles, subMeshes, meshData.WireframeColor,
                                    meshData.BodyStyle, meshData.GlowIntensity, generateLights);
            }
        }

        /// <summary>
        /// Generates a wireframe vehicle mesh with headlights and taillights.
        /// </summary>
        private static void GenerateVehicleMesh(
            DynamicBuffer<MeshVertex> vertices,
            DynamicBuffer<MeshTriangle> triangles,
            DynamicBuffer<SubMeshRange> subMeshes,
            float4 bodyColor,
            int bodyStyle,
            float glowIntensity,
            bool generateLights)
        {
            // Get dimensions based on body style
            float length, width, height, hoodHeight, roofStart, roofEnd;
            GetVehicleDimensions(bodyStyle, out length, out width, out height,
                                 out hoodHeight, out roofStart, out roofEnd);

            int bodyStartIndex = 0;

            // Generate body wireframe
            GenerateBodyGeometry(vertices, triangles, bodyColor, glowIntensity,
                                length, width, height, hoodHeight, roofStart, roofEnd);

            int bodyEndIndex = triangles.Length;

            // Add body sub-mesh
            subMeshes.Add(new SubMeshRange
            {
                StartIndex = bodyStartIndex,
                IndexCount = bodyEndIndex - bodyStartIndex,
                MaterialType = 6 // Vehicle body
            });

            if (generateLights)
            {
                int lightsStartIndex = triangles.Length;

                // Generate headlights (front)
                GenerateHeadlights(vertices, triangles, length, width, hoodHeight);

                // Generate taillights (rear)
                GenerateTaillights(vertices, triangles, length, width, hoodHeight);

                int lightsEndIndex = triangles.Length;

                // Add lights sub-mesh
                subMeshes.Add(new SubMeshRange
                {
                    StartIndex = lightsStartIndex,
                    IndexCount = lightsEndIndex - lightsStartIndex,
                    MaterialType = 7 // Vehicle lights
                });
            }
        }

        /// <summary>
        /// Generates an emergency vehicle with light bar.
        /// </summary>
        private static void GenerateEmergencyVehicleMesh(
            DynamicBuffer<MeshVertex> vertices,
            DynamicBuffer<MeshTriangle> triangles,
            DynamicBuffer<SubMeshRange> subMeshes,
            int bodyStyle,
            float glowIntensity)
        {
            float4 primaryColor = bodyStyle == PoliceStyle ? PoliceBlue : AmbulanceWhite;
            float4 secondaryColor = bodyStyle == PoliceStyle ? PoliceRed : AmbulanceRed;

            float length, width, height, hoodHeight, roofStart, roofEnd;
            GetVehicleDimensions(bodyStyle, out length, out width, out height,
                                 out hoodHeight, out roofStart, out roofEnd);

            // Generate body with alternating colors for emergency look
            GenerateEmergencyBodyGeometry(vertices, triangles, primaryColor, secondaryColor,
                                         glowIntensity, length, width, height, hoodHeight, roofStart, roofEnd);

            // Generate light bar on roof: its housing ends the body, its lamps start the lights
            GenerateLightBar(vertices, triangles, length, width, height, roofStart, roofEnd,
                            primaryColor, secondaryColor, out int lightsStartIndex);

            // Generate headlights and taillights
            GenerateHeadlights(vertices, triangles, length, width, hoodHeight);
            GenerateTaillights(vertices, triangles, length, width, hoodHeight);

            // Add body sub-mesh
            subMeshes.Add(new SubMeshRange
            {
                StartIndex = 0,
                IndexCount = lightsStartIndex,
                MaterialType = 8 // Emergency vehicle
            });

            // Add lights sub-mesh: the renderer draws this type glowing
            subMeshes.Add(new SubMeshRange
            {
                StartIndex = lightsStartIndex,
                IndexCount = triangles.Length - lightsStartIndex,
                MaterialType = 7 // Vehicle lights
            });
        }

        private static void GetVehicleDimensions(int bodyStyle,
            out float length, out float width, out float height,
            out float hoodHeight, out float roofStart, out float roofEnd)
        {
            switch (bodyStyle)
            {
                case SUVStyle:
                    length = SUVLength;
                    width = SUVWidth;
                    height = SUVHeight;
                    hoodHeight = 1.1f;
                    roofStart = 1.0f;
                    roofEnd = 4.0f;
                    break;
                case TruckStyle:
                case AmbulanceStyle: // Built on the van
                    length = TruckLength;
                    width = TruckWidth;
                    height = TruckHeight;
                    hoodHeight = 1.0f;
                    roofStart = 0.8f;
                    roofEnd = 5.0f;
                    break;
                default: // Sedan, police
                    length = SedanLength;
                    width = SedanWidth;
                    height = SedanHeight;
                    hoodHeight = SedanHoodHeight;
                    roofStart = SedanRoofStart;
                    roofEnd = SedanRoofEnd;
                    break;
            }
        }

        /// <summary>
        /// Generates the main vehicle body wireframe.
        /// Shape: Low hood in front, cabin in middle, trunk in back.
        /// </summary>
        private static void GenerateBodyGeometry(
            DynamicBuffer<MeshVertex> vertices,
            DynamicBuffer<MeshTriangle> triangles,
            float4 color,
            float glowIntensity,
            float length, float width, float height,
            float hoodHeight, float roofStart, float roofEnd)
        {
            float hw = width * 0.5f;
            float hl = length * 0.5f;

            // Adjust color intensity
            float4 wireColor = color * glowIntensity;
            wireColor.w = color.w;

            // Vehicle is centered at origin, front is +Z, rear is -Z
            // Cross-section points (viewed from front):
            //
            //     4-------5     <- roof
            //    /         \
            //   3           6   <- window corners
            //   |           |
            //   2-----------7   <- body sides
            //   |           |
            //   1-----------8   <- wheel wells
            //   |           |
            //   0-----------9   <- ground level

            // We'll define 5 cross-sections along the length:
            // 0: Front bumper
            // 1: Hood/windshield base
            // 2: Roof front
            // 3: Roof back
            // 4: Rear bumper

            // Fixed lists instead of managed arrays: this runs inside Burst
            var zPositions = new FixedList32Bytes<float>();
            zPositions.Add(hl);                          // Front
            zPositions.Add(hl - roofStart * 0.3f);       // Hood end
            zPositions.Add(hl - roofStart);              // Windshield top
            zPositions.Add(-hl + (length - roofEnd));    // Rear window top
            zPositions.Add(-hl);                         // Rear

            var heights = new FixedList32Bytes<float>();
            heights.Add(hoodHeight * 0.7f);              // Front (bumper height)
            heights.Add(hoodHeight);                     // Hood
            heights.Add(height);                         // Roof front
            heights.Add(height);                         // Roof back
            heights.Add(hoodHeight * 0.9f);              // Rear (trunk height)

            // Generate cross-sections
            int vertsPerSection = 8; // Simplified octagonal cross-section
            int numSections = 5;

            for (int s = 0; s < numSections; s++)
            {
                float z = zPositions[s];
                float h = heights[s];
                float bodyWidth = hw;

                // Taper slightly at front and rear
                if (s == 0 || s == numSections - 1)
                    bodyWidth *= 0.95f;

                // Generate 8 vertices for this cross-section
                // Bottom left corner and go clockwise (seen from the front, over the roof).
                // The two bottom corners lean down so the underside has outward normals too.
                float groundY = 0.15f; // Slight ground clearance
                float wheelWellY = 0.4f;

                vertices.Add(new MeshVertex { Position = new float3(-bodyWidth, groundY, z), Normal = new float3(-1, -0.3f, 0), UV = new float2(0, s / 4f), Color = wireColor });
                vertices.Add(new MeshVertex { Position = new float3(-bodyWidth, wheelWellY, z), Normal = new float3(-1, 0, 0), UV = new float2(0.15f, s / 4f), Color = wireColor });
                vertices.Add(new MeshVertex { Position = new float3(-bodyWidth, h * 0.7f, z), Normal = new float3(-1, 0.3f, 0), UV = new float2(0.3f, s / 4f), Color = wireColor });
                vertices.Add(new MeshVertex { Position = new float3(-bodyWidth * 0.9f, h, z), Normal = new float3(-0.3f, 1, 0), UV = new float2(0.5f, s / 4f), Color = wireColor });
                vertices.Add(new MeshVertex { Position = new float3(bodyWidth * 0.9f, h, z), Normal = new float3(0.3f, 1, 0), UV = new float2(0.5f, s / 4f), Color = wireColor });
                vertices.Add(new MeshVertex { Position = new float3(bodyWidth, h * 0.7f, z), Normal = new float3(1, 0.3f, 0), UV = new float2(0.7f, s / 4f), Color = wireColor });
                vertices.Add(new MeshVertex { Position = new float3(bodyWidth, wheelWellY, z), Normal = new float3(1, 0, 0), UV = new float2(0.85f, s / 4f), Color = wireColor });
                vertices.Add(new MeshVertex { Position = new float3(bodyWidth, groundY, z), Normal = new float3(1, -0.3f, 0), UV = new float2(1, s / 4f), Color = wireColor });
            }

            // Generate triangles connecting sections
            for (int s = 0; s < numSections - 1; s++)
            {
                int sectionStart = s * vertsPerSection;
                int nextSectionStart = (s + 1) * vertsPerSection;

                for (int v = 0; v < vertsPerSection; v++)
                {
                    int nextV = (v + 1) % vertsPerSection;

                    int bl = sectionStart + v;
                    int br = sectionStart + nextV;
                    int tl = nextSectionStart + v;
                    int tr = nextSectionStart + nextV;

                    // Two triangles per quad, clockwise from outside: the shader culls back faces
                    triangles.Add(new MeshTriangle { Index = bl });
                    triangles.Add(new MeshTriangle { Index = tr });
                    triangles.Add(new MeshTriangle { Index = tl });

                    triangles.Add(new MeshTriangle { Index = bl });
                    triangles.Add(new MeshTriangle { Index = br });
                    triangles.Add(new MeshTriangle { Index = tr });
                }
            }

            // Cap front and back with simple triangles
            // Front cap
            int frontCenter = vertices.Length;
            float frontZ = zPositions[0];
            vertices.Add(new MeshVertex { Position = new float3(0, heights[0] * 0.5f, frontZ), Normal = new float3(0, 0, 1), UV = new float2(0.5f, 0), Color = wireColor });

            for (int v = 0; v < vertsPerSection; v++)
            {
                int nextV = (v + 1) % vertsPerSection;
                triangles.Add(new MeshTriangle { Index = frontCenter });
                triangles.Add(new MeshTriangle { Index = nextV });
                triangles.Add(new MeshTriangle { Index = v });
            }

            // Rear cap
            int rearCenter = vertices.Length;
            int rearSectionStart = (numSections - 1) * vertsPerSection;
            float rearZ = zPositions[numSections - 1];
            vertices.Add(new MeshVertex { Position = new float3(0, heights[numSections - 1] * 0.5f, rearZ), Normal = new float3(0, 0, -1), UV = new float2(0.5f, 1), Color = wireColor });

            for (int v = 0; v < vertsPerSection; v++)
            {
                int nextV = (v + 1) % vertsPerSection;
                triangles.Add(new MeshTriangle { Index = rearCenter });
                triangles.Add(new MeshTriangle { Index = rearSectionStart + v });
                triangles.Add(new MeshTriangle { Index = rearSectionStart + nextV });
            }
        }

        /// <summary>
        /// Generates emergency vehicle body with alternating color stripes.
        /// </summary>
        private static void GenerateEmergencyBodyGeometry(
            DynamicBuffer<MeshVertex> vertices,
            DynamicBuffer<MeshTriangle> triangles,
            float4 primaryColor,
            float4 secondaryColor,
            float glowIntensity,
            float length, float width, float height,
            float hoodHeight, float roofStart, float roofEnd)
        {
            // Similar to regular body but with alternating colors
            // For simplicity, we use the primary color for main body
            GenerateBodyGeometry(vertices, triangles, primaryColor, glowIntensity,
                               length, width, height, hoodHeight, roofStart, roofEnd);
        }

        /// <summary>
        /// Generates headlight geometry (circular/rectangular glowing elements).
        /// </summary>
        private static void GenerateHeadlights(
            DynamicBuffer<MeshVertex> vertices,
            DynamicBuffer<MeshTriangle> triangles,
            float length, float width, float hoodHeight)
        {
            float hw = width * 0.5f;
            float hl = length * 0.5f;
            float frontZ = hl + LightProudness;
            float headY = hoodHeight * 0.5f; // Clear of the bumper's top edge at 0.7 of the hood height

            // Left headlight
            GenerateCircularLight(vertices, triangles,
                new float3(-hw * 0.7f, headY, frontZ),
                HeadlightRadius, HeadlightColor, new float3(0, 0, 1));

            // Right headlight
            GenerateCircularLight(vertices, triangles,
                new float3(hw * 0.7f, headY, frontZ),
                HeadlightRadius, HeadlightColor, new float3(0, 0, 1));
        }

        /// <summary>
        /// Generates taillight geometry (rectangular glowing elements).
        /// </summary>
        private static void GenerateTaillights(
            DynamicBuffer<MeshVertex> vertices,
            DynamicBuffer<MeshTriangle> triangles,
            float length, float width, float hoodHeight)
        {
            float hw = width * 0.5f;
            float hl = length * 0.5f;
            float rearZ = -hl - LightProudness;

            float tailY = hoodHeight * 0.5f;

            // Left taillight (rectangular)
            GenerateRectangularLight(vertices, triangles,
                new float3(-hw * 0.8f, tailY, rearZ),
                TaillightWidth, TaillightHeight, TaillightColor, new float3(0, 0, -1));

            // Right taillight
            GenerateRectangularLight(vertices, triangles,
                new float3(hw * 0.8f, tailY, rearZ),
                TaillightWidth, TaillightHeight, TaillightColor, new float3(0, 0, -1));
        }

        /// <summary>
        /// Generates emergency light bar on roof: the housing, then from
        /// lampsStartIndex on its lamps, so they can get their own sub-mesh.
        /// </summary>
        private static void GenerateLightBar(
            DynamicBuffer<MeshVertex> vertices,
            DynamicBuffer<MeshTriangle> triangles,
            float length, float width, float height,
            float roofStart, float roofEnd,
            float4 color1, float4 color2,
            out int lampsStartIndex)
        {
            float barLength = 0.8f;
            float barWidth = width * 0.6f;
            float barHeight = 0.15f;
            float barY = height + 0.02f;
            float barZ = (roofStart + roofEnd) * 0.25f - length * 0.5f + length * 0.3f;

            // Light bar base
            float4 barColor = new float4(0.2f, 0.2f, 0.2f, 1f);
            GenerateBox(vertices, triangles,
                new float3(0, barY + barHeight * 0.5f, barZ),
                new float3(barWidth * 0.5f, barHeight * 0.5f, barLength * 0.5f),
                barColor);

            lampsStartIndex = triangles.Length;
            float lampY = barY + barHeight + LightProudness;

            // Left light (color1)
            GenerateCircularLight(vertices, triangles,
                new float3(-barWidth * 0.25f, lampY, barZ),
                0.08f, color1 * 1.5f, new float3(0, 1, 0));

            // Right light (color2)
            GenerateCircularLight(vertices, triangles,
                new float3(barWidth * 0.25f, lampY, barZ),
                0.08f, color2 * 1.5f, new float3(0, 1, 0));
        }

        /// <summary>
        /// Helper: Generate a circular light (6-sided polygon).
        /// </summary>
        private static void GenerateCircularLight(
            DynamicBuffer<MeshVertex> vertices,
            DynamicBuffer<MeshTriangle> triangles,
            float3 center, float radius, float4 color, float3 normal)
        {
            int segments = 6;
            int centerIndex = vertices.Length;

            // Center vertex
            vertices.Add(new MeshVertex
            {
                Position = center,
                Normal = normal,
                UV = new float2(0.5f, 0.5f),
                Color = color * 2f // Extra bright for glow
            });

            // Outer vertices
            for (int i = 0; i < segments; i++)
            {
                float angle = (i / (float)segments) * math.PI * 2f;
                float3 offset = new float3(math.cos(angle) * radius, math.sin(angle) * radius, 0);

                // Rotate offset to align with normal
                if (math.abs(normal.z) > 0.9f)
                    offset = new float3(offset.x, offset.y, 0);
                else if (math.abs(normal.y) > 0.9f)
                    offset = new float3(offset.x, 0, offset.y);

                vertices.Add(new MeshVertex
                {
                    Position = center + offset,
                    Normal = normal,
                    UV = new float2(0.5f + math.cos(angle) * 0.5f, 0.5f + math.sin(angle) * 0.5f),
                    Color = color
                });
            }

            // The outer ring turns clockwise seen from +Z, but the other way seen from +Y
            bool reversed = math.abs(normal.z) > 0.9f ? normal.z < 0f : normal.y > 0f;

            // Triangles
            for (int i = 0; i < segments; i++)
            {
                int next = (i + 1) % segments;
                triangles.Add(new MeshTriangle { Index = centerIndex });
                triangles.Add(new MeshTriangle { Index = centerIndex + 1 + (reversed ? next : i) });
                triangles.Add(new MeshTriangle { Index = centerIndex + 1 + (reversed ? i : next) });
            }
        }

        /// <summary>
        /// Helper: Generate a rectangular light facing along +Z or -Z.
        /// </summary>
        private static void GenerateRectangularLight(
            DynamicBuffer<MeshVertex> vertices,
            DynamicBuffer<MeshTriangle> triangles,
            float3 center, float width, float height, float4 color, float3 normal)
        {
            int baseIndex = vertices.Length;
            float hw = width * 0.5f;
            float hh = height * 0.5f;

            // Bright color for glow effect
            float4 glowColor = color * 1.5f;
            glowColor.w = 1f;

            vertices.Add(new MeshVertex { Position = center + new float3(-hw, -hh, 0), Normal = normal, UV = new float2(0, 0), Color = glowColor });
            vertices.Add(new MeshVertex { Position = center + new float3(hw, -hh, 0), Normal = normal, UV = new float2(1, 0), Color = glowColor });
            vertices.Add(new MeshVertex { Position = center + new float3(hw, hh, 0), Normal = normal, UV = new float2(1, 1), Color = glowColor });
            vertices.Add(new MeshVertex { Position = center + new float3(-hw, hh, 0), Normal = normal, UV = new float2(0, 1), Color = glowColor });

            // The corners as listed face +Z; a light on the rear goes round the other way
            bool reversed = normal.z < 0f;

            triangles.Add(new MeshTriangle { Index = baseIndex });
            triangles.Add(new MeshTriangle { Index = baseIndex + (reversed ? 2 : 1) });
            triangles.Add(new MeshTriangle { Index = baseIndex + (reversed ? 1 : 2) });

            triangles.Add(new MeshTriangle { Index = baseIndex });
            triangles.Add(new MeshTriangle { Index = baseIndex + (reversed ? 3 : 2) });
            triangles.Add(new MeshTriangle { Index = baseIndex + (reversed ? 2 : 3) });
        }

        /// <summary>
        /// Helper: Generate a simple box.
        /// </summary>
        private static void GenerateBox(
            DynamicBuffer<MeshVertex> vertices,
            DynamicBuffer<MeshTriangle> triangles,
            float3 center, float3 halfExtents, float4 color)
        {
            int baseIndex = vertices.Length;

            // Corners 0-3 = bottom ring (-y), 4-7 = top ring (+y); each ring winds
            // (-x,-z) -> (+x,-z) -> (+x,+z) -> (-x,+z). No managed arrays: Burst.
            for (int i = 0; i < 8; i++)
            {
                int ring = i & 3;
                float sx = (ring == 1 || ring == 2) ? 1f : -1f;
                float sz = (ring >= 2) ? 1f : -1f;
                float sy = (i < 4) ? -1f : 1f;

                float3 corner = center + new float3(
                    sx * halfExtents.x, sy * halfExtents.y, sz * halfExtents.z);

                vertices.Add(new MeshVertex
                {
                    Position = corner,
                    Normal = math.normalize(corner - center),
                    UV = new float2(0, 0),
                    Color = color
                });
            }

            // 6 faces (12 triangles), clockwise from outside
            AddBoxTriangle(triangles, baseIndex, 0, 1, 2); AddBoxTriangle(triangles, baseIndex, 0, 2, 3); // Bottom
            AddBoxTriangle(triangles, baseIndex, 4, 6, 5); AddBoxTriangle(triangles, baseIndex, 4, 7, 6); // Top
            AddBoxTriangle(triangles, baseIndex, 0, 5, 1); AddBoxTriangle(triangles, baseIndex, 0, 4, 5); // Rear (-z)
            AddBoxTriangle(triangles, baseIndex, 2, 7, 3); AddBoxTriangle(triangles, baseIndex, 2, 6, 7); // Front (+z)
            AddBoxTriangle(triangles, baseIndex, 0, 7, 4); AddBoxTriangle(triangles, baseIndex, 0, 3, 7); // Left
            AddBoxTriangle(triangles, baseIndex, 1, 6, 2); AddBoxTriangle(triangles, baseIndex, 1, 5, 6); // Right
        }

        private static void AddBoxTriangle(DynamicBuffer<MeshTriangle> triangles, int baseIndex, int a, int b, int c)
        {
            triangles.Add(new MeshTriangle { Index = baseIndex + a });
            triangles.Add(new MeshTriangle { Index = baseIndex + b });
            triangles.Add(new MeshTriangle { Index = baseIndex + c });
        }
    }
}

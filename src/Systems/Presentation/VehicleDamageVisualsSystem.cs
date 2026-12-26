// ============================================================================
// Nightflow - Vehicle Damage Visuals System
// Applies visual deformation and color changes based on damage state
// ============================================================================

using Unity.Entities;
using Unity.Burst;
using Unity.Mathematics;
using Nightflow.Components;
using Nightflow.Buffers;
using Nightflow.Tags;

namespace Nightflow.Systems
{
    /// <summary>
    /// Applies visual damage effects to vehicle meshes.
    ///
    /// Effects:
    /// - Vertex deformation (crumpling) in damaged zones
    /// - Color shift toward red/orange at high damage
    /// - Uneven, partly dead wires at critical damage
    /// - Lower opacity when the whole car is severely damaged
    ///
    /// Phase 2 Enhancements:
    /// - Soft-body spring-damper deformation (smooth interpolation)
    /// - Component failure visual indicators
    /// - Enhanced deformation noise based on impact velocity
    ///
    /// Every rebuild starts from the undamaged mesh, so dents never pile up and
    /// a reset car gets its exact shape back. The renderer uploads the mesh again
    /// after each one, which is slow in a browser: nothing here may animate per
    /// frame, and rebuilds only follow visible changes, at a limited rate.
    /// </summary>
    [BurstCompile]
    [UpdateInGroup(typeof(PresentationSystemGroup))]
    [UpdateAfter(typeof(ProceduralVehicleMeshSystem))]
    public partial struct VehicleDamageVisualsSystem : ISystem
    {
        // Damage thresholds
        private const float MinVisibleDamage = 0.1f;      // Damage below this is not visible
        private const float ModerateDamage = 0.4f;        // Noticeable deformation
        private const float SevereDamage = 0.7f;          // Major deformation, lights break
        private const float CriticalDamage = 0.9f;        // Near destruction

        // Rebuild limits
        private const float MinVisibleChange = 0.02f;     // Moves a vertex by less than 1 cm
        private const float MinRebuildInterval = 0.1f;    // Seconds, so at most 10 uploads per second

        // Deformation parameters
        private const float MaxDeformation = 0.4f;        // Maximum vertex displacement (meters)
        private const float DeformationNoise = 0.15f;     // Random variation in deformation
        private const uint DeformationSeed = 12345;       // Fixed, so a dent keeps its shape between rebuilds

        // Phase 2: Soft-body spring-damper parameters
        private const float SoftBodyDefaultSpring = 8f;   // Spring constant (higher = faster response)
        private const float SoftBodyDefaultDamping = 0.7f;// Damping ratio (0.7 = slightly underdamped)
        private const float MaxBounceVelocity = 1f;       // A hard hit starts far above this and would push the nose into the road

        // Color parameters
        private const float DamageColorBlend = 0.5f;      // How much damage affects color
        private const float DeadWireBrightness = 0.4f;    // Dimmest wire at critical damage

        // Damage colors
        private static readonly float4 DamageColorMild = new float4(1f, 0.8f, 0.2f, 1f);    // Yellow-orange
        private static readonly float4 DamageColorSevere = new float4(1f, 0.3f, 0f, 1f);    // Orange-red
        private static readonly float4 DamageColorCritical = new float4(0.8f, 0.1f, 0.1f, 1f); // Dark red

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            float time = (float)SystemAPI.Time.ElapsedTime;
            float deltaTime = SystemAPI.Time.DeltaTime;

            // =============================================================
            // Phase 2: Update Soft-Body Deformation State (spring-damper)
            // =============================================================

            foreach (var (softBody, damageState) in
                SystemAPI.Query<RefRW<SoftBodyState>, RefRO<DamageState>>()
                    .WithAll<PlayerVehicleTag>())
            {
                ref var sb = ref softBody.ValueRW;
                var dmg = damageState.ValueRO;

                // Set target deformation based on current damage
                sb.TargetDeformation = new float4(dmg.Front, dmg.Rear, dmg.Left, dmg.Right);

                // Spring-damper physics: F = -k(x - target) - c*v
                float k = sb.SpringConstant > 0 ? sb.SpringConstant : SoftBodyDefaultSpring;
                float c = sb.Damping > 0 ? sb.Damping : SoftBodyDefaultDamping;

                // Calculate spring force and acceleration
                float4 displacement = sb.CurrentDeformation - sb.TargetDeformation;
                float4 springForce = -k * displacement;
                float4 dampingForce = -c * sb.DeformationVelocity;
                float4 acceleration = springForce + dampingForce;

                // Integrate velocity and position
                sb.DeformationVelocity += acceleration * deltaTime;
                sb.CurrentDeformation += sb.DeformationVelocity * deltaTime;

                // Clamp to valid range [0, 1]
                sb.CurrentDeformation = math.saturate(sb.CurrentDeformation);
            }

            // Player vehicles: follow the interpolated soft-body values, not the raw damage
            foreach (var (meshData, softBody, entity) in
                SystemAPI.Query<RefRW<VehicleMeshData>, RefRO<SoftBodyState>>()
                    .WithAll<PlayerVehicleTag>()
                    .WithEntityAccess())
            {
                float4 dents = GetVisibleDents(softBody.ValueRO.CurrentDeformation);
                if (!NeedsRebuild(meshData.ValueRO, dents, time))
                    continue;

                var vertices = SystemAPI.GetBuffer<MeshVertex>(entity);
                var triangles = SystemAPI.GetBuffer<MeshTriangle>(entity);
                var subMeshes = SystemAPI.GetBuffer<SubMeshRange>(entity);

                RebuildMesh(ref meshData.ValueRW, vertices, triangles, subMeshes,
                    dents, softBody.ValueRO.DeformationVelocity, time);
            }

            // Fallback: vehicles without SoftBodyState deform instantly
            // (traffic only if it has a DamageState)
            foreach (var (meshData, damageState, entity) in
                SystemAPI.Query<RefRW<VehicleMeshData>, RefRO<DamageState>>()
                    .WithAny<PlayerVehicleTag, TrafficVehicleTag>()
                    .WithNone<SoftBodyState>()
                    .WithEntityAccess())
            {
                var damage = damageState.ValueRO;
                float4 dents = GetVisibleDents(new float4(damage.Front, damage.Rear, damage.Left, damage.Right));
                if (!NeedsRebuild(meshData.ValueRO, dents, time))
                    continue;

                var vertices = SystemAPI.GetBuffer<MeshVertex>(entity);
                var triangles = SystemAPI.GetBuffer<MeshTriangle>(entity);
                var subMeshes = SystemAPI.GetBuffer<SubMeshRange>(entity);

                RebuildMesh(ref meshData.ValueRW, vertices, triangles, subMeshes,
                    dents, float4.zero, time);
            }
        }

        /// <summary>
        /// Converts zone damage (x=front, y=rear, z=left, w=right) to dent depth [0, 1].
        /// Zero up to the visible minimum and growing from there, so dents do not
        /// pop in and out while the springs swing around the minimum.
        /// </summary>
        private static float4 GetVisibleDents(float4 zoneDamage)
        {
            return math.saturate((zoneDamage - MinVisibleDamage) / (1f - MinVisibleDamage));
        }

        /// <summary>
        /// Whether the dents differ visibly from the ones in the mesh, and the
        /// last rebuild is long enough ago.
        /// </summary>
        private static bool NeedsRebuild(in VehicleMeshData meshData, float4 dents, float time)
        {
            if (!meshData.IsGenerated || time - meshData.LastRebuildTime < MinRebuildInterval)
                return false;

            var shown = new float4(
                meshData.LastFrontDamage, meshData.LastRearDamage,
                meshData.LastLeftDamage, meshData.LastRightDamage);

            // A repaired car must get its exact shape back, however small the last dent was
            if (math.cmax(dents) <= 0f)
                return math.cmax(shown) > 0f;

            return math.cmax(math.abs(dents - shown)) > MinVisibleChange;
        }

        /// <summary>
        /// Regenerates the undamaged mesh, dents it and tells the renderer to upload it.
        /// </summary>
        private static void RebuildMesh(
            ref VehicleMeshData meshData,
            DynamicBuffer<MeshVertex> vertices,
            DynamicBuffer<MeshTriangle> triangles,
            DynamicBuffer<SubMeshRange> subMeshes,
            float4 dents,
            float4 velocity,
            float time)
        {
            ProceduralVehicleMeshSystem.GenerateUndamagedMesh(meshData, vertices, triangles, subMeshes);
            ApplyDeformation(vertices, dents, velocity, meshData.VehicleLength, meshData.VehicleWidth);

            meshData.LastFrontDamage = dents.x;
            meshData.LastRearDamage = dents.y;
            meshData.LastLeftDamage = dents.z;
            meshData.LastRightDamage = dents.w;
            meshData.LastRebuildTime = time;
            meshData.Revision++;
        }

        /// <summary>
        /// Crumples and recolors an undamaged mesh.
        /// Dents and velocity are per zone: x=front, y=rear, z=left, w=right.
        /// </summary>
        private static void ApplyDeformation(
            DynamicBuffer<MeshVertex> vertices,
            float4 dents,
            float4 velocity,
            float vehicleLength,
            float vehicleWidth)
        {
            if (vehicleLength <= 0) vehicleLength = 4.5f;
            if (vehicleWidth <= 0) vehicleWidth = 1.8f;

            float halfLength = vehicleLength * 0.5f;
            float halfWidth = vehicleWidth * 0.5f;

            // Use velocity to add "bounce" effect during active deformation
            velocity = math.clamp(velocity, new float4(-MaxBounceVelocity), new float4(MaxBounceVelocity));
            float bounceAmount = math.length(velocity) * 0.5f;

            // Calculate overall damage for color effects
            float overallDamage = math.csum(dents) * 0.25f;
            float4 damageColor = GetDamageColor(overallDamage);

            for (int i = 0; i < vertices.Length; i++)
            {
                MeshVertex vertex = vertices[i];
                float3 pos = vertex.Position;
                float4 color = vertex.Color;

                // How much each zone affects this vertex
                var influence = new float4(
                    CalculateZoneInfluence(pos.z, halfLength * 0.5f, halfLength),
                    CalculateZoneInfluence(-pos.z, halfLength * 0.5f, halfLength),
                    CalculateZoneInfluence(-pos.x, halfWidth * 0.3f, halfWidth),
                    CalculateZoneInfluence(pos.x, halfWidth * 0.3f, halfWidth));

                float4 zoneDamage = dents * influence;
                float4 deform = zoneDamage * MaxDeformation;
                float4 bounce = velocity * 0.3f * influence;

                // Each zone crumples inward and down
                float3 offset =
                    new float3(0, -0.5f - bounce.x, -1f) * deform.x +
                    new float3(0, -0.3f - bounce.y, 1f) * deform.y +
                    new float3(1f, -0.2f - bounce.z, 0) * deform.z +
                    new float3(-1f, -0.2f - bounce.w, 0) * deform.w;

                // Add noise for organic deformation
                float deformMagnitude = math.length(offset);
                if (deformMagnitude > 0.01f)
                {
                    float noise = HashPosition(pos, DeformationSeed) * DeformationNoise;

                    // Enhanced noise during active deformation (impact ripple)
                    if (bounceAmount > 0.1f)
                    {
                        noise *= (1f + bounceAmount * 2f);
                    }

                    offset += new float3(
                        HashPosition(pos + new float3(1, 0, 0), DeformationSeed) - 0.5f,
                        HashPosition(pos + new float3(0, 1, 0), DeformationSeed) - 0.5f,
                        HashPosition(pos + new float3(0, 0, 1), DeformationSeed) - 0.5f
                    ) * noise * deformMagnitude;
                }

                // Blend toward the damage color
                float colorInfluence = math.cmax(zoneDamage);
                color = math.lerp(color, damageColor, colorInfluence * DamageColorBlend);

                if (colorInfluence > 0f)
                {
                    // Flash effect during active deformation
                    if (bounceAmount > 0.5f)
                    {
                        color.xyz *= 1f + bounceAmount * 0.3f;
                    }

                    // Uneven, partly dead wires at critical damage. A flicker would
                    // need an upload every frame.
                    if (colorInfluence > CriticalDamage)
                    {
                        color.xyz *= math.lerp(DeadWireBrightness, 1f, HashPosition(pos, DeformationSeed));
                    }
                }

                // Reduce opacity for a severely damaged car (looks "broken")
                if (overallDamage > SevereDamage)
                {
                    float alphaReduction = (overallDamage - SevereDamage) / (1f - SevereDamage);
                    color.w *= (1f - alphaReduction * 0.5f);
                }

                vertex.Position = pos + offset;
                vertex.Color = color;
                vertices[i] = vertex;
            }
        }

        /// <summary>
        /// Calculate how much a vertex is influenced by a damage zone.
        /// Returns 0-1 based on distance from zone center.
        /// </summary>
        private static float CalculateZoneInfluence(float distance, float softStart, float hardEnd)
        {
            if (distance < softStart) return 0f;
            if (distance > hardEnd) return 1f;
            return (distance - softStart) / (hardEnd - softStart);
        }

        /// <summary>
        /// Get damage color based on overall damage level.
        /// </summary>
        private static float4 GetDamageColor(float damage)
        {
            if (damage < ModerateDamage)
            {
                return math.lerp(new float4(1, 1, 1, 1), DamageColorMild, damage / ModerateDamage);
            }
            else if (damage < SevereDamage)
            {
                float t = (damage - ModerateDamage) / (SevereDamage - ModerateDamage);
                return math.lerp(DamageColorMild, DamageColorSevere, t);
            }
            else
            {
                float t = (damage - SevereDamage) / (1f - SevereDamage);
                return math.lerp(DamageColorSevere, DamageColorCritical, t);
            }
        }

        /// <summary>
        /// Simple hash function for pseudo-random values based on position.
        /// Returns value in [0, 1].
        /// </summary>
        private static float HashPosition(float3 pos, uint seed)
        {
            // Through int: converting a negative float straight to uint is undefined,
            // and WebAssembly turns every negative value into the same one
            uint h = seed;
            h ^= (uint)(int)(pos.x * 73856093) ^ (uint)(int)(pos.y * 19349663) ^ (uint)(int)(pos.z * 83492791);
            h = h * 0x85ebca6b;
            h ^= h >> 13;
            h = h * 0xc2b2ae35;
            h ^= h >> 16;
            return (h & 0xFFFF) / 65535f;
        }
    }
}

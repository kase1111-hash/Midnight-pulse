// ============================================================================
// Nightflow - Collision Audio System
// Impacts, scrapes and the whoosh of cars going past
// ============================================================================

using Unity.Burst;
using Unity.Entities;
using Unity.Mathematics;
using Nightflow.Components;
using Nightflow.Tags;

namespace Nightflow.Systems.Audio
{
    /// <summary>
    /// Turns this frame's contacts of the player's car into sounds: a hit is
    /// played once, doors that stay against each other scrape for as long as
    /// they touch, and a car passed close by swooshes.
    /// </summary>
    [BurstCompile]
    [UpdateInGroup(typeof(SimulationSystemGroup))]
    [UpdateAfter(typeof(CrashSystem))]
    [UpdateAfter(typeof(AudioListenerSystem))]
    public partial struct CollisionAudioSystem : ISystem
    {
        // Hits closer together than this are one hit to the ear (s)
        private const float ImpactCooldown = 0.12f;

        // A crash without a hit just before it (a failed engine, a spin into the
        // barrier) still needs its bang
        private const float CrashImpactWindow = 0.3f;

        // Scraping: fast attack, short tail (1/s), loudest at this speed difference (m/s)
        private const float ScrapeAttack = 25f;
        private const float ScrapeRelease = 7f;
        private const float FullScrapeSpeed = 15f;

        // Cars further to the side than this pass unheard, and one that is right
        // in front does not pass at all (m)
        private const float PassByReach = 6.5f;
        private const float MinPassByGap = 1.6f;
        private const float MinPassBySpeed = 6f;          // m/s
        private const float FullPassBySpeed = 35f;

        // Once it is this far away again, a car can pass a second time (m)
        private const float PassByReset = 30f;

        // A passing car is placed beside the listener and slightly ahead: right
        // at the ear it would leave the other one empty (m)
        private const float PassByAhead = 2.5f;

        /// <summary>
        /// The recording of a passing car is loudest this long after its start
        /// (s), so it starts this long before the cars are side by side.
        /// </summary>
        public const float PassByLead = 0.3f;

        // Without an AudioManager in the scene nobody ever empties the queue
        private const int MaxRequests = 64;

        private float _sinceImpact;
        private bool _wasCrashed;
        private uint _variation;

        public void OnCreate(ref SystemState state)
        {
            _sinceImpact = 1f;
            state.RequireForUpdate<OneShotAudioRequest>();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            float deltaTime = SystemAPI.Time.DeltaTime;
            var requests = SystemAPI.GetSingletonBuffer<OneShotAudioRequest>();
            if (requests.Length > MaxRequests) requests.Clear();
            _sinceImpact += deltaTime;

            foreach (var (collision, scrape, transform, velocity, lane, entity) in
                SystemAPI.Query<RefRO<CollisionEvent>, RefRW<ScrapeAudio>, RefRO<WorldTransform>, RefRO<Velocity>,
                                RefRO<LaneFollower>>()
                    .WithAll<PlayerVehicleTag>()
                    .WithEntityAccess())
            {
                // Whether a hit ends the run is up to CrashSystem: the self-driving
                // car, for one, survives them all
                bool crashed = SystemAPI.HasComponent<CrashedTag>(entity);
                bool fatal = crashed && !_wasCrashed;
                CollisionEvent hit = collision.ValueRO;

                // =============================================================
                // Impacts
                // =============================================================

                if (hit.Occurred && (_sinceImpact >= ImpactCooldown || fatal))
                {
                    HazardType type = SystemAPI.HasComponent<Hazard>(hit.OtherEntity)
                        ? SystemAPI.GetComponent<Hazard>(hit.OtherEntity).Type
                        : HazardType.Debris;
                    SoundEffect impact = fatal ? SoundEffect.HeavyImpact
                        : hit.WithVehicle ? ImpactSound.OfVehicle(hit.ImpactSpeed, false)
                        : ImpactSound.OfHazard(type);
                    PlayImpact(ref requests, impact, hit.ContactPoint, hit.ImpactSpeed, hit.WithVehicle, fatal);
                }
                else if (fatal && _sinceImpact > CrashImpactWindow)
                {
                    PlayImpact(ref requests, SoundEffect.HeavyImpact, transform.ValueRO.Position,
                        velocity.ValueRO.Forward, false, true);
                }
                _wasCrashed = crashed;

                // =============================================================
                // Scraping
                // =============================================================

                float contact = 0f;
                float3 contactPoint = scrape.ValueRO.ContactPoint;
                foreach (var (touch, otherTransform, otherVelocity) in
                    SystemAPI.Query<RefRO<VehicleContactState>, RefRO<WorldTransform>, RefRO<Velocity>>()
                        .WithAny<TrafficVehicleTag, EmergencyVehicleTag>())
                {
                    // The delay is held at its full length for as long as they touch
                    if (touch.ValueRO.EndOn || touch.ValueRO.Cooldown < VehicleContact.RepeatDelay)
                        continue;

                    float sliding = math.abs(velocity.ValueRO.Forward - otherVelocity.ValueRO.Forward);
                    contact = math.max(contact, 0.35f + 0.65f * math.saturate(sliding / FullScrapeSpeed));
                    contactPoint = (transform.ValueRO.Position + otherTransform.ValueRO.Position) * 0.5f;
                }

                float rate = contact > scrape.ValueRO.Intensity ? ScrapeAttack : ScrapeRelease;
                float intensity = math.lerp(scrape.ValueRO.Intensity, contact, VehicleDynamics.Damp(rate, deltaTime));
                if (contact == 0f && intensity < 0.01f) intensity = 0f;
                scrape.ValueRW.Intensity = intensity;
                scrape.ValueRW.ContactPoint = contactPoint;
                scrape.ValueRW.Volume = intensity;
                scrape.ValueRW.Pitch = 0.85f + 0.3f * intensity;

                // =============================================================
                // Passing Cars
                // =============================================================

                if (!SystemAPI.TryGetSingleton(out AudioListener listener)) break;
                quaternion heading = transform.ValueRO.Rotation;
                foreach (var (passing, otherTransform, otherVelocity, otherLane) in
                    SystemAPI.Query<RefRW<PassingSound>, RefRO<WorldTransform>, RefRO<Velocity>, RefRO<LaneFollower>>()
                        .WithAll<TrafficVehicleTag>())
                {
                    // Along and across the road: it bends, the axes of the world do not
                    float ahead = math.dot(otherTransform.ValueRO.Position - transform.ValueRO.Position,
                        math.forward(heading));
                    if (passing.ValueRO.Heard)
                    {
                        passing.ValueRW.Heard = math.abs(ahead) < PassByReset;
                        continue;
                    }

                    float closing = velocity.ValueRO.Forward - otherVelocity.ValueRO.Forward;
                    float side = otherLane.ValueRO.LateralOffset - lane.ValueRO.LateralOffset;
                    float gap = math.abs(side);
                    if (gap < MinPassByGap || gap > PassByReach || !IsPassing(ahead, closing))
                        continue;

                    passing.ValueRW.Heard = true;
                    requests.Add(new OneShotAudioRequest
                    {
                        Sound = SoundEffect.PassBy,
                        Volume = PassByVolume(gap, math.abs(closing)),
                        Pitch = 0.9f + 0.25f * math.saturate(math.abs(closing) / FullPassBySpeed) + 0.06f * NextVariation(),
                        Position = listener.Position + math.mul(heading, new float3(side, 0f, PassByAhead)),
                        Is3D = true
                    });
                }
                break;
            }
        }

        /// <summary>
        /// Whether the sound of a passing car is due: it will be alongside in
        /// PassByLead seconds or less.
        /// </summary>
        /// <param name="ahead">How far it is ahead (m), negative behind.</param>
        /// <param name="closing">How much faster the player is (m/s).</param>
        public static bool IsPassing(float ahead, float closing)
        {
            if (math.abs(closing) < MinPassBySpeed) return false;
            float untilAlongside = ahead / closing;
            return untilAlongside >= 0f && untilAlongside <= PassByLead;
        }

        /// <summary>Volume of a passing car (0-1): close and fast is loud.</summary>
        public static float PassByVolume(float sideways, float closing)
        {
            float near = 1f - 0.7f * math.saturate((sideways - 2f) / (PassByReach - 2f));
            float fast = math.saturate(closing / FullPassBySpeed);
            return near * (0.25f + 0.75f * fast);
        }

        private void PlayImpact(ref DynamicBuffer<OneShotAudioRequest> requests, SoundEffect impact,
            float3 position, float speed, bool withVehicle, bool fatal)
        {
            requests.Add(new OneShotAudioRequest
            {
                Sound = impact,
                Volume = ImpactSound.Volume(impact, speed, withVehicle, fatal),
                Pitch = 1f + 0.08f * NextVariation(),
                Position = position,
                Is3D = true
            });
            if (ImpactSound.BreaksGlass(impact, speed, fatal))
            {
                requests.Add(new OneShotAudioRequest
                {
                    Sound = SoundEffect.GlassShatter,
                    Volume = fatal ? 0.9f : 0.6f,
                    Pitch = 1f + 0.1f * NextVariation(),
                    Position = position,
                    Is3D = true
                });
            }
            _sinceImpact = 0f;
        }

        // Between -1 and 1, different every time
        private float NextVariation()
        {
            _variation = _variation * 1664525u + 1013904223u;
            return (_variation >> 16) / 32767.5f - 1f;
        }
    }
}

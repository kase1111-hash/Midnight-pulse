# Camera & Rendering Specification

> Part of the [Nightflow Technical Specification](../SPEC-SHEET.md)

---

## Camera System

### Base Configuration

| Property | Specification |
|----------|---------------|
| Type | Third-person chase (low angle, slight lead look-at) |
| Base FOV | 55 degrees |
| Max FOV | 95 degrees (asymptote, +5 drifting) |
| FOV Coupling | Speed-driven via `VehicleDynamics.SpeedFeel` (keeps building: there is no top speed) |

### Dynamic Behaviors

| Behavior | Description |
|----------|-------------|
| Speed FOV | FOV widens with SpeedFeel (~76° at 180 km/h, ~88° at 360 km/h, still creeping up beyond) |
| Pull-back | Camera distance increases with speed, plus a touch more while accelerating (less while braking) |
| Height Increase | Camera height increases at high speed |
| Heading Follow | Camera follows the smoothed direction of travel, not the car's nose: during a slide or spin it keeps looking down the road and watches the car rotate |
| No Speed Lag | The camera's offset from the car is smoothed, never its world position, so it doesn't fall further behind as the speed builds |
| Drift Whip | Extra rotational follow during drift |
| Motion Blur | Speed^2 intensity scaling on SpeedFeel |
| Look Ahead | Forward offset based on speed (max 15m) |
| Reset Cut | Whenever the car is reset under the black (after a crash, RESTART from the pause menu, leaving a run for the main menu), the camera cuts straight to its chase position |

### Impact & Feedback

| Effect | Trigger |
|--------|---------|
| Impact Recoil | Collision impulse: one kick per collision, decaying exponentially |
| Impact Shake | Every hit, by its damage energy (spec 05); the whole crash sequence |
| Procedural Shake | Rough road, construction, suspension damage |
| Damage Wobble | Accumulated damage |
| Tunnel Squeeze | Entering tunnel segments |
| Speed Shake | Subtle vibration that grows with speed |
| Traction Shake | Grows as the tyres near their grip limit (with a slight roll) |
| Crash Slow Motion | 0.3x on impact easing back to 1x (TimeScaleDriver) while the camera pulls out |

All motion exponentially damped per axis (frame-rate independent).

Two settings scale every shake, the recoil and the rolls above: CAMERA SHAKE turns them off, SHAKE INTENSITY sets how much is left (`CameraSettings.ShakeScale`). Framing (FOV, pull-back, heading) is not affected.

### Default Parameters

| Parameter | Value |
|-----------|-------|
| Base FOV | 55 degrees |
| Max FOV | 95 degrees |
| Base Height | 3 m |
| Base Distance | 8 m |
| Speed Height Bonus | 1.5 m |
| Speed Distance Bonus | 4 m |
| Max Look Ahead | 15 m |
| Heading / Distance / Height / FOV response | 6 / 4 / 4 / 3 per s |
| Rotation response | 10 per s |
| Collision Shake Intensity | 0.5 m |
| Collision Shake Duration | 0.3 s |

---

## Visual Style

- Entire world rendered in wireframe (initial MVP)
- Solid light volumes, bloom, and additive glows
- Night-time city with procedural buildings and light grids
- Screen-space reflections with distance-based light bounce; SSR as primary path
- Neon color palette for night aesthetics

---

## Lighting Types

| Light Type | Description |
|------------|-------------|
| Headlights | Dynamic, distance-based reflections (SSR) |
| Streetlights | Static ambient |
| City glow | Distant illumination from buildings |
| Emergency strobes | Red/blue or red/white flashing |
| Tunnel lights | Interior focused |
| Window lights | Procedural flickering in buildings |
| Neon signs | Decorative city illumination |

---

## Reflection System

### Features
- Distance-based headlight reflections on wet roads (SSR)
- Emergency vehicle light bounce estimation
- Tunnel light bounce and reflections (distance-based)
- Real-time SSR reflection updates

### Configuration
```
ReflectionState { Enabled: bool, QualityLevel: byte, MaxBounces: int }
SSRConfig { Enabled: bool, StepSize: float, MaxSteps: int }
```

> **Note:** The reflection system uses screen-space reflections (SSR) and distance-based
> light bounce estimation. Hardware raytracing (DXR/BVH) is not implemented.
> See `src/Systems/Presentation/ReflectionSystem.cs` for implementation details.

---

## Procedural City System

### Building Generation
- Maximum 256 full buildings + 512 impostors
- GPU-light geometry for performance
- Aggressive LOD system

### LOD Distances
| Level | Distance | Description |
|-------|----------|-------------|
| LOD0 | 0-50m | Full detail geometry |
| LOD1 | 50-150m | Simplified geometry |
| LOD2 | 150-400m | Impostor billboards |
| Cull | 600m+ | Not rendered |

### City Lighting
- Dynamic window lights with flicker patterns
- Neon sign intensity control
- Time/distance-based illumination

### Components
```
CityGenerationState { Seed: uint, MaxBuildings: int, MaxImpostors: int }
BuildingDefinition { Position: float3, Footprint: float2, Height: float, Style: byte }
BuildingLOD { CurrentLevel: byte, DistanceToCamera: float, FadeProgress: float }
CityLightingState { WindowLightDensity: float, NeonIntensity: float }
```

---

## Post-Processing

### Effects
| Effect | Configuration |
|--------|---------------|
| Motion Blur | Intensity proportional to speed^2, from ~80 km/h |
| Bloom | Additive glow for lights |
| Chromatic Aberration | Subtle at high speed |
| Vignette | Subtle darkening at edges |

`PostProcessingSyncSystem` is the only one that writes motion blur, chromatic aberration and vignette.

### Motion Blur
URP's motion blur reads depth, and the wireframe world has none: it is drawn as transparent. `MotionBlurPass` works the distances out from the shape of the road instead: a flat road below the camera, walls at its edges, 8.7 m from the middle (outside only as high as the barriers), a ceiling in tunnels. With the car's velocity that gives each pixel its own motion, fast close to the car and none at the horizon. The skyline, moon and stars above it stay sharp.

- The player's car moves with the camera and stays sharp
- It runs before bloom, so bright lines streak and then glow
- Streaks are 12% of the screen's height at most, and shorter in slow motion
- MOTION BLUR on the settings screen turns it off

### Quality Levels
Nothing in the game is lit, so Unity's own quality levels change next to nothing. The QUALITY setting (`GraphicsQuality`) changes what costs time:

| Level | Resolution | Line smoothing | Blur samples | Grain and colour fringes | Smooth glow |
|-------|-----------|----------------|--------------|--------------------------|-------------|
| Low | 70% | None | 6 | No | No |
| Medium | 85% | 2x | 8 | Yes | No |
| High (default) | 100% | 4x | 12 | Yes | No |
| Ultra | 140% | 4x | 16 | Yes | Yes |

Resolution is per side. Lines keep their width on screen at every level.

### Crash Flash
- Flash-in: 0.05s
- Hold: 0.08s
- Fade-out: 0.4s

---

## Wireframe Rendering

### Road Mesh
- Procedural generation from spline data
- Lane markers as separate geometry
- Support for tunnels and overpasses

### Vehicle Mesh
- Procedural wireframe with soft-body deformation
- Damage-responsive vertex displacement
- Component failure visual indicators

### Hazard Mesh
- Type-specific wireframe geometry
- Severity-based visual intensity

---

## Particle Systems

| System | Description |
|--------|-------------|
| Tire Smoke | Drift-triggered smoke particles |
| Sparks | Collision-triggered spark bursts |
| Speed Lines | High-speed visual streaks |

---

## Environment Rendering

### Star Field
- Procedural star placement
- Subtle twinkle effect

### Moon
- Single moon renderer
- Phase-independent (always full)

### Ground Fog
- Distance-based density
- Color matched to city glow

### City Skyline
- Distant building silhouettes
- Light grid patterns

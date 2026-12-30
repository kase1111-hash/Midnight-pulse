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
| Side Lag | In a lane change the camera follows a moment later (at most 1.2 m), so the car is seen to move across the road; not in a drift or a crash |
| No Speed Lag | The camera's offset from the car is smoothed, never its world position, so it doesn't fall further behind as the speed builds |
| Drift Whip | Extra rotational follow during drift |
| Motion Blur | Speed^2 intensity scaling on SpeedFeel |
| Look Ahead | Forward offset based on speed (max 15m) |
| Narrow Windows | The FOV is for the height. In windows narrower than 3:5, such as a phone held upright, it gets larger, so that the view stays as wide as in one of 3:5 and shows the lanes beside the car (`CameraSyncBridge.FieldOfView`) |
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
| Emergency light bars | Red and blue (police), red and white (ambulance), blue (fire engine) |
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
| Bloom | Additive glow for lights. Nothing counts for more than 64 times white, so a faulty pixel stays a dot |
| Chromatic Aberration | Subtle at high speed |
| Vignette | Subtle darkening at edges |

`PostProcessingSyncSystem` is the only one that writes motion blur, chromatic aberration and vignette.

### Motion Blur
URP's motion blur reads depth, and the wireframe world has none: it is drawn as transparent. `MotionBlurPass` works the distances out from the shape of the road instead: a flat road below the camera, walls at its edges, 8.7 m from the middle (outside only as high as the barriers), a ceiling in tunnels. With the car's velocity that gives each pixel its own motion, fast close to the car and none at the horizon. Bends and hills are left out: they only show further ahead, where the motion is small. The skyline, moon and stars above it stay sharp.

- Walls and ceiling of a tunnel count while the camera is between them (`TunnelSystem.GetEnclosure`), not as long as the light needs to change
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

### Glowing Lines on Dark Panels
Everything solid is built from dark panels with glowing outlines. A panel is one shape, flat or folded, however many triangles it takes: its outline glows, the edges between its triangles do not.

- Mesh systems add panels with `WirePanels`, vehicles with `WireModel`. `MeshTriangle.LineFade` says how much each line is held back: 0 draws it in full, 1 leaves it out. Every panel draws its own half of a line, so a side without a panel behind it is drawn at double width (`WirePanels.EdgeLine`)
- WebGL 2 has no geometry shaders, so `WireframeMeshBuilder` writes into every corner of a triangle how far it is from the nearest four lines of its panel, and `WireLines.hlsl` draws the lines from that
- Line widths are in meters, and no full line gets thinner than a pixel and a half; fainter ones in proportion
- The lines of the road fade where one pixel covers more than 6 cm, fainter ones earlier: the distant grid sinks into the haze instead of flickering. Vehicles and hazards hold out longer (`WireLook.FadeSize`), because the player has to see them from afar
- Panels hide what is behind them, so the lines of near and far things do not mix. Only the ghost can be seen through
- `ProceduralMeshRenderer` sets the look of each material: panel color, line width, brightness and glow
- The road has no end, so the shaders of wireframes and lamps place their meshes relative to the camera (`CameraRelative.hlsl`). With absolute positions, lane markings would sink into the road and lamps into the cars tens of kilometers from the start
- What is more than about 400 m away has gone in the haze altogether (`ProceduralMeshRenderer.HazeDepth`) and is not drawn. The road reaches 1 km ahead, with everything on it, so that saves about half of the drawing

### Road Mesh
- Procedural generation from spline data
- The pattern is a violet grid of lane-wide squares, 3.6 m wide and about as long, with fainter lines down the middle of each lane (`RoadGrid`)
- Its lines run only along and across the road. At speed the ones along the road stay sharp and the ones across it soften into even bands, while the slanted lines of triangles, diamonds or hexagons smear into haze and fight with the lane dashes
- The lane dashes light up the edge of every third square in blue. Barrier posts, tunnel ribs and overpass posts stand on the same cross lines
- Rows are spaced by distance, not by spline parameter (`SplineUtilities.EvenlySpacedParameters`), with a whole number of dashes in each segment: the grid carries on unbroken from one segment to the next
- Support for tunnels and overpasses

### Vehicle Mesh
- Built in code from panels: `SedanModel` (the player, the ghost, traffic), `SuvModel`, `TruckModel`, `PoliceModel`, `AmbulanceModel` and `FireEngineModel`, with wheels, seats and other parts from `CarParts`
- The siren of an emergency vehicle decides which of the last three it gets
- Every part of the body has its outline: doors with handles, hood, trunk lid, fenders, bumpers, lamps, license plate, mirrors, wheels. Outlines are the widest lines, creases within a panel the thinnest: in the distance the thin ones go first, and the shape stays clear
- Windows are gaps between the panels. Behind them are seats, headrests, a dashboard with a steering wheel, or cargo
- The interior is added after the body in the same draw call. The panels of the body are solid and hide it everywhere but in the windows. It has one color of its own in every vehicle, so its lines do not mix with the outline of the car
- Damage dents the body (`VehicleDamageVisualsSystem`). Points next to each other move together, so panels fold and stay closed where they share corners, and a wreck stays solid

### Hazard Mesh
- Cones, tires, debris and barriers have a shape and a color each. Cones and debris are the brightest things on the road next to the lamps; barriers are about as bright as the lane dashes, tires a little darker. None of them fades with distance as the grid does
- A crashed car is the sedan after a crash (`WreckModel`): bent, unlit and in the way

---

## Particle Systems

| System | Description |
|--------|-------------|
| Tire Smoke | Drift-triggered smoke particles |
| Sparks | Collision-triggered spark bursts |
| Speed Lines | Thin streaks from ~120 km/h, outside the barriers and 5 to 14 m above the road, so they keep clear of the road and the cars for the next 50 m. None in tunnels |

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

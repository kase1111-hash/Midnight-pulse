# Claude.md - Nightflow Project Guide

## Project Overview

**Nightflow** is a synthwave-inspired endless driving game built with Unity DOTS (Data-Oriented Technology Stack) 1.0+. It features procedurally generated highways with fast-paced arcade gameplay in a neon-lit night environment.

- **Philosophy:** "Flow over precision" - relaxing yet high-speed gameplay
- **Core Loop:** Infinite freeway driving, one-life scoring, instant crash reset to autopilot
- **Tagline:** *"Infinite neon freeway. One life. Flow or crash."*

## Tech Stack

| Layer | Technology |
|-------|------------|
| Engine | Unity 2023 LTS with DOTS 1.0+ (ECS) |
| Rendering | URP + Entities.Graphics |
| Language | C# |
| Physics | Custom impulse-based (Unity.Physics) |
| Performance | Unity.Burst for hot paths |
| Math | Unity.Mathematics |
| Build | PowerShell/Batch scripts, Inno Setup |
| CI/CD | GitHub Actions |

## Project Structure

```
src/
├── Components/          # ECS components (60+ types)
│   ├── Core/           # WorldTransform, Velocity, PreviousTransform
│   ├── Vehicle/        # PlayerInput, Autopilot, SteeringState, DriftState
│   ├── Damage/         # DamageState, ComponentHealth, ComponentFailureState
│   └── ...             # Scoring, Network, Lane, AI, World, Presentation, Audio, UI
├── Systems/            # ECS systems (70+ organized in groups)
│   ├── Simulation/     # Movement, physics, AI, collision, damage
│   ├── Presentation/   # Camera, rendering, particles, post-processing
│   ├── Audio/          # Audio playback and mixing
│   ├── UI/             # HUD, menus, performance stats
│   ├── Network/        # Multiplayer (framework only — deferred to v0.3.0)
│   └── World/          # City generation, LOD, lighting
├── Tags/               # Entity tag components (20+)
├── Buffers/            # Dynamic buffer types (10+)
├── Config/             # GameConstants, GameplayConfig, VisualConfig
├── Input/              # Input management, wheel support
├── Rendering/          # Reflections/SSR, post-processing, city skyline
├── Audio/              # Audio manager, clip collections
├── Save/               # Save/load system
├── UI/                 # UI controllers and canvas
├── Editor/             # Setup wizard, editor tools
└── Utilities/          # SplineUtilities, vehicle models, road grid, logging, validation

specs/                  # Technical specification documents (11 files)
build/                  # Build scripts (build.ps1, build.bat, installer.iss)
```

## Build & Run

```bash
# Build game only
./build/build.bat

# Build game + create installer
./build/build.bat --installer

# PowerShell with options
./build/build.ps1 -CreateInstaller -CleanBuild
```

**Output:**
- Game: `Build/Windows/Nightflow.exe`
- Installer: `Installer/Nightflow_Setup_<version>.exe`

## Architecture

### ECS Pattern

- **Entities:** Pure IDs without data
- **Components:** Immutable data structures (`IComponentData`)
- **Systems:** Query components and apply logic
- **Tags:** Lightweight query filters (e.g., `PlayerVehicleTag`)

### System Execution Order (60 ticks/sec)

1. **Simulation Group:** Input → Autopilot → Steering → Lane Magnetism → Movement → Collision (hazards, then cars) → Damage → Track Generation → Traffic AI → Scoring
2. **Presentation Group:** Camera → Rendering → Particles → Post-Processing → Audio → UI
3. **Network/World Groups:** As needed

### Key Patterns

- **Burst Compilation:** Hot paths marked with `[BurstCompile]`
- **Centralized Constants:** All magic numbers in `GameConstants.cs`
- **Configuration Objects:** `GameplayConfig`, `VisualConfig`, `AudioConfig`
- **Two-Phase Damage:** Zone-based damage → Component health degradation

## Code Conventions

### Naming

```csharp
// Systems end with "System"
public partial struct VehicleMovementSystem : ISystem

// Components are nouns
public struct PlayerInput : IComponentData
public struct DriftState : IComponentData

// Tags end with "Tag"
public struct PlayerVehicleTag : IComponentData

// Constants: PascalCase (in GameConstants.cs)
public const float LaneWidth = 3.6f;
```

### Namespaces

```csharp
namespace Nightflow.Components
namespace Nightflow.Systems
namespace Nightflow.Config
```

### System Template

```csharp
[BurstCompile]
[UpdateInGroup(typeof(SimulationSystemGroup))]
[UpdateAfter(typeof(InputSystem))]
public partial struct MySystem : ISystem
{
    public void OnCreate(ref SystemState state) { }
    public void OnUpdate(ref SystemState state) { }
    public void OnDestroy(ref SystemState state) { }
}
```

### Documentation

- XML comments on all public types and methods
- 80-char separator lines for section headers in comments
- Heavy inline documentation

## Key Files

**Architecture:**
- `src/Components/Core/TransformComponents.cs` - Core transform data
- `src/Components/Vehicle/VehicleComponents.cs` - Vehicle state
- `src/Tags/EntityTags.cs` - Entity categorization
- `src/Config/GameConstants.cs` - Central constants reference

**Gameplay:**
- `src/Systems/Core/VehicleDynamics.cs` - Pure momentum / grip / yaw / loss-of-control rules (unit-tested)
- `src/Systems/Simulation/InputSystem.cs` - Input handling
- `src/Systems/Simulation/VehicleMovementSystem.cs` - Momentum, yaw & drift
- `src/Systems/Simulation/LaneMagnetismSystem.cs` - Lateral motion, grip, traction state
- `src/Systems/Simulation/SteeringSystem.cs` - Lane changes
- `src/Systems/Core/PlayerSteering.cs` - What the player's wheel does: lane changes, room beside others, sideways motion
- `src/Systems/Core/RoadPlan.cs` - How the road winds: straights, bends, hills, structures
- `src/Systems/Simulation/TrackGenerationSystem.cs` - Builds and removes the road's segments

**Rendering:**
- `src/Systems/Presentation/WireframeRenderSystem.cs` - Visual style
- `src/Rendering/ProceduralMeshRenderer.cs` - Draws the road, vehicles and hazards; look of each material
- `src/Utilities/WireModel.cs`, `src/Utilities/CarParts.cs` - Building blocks of the vehicle models (`SedanModel`, `SuvModel`, ...)
- `src/Utilities/RoadGrid.cs` - Pattern of the road
- `src/Systems/Presentation/ReflectionSystem.cs` - Screen-space reflections and light bounce
- `src/Systems/Presentation/CameraSystem.cs` - Chase camera

**Configuration:**
- `src/Config/GameplayConfig.cs` - Tunable gameplay parameters
- `src/Input/InputBindingManager.cs` - Input rebinding
- `src/Input/TouchControls.cs` - Fingers on the screen (`TouchController` draws the buttons, `PhoneLayout` sizes the display)

## Documentation

- `README.md` - Project overview and quick start
- `SPEC-SHEET.md` - Master specification index
- `CHANGELOG.md` - Version history
- `specs/` folder - 11 detailed technical specifications:
  - `01-architecture.md` - ECS design
  - `02-vehicle-systems.md` - Movement, lane magnetism, drift
  - `03-track-generation.md` - Procedural generation with Hermite splines
  - `04-traffic-ai.md` - Lane decisions, emergency vehicles
  - `05-hazards-damage.md` - Damage types, impulse physics
  - `06-camera-rendering.md` - Visual style, reflections/SSR
  - `07-audio.md` - Audio layers, spatial audio
  - `08-scoring-progression.md` - Score formula, difficulty scaling
  - `09-ui-systems.md` - HUD, autopilot, replay modes
  - `10-parameters.md` - Complete tuning values
  - `11-roadmap.md` - MVP phases and roadmap

## Common Tasks

### Adding a New Component

1. Create in `src/Components/{Domain}/` with appropriate naming
2. Use `IComponentData` interface
3. Add XML documentation
4. Reference constants from `GameConstants.cs`

Example — adding a weather component:

```csharp
using Unity.Entities;

namespace Nightflow.Components
{
    /// <summary>
    /// Tracks current weather conditions for visual and audio effects.
    /// </summary>
    public struct WeatherState : IComponentData
    {
        /// <summary>Rain intensity from 0 (dry) to 1 (heavy rain).</summary>
        public float RainIntensity;

        /// <summary>Road wetness affects reflection strength in ReflectionSystem.</summary>
        public float RoadWetness;
    }
}
```

### Adding a New System

1. Create in `src/Systems/{Group}/`
2. Implement `ISystem` interface
3. Add `[UpdateInGroup]` and ordering attributes
4. Mark with `[BurstCompile]` for hot paths
5. Use `SystemAPI.Query<>` for entity iteration

Example — a system that reads velocity and updates a custom component:

```csharp
using Unity.Burst;
using Unity.Entities;
using Unity.Mathematics;
using Nightflow.Components;
using Nightflow.Config;

namespace Nightflow.Systems
{
    [BurstCompile]
    [UpdateInGroup(typeof(SimulationSystemGroup))]
    [UpdateAfter(typeof(VehicleMovementSystem))]
    public partial struct WindEffectSystem : ISystem
    {
        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<WeatherState>();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            float deltaTime = SystemAPI.Time.DeltaTime;

            foreach (var (weather, velocity) in
                SystemAPI.Query<RefRW<WeatherState>, RefRO<VehicleVelocity>>())
            {
                float speed = velocity.ValueRO.Forward;
                weather.ValueRW.RoadWetness = math.saturate(
                    weather.ValueRO.RainIntensity * 0.8f
                );
            }
        }

        public void OnDestroy(ref SystemState state) { }
    }
}
```

### Using EntityCommandBuffer Safely

Always dispose ECB in a try-finally block:

```csharp
var ecb = new EntityCommandBuffer(Unity.Collections.Allocator.Temp);
try
{
    // ... entity operations ...
    ecb.Playback(state.EntityManager);
}
finally
{
    ecb.Dispose();
}
```

### Modifying Game Constants

Edit `src/Config/GameConstants.cs` - never use magic numbers directly in systems.

### Adding a New Tag

Create in `src/Tags/EntityTags.cs` as empty struct implementing `IComponentData`.

```csharp
/// <summary>Marks entities affected by weather.</summary>
public struct WeatherAffectedTag : IComponentData { }
```

## Critical Rules

1. **No Magic Numbers:** All constants go in `GameConstants.cs`
2. **Min Forward Speed:** Vehicle must never stall (8 m/s minimum) - spins can't stop the car
3. **No Scene Reloads:** Continuous gameplay loop, reset via entity state only
4. **ECB Disposal:** Always dispose `EntityCommandBuffer` after playback
5. **Burst Safety:** No managed types in Burst-compiled code
6. **The World Never Stops:** Menus and the crash sequence are overlays. Nothing zeroes the time scale or gates simulation on `IsPaused`; the autopilot drives whenever the player does not. The only time-scale change is the crash slow-motion (`GameState.TimeScale`, applied by `TimeScaleDriver`, never below 0.25). A suspended run (pause, idle) keeps its speed under the autopilot (up to `GameFlowLogic.SuspendedRunHoldSpeed`, scaled by the car's grip share so its dodges stay below the tyre squeal; a run paused faster is brought down to it at `AutopilotLogic.SettleDecel`), so a pause never sheds momentum short of that
7. **Query Arity:** `SystemAPI.Query` takes at most 7 type arguments; fetch extra components with `SystemAPI.GetComponent(entity)` and never put zero-sized tags in `RefRO`/`RefRW`
8. **No Terminal Velocity:** Nothing caps or drags the player's speed (`GameConstants.MaxForwardSpeed` is a reference value, not a limit). Runs end when the momentum outruns the grip; tune difficulty through `VehicleDynamics`, never with a speed clamp
9. **Frame-Rate Independence:** Integrate vehicle motion with `VehicleDynamics.SubSteps` and smooth with `VehicleDynamics.Damp` (exponential), never `lerp(a, b, k * dt)` or a position step that multiplies `dt` twice
10. **WebGL 2 Is a Target:** No geometry or compute shaders, no threads; the glowing lines are baked into the mesh by `WireframeMeshBuilder`. Build shapes from panels with `WirePanels` (vehicles with `WireModel`), so that only outlines glow and not every triangle. Build with `build/build-webgl.sh`
11. **Solid Cars:** `VehicleCollisionSystem` applies the rules in `VehicleContact`; traffic must leave the player a way through (`WayThrough`)

## Game Flow (who drives, who scores)

- `GameStateSystem` (Simulation, right after `InputSystem`) is the **only** writer of flow transitions on the `GameState` singleton: crash phases, pilot handoff, run start. `ScreenFlowSystem`/`UISystem` only derive UI flags from it.
- `GameFlowLogic` holds the pure rules (`EvaluatePilot`, `AdvanceCrashPhase`, `CoastingSpeed`, fresh-run defaults) so they are unit-testable without a World (`src/Tests/GameFlowLogicTests.cs`).
- `InputSystem` reports human intent on `Autopilot.HumanInputDetected` (and the wheel on `HumanSteer`, so the tap that takes over already steers, and the gas on `HumanThrottle`, the only control that dismisses the crash summary); it never decides the handoff. Any menu open ⇒ autopilot drives and input cannot grab the wheel. Idle for `IdleTimeoutForAutopilot` ⇒ autopilot, score frozen. Input while autopilot drives ⇒ player takes over; if no run is active a fresh `ScoreSession` starts.
- Takeover needs a deliberate input: `GameFlowLogic.TakeoverIntent` disarms while a menu is open or the crash flow plays and re-arms once every control is released (`GameState.TakeoverArmed`), so a key held from a menu never grabs the wheel. The gas dismisses the summary by the same rule (`GameState.DismissArmed`).
- Pause: the rules live in `GameFlowLogic.TogglePause` / `UpdateHeldPause` (`ScreenFlowSystem` delegates). While `GameState.PlayerLosingControl` (mirrored by `GameStateSystem` from `GameFlowLogic.LosingControl`) the request is latched in `GameState.PauseRequested` (HUD `PAUSE QUEUED`) and opens once the car is back in hand, so the autopilot's extra grip can never catch a slide the player lost; `PauseResumeGuard` ignores a stray second press and the keys of the pause menu, until then meant for the car. The pause menu's MAIN MENU leaves a suspended run (`GameState.RunSuspended`), abandoning it through `RequestVehicleReset`.
- `AutopilotSystem` writes `PlayerInput`; movement, steering and lane magnetism do not special-case the autopilot (`AutopilotActiveTag` is informational) beyond its 2x grip and stronger magnetism. It eases from the speed it was handed (`AutopilotLogic.EaseTargetSpeed`, never from above a car something else slowed), holds a suspended run's own speed, and never steers past the lane-change threshold (lane changes are requests). While the autopilot drives: no score, no risk events, no structural damage or component wear (`DamageSystem`, `ComponentFailureSystem`), no crash evaluation, and no run pace (it manages its own speed). It changes lanes for any hazard it would reach within `AutopilotLogic.LeaveLaneSeconds` (`LaneEscape`), asking every frame until `SteeringSystem` starts the change (a blocked lane only defers it; the other side is tried in turn when it is a way out too), with its cooldown running from the start of each change; its changes are timed and take `AutopilotLogic.LaneChangeDuration` (`HazardPlacement.LaneChangeDuration` well below its hold speed, the full second near it, up to 2.5 s above it, so a worn car never squeals).
- Steering: while the player drives, `PlayerSteering` (pure rules) moves the car: `SteeringSystem` turns the wheel into lane changes (`SteeringState.Steered`, `GoalLane`, `WishDirection`) and works out the room others leave (`SteeringState.Taken`); `LaneMagnetismSystem` moves the car (`PlayerSteering.Plan`/`Acceleration`). Nothing refuses a press, and nothing in the car's own path ever holds it; beside somebody it waits for room, with the wheel let go too while something is right ahead, and a press back never means in front of that (`SideRoom.HomeImpact`). The lane spring only holds the car under the autopilot, and weakly in a handbrake slide or a drift. `SteeredCar` is the car without a world for tests; `SteeringSystemTests` checks that it still does what the systems do.
- Momentum: while the player drives a run, `VehicleMovementSystem` carries the car at `VehicleDynamics.PaceSpeed(TimeSurvived, Distance)` (no ceiling) with the brake floored at 70% of it. `LaneMagnetismSystem` writes `TractionState` (tyre usage vs grip); `CrashSystem` ends the run with `CrashReason.LostControl` when `DriftState.SlipAngle` passes `VehicleDynamics.LostControlSlip(speed)`.
- Crash: `CrashSystem` sets `IsCrashed`, closes the run, starts the flow (`ScreenFlowSystem.TriggerCrash`). `GameStateSystem` times Impact → Shake → FadeOut → Summary → Reset → FadeIn and raises `GameState.VehicleResetPending` on Reset; `CrashSystem` consumes it (`ResetVehicle`) and hands the car to the autopilot. Menus that leave the summary call `ScreenFlowSystem.RequestVehicleReset`, never clear `CrashPhase` directly. `CameraSystem` cuts to its chase position through the black Reset phase of every vehicle reset, so the fade-in shows a settled view.
- Managed UI (`MenuController`) must go through the static helpers on `ScreenFlowSystem` / `MenuNavigationSystem` (`GoToMainMenu`, `StartGame`, `RequestRestart`) for whatever touches the run, the pause or the crash flow, rather than poking `GameState` fields. Between two menus it only changes `CurrentMenu` (`NavigateToMenu`).
- Which menu window shows follows from `GameState` alone, and so does the black cover: `MenuController.UpdateOverlays` switches all of them, after the keys of the frame. No screen shows or hides itself, or a frame would show two menus, or none.
- Menu keys are read in one place: `MenuController` takes `MenuKeys.Read()` once a frame and hands it to the open menu (`RowSelection` works the settings and the high scores). Nothing in the HUD document may take UI Toolkit's focus; a new setting needs a row of its own with a `Button`, `Slider`, `Toggle` or `DropdownField` (`RowSelection.Controls`). Tests pass their own `MenuKeys` (`MenuTests`).
- Phones and tablets: whatever is added to the HUD or a menu has to fit there as well. `PhoneLayout` sets classes for the shape of the window, `NightflowTouch.uss` arranges everything by them and changes nothing without them, and `MenuTests.Phones.cs` checks 22 window sizes. Elements only for keys get the class `for-keys`, those only for fingers `for-fingers`. Hide with a class, not with `style.display`, which no style sheet can overrule.

## Version

Current: 0.1.0-alpha (2026-01-02)

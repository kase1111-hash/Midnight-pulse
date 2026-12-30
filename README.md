# Nightflow

A **synthwave driving game** featuring procedural night highway generation for an endless night drive experience. This **atmospheric driving** game combines lo-fi aesthetics with high-speed gameplay, creating a **relaxing driving game** that's as much about flow as it is about speed.

> **Tagline:** *Infinite neon freeway. One life. Flow or crash.*

**Genre:** Endless **procedural driving** / **night driving game** (flow runner)
**Core Inspiration:** Subway Surfers x BeamNG x OutRun x high-speed night aesthetics
**Engine:** Unity DOTS 1.0+ (URP/Entities.Graphics)
**Version:** 0.1.0-alpha (2026-01-02)

---

## Core Pillars

| Pillar | Description |
|--------|-------------|
| **Flow Over Precision** | Smooth, forgiving controls with lane magnetism and autopilot respite |
| **Speed = Score** | Faster driving multiplies score; braking/stopping kills multiplier |
| **Visual Rhythm** | Wireframe world, dynamic night lighting, emergency strobes, tunnels/overpasses |
| **One Continuous Loop** | Crash -> instant reset -> autopilot -> resume; no loading, no hard restarts |

---

## Gameplay

Experience the ultimate **endless highway game** - a **chill driving experience** through neon-lit procedural highways.

1. Drive endlessly on procedurally generated freeway
2. Steer smoothly between lanes, speed up/down, handbrake drift
3. Avoid/pass traffic, hazards, emergency vehicles
4. Small hits damage vehicle -> handling degradation -> component failures
5. Large hit, total failure or a slide you can't catch -> crash -> slow motion -> fade -> score summary -> autopilot reset -> resume

**There is no top speed.** Every run carries you at a pace that keeps climbing (about 195 km/h after two minutes, 340 km/h after four) with nothing to slow you down: throttle adds speed you keep, the brake only trims it so far. The car goes light as it gets faster while corners and lane changes ask more of the tyres, until the momentum outruns the grip, the rear steps out and you either catch it or lose control.

Whether you're looking for a **night driving simulator** to unwind or a **vaporwave driving simulator** to test your reflexes, Nightflow delivers both.

**Win Condition:** Highest score/distance before debilitating crash.

**Critical Rule:** No scene reloads. Ever.

**The car never stops.** Menus and the crash sequence are overlays on a world that keeps moving: the autopilot drives under the title screen, through the pause menu and after every crash, and the moment you touch the controls the wheel is yours and the score starts counting. Walk away for fifteen seconds, or pause, and the autopilot takes over again with your run frozen until you come back, still carrying its speed (up to ~300 km/h; less on worn tyres).

---

## Features

| Feature | Description |
|---------|-------------|
| **Reflections** | Screen-space reflections, distance-based headlight/emergency light effects |
| **Multiplayer (Deferred)** | Ghost racing, spectator mode, leaderboards (framework scaffolding only — deferred to v0.3.0, no transport layer or backend) |
| **Procedural City** | GPU-light buildings with aggressive LOD (256 buildings, 512 impostors) |
| **Advanced Damage** | Component-level failures (suspension, steering, tires, engine, transmission) |
| **Soft-Body Deformation** | Spring-damper physics for visual mesh deformation |
| **Force Feedback** | Logitech wheel support with dynamic force feedback |
| **Daily Challenges (Deferred)** | Procedurally generated challenges (deferred to v0.2.0) |
| **Adaptive Difficulty** | Skill-based scaling for traffic, hazards, and emergency vehicles |

---

## Controls

| Input | Function |
|-------|----------|
| Analog Steer | Tap for one lane, hold to keep going, a light touch leans inside the lane. The lanes hold the car loosely |
| Throttle | Boost above the run's pace (no top speed; speed you gain is speed you keep) |
| Brake | Trim speed, never below 70% of the pace (halves the risk multiplier) |
| Handbrake | Drift/spin (maintains forward velocity >= 8 m/s); riskier the faster you go |

**Wheel Support:** Full Logitech SDK integration with force feedback effects.

**Phones and Tablets:** The browser version has buttons on the screen: two arrows side by side for the left thumb, `E-BRAKE`, `BRAKE` and `GAS` side by side for the right one, and pause in the top right corner. `E-BRAKE` is the handbrake while the car is slow; at speed it only brakes. Held sideways, a phone shows more of the road.

---

## Documentation

For complete technical specifications, see the [Master Spec Sheet](SPEC-SHEET.md).

The specs are organized into focused documents:

| # | Document | Description |
|---|----------|-------------|
| 01 | [Architecture](specs/01-architecture.md) | ECS entities, components, systems, execution order |
| 02 | [Vehicle Systems](specs/02-vehicle-systems.md) | Movement, lane magnetism, drift/yaw, component health |
| 03 | [Track Generation](specs/03-track-generation.md) | Hermite splines, forks, tunnels, overpasses |
| 04 | [Traffic & AI](specs/04-traffic-ai.md) | Lane decisions, emergency vehicles, yielding |
| 05 | [Hazards & Damage](specs/05-hazards-damage.md) | Impulse physics, component failures, cascade damage |
| 06 | [Camera & Rendering](specs/06-camera-rendering.md) | Visual style, reflections/SSR, city generation |
| 07 | [Audio](specs/07-audio.md) | Synthesized sound, engine, sirens, music layers, mix |
| 08 | [Scoring & Progression](specs/08-scoring-progression.md) | Score formula, difficulty scaling, challenges |
| 09 | [UI Systems](specs/09-ui-systems.md) | HUD, autopilot, replay, spectator modes |
| 10 | [Parameters](specs/10-parameters.md) | Complete tuning values reference |
| 11 | [Roadmap](specs/11-roadmap.md) | MVP phases, implemented features |

---

## Project Structure

```
src/
├── Components/         ECS component definitions
│   ├── Core/           Transform, velocity components
│   ├── Vehicle/        Player input, autopilot, steering, drift state
│   ├── Damage/         Zone damage, component health, soft-body
│   ├── Scoring/        Score session, risk multiplier
│   ├── Network/        Multiplayer (framework only, deferred to v0.3.0)
│   ├── Lane/           Lane following, splines
│   ├── AI/             Traffic AI components
│   ├── World/          City building components
│   ├── Presentation/   Rendering, particles, reflections/SSR
│   ├── Audio/          Audio state components
│   ├── Signaling/      Off-screen warning signals
│   ├── UI/             UI state components
│   ├── Input/          Force feedback components
│   ├── Replay/         Recording/playback components
│   ├── Challenge/      Daily challenge components
│   └── Ambient/        Environment ambient components
├── Systems/            ECS system logic
│   ├── Simulation/     Movement, collision, damage, scoring
│   ├── Presentation/   Camera, rendering, particles, mesh generation
│   ├── Audio/          Engine, collision, siren, ambient, music, interface
│   ├── UI/             HUD, screen flow, warnings, performance stats
│   ├── Network/        Ghost racing, spectator, leaderboards (framework only)
│   ├── World/          City generation, LOD, lighting
│   ├── Core/           Game state, mode, world initialization
│   └── Initialization/ Bootstrap system
├── Tags/               Entity tag components
├── Buffers/            Dynamic buffer element data
├── Archetypes/         Entity archetype definitions
├── Input/              Input management, wheel support, force feedback
├── Rendering/          Reflections/SSR, wireframe, post-processing, skyline
├── Audio/              Mix, sound bank, synthesizer (Synth/)
├── Config/             Game constants, gameplay config, visual/audio config
├── Save/               Save/load system
├── UI/                 UI controllers
├── Editor/             Setup wizard, editor tools
├── Materials/          Shader materials
├── Shaders/            Custom shaders
└── Utilities/          Spline math, vehicle models, road grid, helpers

specs/                  Technical specification documents
build/                  Build system and scripts
```

---

## Key Constants

| Parameter | Value | Purpose |
|-----------|-------|---------|
| `LaneWidth` | 3.6 m | Standard freeway lane width |
| `MinForwardSpeed` | 8 m/s | Minimum speed (spins never stall) |
| `MaxForwardSpeed` | 80 m/s | Reference speed (no cap: momentum builds until you lose control) |
| `MaxDamage` | 100 | Crash threshold |
| `SegmentLength` | 200 m | Unit of the next two, and the length of a perfect segment; the pieces of the road are 43-194 m long |
| `SegmentsAhead` | 5 | Road ahead of the car (1 km) |
| `SegmentsBehind` | 2 | Road kept behind the car (400 m) |

---

## Quick Start

The project includes a one-click setup wizard. See `src/Editor/NightflowSetupWizard.cs` for automatic project configuration.

### Build Commands

```batch
# Build game only
build.bat

# Build game + create installer
build.bat --installer
```

```bash
# Build the browser version (WebGL 2) from source with Unity 2022.3
build/build-webgl.sh
```

See [Build System](build/README.md) for complete build documentation.

---

## Architecture Highlights

- **195 C# Files** across a modular ECS architecture
- **70+ Systems** organized by function (Simulation, Presentation, Audio, UI, Network, World)
- **21 Component Files** defining 60+ component types
- **Burst Compiled** hot paths for performance
- **Deterministic Simulation** for replay playback (ghost racing and network replication deferred)
- **No Havok Dependency** - custom impulse-based physics

---

## Related Repositories

Part of the **Game Development** collection. Check out these connected projects:

| Repository | Description |
|------------|-------------|
| [Shredsquatch](https://github.com/kase1111-hash/Shredsquatch) | 3D first-person snowboarding infinite runner - a SkiFree spiritual successor |
| [Long-Home](https://github.com/kase1111-hash/Long-Home) | Atmospheric indie narrative game built with Godot |

---

## License

Copyright (c) 2025-2026 Kase Branham. All rights reserved.

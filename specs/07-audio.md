# Audio Specification

> Part of the [Nightflow Technical Specification](../SPEC-SHEET.md)

---

## Overview

Every sound and all music are synthesized in code when the game starts; the repository contains no recordings. The audio systems decide what should be heard and how loud, from gameplay state (speed, load, damage, contact, environment). `AudioManager` only mixes and plays it.

```
Audio systems (Burst) → audio components + OneShotAudioRequest buffer → AudioManager → AudioSources
                                       Synth/ → SoundBank (clips) ──────────┘
```

### Audio Systems

| System | File | Purpose |
|--------|------|---------|
| AudioSystem | `src/Systems/Presentation/AudioSystem.cs` | Finds the zone the player is in (open road, tunnel, overpass) |
| AudioListenerSystem | `src/Systems/Audio/AudioListenerSystem.cs` | Position and velocity of the listener |
| EngineAudioSystem | `src/Systems/Audio/EngineAudioSystem.cs` | Engine (`EngineSound`), tires and wind |
| CollisionAudioSystem | `src/Systems/Audio/CollisionAudioSystem.cs` | Impacts (`ImpactSound`), scraping, cars passing by |
| SirenAudioSystem | `src/Systems/Audio/SirenAudioSystem.cs` | Emergency vehicle sirens with doppler |
| AmbientAudioSystem | `src/Systems/Audio/AmbientAudioSystem.cs` | Road ambience and tunnel echo |
| MusicSystem | `src/Systems/Audio/MusicSystem.cs` | Track per screen, intensity layers on the road |
| UIAudioSystem | `src/Systems/Audio/UIAudioSystem.cs` | Menu, score and warning sounds |

---

## Synthesis

| File (`src/Audio/Synth/`) | Sounds |
|------|---------|
| `VehicleSounds.cs` | Engine at four speeds, tire roll and skid, wind, passing car, lane change |
| `ImpactSounds.cs` | Light, medium and heavy impacts (three takes each), scraping, glass |
| `SirenSounds.cs` | Police, ambulance, fire |
| `AmbientSounds.cs` | Open road, distant traffic, tunnel |
| `InterfaceSounds.cs` | Menu, score, multiplier, near miss, damage warning, game over, high score |
| `MusicSynth.cs` | Menu, gameplay (base, low, high) and terminal music |
| `Dsp.cs`, `SynthClip.cs` | Oscillators, filters, noise, loop crossfades, levelling |

- The synth is plain C# without engine types, and deterministic: the same seed gives the same sound.
- `SoundBank` spreads the work over frames (`AudioManager.synthesisBudget`, 5 ms per frame), menu sounds first. A sound that is not ready yet is skipped or fades in when it is; the menu music plays on until all gameplay layers are ready.
- Sounds of the world are mono, interface sounds and music are stereo. `NightflowAudio.jslib` depends on this (see [Browser output](#browser-output)).

### Using recordings

An `AudioClipCollection` asset (Create > Nightflow > Audio Clip Collection) assigned to `AudioManager` replaces synthesized sounds. Every slot is optional; empty ones stay synthesized. For engine recordings, set `engineRecordedRPM` to the speeds they were recorded at.

---

## Engine

`EngineSound` turns road speed and throttle into an engine with six gears. The gearbox exists only in the sound.

| Parameter | Value |
|-----------|-------|
| Idle / maximum | 950 / 7,600 rpm |
| Recorded speeds of the four layers | 950, 2,200, 4,200, 6,800 rpm |
| rpm per m/s, gears 1-6 | 528, 285, 185, 132, 97, 62 |
| Top gear above 4,700 rpm | Bends toward the maximum without reaching it: there is no top speed |
| Shift up | 3,000 rpm (no load) to 7,000 rpm (full load) |
| Shift down | 1,400 rpm (no load) to 3,000 rpm (full load) |
| Shortest time in a gear | 0.5 s |
| Throttle cut during a shift | 0.14 s |
| Damage | Runs up to 15% flat |

- Neighbouring layers crossfade at constant power; each is pitched by `rpm / recorded rpm`.
- Load (throttle and acceleration) drives the volume and when it shifts.
- The engine dies in a crash and starts again with the next run.

## Tires and Wind

| Sound | Volume | Pitch |
|-------|--------|-------|
| Roll | Full from 40 m/s | `min(0.75 + v / 160, 1.6)` |
| Skid | From 75% to 115% grip usage, or the slip angle in a slide | 0.85-1.1 |
| Wind | `1 - exp(-(v / 70)²)` | `min(0.8 + 0.3 · v / 70, 1.8)` |

The tires start to complain before the grip limit, so the sound is a warning.

---

## Impacts

| Contact | Sound |
|---------|-------|
| Traffic below 4 m/s closing speed, cones, loose tires | Light |
| Traffic from 4 m/s, debris | Medium |
| Traffic from 13 m/s, barriers, crashed cars, any crash that ends the run | Heavy |

- A heavy impact from 18 m/s, and every crash, also breaks glass, and briefly pulls the music down.
- Scraping lasts as long as two cars stay in touch or the car slides along something.
- A car passing 1.6-6.5 m to the side, at 6 m/s or more relative speed, is heard once, starting 0.3 s before the two are level.
- World sounds keep their direction from the listener while they play: at speed, the camera would leave them behind before they are over.

---

## Sirens

| Vehicle | Pattern |
|---------|---------|
| Police | Slow wail, 4.4 s: climbs quickly, falls back slowly |
| Ambulance | Fast yelp, three a second |
| Fire | Low mechanical siren with blasts of a two-note air horn |

| Parameter | Value |
|-----------|-------|
| Audible up to | 300 m |
| Volume | `(1 / (1 + d / 25))^1.5`, fading out over the last 80 m |
| Doppler | `1 + approach / 343 · 2`, limited to 0.7-1.4 (exaggerated) |
| Sirens at once | 4 |
| Vehicle removed while audible | Fades out over about 2 s in the direction it was last in |

Half of the emergency vehicles are police; ambulances and fire engines share the rest.

---

## Surroundings

| Zone | Open road | Distant traffic | Tunnel drone | Echo |
|------|-----------|-----------------|--------------|------|
| Open road | 100% | 100% | - | - |
| Under an overpass | In between, for the moment it lasts | | | |
| Tunnel | 10% | 20% | 100% | 100% |

---

## Music

120 BPM, 16 bars (32 s), all parts equally long and in the same key, so they stay in time and fade into each other. The gameplay layers start at the menu music's position.

| Screen | Music |
|--------|-------|
| Menus, pause | Menu |
| Driving | Base, plus low and high layers by intensity |
| Impact and shake of a crash | None |
| Fade out and summary | Terminal |

### Intensity

```
intensity = 0.85 · SpeedFeel(v) + 0.35 · (multiplier - 1) / 4 + 0.2 · damage
```

| Layer | Volume |
|-------|--------|
| Base | Always |
| Low (pads, melody) | 100% at intensity 0.3, 35% from 0.7 |
| High (drums, arpeggios) | From about 0.46, 100% from 0.7 |

Near misses and emergency vehicles lift the intensity for a few seconds.

---

## Interface

| Event | Sound |
|-------|-------|
| Menu selection, back, pause, resume | One each |
| Every 1,000 points | Tick, at most once a second |
| Multiplier reaches a new whole number | Chime, higher with each step but always in the key of the music |
| Multiplier drops sharply without a hit | Falling chime |
| Near miss, slide save | Ding |
| Damage critical, component failure | Warning, repeated every 6 s |
| Run over, new high score | One each |

`UIAudioSystem` plays the sounds of menus that open or close, of PRESS START and of the steps through the main menu. Any other click, such as on a setting or on RETRY, which closes no menu, goes straight to `AudioManager.PlayInterface`.

---

## Mix

| Situation | Effect |
|-----------|--------|
| Menu or pause | World at 30% (it keeps moving behind the menu) |
| Crash summary | World at 12% |
| Crash slow motion | World pitch follows the time scale, down to -45% |
| Window in the background | Silent, if "mute in background" is on |

Volume settings: master, music, effects, engine, ambience, interface. They can be heard while the slider moves. When the output device changes, `AudioManager` synthesizes its clips again, because Unity forgets them. The levels between the sounds are constants at the top of `AudioManager`.

### Browser output

Unity's browser audio has no mixer, effects or limiter. `src/Plugins/WebGL/NightflowAudio.jslib` adds, between Unity and the speakers:

- A tunnel echo for mono clips, that is, for the world but not for music and interface
- A limiter, so that a crash over loud music does not distort
- Silence while the tab is hidden, and a resume on the first key press as well as on a click
- When the page is visible again, a resume of the sound, which phones may have stopped for a call or another app

While the window has lost the focus, `AudioManager` mutes the game (MUTE IN BACKGROUND).

Browsers keep sound off until the first click or key press. `AudioManager` starts nothing before that (`AudioOutput.IsRunning`), because Unity plays loops that were waiting at the wrong speed.

On other platforms the same calls do nothing: there is no tunnel echo or limiter unless mixer groups with those effects are assigned to `AudioManager`.

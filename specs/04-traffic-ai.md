# Traffic & AI Specification

> Part of the [Nightflow Technical Specification](../SPEC-SHEET.md)

---

## Traffic AI Lane-Change Decision

Continuous lane desirability scoring — cars "slide downhill" in a desirability landscape.

### Lane Candidates

For current lane index i, candidates are:
```
L = {i-1, i, i+1}
```

Filtered by:
- Lane existence
- Merge legality
- Barrier presence

### Lane Score Function
```
S_i = w_s·S_speed + w_d·S_density + w_e·S_emergency + w_h·S_hazard + w_p·S_player + w_m·S_merge
```

All terms normalized to [0, 1].

### Score Terms

| Term | Formula | Description |
|------|---------|-------------|
| Speed Advantage | `S_speed = clamp(v_i/v_t, 0, 1)` | Prefer lanes allowing target speed |
| Density | `S_density = e^(-k_d × n_i)` | Avoid crowded lanes |
| Emergency Pressure | `S_emergency = 1 - u` | Avoid emergency vehicle lanes |
| Hazard Avoidance | `S_hazard = clamp(d_h/d_safe, 0, 1)` | Avoid hazards ahead |
| Player Proximity | `S_player = clamp(d_p/w_lane, 0.3, 1)` | Avoid crowding player |
| Merge Logic | `S_merge = l_valid × (1 - d_m/d_merge)` | Early, smooth merges |

### Decision Hysteresis
```
Change allowed only if: ΔS > θ (threshold = 0.15)
```

Prevents jitter.

### Commitment Lock
```
Lock time = 1.2s during lane change
```

Prevents mid-change dithering.

### Default Weights

| Weight | Value |
|--------|-------|
| Speed | 0.35 |
| Density | 0.25 |
| Emergency | 0.4 |
| Hazard | 0.3 |
| Player | 0.15 |
| Merge | 0.3 |
| Threshold | 0.15 |
| Lock time | 1.2 s |

---

## Emergency Vehicle System

### Detection Space (Rear Influence Cone)
```
d_f = D · F (behind if < 0)
d_l = D · R (lateral offset)

Detection if:
  d_f < 0 AND |d_l| < w_detect AND |d_f| < d_max
```

Two lanes over (7.2 m) is right at the edge of the cone (built: 7 m). It is 2 m wider while a vehicle is detected, so that the warnings do not blink there.

### Urgency Scalar
```
u = clamp(1 - |d_f|/d_max, 0, 1)
```

This single scalar drives:
- Light intensity
- Audio volume
- Steering pressure
- Scoring penalties

### Avoidance Offset
```
dir = -sign(d_l)
x_avoid = dir × min(k_a × u × w, x_max)

Player override:
  m_player = clamp(1 - |s|, 0.3, 1)
  x_avoid *= m_player
```

The cap x_max (0.7 m) keeps the car clear of whatever drives or stands in the next lane, a hazard on its near edge included: the yield happens without the player steering, so it must never cause a collision.

### Escalation Logic
```
If u > 0.6 AND time > 1.5s AND no lane change:
  - Emergency initiates aggressive overtake
  - Flash rate increases
  - Audio spikes
  - Score multiplier decays: M ← M × (1 - 0.1 × u × Δt)
```

No instant fail.

As built: escalation only raises the flash rate. The emergency vehicle goes around the player as soon as there is a way, escalated or not (see "Driving Through Traffic").

### Warning and Yielding, as built

Both go by the time until the emergency vehicle is right behind the player. What counts is the speed it is actually doing, without the extra it drives further back to make up for lost time. The warning comes on 2 s before that, stays on while the emergency vehicle is less than 40 m behind, and lasts at least 1.5 s. One that waits further back, or falls back by 3 m/s or more, does not set it off; one that tries to get past and has to break off can, for a moment. The player's car starts to ease aside at 4 s and stays aside while the warning is on; the offset is never more than u allows.

### Collision Rules (Fairness)

Only crash if:
- Player is braking
- OR speed < threshold
- OR vehicle is already damaged

Otherwise:
- Heavy shake
- Forced lane displacement
- Score ends (the risk multiplier drops to 0; the run goes on)

Emergency vehicles should feel invincible, not lethal.

As built (`VehicleContact`, `VehicleCollisionSystem`): "braking" is the brake pedal, the speed threshold is 20 m/s and "already damaged" is more than 60% of the crash threshold. Of its rams, only one from behind can wreck the player. The forced lane change is as quick as one the player steers (spec 02) and only goes into a lane with room for a timed one (0.45 to 1 s) plus 1.25 s to react to a slower car or a hazard ahead. Without such a lane the player keeps the lane: the emergency vehicle stays behind the bumper and changes lanes itself. One that touches the player's doors drives on past. A paused or idle run keeps its risk multiplier.

One that is held up can be slower than the player. Running into the back of it is like running into any other car (see "Traffic Collisions"), except that it is not pushed ahead (the player drops back to its speed) and that it costs the risk multiplier.

### Driving Through Traffic

> **Source:** `src/Systems/Simulation/EmergencyVehicleSystem.cs`, `src/Systems/Core/WayThrough.cs`

- An emergency vehicle wants to go 162 km/h, or 43 km/h or a quarter more than the player, whichever is fastest. More than 60 m behind the player it goes faster still, by up to 108 km/h, to make up for lost time
- It picks its lanes by the same look ahead that keeps the road open for the player (see "Leaving a way through"): 6 s ahead, around cars, hazards, other emergency vehicles and the player. Cars it would only reach in more than 2 s do not count: they will have made room by then. One that is changing lanes is out of its old lane after 1 s
- It changes lanes only if that gets it further than its own lane does. It waits if changing later gets it further still, or just as far while its own lane is clear for longer than the new one
- For 2.5 s from the start of a lane change it changes again only if its new lane is blocked within 1.5 s, or so soon that it would have to brake. Cones and debris do not count then
- What it cannot get around it follows, 1.5 m off the bumper (plus 0.2 s behind the player). It never moves into another vehicle, a barrier or a wreck. It brakes late while there is a way around them, earlier if there is none, and not at all for somebody in the lane it is leaving if it is out of there first
- Cones, debris and loose tyres it avoids too, but it drives over them if there is no way around them
- The player is the exception: brake in front of one or give it no time, and it can ram. A player who holds the lane is followed until there is a way round
- One that has been held up ahead of the player does not pull out in front of them when they are less than 10 m plus 2.5 s behind. It pulls out in front of faster cars only if they can still brake behind it
- One that the player overtakes again does not come past a second time: it leaves the road 25 m behind the player

A fast player leaves the traffic behind, and an emergency vehicle has to come through all of it. So while one is behind the player, cars are taken off the road 25 m behind the player instead of 60 m, and hazards instead of 50 m. Nobody sees that: the camera is never more than 20 m behind the car, not even after a crash. The emergency vehicle knows it: cars and hazards that will be gone when it gets there do not count. If the traffic around the player leaves it no way through, it waits on the empty road, some 33 m back; if only the player holds it up, it comes up to the bumper.

---

## Traffic Collisions

> **Source:** `src/Systems/Core/VehicleContact.cs`, `src/Systems/Simulation/VehicleCollisionSystem.cs`

- A hit counts by **closing speed**, not by the player's speed: tapping a car at 60 m/s that drives 55 m/s is a 5 m/s hit
- Below 2 m/s the cars only push each other apart
- Up to 25 m/s the hit dents the car (severity 0.9) and costs 30% of the closing speed
- Above 25 m/s it wrecks the car: crash reason `VehicleCollision`
- The other car is knocked up to the player's speed and then changes lanes to get out of the way
- The same car can hurt the player again 0.5 s after the two have parted: cars that stay in touch are still in the same hit
- Hits below 5 m/s dent the car but wear no components
- Cars pushed sideways stop at the barrier
- Cars never overlap with the player: the other car gives way, also to a wreck coasting through the crash sequence. Only behind an emergency vehicle, or where the barrier leaves the other car no room, it is the player who gives way
- A car that is knocked ahead cannot always brake in time. It then goes through what is in front of it: a slower vehicle, an emergency vehicle included, or a wreck

### Leaving a way through

Hazard rows are placed so that a lane stays open (spec 05), but moving cars line up on their own. Five times a second `WayThrough` looks 6 s ahead and tries every sequence of timed lane changes there is room for. The player, steering by hand, needs no more time than that and less room. If none gets the player through, the car whose absence would open a way hurries on (up to 1.6 times its cruise speed) or changes lanes.

Traffic also keeps its distance to the car ahead, the player included, and only changes into a lane with room for it. The player coming up from behind counts from 2.5 s away. It moves over for a hazard in its lane and for a siren behind it, for a siren never into the lane of a player coming up from behind. If it cannot get out of the lane of a wreck or barrier, it stops in front of it until there is room to pull out.

### Default Parameters

| Parameter | Value |
|-----------|-------|
| Detection distance | 120 m |
| Detection width | 6-8 m, 2 m more while a vehicle is detected |
| Avoid strength | 0.8 |
| Avoid offset, at most | 0.7 m |
| Warning time | 2 s |
| Player min override | 0.3 |
| Light intensity boost | ×3 |

---

## Traffic Yielding Behavior

```
If emergency urgency u > 0.7:
  v_f ← v_f × (1 - 0.3u)
  Prefer outermost lane
```

Traffic yields and clears wave naturally — emergent behavior with no extra AI logic.

As built (`TrafficAISystem`):

- Cars react to every emergency vehicle on the road. How much they slow down depends on the closest one
- A car in the lane an emergency vehicle drives in, or is changing to, leaves it from 5 s before it is caught. Until it has room to, it speeds up by 30% instead of slowing down
- If the look ahead finds no way through for an emergency vehicle, the car whose absence would open one makes room, as it does for the player
- No car pulls out in front of an emergency vehicle that is less than 3 s behind, and none appears in its lane less than 4 s ahead of it

---

## Emergent Behaviors

The scoring system produces these behaviors "for free":
- Natural lane waves
- Emergency clearing corridors
- Traffic bunching before hazards
- Player gets breathing room
- No AI cheating
- Fully deterministic replay

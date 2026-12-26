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

As built (`VehicleContact`, `VehicleCollisionSystem`): "braking" is the brake pedal, the speed threshold is 20 m/s and "already damaged" is more than 60% of the crash threshold. Only a hit from behind can wreck the player. The forced lane change takes as long as the player's own at that speed (0.45 to 1 s) and only goes into a lane with room for it plus 1.25 s to react to a slower car or a hazard ahead. Without such a lane the player keeps the lane: the emergency vehicle stays behind the bumper and changes lanes itself. Going around the player, it never picks the lane the player is making for, and the one the player is still leaving only when there is no other way round. One that touches the player's doors drives on past. A paused or idle run keeps its risk multiplier.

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
- Cars never overlap: the other car gives way, also to a wreck coasting through the crash sequence

### Leaving a way through

Hazard rows are placed so that a lane stays open (spec 05), but moving cars line up on their own. Five times a second `WayThrough` looks 6 s ahead and tries every sequence of lane changes the steering allows. If none gets the player through, the car whose absence would open a way hurries on (up to 1.6 times its cruise speed) or changes lanes.

Traffic also keeps its distance to the car ahead, the player included, and only changes into a lane with room for it. The player coming up from behind counts from 2.5 s away. It moves over for a hazard in its lane and for a siren behind it, for a siren never into the lane of a player coming up from behind.

### Default Parameters

| Parameter | Value |
|-----------|-------|
| Detection distance | 120 m |
| Detection width | 6-8 m |
| Avoid strength | 0.8 |
| Avoid offset, at most | 0.7 m |
| Warning time | 1.5 s |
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

---

## Emergent Behaviors

The scoring system produces these behaviors "for free":
- Natural lane waves
- Emergency clearing corridors
- Traffic bunching before hazards
- Player gets breathing room
- No AI cheating
- Fully deterministic replay

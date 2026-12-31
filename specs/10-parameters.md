# Implementation Parameters Reference

> Part of the [Nightflow Technical Specification](../SPEC-SHEET.md)

Complete reference of all tuning values and defaults. Source files are noted for each section to enable cross-referencing with the implementation.

---

## Core Game Constants

> **Source:** `src/Config/GameConstants.cs`

| Parameter | Value | Purpose |
|-----------|-------|---------|
| LaneWidth | 3.6 m | Standard freeway lane width |
| DefaultNumLanes | 4 | Lanes per road |
| MinForwardSpeed | 8 m/s | Never stalls (critical rule) |
| MaxForwardSpeed | 80 m/s | Reference "fast" speed (not a cap: there is no top speed) |
| MaxPlausibleSpeed | 400 m/s | Save-data sanity bound for recorded speeds |
| MaxDamage | 100 | Crash threshold |
| SegmentLength | 200 m | Unit of the next two, and the length of a perfect segment (spec 08); the pieces of the road are 43-194 m long |
| SegmentsAhead | 5 | Road ahead of the car (1 km) |
| SegmentsBehind | 2 | Road kept behind the car (400 m) |

---

## Momentum (no terminal velocity)

> **Source:** `src/Systems/Core/VehicleDynamics.cs` (rules), `src/Systems/Simulation/VehicleMovementSystem.cs`

`pace(t, d) = 25 + 0.25 × t² / (t + 30) + 0.0012 × d` (t = seconds driven this run, d = metres driven). There is no top speed and no drag: off the pedals the car is pulled up to the pace, throttle boosts above it, the brake trims down to the floor, and speed you gain is speed you keep.

| Parameter | Value |
|-----------|-------|
| Pace at run start | 25 m/s (90 km/h) |
| Pace climb (eased in over 30 s) | 0.25 m/s per second |
| Pace per metre driven | 0.0012 m/s |
| Pull toward the pace | 0.8/s of the gap, max 3 m/s² |
| Throttle boost | 7 / (1 + v / 25) m/s² (never zero) |
| Brake | 25 m/s² |
| Momentum floor (brake limit) | 70% of the pace (a held brake trails it as it rises) |
| Redline mode | pace climb ×1.3, throttle boost ×1.6 |
| Freeflow mode | no pace climb, no floor |
| Collision speed penalty | 30% of impact speed |

Cruising at the pace: ~195 km/h after 2 min, ~265 km/h after 3 min, ~340 km/h after 4 min, ~420 km/h after 5 min, ~505 km/h after 6 min. Full throttle reaches 360 km/h in ~40 s.

## Grip & Loss of Control

> **Source:** `src/Systems/Core/VehicleDynamics.cs`, `src/Systems/Simulation/LaneMagnetismSystem.cs`, `src/Systems/Simulation/CrashSystem.cs`

`grip(v) = 32 × tyres × suspension / (1 + (v / 140)²)` m/s², `load = v² × curvature / 3 + LaneLoad(v) × sideways acceleration` (the road leans into its bends and takes the other two thirds), `LaneLoad(v) = 0.5 × max(0, v − 20) / 40`. Usage = load / grip (smoothed at 12/s). Past usage 1 the tyre force is scaled back by the usage (the car runs wide), the alignment torque fades (`1 / (1 + 4 × excess)`) and an oversteer torque (`6 × excess × v / 40`) steps the rear out. The run ends (`LOST CONTROL`) when the slip angle passes the limit for the speed.

| Parameter | Value |
|-----------|-------|
| Grip at low speed | 32 m/s² |
| Lift speed (grip halves) | 140 m/s |
| Worn / failed tyres | 70% / 55% |
| Worn / failed suspension | 90% / 80% |
| Handbrake grip | 35% |
| Autopilot grip | 200% of the car's own (with the hold speed below and its calm lane changes, its dodges stay below the tyre squeal) |
| Suspended-run hold speed | 85 m/s × √(grip share) (~63 m/s on failed tyres), never below 35 m/s; a run paused faster is brought down at 8 m/s² (the comfort rate below it is 4 m/s²) |
| Autopilot lane change | the duration below (Timed Lane Change) up to 60% of the hold speed, easing to 1 s by 75% of it; above the hold speed longer in step with the speed, up to 2.5 s; asked again every frame while the lane is blocked; cooldown 1.6 s from the start of a change |
| Traction warning | usage 0.85 (off below 0.75) |
| Survivable slip | any below 35 m/s, easing to 0.85 rad (~49°) at 75 m/s and above |

Where it bites: just holding the lane takes about half the grip, up to three quarters for a player who suddenly stays on the gas, because bends are built for the speed the car will have there (spec 03). Lane changes start to slide at ~78 m/s in the sharpest bends and at ~108 m/s on a straight, and to spin out at ~125 and ~140 m/s; handbrake drifts are survivable up to ~55 m/s.

---

## Player Steering

> **Source:** `src/Systems/Core/PlayerSteering.cs`, `src/Systems/Simulation/SteeringSystem.cs`, `src/Input/SteeringKeys.cs`

The driver's hands move the car while the player drives (spec 02).

| Parameter | Value |
|-----------|-------|
| A press | past 0.35, until back below 0.28 |
| Analog in-lane lean | up to 0.9 m below that, eased at 6/s |
| Sideways speed | up to 8 m/s, at most a quarter of the forward speed; a quarter faster at sensitivity 2 |
| Sideways acceleration | 70% of the grip / LaneLoad(v), 18.4 to 40 m/s²; takes up the speed asked for at 20/s |
| Settling in a lane | brakes at 16 m/s² (24 at sensitivity 2), eases in at 5/s |
| Going home after a lean | 4 m/s |
| A lane crossed with the wheel held | half the speed in its middle, let go from 0.6 to 1.5 m past it |
| Furthest ahead of the car | 2 lanes |
| A press the other way | back to the lane the car came from; to the one beyond it within a quarter of a lane of its middle, or within half a lane while the car only waits for room; also if something comes up in the lane it came from in less than 1 s (2 s while it only waits) and it gets across in front of it |
| Furthest from the centre line | 6.0 m |
| A tap waits for room | 0.6 s, up to 1.5 s if the gap opens by then, and while something in the car's own path is less than 2 s ahead |
| Two taps while it waits | two lanes if they are at most 0.4 s apart; a later one only repeats the first, also up to 0.25 s after the car has gone |
| Air to others | 0.25 m beside, 0.5 m in front and behind |
| Look-ahead away from the driver's side, and for whoever comes from behind | 1.2 s; 2 s for what the car drives up to at more than 8 m/s |
| Time to get across | the way at full sideways speed, 0.05 s to answer the wheel, and what is lost until the car goes that fast |
| Nose straight again | 0.4 s after the car has moved over |
| Pushing past a traffic car | when something it closes in on at more than 8 m/s is less than 1 s ahead, the car cannot get clear of it in the room there is, and the gap would open less than 0.35 s before that; at least 0.3 m of doors against doors |
| Handbrake | takes a lane change under way out of the driver's hands from 0.3 rad (17°) of yaw |

---

## Lane Magnetism

> **Source:** `src/Systems/Simulation/LaneMagnetismSystem.cs`, `src/Systems/Core/VehicleDynamics.cs`

Critically damped spring toward the lane target (and the lane-change blend's velocity, so timed lane changes don't lag). It holds the car while the autopilot drives, and weakly in a handbrake slide or a drift. Integrated in sub-steps of at most 1/120 s, as the player's steering is, so both behave the same at any frame rate. The in-lane lean and the emergency yield move the target's position only (their rate is never fed to the spring's damper).

| Parameter | Value |
|-----------|-------|
| omega | 8.0 |
| v_ref | 40 m/s |
| Max lateral speed of the spring | 6 m/s (10 m/s sliding, 15 m/s drifting) |
| Edge stiffness | 60 |
| Soft zone | 85% of half the road width |
| Emergency yield | moves at most 1.5 m/s, never aims within 0.5 m of the soft edge; holds still while a timed lane change is in flight; a change the way it points takes it over (it fades with the blend, its rate fed to the spring), one pointing back at the old lane stays applied |
| Magnetism strength | 1.0 (side damage reduces it) |
| Fork magnetism | eases to 70% across a fork, back to 100% at 1/s after it |

---

## Timed Lane Change

> **Source:** `src/Systems/Core/HazardPlacement.cs`, `src/Systems/Core/WayThrough.cs`

The autopilot's, traffic's and emergency vehicles'.

| Parameter | Value |
|-----------|-------|
| Base duration | 0.6 s |
| Min duration | 0.45 s |
| Max duration | 1.0 s |
| Lane width | 3.6 m |
| Blocking window ahead | 12 m + closing speed × lane-change time |
| Blocking window behind | 10 m + closing speed × 1.5 s |

---

## Drift / Yaw

> **Source:** `src/Systems/Core/VehicleDynamics.cs`, `src/Systems/Simulation/VehicleMovementSystem.cs`

| Parameter | Value |
|-----------|-------|
| Min forward speed | 8 m/s |
| Steering gain (k_s) | 1.2 |
| Drift gain (k_d) | 2.5 |
| Recovery gain (k_r) | 2.0 |
| Alignment stiffness | 40 rad/s² per rad of slip |
| Yaw damping | 9/s at 40 m/s, × sqrt(40 / v) (min 45%): twitchier at speed |
| Handbrake alignment | 15% |
| Max yaw rate | 6 rad/s |
| Slip gain (k_slip) | 1.1 |
| Drift magnetism | 0.3 |

---

## Camera

> **Source:** `src/Systems/Presentation/CameraSystem.cs`

Speed-driven values follow `SpeedFeel(v) = 1 − exp(−max(0, v − 12) / 50)` (~0.5 at 50 m/s, ~0.8 at 90 m/s, still creeping toward 1), so FOV, pull-back, blur, speed lines and audio keep building with no top speed. The camera follows the smoothed direction of travel (not the car's nose), smooths its offset rather than its world position (no speed-proportional lag), and cuts to its chase position whenever the car is reset under the black (crash, RESTART, leaving a run for the menu). Sideways it follows the car at 5/s, at most 1.2 m behind it, and turns with 40% of its sideways motion, so a lane change is seen as the car moving; not in a drift or a crash. All smoothing is exponential (frame-rate independent).

| Parameter | Value |
|-----------|-------|
| Base FOV | 55 degrees |
| Max FOV (asymptote) | 95 degrees (+5 drifting) |
| Narrowest view | 0.6 (width by height; in narrower windows the FOV grows) |
| Base Height | 3 m |
| Base Distance | 8 m |
| Speed Height Bonus | 1.5 m |
| Speed Distance Bonus | 4 m |
| Look Ahead Factor | 0.5 |
| Max Look Ahead | 15 m |
| Heading / Distance / Height / FOV response | 6 / 4 / 4 / 3 per s |
| Look response | 10 per s |
| Acceleration pull-back | 0.12 m per m/s² (max 1.2 m back, 0.8 m in) |
| Speed shake | up to 0.06 m, from 45 m/s |
| Traction shake | up to 0.12 m as usage passes 0.8 |
| Impact shake | up to 0.5 m and 0.035 rad for 0.3 s; E_ref 40, floor 0.25 |

---

## Emergency Vehicles

> **Source:** `src/Systems/Simulation/EmergencyVehicleSystem.cs`

| Parameter | Value |
|-----------|-------|
| Detection distance (d_max) | 120 m |
| Detection width (w_detect) | 6-8 m, 2 m more while a vehicle is detected |
| Avoid strength (k_a) | 0.8 |
| Avoid offset, at most (x_max) | 0.7 m |
| Yielding starts | 4 s before it is right behind the player |
| Warning time (t_warn) | 2 s before it is right behind the player; stays on within 40 m, and at least 1.5 s |
| Player min override | 0.3 |
| Light intensity boost | x3 |
| Escalation threshold | u > 0.6 |
| Yield threshold | u > 0.7 |
| Emergency speed | 162 km/h (45 m/s), at least 12 m/s and 25% more than the player |
| Making up for lost time | 0.25 m/s more per metre beyond 60 m behind the player, at most 30 m/s |
| Acceleration / easing off | 20 / 5 m/s² |
| Braking, planned | 12 m/s², 20 m/s² for a wreck or while there is a way around |
| Braking, at most | 25 m/s² (the player's brakes); harder only if it would otherwise drive into another vehicle or a wreck |
| Gap to the car ahead | 1.5 m, plus 0.2 s behind the player |
| Look-ahead for a lane | 6 s, at its wanted speed or at 10 m/s more than it is doing, whichever is slower; never at less than it is doing |
| Cars that do not count in it | those it would only reach in more than 2 s; in the lane they are leaving, after 1 s |
| Lane change | the timed duration at that speed, 0.7 to 1 s |
| Settles in its new lane | until 2.5 s after the change began, unless that is blocked within 1.5 s or it would have to brake there |
| Pulls out in front of the player | not if they are less than 10 m + closing speed x 2.5 s behind |
| Pulls out in front of faster cars | only if they can brake behind it at 12 m/s² |
| Road cleared while one is behind | from 25 m behind the player |
| Spawn distance behind player | 200 m, at least 20 m from another one |
| Taken off the road | 100 m ahead of the player, 250 m behind, or 25 m behind once it has been past |
| On the road at once | at most 2 |

---

## Hazards / Damage

> **Source:** `src/Systems/Simulation/ImpulseSystem.cs`, `src/Systems/Simulation/DamageSystem.cs`

| Parameter | Value |
|-----------|-------|
| Impulse scale (k_i) | 1.2 |
| Damage scale (k_d) | 0.04 |
| Virtual mass (m_virtual) | 1200 |
| Crash speed (v_crash) | 25 m/s |
| Max damage (D_max) | 100 |
| Min forward speed (v_min) | 8 m/s |
| Yaw kick scale (k_y) | 0.5 |
| Collision invulnerability | 0.5 s |
| Collision speed penalty | 0.3 (30%) |

### Handling Degradation Coefficients

| Effect | Coefficient |
|--------|-------------|
| Front damage -> steering | 0.4 |
| Side damage -> magnetism | 0.5 |
| Rear damage -> slip | 0.6 |

---

## Component Health

> **Source:** `src/Systems/Simulation/ComponentFailureSystem.cs`

| Parameter | Value |
|-----------|-------|
| Failure threshold | 0.1 |
| Front -> Steering ratio | 0.8 |
| Rear -> Transmission ratio | 0.6 |
| Side -> Suspension ratio | 0.5 |
| Total -> Engine ratio | 0.3 |
| Impact -> Tires ratio | 0.4 |
| Cascade failure threshold | 3 components |

---

## Soft-Body Deformation

> **Source:** `src/Systems/Simulation/SoftBodyDeformationSystem.cs`

| Parameter | Value |
|-----------|-------|
| Spring constant | 8.0 |
| Damping | 0.7 |

---

## Traffic AI

> **Source:** `src/Systems/Simulation/TrafficAISystem.cs`

| Weight | Value |
|--------|-------|
| Speed (w_s) | 0.35 |
| Density (w_d) | 0.25 |
| Emergency (w_e) | 0.4 |
| Hazard (w_h) | 0.3 |
| Player (w_p) | 0.15 |
| Merge (w_m) | 0.3 |

| Parameter | Value |
|-----------|-------|
| Decision threshold | 0.15 |
| Lock time | 1.2 s |
| Base traffic density | 3 vehicles/100m |
| Max traffic density | 8 vehicles/100m |
| Base traffic speed | 100 km/h |
| Speed variation | +/- 20 km/h |
| Slow vehicle chance | 15% |
| Lane change chance/sec | 5% |
| Moves over for a hazard or a siren | from 5 s before they meet |
| Stops for a wreck or barrier | 9.5 m before its centre, braking planned at 6 m/s² |
| Pulls out around one | at up to 5 m/s, or at the speed it still has |
| Acceleration / braking | 8 / 12 m/s² |
| Hurries on in front of a siren | 1.3 x cruise |
| Room behind to change lanes | 10 m + closing speed x 1.5 s (the player 2.5 s, a siren 3 s) |
| New car in a siren's lane | at least 15 m + closing speed x 4 s ahead of it |

### Vehicle Contact

> **Source:** `src/Systems/Core/VehicleContact.cs`, `src/Systems/Core/WayThrough.cs`

| Parameter | Value |
|-----------|-------|
| Smallest closing speed that counts as a hit | 2 m/s |
| Closing speed that wrecks the player (traffic, or the back of an emergency vehicle) | 25 m/s |
| Traffic hit severity, also for the back of an emergency vehicle | 0.9 |
| Severity of a ram or shove by an emergency vehicle | 0.3 |
| Emergency ram wrecks below | 20 m/s |
| Emergency ram wrecks above | 60% damage |
| Same car can hit again after | 0.5 s apart |
| Smallest hit that wears components | 5 m/s |
| Time to react after a forced lane change | 1.25 s |
| Look-ahead for a way through | 6 s |
| Give-way speed | up to 1.6 x cruise |
| Traffic on the road | 12 to 30 cars (from 7 for a struggling player), spawned 80 to 500 m ahead; above 50 m/s from 1.6 s of travel to that + 420 m |

---

## Scoring

> **Source:** `src/Systems/Simulation/ScoringSystem.cs`, `src/Systems/Simulation/RiskEventSystem.cs`

| Parameter | Value |
|-----------|-------|
| Cruise multiplier | 1.0x |
| Fast multiplier | 1.5x |
| Boosted multiplier | 2.5x |
| Fast threshold | 30 m/s |
| Boosted threshold | 50 m/s |
| Risk decay | 0.8/s |
| Brake penalty | 50% + 2s delay |
| Base risk cap | 2.0x |
| Min risk cap | 0.5x |
| Points per meter | 1 |
| Points per second | 10 |
| Near miss distance | 2 m |
| Near miss points | 500 |
| Perfect dodge distance | 1 m |
| Perfect dodge points | 1000 |
| Perfect segment | 200 m without damage, at 25 m/s or more |
| Kilometer bonus | 1000 points |
| Minute bonus | 500 points |

---

## Procedural Generation

> **Source:** `src/Systems/Core/RoadPlan.cs`, `src/Systems/Simulation/TrackGenerationSystem.cs`, `src/Utilities/SplineUtilities.cs`. How the values work together: spec 03

| Parameter | Start of a run | From run progress 0.6 on |
|-----------|----------------|--------------------------|
| Straight stretch | 4-7 s | 3-5.5 s |
| Sharpest bend (radius) | 350 m | 150 m |
| Turn of one bend | 0.45 rad | 1 rad |
| Bends in a row | 1 | 5 |
| Steepest slope | 5 % | 11 % |

| Parameter | Value |
|-----------|-------|
| Grip a bend may take | 50 % up to 80 m/s, then 0.5 % less per m/s, down to 30 % |
| Into a bend, out of it | at least 1.1 s and 60 m each |
| Heading limit | 0.56 rad (32°) from +Z |
| Sight over a crest | 2.2 s |
| Dips | 9 m/s² at most, radius at least 400 m |
| Lean in bends | 26 rad × curvature (1/m), 0.2 rad at most |
| Segment length | 43-194 m (4 to 18 lane dashes) |
| Road ahead / behind | 1 km / 400 m |
| Start of a new road | 250 m behind the car, straight and level for 500 m ahead |
| Street lamps | every 43.2 m (4 lane dashes), on alternating sides |
| Tunnel lights | every 21.6 m (2 lane dashes) |
| Arc-length samples | 256 (for evenly spaced rows) |

---

## Light Signaling

| Parameter | Formula |
|-----------|---------|
| Intensity | I = I_0 x (1 + 2u) |
| Strobe rate | f = f_0 + 4u |
| Light radius | r = r_0 x (1 + u) |
| Warning flash rate | 4 Hz |

---

## UI Parameters

| Parameter | Value |
|-----------|-------|
| Score display smoothing | 8.0 |
| Crash flash-in duration | 0.05 s |
| Crash flash hold duration | 0.08 s |
| Crash flash fade-out | 0.4 s |
| Pause cooldown | 5 s |
| Unit of the display | window height / 860; on touch screens at most window width / 480, but at least 0.8 CSS px, less only in windows smaller than 640x288 sideways or 320x392 upright |
| Smallest letters / buttons on touch screens | 14 / 56 units (11 / 45 CSS px) |
| Touch: area in which fingers drive | lower 60% of the window: the left half steers, the right half has the pedals |
| Touch: pedals take fingers beside them | up to 24 units |
| Touch: a sliding finger changes the button | in the middle of the gap, after 18 units of movement at more than 24 units/s |
| Touch: phone arrangement | in windows less than 860 units high or 1,040 wide |

---

## City Generation

> **Source:** `src/Systems/World/CityGenerationSystem.cs`, `src/Systems/World/CityLODSystem.cs`

| Parameter | Value |
|-----------|-------|
| Max buildings | 256 |
| Max impostors | 512 |
| LOD0 distance | 50 m |
| LOD1 distance | 150 m |
| LOD2 distance | 400 m |
| Cull distance | 600 m |

---

## Network

> **Source:** `src/Systems/Network/` (framework only — deferred to v0.3.0, no transport layer or backend)

| Parameter | Value |
|-----------|-------|
| Tick rate | 60 ticks/sec |
| Max players | 8 |
| Max ghosts | 8 |
| Input buffer size | 128 |
| Leaderboard page size | 50 |

---

## Difficulty Scaling

> **Source:** `src/Systems/Core/DifficultyCurve.cs` (in-run ramp), `src/Systems/Core/AdaptiveDifficultyLogic.cs` (cross-run skill modifier), `src/Systems/Core/HazardPlacement.cs` (fairness)

Run progress = `0.5 × distance / 10 km + 0.5 × time / 5 min`. Intensity eases in from 0, reaches 1 ("full difficulty") at progress 1 while still climbing, then continues on a smooth exponential tail toward 1.5. Each value below is `start + (full − start) × intensity`: no steps, no plateau.

| Parameter | Start | Full (intensity 1) | Cap (intensity 1.5) |
|-----------|-------|--------------------|---------------------|
| Full difficulty distance / time | | 10 km / 5 minutes | |
| Traffic multiplier | 1x | 2x | 2.5x |
| Traffic speed bonus | 0 | 30 km/h | 45 km/h |
| Hazard multiplier | 1x | 2.5x | 3.25x |
| Lethal hazard share | 0.6x | 1x | 1.2x |
| Emergency multiplier | 1x (every 45 s) | 3x (15 s) | 4x (~11 s) |
Speed is not on this table: the run's pace (see Momentum above) climbs with no ceiling and is what ends runs. Traffic never spawns faster than 65% of the 80 m/s reference speed (52 m/s), so the player only pulls further ahead as the run builds; traffic and hazards spawn at least 1.6 s / 2 s of travel ahead so they come out of the fog at any speed, and emergency vehicles want to drive at least 12 m/s faster than the player (spec 04, "Driving Through Traffic").

### Adaptive Difficulty (across runs)

Every player-driven run that lasts at least 3 s is folded into a skill profile when it crashes (rolling averages of score-per-meter multiplier, survival time and hazard avoidance, plus good/bad streaks). After a warm-up of 60 s and 2 runs, a modifier eases (10%/s, held 5 s after each crash) toward a target derived from skill, and multiplies traffic density, traffic speed, hazard rate and hazard lethality.

| Parameter | Value |
|-----------|-------|
| Modifier range | 0.6x – 1.5x |
| Struggling streak (3 runs: avg multiplier < 1.5x or < 30 s) | target × 0.8 |
| Dominating streak (3 runs: avg multiplier ≥ 3x and ≥ 120 s) | target × 1.2 |

### Hazard Fairness

Any stretch of road as long as a lane change at the current speed (lane-change time × speed + 10 m, ~90 m at 80 m/s, never sized below 80 m/s) keeps at least two lanes free, and every blocked lane keeps a free neighbour. Hazards that would break this are placed in another lane instead. Brute-force path search finds no unavoidable walls at any hazard rate.

# Vehicle Systems Specification

> Part of the [Nightflow Technical Specification](../SPEC-SHEET.md)

---

## Movement Model

- Always moving forward; there is **no top speed** (no terminal velocity)
- Lane-based steering with analog offset
- Curvature eased with cubic interpolation

### Momentum

The run carries the car at a **pace** that keeps climbing:

```
pace(t, d) = 25 + 0.25 x t^2 / (t + 30) + 0.0012 x d     (m/s)

t = seconds driven this run, d = metres driven this run
```

- Off the pedals the car is pulled up to the pace (0.8/s of the gap, max 3 m/s^2)
- Throttle boosts above it: `7 / (1 + v/25)` m/s^2, shrinking with speed but never zero
- The brake trims speed (25 m/s^2) but never below the **momentum floor**, 70% of the pace
- Nothing slows the car on its own (no drag): speed you gain is speed you keep
- Hits cost momentum (30% of the impact speed); the pace rebuilds it

So every run keeps getting faster (~195 km/h at 2 min, ~340 km/h at 4 min, ~505 km/h at 6 min) until the driver can't hold it. Redline climbs 1.3x faster with a 1.6x throttle boost; Freeflow has no climb and no floor. Rules: `VehicleDynamics` (pure, unit-tested).

### Grip and Loss of Control

```
grip(v) = 32 x tyres x suspension / (1 + (v/140)^2)       (m/s^2)
load    = v^2 x curvature / 3 + LaneLoad(v) x a_lane      (the road leans into its bends and takes the rest)
LaneLoad(v) = 0.5 x max(0, v - 20) / 40
usage   = |load| / grip      (smoothed, 12/s)
```

The car goes light as it gets faster (no downforce holds it down) while corners and lane changes ask for more. Past usage 1:
- the tyre force is scaled back by the usage, so the car runs wide of its lane
- the alignment that keeps the nose in line fades: `1 / (1 + 4 x excess)`
- the rear steps out toward the load: `6 x excess x v/40` rad/s^2

Brake, counter-steer or stop asking for more and the tyres bite again (a **slide save** pays a risk bonus). Let the slip angle pass the survivable limit (unlimited below 35 m/s, easing to 0.85 rad at 75 m/s and above) and the run ends: `LOST CONTROL`. Just holding the lane takes about half the grip, up to three quarters for a player who suddenly stays on the gas, because bends are built for the speed the car will have there (03-track-generation). After a hit they are built for the grip that is left as well; only on the next kilometre, which is there already, a car with failed tyres may have to lift off. Lane changes slide from ~78 m/s in the sharpest bends and from ~108 m/s on a straight, and spin out from ~125 and ~140 m/s; handbrake drifts are survivable up to ~55 m/s. The HUD warns `TRACTION LIMIT` / `LOSING GRIP`, the tyres squeal, the camera shakes and the image fringes as usage nears 1.

### Speed Tiers

| Tier | Multiplier | Threshold | Effect |
|------|------------|-----------|--------|
| Cruise | 1.0x | < 30 m/s | Base speed, standard effects |
| Fast | 1.5x | 30-50 m/s | Enhanced lighting, increased FOV |
| Boosted | 2.5x | > 50 m/s | Maximum effects, highest risk/reward |

---

## Player Steering

The driver's hands move the car, not a spring: `PlayerSteering`, fed by `SteeringSystem` and stepped by `LaneMagnetismSystem`. The lanes hold the car loosely. It must be possible to dodge whatever can be seen coming.

### What the Wheel Means
- **A press** (`|s| > 0.35`; it lasts until the wheel is back below 0.28) moves the car at once. Nothing refuses it
- **A tap** is worth one lane, from where the car is. Two taps are two lanes, never more than two ahead. While the car waits for room, and until 0.25 s after it has gone, a tap more than 0.4 s after the last one only repeats it: the driver taps again because nothing seems to happen
- **Held on**, the car keeps going across the road. Each lane it comes to catches it a little: half the sideways speed in its middle, let go 1.5 m past it. So a key held a moment too long (up to ~0.85 s) is still one lane
- **The other way**, at any time, takes the car back to the lane it came from. While it only leans over and waits for room, it has not left its lane: then the press is the lane on the other side. It never means the place right in front of something: with less than 1 s to go (2 s while the car only waits) the car goes on to the lane beyond it if it gets across in time. If not, or if there is no lane beyond, it waits beside it and comes back when it is past
- **Below 0.35** the car leans inside its lane, up to 0.9 m
- **At the edge of the road** it leans out to 6 m from the centre line while the wheel is held, and comes back
- A gentle press of a stick takes the car over gently

`LaneFollower.CurrentLane` is the lane the car leaves and `TargetLane` the one next to it; `SteeringState.GoalLane` is where it is going.

### Others on the Road
The car goes as far over as it can without touching anybody (0.25 m of air) and waits there: as long as the wheel is held; after a tap for 0.6 s, or up to 1.5 s if the gap opens by then; and with the wheel let go too, as long as something in its own path is less than 2 s ahead. It goes on as soon as there is room. A gap that is open right now can be used, however short it is, if the car gets across it in time; getting going sideways, or turning round first, takes a part of that. On the side the driver is not steering to, and behind the car, it looks 1.2 s ahead; 2 s for what it drives up to, so it does not go back in front of a cone it has just got clear of.

- What is in the car's own path never holds it: the driver must be able to steer out of it
- Trapped, with something less than 1 s ahead that it would hit hard and a traffic car beside it, the car pushes past and they rub doors, unless it gets clear in time in the room there is, as between a cone and a car. Its nose is turned on the way over and needs 0.4 s to get straight again. Never against an emergency vehicle, nor where a corner would hit instead of the doors

### Motion
```
a_lat = clamp(20 x (v_wanted - v_lat), -A, A)
A     = 0.7 x grip / LaneLoad(v), between 18.4 and 40 m/s^2      (in a bend more to its outside, less to its inside)
v_wanted <= 8 m/s, a quarter of the forward speed when slow, and what the car can stop from within 1.5 m
```
To settle in a lane it brakes at 16 m/s^2 and eases in at 5/s, without swinging past.

| Speed | Out of the way of a cone (1.15 m) | One lane (3.3 of 3.6 m) |
|-------|-----------------------------------|-------------------------|
| 30-60 m/s | 0.25 s | 0.65 s |
| 75 m/s | 0.30 s | 0.70 s |
| 90 m/s | 0.35 s | 0.77 s |

Side damage takes up to 15% off `A`. A pulled handbrake does not take a lane change out of the driver's hands until the car points 0.3 rad out of the lane; then it slides.

---

## Lane Magnetism System

Critically damped spring toward the lane centerline. It holds the car while the autopilot drives, and weakly in a handbrake slide or a drift. When the autopilot takes over, the car first comes home to its lane as it does under the driver's hands.

### Core Spring-Damper Equation
```
x_error = current_lateral - target_lateral
a_lat = m x (-omega^2 x x_error - 2*omega x lateral_vel)
```

### Magnetism Modulation
```
m = m_auto x m_speed x m_handbrake x m_drift x m_damage

Where:
  m_auto = 1.5 if autopilot else 1.0
  m_speed = sqrt(v/v_ref), clamped [0.75, 1.25]
  m_handbrake = 0.25 if engaged else 1.0
  m_drift = 0.3 while drifting
  m_damage = 1 - 0.5 x D_side        (side damage reduces magnetism)
```

The spring tracks the target's velocity as well as its position, so the car follows a timed lane change without lag:

```
a_lat = m x (-omega^2 x (x - x_target) - 2 x omega x (v_lat - v_target))
```

Spring and hands are integrated in sub-steps of at most 1/120 s, so lane changes take the same time at 30, 60 or 144 fps.

### Edge Force (Soft Constraint)
```
If |x| > w_soft (85% lane width):
  a_edge = -sign(x) x k_edge x x_edge^2
```

### Default Parameters

| Parameter | Value |
|-----------|-------|
| omega | 8.0 |
| v_ref | 40 m/s |
| Max lateral speed of the spring | 6 m/s (10 sliding, 15 drifting) |
| Edge stiffness | 60 |
| Soft zone | 85% of half the road width |
| Fork magnetism | 70% |

---

## Timed Lane Change

How the autopilot, traffic and emergency vehicles change lanes: a blended virtual spline via smoothstep on lateral offset.

### Transition Math (Smoothstep)
```
lambda(t) = 3t^2 - 2t^3

x(t) = (1-lambda) x x_from + lambda x x_to
```

### Speed-Aware Duration
```
T = clamp(T_base x (v/v_ref), T_min, T_max)

T_base = 0.6s
T_min = 0.45s
T_max = 1.0s
```

The autopilot takes longer near the speed its tyres can hold (10-parameters).

### Blocked Lanes
The autopilot is refused a lane change while a car, an emergency vehicle or a hazard in the target lane is within `12 m + closing speed x lane-change time` ahead (or `10 m + closing speed x 1.5 s` behind): the road the car would close while the change is under way. It scales with speed but never refuses a change because of something far down the road. It asks again every frame.

### Default Parameters

| Parameter | Value |
|-----------|-------|
| Base duration | 0.6 s |
| Min duration | 0.45 s |
| Max duration | 1.0 s |
| Lane width | 3.6 m |

---

## Drift, Yaw & Forward Constraint

### Forward-Velocity Constraint (Critical)
```
v_f >= v_min (~8 m/s)

If v_f < v_min:
  v_f <- v_min
  V <- v_f x F + v_l x R
```

This is why spins never stall the run.

### Yaw Dynamics (Explicit Torque Model)
```
psi_ddot = tau_steer + tau_drift + tau_align + tau_slide - c_psi(v) x psi_dot

tau_steer = k_s x s x (v_f/v_ref)
tau_drift = k_d x sign(s) x sqrt(v_f)              (if handbrake)
tau_align = -k_a x align x beta                     (tyres pull the nose in line with the velocity)
tau_slide = k_sl x sign(load) x excess x v_f/v_ref  (past the grip limit)
c_psi(v)  = 9 x max(0.45, sqrt(v_ref / v_f))        (twitchier at speed)
```

`beta` is the slip angle between the nose and the direction of travel. Without the alignment term the yaw used to integrate steering with nothing pulling it back, leaving the car permanently crooked after every lane change. Yaw is kept wrapped to [-pi, pi), so a full spin settles facing forward.

### Drift Slip Angle
```
beta = psi - arctan(v_l/v_f)

During handbrake:
  v_l <- v_l + k_slip x sin(beta) x v_f x dt
```

### Drift Recovery
```
tau_recover = -k_r x psi  (when handbrake released)
```

### Default Parameters

| Parameter | Value |
|-----------|-------|
| Min forward speed | 8 m/s |
| Steering gain | 1.2 |
| Drift gain | 2.5 |
| Yaw damping | 9/s at v_ref, x sqrt(v_ref/v) (min 45%) |
| Alignment stiffness | 40 |
| Max yaw rate | 6 rad/s |
| Slip gain | 1.1 |
| Drift magnetism | 0.3 |

---

## Handbrake Mechanics

- Reduces rear tire traction (35% grip)
- Allows drift and 180-360 degree spins: survivable at low speed, but a big drift angle at speed is a `LOST CONTROL` crash, so the handbrake gets riskier as the momentum builds
- Forward velocity must be maintained
- If forward velocity drops below threshold -> crash state

---

## Component Health System

Vehicle components degrade independently based on damage zone and impact type.

### Components
| Component | Affects | Failure Effect |
|-----------|---------|----------------|
| Suspension | Handling stability | Camera shake, instability |
| Steering | Steering responsiveness | Complete loss of control |
| Tires | Grip and magnetism | Reduced lane holding |
| Engine | Acceleration and speed | Limp mode (50% power) |
| Transmission | Speed changes, drift recovery | Sluggish response |

### Health Degradation
```
Health[component] -= damage x sensitivity_ratio

Sensitivity Ratios:
  Front damage -> Steering: 0.8
  Rear damage -> Transmission: 0.6
  Side damage -> Suspension: 0.5
  Total damage -> Engine: 0.3
  All impacts -> Tires: 0.4
```

### Failure Threshold
```
Component fails when Health < 0.1
Cascade failure: 3+ components = crash
Critical failure: Steering OR Suspension = crash
```

### Handling Degradation (Before Failure)
```
k_steer <- k_steer x (1 - 0.4 x D_front)
omega <- omega x (1 - 0.5 x D_side)
k_slip <- k_slip x (1 + 0.6 x D_rear)
```

---

## Input System

### Supported Devices
- Keyboard/Mouse
- Gamepad (Xbox, PlayStation, generic)
- Racing Wheels (Logitech SDK)
- Touch screens (browser version)

### Force Feedback Effects
- Impact jolts
- Road surface texture
- Drift resistance
- Lane edge rumble

### Gamepad Vibration
`GamepadRumble` feels what the car goes through, `Rumble` mixes the two motors, `GamepadMotors` drives them (browsers: `NightflowGamepad.jslib`; Windows: XInput; elsewhere there is none).

| Event | Strong motor | Weak motor |
|-------|--------------|------------|
| Hit | Strength of the impact shake (spec 05), fading over 0.25 s | 0.7x of that |
| Crash | 1, fading over 0.9 s | 0.7 |
| Tyre usage 0.85 to 1.4 | up to 0.25 | up to 0.6: the edge can be felt before the car lets go |
| Handbrake drift | None | 0.35 |

Only the pad last touched, and only while the player is driving with it: the autopilot, the menus, a window in the background, a second pad and one lying next to the keyboard stay still.

### Input Binding
- Full rebinding support via InputBindingManager
- Configurable deadzones
- Analog sensitivity curves: `steer = |input|^1.5 x sensitivity`, limited to 1
- A key is full lock at once. With both steering keys down the one pressed last counts, so a quick change of direction loses no time (`SteeringKeys`)
- A sensitivity above 1 also makes lane changes quicker, since a key is always at full lock: at 2, the car goes sideways a quarter faster (10 m/s) and brakes harder into its lane. At 45 m/s one lane takes 0.53 s instead of 0.65. Up to 70 m/s it takes no car past the grip limit, also in bends
- A sensitivity below 1 makes a press gentler: the car goes over more slowly, and just as far

### Touch Controls
`TouchControls` turns the fingers on the screen into the same actions as keys, and `TouchController` draws the buttons (spec 09). Where a finger comes down decides whether it steers or has the pedals, until it is lifted:

| Comes down | Until it is lifted |
|------------|--------------------|
| In the left half, below two fifths of the height | Steers left on the left of the line between the two arrows, right on the right of it |
| In the right half, below two fifths of the height | Holds the pedal that it came down on, or the nearest one at most 24 units to the side, and then the one that it slides on to. Where there is no pedal it keeps the last one |
| Above that | Nothing, unless it slides down over GAS |

- Only the place from side to side counts, not the height: nobody can feel the edges of a button on glass, and a thumb moves in an arc
- A sliding finger changes to the next button in the middle of the gap between the two, if it has lately moved at least 18 units that way. This is measured from the places furthest to either side where it has been, and those follow it by 24 units a second. So a thumb that rocks from arrow to arrow changes the direction every time, one that trembles on the line presses once (each press is a lane), and one that creeps while it holds GAS never brakes (that costs half of the risk bonus)
- E-BRAKE is the handbrake. Above 137 km/h, until the car is below 130 again, it is dim and its place belongs to BRAKE. A finger that brakes there goes on braking when the handbrake is back, until it slides on to it or presses again. One that holds the handbrake keeps it at any speed
- A tap counts even if it is over before the next frame, and one more finger on the same button counts as another tap
- In browsers `TouchScreen` asks the page itself for the fingers (`NightflowPage.jslib`): when a third one comes or goes, Unity's own list can lose a finger that rests, or have it where another one is
- While the autopilot drives, any tap takes the wheel, and none changes the lane or brakes unasked. Only a finger on a button, or at most 24 units beside it in any direction, does what the button says. Any other one, except at the pause button, is a thumb on the gas, wherever it came down. A finger that has been resting there all the time does not count
- A finger that was already down when the buttons appear, after a menu or a crash, does nothing until it has been lifted. The exception is a thumb over GAS, or one that slides there. It counts at once and takes the wheel: after RETRY and RESUME it is often back there before the car is
- When a button gets another place under a finger, for example because the bars of the browser come or go, the finger goes on with what it does
- The deadzone and INVERT STEERING do not apply: everybody sees which arrow is which
- `InputBindingManager` changes to touch, and back to keys, controller or wheel, by what was used last. With a finger on the screen or the mouse button down it waits until that is over: the menus have larger buttons for fingers, and the one being pressed must not move away

---

## Autopilot System

### Activation
- After crash recovery
- Manual toggle

### Behavior
- Lane-following with magnetism (it never steers against the road centre, so it never weaves)
- Target speed: 20-35 m/s cruise; taking over from a faster car it eases down at 4 m/s^2 instead of braking hard
- Hazard avoidance (looks max(80 m, 2.5 s) ahead; a lane change into a blocked lane is refused, see Timed Lane Change)
- Traffic evasion
- Visual flow maintenance
- 2x grip (damage still applies): attract mode never slides, and with its hold speed and calm lane changes a paused run's dodges stay below the tyre squeal

### Override
- Any player input disables autopilot
- Immediate control handoff
- A key still held from a menu or the crash summary must be released first (`GameFlowLogic.TakeoverIntent`), so the Space/Enter that started a run never fires a handbrake or brake

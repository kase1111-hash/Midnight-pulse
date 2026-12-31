# Track Generation Specification

> Part of the [Nightflow Technical Specification](../SPEC-SHEET.md)

---

## Overview

Piecewise Cubic Hermite splines provide:
- Easy tangent control
- Stable curvature
- Deterministic generation
- Cheap evaluation

---

## Hermite Spline Definition

For a segment with start/end positions P₀, P₁ and tangents T₀, T₁:

### Position
```
S(t) = (2t³-3t²+1)P₀ + (t³-2t²+t)T₀ + (-2t³+3t²)P₁ + (t³-t²)T₁
```

### First Derivative (Direction)
```
S'(t) = (6t²-6t)P₀ + (3t²-4t+1)T₀ + (-6t²+6t)P₁ + (3t²-2t)T₁
```

### Local Coordinate Frame
```
Forward: F(t) = normalize(S'(t))
Right: R(t) = normalize(F(t) × Up)
Up': U'(t) = R(t) × F(t)
```

In a bend the road leans, its inner side down: R and U' turn around F by

```
β = clamp(26 × κ, -0.2, 0.2) rad      (κ = signed curvature)
```

This frame is stable at high speed and lane-magnetism friendly. Everything on the road uses it (`SplineUtilities.BuildFrameAtT`): cars, hazards, markings, barriers. Only lamp posts and overpass pillars stand upright.

---

## Segment Generation

`RoadPlan` decides how the road winds: pure, unit-tested logic (`RoadPlanTests`). `TrackGenerationSystem` tells it how the run is going, turns its segments into entities 1 km ahead of the car and removes them 400 m behind it.

### Build-Up

A run starts on a calm road, straight for a while. Bends and hills build up slowly, and straight, level stretches lie between them: straight, winding, straight, winding.

```
level = min(1, progress / 0.6)        progress: see Difficulty Scaling in 10-parameters
```

At the pace of the run the level reaches 1 after about 2.5 minutes, with the throttle down sooner. Between its two ends every value goes evenly:

| | Level 0 | Level 1 |
|---|---------|---------|
| Straight stretch | 4-7 s | 3-5.5 s |
| Sharpest bend (radius) | 350 m | 150 m |
| Turn of one bend | up to 0.45 rad (26°) | up to 1 rad (57°) |
| Bends in a row | 1 | up to 5 |
| Steepest slope | 5 % | 11 % |
| Winding stretch with bends and hills at once | 60 % | 100 % (from level 0.4) |

A winding stretch without both has either bends or hills, in turn. Left and right bends take turns, and so do climbs and descents. What a road looks like at the pace of the run:

| Time | Straight | Tightest bend (median) | Steepest slope (median) |
|------|----------|------------------------|-------------------------|
| 0-30 s | 72 % | R 430 m | 4 % |
| 30-60 s | 45 % | R 320 m | 5 % |
| 60-90 s | 38 % | R 260 m | 6.5 % |
| 90-120 s | 37 % | R 220 m | 7.5 % |
| 2-3 min | 31 % | R 170-190 m | 9 % |
| 3-4 min | 27 % | R 220-290 m | 9 % |

Many runs are over after a minute or two, so the road must not wait that long. The first bend that everyone can see (it turns by more than 15°) comes about 20 s after the start, and there are three or four in the first minute (`RoadPlanTests`).

### Built for the Speed the Car Will Have There

Each segment is planned for the level and the speed the car will have when it gets there (`RoadPlan.Outlook`): the pace of the run by then, or, if that is more, halfway between the car's present speed and what the throttle could add until then.

- **Bends** take at most half of the grip at that speed, past 80 m/s less and less (half a percent per m/s, down to 30 %): the rest is for lane changes. So from ~75 m/s on, bends get wider with speed
- **After a hit** they take at most half of the grip that is left (`VehicleDynamics.GripShare`): failed tires keep 55 % of it, and for them bends get wider from ~60 m/s on. The kilometre that is built already stays as it is. One hit at 100 km/h ruins the tires for the rest of the run, so this is common: on a road for a healthy car, one in five such cars was lost within a minute after a hit at 150 s, off the gas and only changing lanes every 4 s; now none is
- **Into a bend and out of it** takes at least 1.1 s and 60 m; the curvature grows evenly on the way. A bend holds its peak for 3 s at most
- **Crests** are wide enough to see a tire on the road 2.2 s before getting there, in bends half as wide again. **Dips** press the car down with 9 m/s² at most
- **Heading** never strays more than 0.56 rad (32°) from +Z: world Z is how far along the road something is, everywhere in the game. Where it has strayed, the next winding stretch starts by turning back toward +Z and x = 0
- **Height** stays within about 50 m of zero

### Segments

| Parameter | Value |
|-----------|-------|
| Length | 43-194 m, whole lane dashes (10.8 m), so the road's grid carries on unbroken |
| Tangents | As long as the segment: the spline covers it evenly |
| Joints | Position, direction, slope and curvature carry on |
| Arc-length Samples | 256 (for evenly spaced rows) |

```
κ(t) = ‖S'(t) × S''(t)‖ / ‖S'(t)‖³
```

### A New Road for Every Run

While the screen is black after a run, whether it ended in a crash, with RESTART or in the main menu, the winding road makes way for a new one. It starts 250 m behind the car (emergency vehicles come up from there), and is straight and level for 500 m ahead of it. Traffic, hazards and lamps of the old road go with it. Until the next run starts, the road ahead stays at level 0.

---

## Segment Types

| Type | Description |
|------|-------------|
| Straight | No bend; it may climb or descend |
| Curve | Part of a bend |
| Tunnel | Reduced lighting, increased reverb. 1 to 4 segments: as many as a car passes in 8 s at the speed the road is built for, or down to half as many |
| Overpass | Elevated stacked segments |
| Fork | Branching decision point |

Tunnels, overpasses and forks only stand on straight, level stretches, with at least 1 s and 60 m of open road before and after them. A straight stretch carries one of them, or nothing:

| On a straight stretch | Share | From one to the next at least about |
|-----------------------|-------|-------------------------------------|
| Tunnel | 40 % | 1 km |
| Overpass | 33 % | 1.6 km |
| Fork | 22 % | 2.4 km |
| Nothing | 5 % | |

One that would be too close to the last of its kind is left out, and the others share its part. With that, about every seventh straight stretch is empty, and one of the three comes about every 25 s, however fast the car is.

---

## Lane Generation

```
S_i(t) = S(t) + R(t) × (i × w)

Where:
  i = lane index [-n, n]
  w = lane width
```

Each lane gets:
- Its own spline buffer
- Shared arc-length mapping

---

## Fork Generation

At fork point P_f:
```
θ_L = -θ_fork
θ_R = +θ_fork

Gradual separation:
  S_fork(t) += R(t) × (d_fork × t²)
```

Forks gradually diverge; unchosen path despawns after commit.

### Fork Magnetism Reduction
```
m_fork(s) = smoothstep(1, 0.7, s/L_fork)
```

Prevents "yo-yo" behavior.

---

## Elevation & Overpasses

### Height Offset
```
h(t) = A × sin(πt)

S(t).y += h(t)
```

Where A = elevation gain (used for bridges/ramps). The curve only lifts the chase camera, by a quarter of this height; the road itself follows its spline.

### Stacked Overpasses
- Duplicate segment at higher y
- Independent lane entities
- No physical intersection
- Visual overlap only

---

## Tunnels

Tunnel flag on segment triggers:
- Spawn tunnel mesh aligned to frame
- Reduce lighting radius
- Increase reverb

Spline math unchanged.

---

## Deterministic Generation

```
roadSeed = hash(sessionSeed, number of the road)
```

The same seed driven the same way gives the same road: segments also depend on how far, how long and how fast the car has driven by the time they are built.

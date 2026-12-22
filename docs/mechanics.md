# Air-strafe mechanics

This document derives the math behind the trainer's zones. The code lives in
[`StrafeMath`](../src/StrafeTrainer.Core/Physics/StrafeMath.cs) (closed forms),
[`AirStrafeModel`](../src/StrafeTrainer.Core/Physics/AirStrafeModel.cs) (the same math bound to a hero) and
[`HeroProfile`](../src/StrafeTrainer.Core/Physics/HeroProfile.cs) (the constants).

## 1. What happens in one tick

Deadlock runs Source-style air acceleration. On every server tick (64 per second) while airborne:

1. The held movement keys and the view yaw give a **wish direction** `ŵ` (a unit vector).
2. The engine measures how fast you already move along it: `x = v⃗ · ŵ`.
3. It adds speed along `ŵ`, but only up to the **air-control cap** `C`:

```
s = max(0, min(A, C − x))        speed added along ŵ this tick
v⃗' = v⃗ + s·ŵ                     new horizontal velocity
```

`A` is the per-tick acceleration budget (Source: `sv_airaccelerate × wishspeed / tickrate`). Vertical
velocity is unaffected (gravity is applied separately).

The trick of air strafing: `C` limits only the velocity **along ŵ**, not the total speed. If `ŵ` points
almost sideways to your velocity, `x` is small, so the engine keeps adding speed. Turning the camera keeps
`ŵ` sideways while the velocity follows it around.

### Notation

| Symbol | Meaning |
|--------|---------|
| `v` | Horizontal speed at the **start** of the tick |
| `θ` | Angle from the velocity heading (start of tick) to the wish direction; signed, counter-clockwise positive |
| `C` | Air-control cap for the current speed |
| `A` | Per-tick acceleration budget |
| `x = v·cosθ` | Velocity already along the wish direction |
| `s` | Speed added along the wish direction this tick |

### Angle and key conventions

Source yaw grows **counter-clockwise** seen from above (+X is 0°, +Y is 90°). The wish direction is the
view yaw plus an offset from the keys ([`WishDirection`](../src/StrafeTrainer.Core/Input/WishDirection.cs)):

| Keys | Offset | Keys | Offset |
|------|--------|------|--------|
| W | 0° | W+A | +45° |
| A | +90° | W+D | −45° |
| D | −90° | S+A | +135° |
| S | 180° | S+D | −135° |

A+D and W+S cancel. Strafing left (A) means `θ > 0`: the wish direction is to the left of the velocity
and the velocity turns left. All angles are wrapped to (−180°, 180°].

## 2. Speed change

Writing the new velocity in the frame of the old heading:

```
v⃗' = (v + s·cosθ,  s·sinθ)
v'² = v² + 2·s·x + s²            so    Δ(v²) = s·(2x + s)
```

Speed grows when `s > 0` and `2x + s > 0`.

## 3. Zone edges

The trainer shows the angle `|θ|` against mirrored zones (left and right of the velocity).

### Lockout edge (under-strafing), `θ_lock = acos(C / v)`

If `x ≥ C` then `s = 0`: the tick adds **nothing** and the velocity does not turn. That happens when
`v·cosθ ≥ C`, i.e. `|θ| < acos(C / v)`.

- When `v ≤ C` there is no lockout cone (`θ_lock = 0`).
- This edge depends only on `C` and `v`, **not on `A`**, so it is reliable even before `A` is calibrated.

### Perpendicular, 90°

From `θ_lock` up to 90° every angle gains speed. This is the **sweet spot** (green). Past 90° the wish
direction points partly backwards. The trainer calls that **over-strafing** (blue): it turns the velocity
faster but gains little or loses speed.

### Optimal angle, `θ_opt = acos(clamp((C − A) / v, 0, 1))`

`Δ(v²)` as a function of `x`:

- If `x ≤ C − A` then `s = A` and `Δ(v²) = A·(2x + A)`, which **grows** with `x`.
- If `C − A < x < C` then `s = C − x` and `Δ(v²) = C² − x²`, which **shrinks** as `x` moves away from 0.

When `A < C`, the maximum is where the two pieces meet, at `x = C − A`, giving `θ_opt = acos((C − A)/v)`.
Clamps cover the edge cases:

| Case | Result | Why |
|------|--------|-----|
| `A ≥ C` | `θ_opt = 90°` | `x = 0` maximizes `C² − x²` and beats `A(2(C−A)+A)` by `(C−A)²` |
| `v ≤ C − A` | `θ_opt = 0°` | `x = C − A` is out of reach; push straight ahead |
| `v = 0` | `0°` by convention | Heading undefined; every direction gives the same result |

`θ_opt` sits just above the lockout edge, inside the green zone. It **depends on `A`**.

### Speed-loss edge, `θ_loss = 90° + asin(min(A/2, C) / v)`

Past 90° (`x < 0`), the case analysis of `Δ(v²) < 0` gives:

- `A ≤ 2C`: with `s = A`, loss iff `2x + A < 0`, i.e. `x < −A/2`. When `C < A`, the
  `s = C − x` region has `Δ = C² − x² > 0` and never loses.
- `A > 2C`: the `s = C − x` region extends to `x = −C`, so loss iff `x < −C`.

So loss iff `x < −min(A/2, C)`. When `v ≤ min(A/2, C)` (or `A = 0`) no angle loses speed. Between 90° and
`θ_loss` the trainer reports **OverStrafe** (tiny or zero gain); past it, **SpeedLoss**. This edge depends
on `A`.

### Heading deflection per tick, `δ = atan2(s·sinθ, v + s·cosθ)`

This is how far the velocity turns in one tick (signed like `θ`). Holding `θ_opt` requires turning the
camera at about `δ × 64` degrees per second. It equals the ideal camera turn rate only while the keys and
`θ` are held steady. In lockout `δ = 0`, so the guidance there must be corrective: turn faster.

## 4. Sampling phase (why the angle must use start-of-tick velocity)

After an optimal tick the **same** wish direction lands exactly on the new lockout edge:

```
x' = v⃗'·ŵ = x + s = (C − A) + A = C        →   θ' = acos(C / v')  =  θ_lock(v')
```

Example (`v = 450`, `C = 80`, `A = 46.875`): `θ_opt = 85.78°`. The velocity turns `5.89°`, so the same
input now reads `θ' = 79.89°`, which is exactly the new lockout edge.

If the estimator paired the current key/yaw with the velocity measured **after** the tick, perfect strafing
would flicker red. The estimator must pair each input with the velocity at the **start** of the tick it
applies to. This is pinned by the regression test
`OptimalInputLandsOnLockoutEdgeWhenMeasuredAgainstPostTickVelocity`.

## 5. Reference values

Default profile, step cap (80 below 700 u/s, 50 at and above). Angles are `|θ|`. Turn rate is `δ × 64`.

**`A = 12.5`** (provisional built-in estimate: `800 / 64`). No drag. Values outside 200-430 u/s
are extrapolations, including the assumption that `A` stays constant when the cap changes. The
trainer grades those speeds but marks the cue "estimated speed".

| v (u/s) | C | Lockout | Optimal | Loss | Green width | Gain/tick at θ_opt | δ at θ_opt | Turn rate |
|--:|--:|--:|--:|--:|--:|--:|--:|--:|
| 100 | 80 | 36.87° | 47.55° | 93.58° | 53.13° | 8.83 | 4.86° | 311°/s |
| 200 | 80 | 66.42° | 70.28° | 91.79° | 23.58° | 4.56 | 3.30° | 211°/s |
| 320 | 80 | 75.52° | 77.82° | 91.12° | 14.48° | 2.87 | 2.17° | 139°/s |
| 370 | 80 | 77.51° | 79.49° | 90.97° | 12.49° | 2.48 | 1.89° | 121°/s |
| 450 | 80 | 79.76° | 81.37° | 90.80° | 10.24° | 2.04 | 1.57° | 100°/s |
| 600 | 80 | 82.34° | 83.54° | 90.60° | 7.66° | 1.53 | 1.18° | 76°/s |
| 700 | 50 | 85.90° | 86.93° | 90.51° | 4.10° | 0.78 | 1.02° | 65°/s |
| 900 | 50 | 86.82° | 87.61° | 90.40° | 3.18° | 0.61 | 0.79° | 51°/s |
| 1200 | 50 | 87.61° | 88.21° | 90.30° | 2.39° | 0.46 | 0.60° | 38°/s |

**`A = 62.5`** (earlier alternative for comparison, not supported by the Violet trials)

| v (u/s) | C | Lockout | Optimal | Loss | Gain/tick at θ_opt | δ at θ_opt | Turn rate |
|--:|--:|--:|--:|--:|--:|--:|--:|
| 200 | 80 | 66.42° | 84.98° | 98.99° | 14.70 | 16.86° | 1079°/s |
| 450 | 80 | 79.76° | 87.77° | 93.98° | 6.72 | 7.86° | 503°/s |
| 900 | 50 | 86.82° | 90.00° | 91.99° | 1.39 | 3.18° | 204°/s |

The lockout column is identical in both tables because it does not depend on `A`. The green window shrinks
from ~10° at 450 u/s to ~3° at 900 u/s, which sets the accuracy the telemetry must reach.

## 6. Constants

| Constant | Value | Confidence | Source |
|----------|-------|------------|--------|
| Tick rate | 64 Hz | Confirmed | 2025-02-25 patch notes (60 → 64) |
| `sv_airaccelerate` | 10 | Convar dump | May be outdated |
| Slow cap `C` | 80 u/s | Supported for Violet | `citadel_aircontrol_speed_slow 80` and six fixed-view trials |
| Fast cap `C` | 50 u/s | Convar dump | `citadel_aircontrol_speed_fast 50` |
| Cap threshold | ~700 u/s | Unverified | Community videos; deadlock.wiki mentions 450 u/s; step vs blend unknown |
| `A` | 12.5 u/s per tick | Provisional | Two Violet sessions support `800 / 64`; this does not prove that acceleration scales with the cap |
| Air drag | `citadel_air_drag_min 0.2` | Unknown form | Slows add drag (`citadel_slow_air_drag_penalty_scale 0.5`); default profile drag is 0 |
| Gravity | 800 u/s² | Convar dump | `sv_gravity 800` |
| Celeste | ×1.44 air control, ×1.10 air accel, ×0.75 gravity | Community | deadlock.wiki |
| Dash-jump | ×1.3 air control, temporary | Unverified | Reported in a patch note |

The [Violet measurements](calibration.md#controlled-follow-up-violet) suggest a materially different
optimum: at 370 u/s with cap 80, `A = 12.5` predicts 79.49° instead of 84.86° for `A = 46.875`.
These are pre-step model angles, not targets for the raw replay angle. Neither recording directly
identifies which command produced each visible change in velocity.

### What depends on `A`

| Output | Depends on `A`? |
|--------|-----------------|
| Lockout edge (red/green boundary) | No |
| 90° (green/blue boundary) | No |
| Optimal-angle marker | Yes |
| Speed-loss edge | Yes |
| Turn-rate hint, efficiency % | Yes |

While `HeroProfile.IsAccelerationCalibrated` is false, treat outputs that depend on `A` as
**uncalibrated**. [Recording review](../README.md#review-a-recording) labels its feedback provisional
and withholds efficiency on neutral frames.

## 7. Hero profiles

Constants live in versioned JSON ([`HeroProfileJson`](../src/StrafeTrainer.Core/Physics/HeroProfileJson.cs)).
Violet records the measured patch and uses the same estimates as Default. Celeste applies provisional
multipliers to that baseline. Other hero names fall back to Default. Example:

```json
{
  "schemaVersion": 1,
  "hero": "Celeste",
  "gameBuild": null,
  "checkedOn": null,
  "source": "Default profile with deadlock.wiki multipliers ...",
  "confidence": "hypothesis",
  "tickRate": 64,
  "airControl": { "slowCap": 80, "fastCap": 50, "thresholdSpeed": 700, "blendWidth": 0 },
  "airControlMultiplier": 1.44,
  "airAcceleration": 800,
  "airAccelerationMultiplier": 1.1,
  "isAccelerationCalibrated": false,
  "airDragPerSecond": 0,
  "gravity": 800,
  "gravityScale": 0.75
}
```

- `C = airControl.CapAt(v) × airControlMultiplier`. Assumption: the hero multiplier scales the caps but
  not the threshold speed.
- `A = airAcceleration × airAccelerationMultiplier / tickRate`.
- Built-ins specify `airAcceleration` explicitly. Existing JSON values are respected; schema v1
  files omitting it still fall back to 3000 u/s². Use 800 to opt into the new baseline.
- `blendWidth > 0` blends linearly between the caps across `thresholdSpeed ± blendWidth/2`.
- Loading rejects newer schema versions and out-of-range values.

## 8. Simulator

[`AirStrafeSimulator`](../src/StrafeTrainer.Core/Simulation/AirStrafeSimulator.cs) applies the tick update
above, plus gravity and position integration, and records the ground-truth `θ` and zone of every tick.
[`SyntheticTelemetry`](../src/StrafeTrainer.Core/Simulation/SyntheticTelemetry.cs) turns those ticks into
per-frame readings with the flaws the live trainer will face: frame rate and jitter, display latency, yaw
updating ahead of movement, rounding to 2 decimals, scalar-only velocity, and a third-person camera offset.

## 9. Outside the model

The free-air model does not cover:

- ground movement, slides and friction;
- dashes, double jumps, late hops, and ability or item impulses;
- wall contact and air drag (its form is unknown).

The trainer withholds feedback on the ground, while sliding and during an impulse. After a jump,
double jump or dash it waits for 90 ms of readings that fit a gravity arc, then grades the rest of
the arc with the free-air model, rising or falling. That model ignores the reported temporary dash
air-control boost and any drag, so feedback right after a dash is less certain. Constants change
with game patches, so profiles record the game build and must be re-checked after updates.

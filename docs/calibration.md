# Practice recording and calibration

## First run: no physics changes

1. Use Hero Testing, borderless 2560x1440, a non-Celeste hero, no items or movement buffs.
   Enable `cl_showpos 2` in the console and close it. The optional `cl_showtick 1` line can stay on.
   No OBS, `cl_pdump`, external key log or additional screenshots are needed.
2. Launch the trainer using the [build instructions](../README.md#building). Set the four movement
   letters in forward, left, back, right order (for example `WASD` or `ESDF`). Select **Save numeric
   readings and movement keys to this PC** and **Start practice capture**. Switch to the game.
3. Stand still and turn, run straight, jump and release all keys to coast. Repeat, holding just A while
   turning left, then just D while turning right. Try both gentle and fast turns. Leave a stationary
   pause between attempts. Avoid walls, dashes, crouching, abilities and extra jumps during these runs.
4. Switch back to end the run. Check the accepted/rejected counts. If everything was rejected, verify
   the resolution, mode and unobstructed left HUD, and try again. No file is created until a frame passes.
5. Use **Review a recording** and drag the slider or use the arrow keys. Check that XYZ is stationary
   while rotating, the movement labels follow the run, and speed changes during the jumps. Missing
   motion estimates are expected at rest, at a key change or after a gap. **Raw estimate** prefers two adjacent
   readings. If the latest XY movement is nonzero but below two units, it looks back up to 20 ms for
   two units of travel without crossing missing frames, stops, uncertain inputs or key changes.
   The observed angle uses a recent displacement, not a calibrated pre-tick measurement.
6. Use **Next cue** to find sustained turns. [Provisional feedback](architecture.md#provisional-turn-feedback)
   uses a separate estimate of the angle before acceleration. Coasts, fixed-camera strafes and
   uncertain readings should stay neutral. They can still be useful for calibration.

Logs are opt-in, local and unencrypted under `%LOCALAPPDATA%\StrafeTrainer\Recordings`. The app shows
the file path. Each `.session.jsonl` contains numeric HUD readings, clocks, a sequence number, match
score, input uncertainty and movement flags (forward 1, back 2, left 4, right 8). No names, audio, images, mouse movement
or typed text are recorded. The game console and chat are not reliable focus boundaries; stop first.
To share a run, copy just that file to the repository's ignored `media` directory and provide the hero,
game build if available, any changed settings and the order of the maneuvers. Do not commit raw sessions.

## Analyze a recording

From the repository root with the .NET 10 SDK, substitute the actual local file name:

```powershell
dotnet run -c Release --file .\tools\Calibrate.cs -- ".\media\practice-example.session.jsonl"
```

This reads the session locally and reports exploratory fits for the whole run and each half. It does
not write a profile. Use normal gravity, unmodified time and a non-Celeste hero. The command selects
A-only or D-only turns, **not** the modified-physics experiments below.

The [window estimator](../src/StrafeTrainer.Core/Telemetry/StrafeObservation.cs) projects the current
3D speed along a displacement spanning at least 27 ms, at the center and about 43 ms on either side.
It rejects missing indices, stalls, uncertain or changing controls, weak OCR, large speed/yaw jumps,
inconsistent displacement and implausible vertical acceleration. The gravity gate (675-925 u/s²)
selects possible ballistic arcs; it cannot independently measure gravity or rule out abilities.
This uses **future** readings, unlike replay scrubbing or a live estimator.

By default the [analysis command](../tools/Calibrate.cs) fits only 200-430 horizontal u/s and spaces
centers by at least 170 ms within each comparison. Multiple observations can still belong to one jump.
With speed `v`, signed wish angle `theta`, heading `h` and projection `x = v cos(theta)`:

- Away from the cap (`-60 < x < 40`), estimate applied acceleration as `v * dh/dt / sin(theta)`
  with radians per second. Parallel drag drops out. Divide by 64 for a **tick-equivalent average**,
  not a measurement of discrete engine updates.
- In likely lockout (`x > 145`, heading change below 6 degrees/s), estimate fractional decay
  `-(dv/dt)/v`. This is not a release-all-keys coast.
- During steady, partially accelerating turns, regress `x` on `v * |sin(theta)| * yawRate`,
  where yaw rate is positive toward the held key, in radians/s. The intercept estimates the cap;
  the slope estimates an **apparent phase** under the first-order small-angle model. It can absorb
  interpolation, measurement windows, command timing and model error. Do not apply it as a fixed
  input delay or interpret it as overlay latency.

### High-speed check

For a speed sweep, use `--speed-sweep` instead of `--single-jumps`. This compares the built-in
Default profile with the earlier hypotheses without changing any settings:

```powershell
dotnet run -c Release --file .\tools\Calibrate.cs -- ".\media\practice-example.session.jsonl" --speed-sweep
```

- **Cap:** use partial turns with `x > 40`, heading rate above 10 degrees/s toward the key,
  heading and view rates within 8 degrees/s, and applied acceleration below 7 u/s per tick.
  Estimate `C = x - 0.027 * sqrt(v² - x²) * yawRate` with yaw rate in radians/s. The 27 ms phase
  comes from the earlier ordinary-speed run, not a fit to the fast turns.
- **Budget:** use separate turns with `-200 < x < -5` and yaw rate above 5 degrees/s toward the
  key. Negative projection leaves room to apply the full budget. Use the heading-based acceleration
  estimate above, not the change in scalar speed.

The command spaces each measure by 170 ms before grouping by XY speed. It reports medians, means
and mean absolute error (MAE) against each observation at its own speed, not the middle of a band.
Fewer than three observations are reported as insufficient. These are window counts, not independent
jumps. Wall contact and launches can still affect a window that passes the gravity check.

### Single-jump check

For normal-gravity, near-level jumps like the first-run protocol, append `--single-jumps`:

```powershell
dotnet run -c Release --file .\tools\Calibrate.cs -- ".\media\practice-example.session.jsonl" --single-jumps
```

The [jump filter](../src/StrafeTrainer.Core/Telemetry/PracticeJump.cs) looks for a roughly 54-unit
rise and return (50-61 units on each side within 450 ms), with no stall longer than 50 ms. Within
300 ms of the apex, height must follow `peak - 400 * dt²` to within five units. This rejects many
extra impulses, ledges and partial jumps but cannot identify an actual jump button press.
Only turn windows centered within 220 ms of an accepted apex count toward the fits.

With steady keys and no more than 0.25 degrees of view movement from the apex, the same central
interval also gives an independent fixed-view check. Each velocity estimate requires a contiguous,
stable local baseline. With no keys, fit a line to forward speed versus time and report the loss rate.
With A or D, report median speed projected toward that side. This estimates the cap **only** if
side speed started below the cap and settled before the measurement interval.

### Dash-jump check

For fixed-view dash-jump trials, append `--dash-jumps`:

```powershell
dotnet run -c Release --file .\tools\Calibrate.cs -- ".\media\practice-example.session.jsonl" --dash-jumps
```

This replays the session through the same causal estimator and
[dash-jump detector](architecture.md#dash-jump-detection) as the overlay, so each row is a launch as
live coaching classified it: kind, takeoff interval, vertical launch speed, horizontal speed and the
number of airborne readings with an active or uncertain boost. Unseen takeoffs and later
reclassifications of the same flight get their own rows.

A flight is a fixed-view trial when, from its first airborne reading with only A or D, the key and
a view within 0.25 degrees last until at least 0.60 s after takeoff. For those, the report gives the
peak estimated speed toward the held side, when it occurred and the unboosted and boosted caps at
the horizontal speed **of that reading**. Drag lowers horizontal speed later in the jump, which raises
the unboosted cap, so the later plateau (also shown, for 0.30-0.60 s) would understate the boost. The
summary is the median ratio of peak side speed to unboosted cap for trials whose side key was held
within 150 ms of takeoff. Peaks include estimate noise: ordinary jumps read about 1% above the cap.
The "by" time is the first airborne reading with the key, so it cannot be earlier than about 90 ms.

## First numeric session: Violet

Reported Street Brawl hotfix 2026-12-19, normal settings, no items or buffs. The run mixed jumps,
slides, dashes and abilities without event labels. The reader validated 21,248 rows over 103.30 s;
901 of 22,149 capture indices were absent (4.07%). There were 3,909 uncertain input readings.
Capture spacing was 4.75 ms median, 9.43 ms p95 and 281 ms maximum. Adjacent positions repeated
2,922 times. Neither accepted frames nor changed positions count simulation ticks.

Of 3,324 overlapping candidate windows, 3,140 were in the analysis speed range. Spaced results:

| Measurement | Full session | First half | Second half |
| --- | ---: | ---: | ---: |
| Median applied u/s per tick | 12.55 (29) | 12.62 (14) | 12.46 (15) |
| Median locked decay, per second | 0.218 (7) | 0.241 (3) | 0.217 (4) |
| Fitted cap, u/s | 79.80 (69) | 79.68 (45) | 80.30 (24) |
| Apparent phase, ms | 27.00 | 27.26 | 25.67 |

Applying the first-half cap and phase to the 24 later steady turns gave 0.91 u/s RMS projection
error, versus 9.54 with cap 80 and no phase. For example, 370 u/s at a displayed 76 degrees gives
89.5 u/s along the wish direction. At a steady 60 degrees/s, an extra 1.62 degrees gives 79.3 u/s.
This could explain the earlier video observation without raising the cap. It does not validate
pre-step angles on reversals, other setups or at high speed.

The 12.5 candidate (`10 * 80 / 64`) fits much better than the simulator's 46.875 hypothesis. On
15 later accelerating windows, mean absolute errors against `min(A, 80 - x)` were 0.55, 33.29 and
44.20 u/s per tick for `A` = 12.5, 46.875 and 62.5 respectively. These are same-session checks, not
independent validation of the engine formula. Separately, fitting parabolas to 33 non-overlapping
400 ms height traces (continuous readings, downward curvature above 200 u/s², RMS height residual
below 0.35 units) gave median gravity 799 u/s².

No qualifying turn in this recording reached 700 u/s horizontally. Seven locked samples cannot
distinguish constant from proportional drag; the longest stable no-key period was stationary.

## Controlled follow-up: Violet

Same reported hotfix and normal settings, no items or buffs. The second recording contained 26,642
readings over 119.70 s, with 1,073 missing capture indices. The single-jump check retained 47 candidate
arcs, including all nine fixed-view trials. Four unusually high sequences with a second upward impulse
near 55, 58, 93 and 110 s were excluded. These are inferred from position, not logged jump presses.

| Trial | Results in recording order | Interpretation |
| --- | --- | --- |
| Release all movement keys | 82.41, 81.87, 81.57 u/s² | Forward speed loss near 344 u/s. Not evidence for a universal constant drag force. |
| Hold A without turning | 79.60, 80.17, 79.76 u/s | Settled lateral speed, independent of the yaw-phase fit. |
| Hold D without turning | 79.42, 80.50, 80.67 u/s | Same plateau on the opposite side. |

The lateral component rose from below the cap. Separately fitting its early rise (10-69 u/s,
centered displacements spanning at least 36 ms, stable input and at least 50 ms of usable coverage)
gave 11.97-12.97 u/s per tick across five trials. One trial had insufficient early coverage.
The single-jump turn analysis gave a median of 12.35 u/s per tick in six spaced accelerating windows,
and 81.10 u/s cap with 23.56 ms apparent phase across 35 steady turns. The unfiltered 17 accelerating
windows gave 12.55. These agree with the first recording on approximately 12.5 u/s per tick and
80 u/s cap, not a universal timing correction. Neither the fixed-camera tests nor the steady turns
directly measure the maximum-gain angle.

Constant and proportional fits describe the short coasts similarly over this narrow speed range.
The simulator still omits drag. Its predicted acceleration gain is not net speed gain in the game.

## Vent and jump runs: Violet

Three runs on 2026-12-21, same reported Street Brawl hotfix, normal gravity and time, no items or
movement buffs. Peak XY is the highest horizontal speed in a qualifying single-key window, not
the HUD's 3D speed or an estimate of the maximum possible speed.

| Run | Duration | Accepted | Missing indices | Of accepted, input uncertain | Peak XY (u/s) |
| --- | ---: | ---: | ---: | ---: | ---: |
| Vent launches | 157.92 s | 32,145 | 1,791 (5.28%) | 1,542 | 1,541 |
| Dash jumps | 66.47 s | 13,918 | 386 (2.70%) | 736 | 661 |
| Mostly normal jumps | 46.78 s | 9,927 | 130 (1.29%) | 442 | 460 |

The mostly normal run reproduced the ordinary-speed fit: cap 79.97 u/s and apparent phase 27.03 ms
on 86 spaced turns, median acceleration 12.423 u/s per tick on 20 windows. The single-jump check
retained 23 near-level arcs. The [speed sweep](#high-speed-check) on the vent run gave:

| Vent XY speed | Median cap (n) | Cap MAE: step 450 / step 700 / blend | Median budget (n) | Budget MAE: fixed 12.5 / scaled |
| --- | ---: | ---: | ---: | ---: |
| 200 to <430 | 79.46 (7) | 0.46 / 0.46 / 0.46 | Insufficient (2) | - |
| 430 to <600 | 80.04 (19) | 27.30 / 1.10 / 1.10 | 12.365 (5) | 0.27 / 0.27 |
| 600 to <800 | 59.82 (17) | 11.43 / 6.74 / 0.74 | 10.307 (6) | 2.52 / 0.11 |
| 800 and up | 50.18 (13) | 1.00 / 1.00 / 1.00 | 7.790 (30) | 4.94 / 0.38 |

Caps are in u/s and budgets in u/s per tick. A search over linear blends in 10 u/s increments
favored **80 through 600 horizontal u/s, falling to 50 at 800**. On the 49 cap windows at or above
430 u/s, MAE was 0.95 u/s using XY speed versus 6.48 using 3D speed. The first half alone favored
the same blend; on the nine later windows it gave 0.92 u/s MAE versus 2.54 for the 700 step.
Those nine alone favored 610-810, so the exact endpoints are uncertain.
The separate budget windows support `A = 10 * C / 64`, including about 7.81 above the blend.
These are estimates from one high-speed session, not engine constants or independently timed
pre-step labels. Coaching outside 200-430 u/s still says **estimated speed**.

### Dash-jump boost: Violet

Five clear launches in the 2026-12-21 dash run followed about 635 u/s of travel and rose about 109
units, but the camera turned. The first usable turn centers came 0.29-0.47 s after takeoff and
matched the unboosted model: at 26.53 s the estimated cap was 74.25 u/s at 650.3 horizontal u/s,
close to the unboosted 72.46 rather than 94.20. That is consistent with a boost that has already ended.

A fixed-view run on 2026-12-22 (90.31 s, 18,604 readings, 904 missing indices) then followed the
protocol below: six dash-jumps and eight ordinary jumps, each holding only A or D without moving the
mouse. The [dash-jump check](#dash-jump-check) gives:

| Launch | Trials (side key by 150 ms) | `v₀` (u/s) | Takeoff XY (u/s) | Peak side speed / unboosted cap |
| --- | ---: | ---: | ---: | --- |
| Dash-jump | 6 (5) | 419.2-423.8 | 688.1-695.3 | median 1.308 (1.277-1.327) |
| Ordinary | 8 (7) | 293.5-295.1 | 366.6-368.2 | median 1.007 (1.002-1.013) |

Six further ordinary rows had unseen takeoffs and no fixed-view trial.
The dash-jumps peaked at 89.3-90.0 u/s toward the held key, against an unboosted cap of 67.8-70.2 u/s
and a boosted cap of 88.1-91.2 u/s at the same horizontal speed. The trial with the key first seen
150 ms after takeoff peaked at only 83.4 u/s, which suggests the boost ends roughly 0.25-0.30 s after
takeoff. The rise also looked about 30% faster, so the trainer scales the acceleration budget with
the cap. These are estimates from one hero and session, not engine constants; no convar for the
boost was found. All six launches were detected as dash-jumps with the boost active from the first
airborne reading.

Detection on the other sessions (Violet):

| Session | Result |
| --- | --- |
| 2026-12-22 22:24 (after removing a truncated final line) | 7 of 7 dash-jumps detected. One flight was confirmed 0.39 s after takeoff, too late for a boost |
| 2026-12-21 dash run | 5 dash-jumps at `v₀` 419-421 u/s; frequent launches near 520 u/s stayed ordinary. One 322 u/s launch at 549 u/s horizontal is uncertain |
| 2026-12-21 vent launches | No dash-jumps. 6 flights with unseen takeoffs and one launch after a replaced cluster whose climb fit a dash-jump were uncertain (190 airborne readings) |
| 2026-12-20 double jumps and other runs | All ordinary |

For a repeat on another hero or patch, dash straight ahead, release W at takeoff and immediately
hold **only A** until landing, without moving the mouse. Repeat with D. Aim for three clear trials per
side, then repeat with ordinary jumps. Pause between attempts, avoid walls and extra jumps, and note
the order. One numeric recording is enough. A fixed view separates the lateral speed plateau from yaw
timing.

## Optional controlled runs for fitting constants

Only do this in a private local test session you control. Check and note existing values first, including
`sv_gravity`, `citadel_air_drag_min`, `host_timescale`, `sv_airaccelerate` and `citadel_min_accel_speed`.
Some builds may reject these commands. Skip unavailable tests and report that rather than assuming changes
took effect. Stop the trainer before opening the console. Start a new recording after each setup change.

| Run | Setup and action | What to compare |
| --- | --- | --- |
| Coasting | Normal gravity; release all keys in free flight. Repeat with `citadel_air_drag_min 0`. | XY speed decay, not total speed while falling. |
| Slow cap | If supported, set `sv_gravity 0`, `citadel_air_drag_min 0` and `host_timescale 0.3`. From a free-air start with no horizontal motion, hold W with a fixed view. | Settled projection along W; exclude takeoff, floor and wall contact. |
| Fast cap | Start at varied horizontal speeds below, within and above 600–800 u/s. Hold one sideways direction without turning, in clear air. | Settled velocity projected onto that direction, independently checking the provisional blend. |
| Acceleration | Repeat the fixed-view test at the original acceleration and with only `sv_airaccelerate` reduced. Separately vary `citadel_min_accel_speed` if supported. | Initial projected speed increments before the cap, not wall-clock frames per jump. |
| Exceptions | Repeat a baseline with crouch, then separately with Celeste. | Changes to drag, cap, acceleration and gravity. |

Restore all original values and leave the private session when finished. Do not use movement-modifying
commands in matchmaking. Record which values actually applied. A fixed-angle plateau can help identify
the cap without exact key timing; acceleration and lag still need independent timing checks. Do not
promote a profile to calibrated solely from the replay display.

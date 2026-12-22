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

The [analysis command](../tools/Calibrate.cs) restricts fits to 200-430 horizontal u/s and spaces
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

No qualifying turn reached 700 u/s horizontally. Seven locked samples cannot distinguish constant
from proportional drag; the longest stable no-key period was stationary. Keep the fast cap, transition,
boosts, drag law and other heroes uncalibrated.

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

## Requested recordings: high speed and dash jumps

The overlay now grades speeds outside 200-430 u/s, marked "estimated speed", and the arc after a
double jump or dash. Two kinds of normal-settings Violet recording, saved with **Save numeric readings
and movement keys to this PC**, would test those extrapolations:

| Recording | Action | What it tests |
| --- | --- | --- |
| High speed | Reach 450-1000 horizontal u/s (for example by chaining slides and jumps), then hold A or D alone with a fixed view for half a second in clear air. Repeat at a few speeds, then add steady strafes. | The cap threshold (700 versus 450 u/s, step versus blend) and whether `A` stays 12.5 u/s per tick. |
| Dash jumps | Dash-jump, then hold A or D alone with a fixed view until landing. Repeat with plain jumps at a similar speed for comparison. | The reported temporary ×1.3 air control after a dash, and how long it lasts. |

Note in the file name or a message which segments are which. Fixed-view plateaus measure the cap
without relying on turn timing.

## Optional controlled runs for fitting constants

Only do this in a private local test session you control. Check and note existing values first, including
`sv_gravity`, `citadel_air_drag_min`, `host_timescale`, `sv_airaccelerate` and `citadel_min_accel_speed`.
Some builds may reject these commands. Skip unavailable tests and report that rather than assuming changes
took effect. Stop the trainer before opening the console. Start a new recording after each setup change.

| Run | Setup and action | What to compare |
| --- | --- | --- |
| Coasting | Normal gravity; release all keys in free flight. Repeat with `citadel_air_drag_min 0`. | XY speed decay, not total speed while falling. |
| Slow cap | If supported, set `sv_gravity 0`, `citadel_air_drag_min 0` and `host_timescale 0.3`. From a free-air start with no horizontal motion, hold W with a fixed view. | Settled projection along W; exclude takeoff, floor and wall contact. |
| Fast cap | Start at varied horizontal speeds below, within and above 450–700 u/s. Hold one sideways direction without turning, in clear air. | Settled velocity projected onto that direction, testing a step versus a blend. |
| Acceleration | Repeat the fixed-view test at the original acceleration and with only `sv_airaccelerate` reduced. Separately vary `citadel_min_accel_speed` if supported. | Initial projected speed increments before the cap, not wall-clock frames per jump. |
| Exceptions | Repeat a baseline with crouch, then separately with Celeste. | Changes to drag, cap, acceleration and gravity. |

Restore all original values and leave the private session when finished. Do not use movement-modifying
commands in matchmaking. Record which values actually applied. A fixed-angle plateau can help identify
the cap without exact key timing; acceleration and lag still need independent timing checks. Do not
promote a profile to calibrated solely from the replay display.

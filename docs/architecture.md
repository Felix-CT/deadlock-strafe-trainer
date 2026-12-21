# Practice telemetry: recording and provisional replay estimates

The 2560x1440 recordings support a numeric reader without `cl_pdump`. They do not provide independent
per-tick velocity, command yaw or key timestamps. Do not treat plausible angles as calibrated feedback.

## What the game displays

- `cl_showpos 1` moves the reported position as the camera rotates while standing still. In mode 2 the
  position stayed fixed at `-277.44 -3023.16 376.06` through the turn. Use **mode 2** for player motion.
  Both have the same layout; mode selection is manual. The second angle is a yaw candidate, not proof of
  the exact input yaw applied during a tick.
- `vel: 0.00 (1480.14)` persisted after a fall. During the drop the first number rose from 287.91 to
  1340.20 despite decreasing horizontal displacement per frame. This is consistent with current **3D**
  speed and a held high value, not horizontal and vertical components. Preserve both; do not use the
  parenthesized number for current motion or assume a particular hold interval.
- For observed displacement `d`, estimate heading as `atan2(d.y, d.x)` and horizontal speed as
  `currentSpeed * length(d.xy) / length(d)`. A repeated position supplies no new direction. This
  estimates motion over an interval, not necessarily at the start of a simulation tick.

## Read path

[WindowCapture](../src/StrafeTrainer.Windows/Capture/WindowCapture.cs) opens a free-threaded Windows
Graphics Capture session on the foreground Deadlock window after explicit activation. The window must
be borderless, 2560x1440 physical pixels. A resize stops the run. Cursor capture is off; Windows retains
control of the capture indicator. D3D11 stages just `(0,340)` through `(759,467)` inclusive, excluding
the player name and optional RenderTime row. The byte buffer is reused on the frame thread.

[GlyphReader](../src/StrafeTrainer.Core/Telemetry/GlyphReader.cs) matches a 23-pixel grid at x=2,
starting with row initials at y=353,396,439. Numbers begin at column 6. The embedded mask is one
23x24 row-major byte array per character in `0123456789.-()pav` order, 1 for screenshot luma >=160,
0 otherwise. It uses the first occurrence in the mode-2 still's three rows, then the mode-1 position
row for `5`. Only binary masks and two anonymous 760x128 grayscale test crops are in Git.
Centered correlation suppresses changes in background brightness. The lowest matched score is a
diagnostic, not a probability. Ambiguous cells, unexpected formats, non-increasing timestamps and
implausible short-interval displacements can reject a frame. There is no interpolation across bad reads.

[PracticeMonitor](../src/StrafeTrainer.Windows/Capture/PracticeMonitor.cs) enables just four configured
movement letters after recognition and a foreground check. A high-resolution timer targets one poll
per millisecond (200 waits in 200.4 ms on the test machine; scheduling varies). A rejected frame
disables polling, as does a 50 ms capture stall. The 256-observation [timeline](../src/StrafeTrainer.Core/Input/InputTimeline.cs)
selects the newest observation at or before the frame, no more than 10 ms old. Startup, gaps and the
first 32 ms after a transition are marked `InputUncertain`. If history is missing, record a separate
current observation as uncertain instead of treating it as aligned. This does not correct game-side lag.
The diagnostic displays snapshots, not a queued video
stream. Focus loss ends the run. The app cannot reliably detect in-game text entry or matchmaking;
stop before chat or leaving practice. It never injects code, sends controls or inspects game memory.

An optional [SessionRecorder](../src/StrafeTrainer.Core/Telemetry/SessionRecorder.cs) writes one JSON
object per accepted capture. `Sequence` counts all attempted reads; gaps indicate rejection. `Time` is
the WGC timestamp and `InputTime` the movement observation clock in seconds. The position, wrapped yaw,
two original speed fields, weakest glyph match and movement flags are stored without images. Opening
a file validates each row and its order. Scrubbing uses the captured values rather than current inputs.
The raw diagnostic requires two units of horizontal displacement without a missing frame or gap above
50 ms. Its [short lookback](calibration.md#first-run-no-physics-changes) is distinct from the estimator below.

## Streaming estimator

[MotionEstimator](../src/StrafeTrainer.Core/Telemetry/MotionEstimator.cs) consumes one accepted
frame at a time. Use one instance per stream, pass the original capture indices, and call `Reset`
when ending the stream. There is no access to future samples or dependency on playback speed.
It retains at most 64 readings. A missing index, non-increasing clock, gap over 50 ms, switch of
readout type, yaw jump over 20 degrees or glyph score below 0.65 breaks the history. Confidence is
a filter, not a probability. Input must be at most 10 ms old, not from the future, and stable
through the pairing interval. Changes restart that interval, not the physical jump.

[MovementStateClassifier](../src/StrafeTrainer.Core/Telemetry/MovementStateClassifier.cs) treats
45 ms of flat height as ground or sliding. To recognize flight it compares vertical velocities
over the last 30 ms and the 30 ms ending 60 ms earlier. Their difference must match 60 ms of
profile gravity within 20%. For scalar speed the velocity estimate uses the displacement direction
and the midpoint's displayed speed, not distance divided by capture time. Very short or implausible
displacements give no evidence. A sudden velocity change discards the old arc. Large horizontal
kicks or launches over 350 vertical u/s veto flight for up to 1 or 1.5 seconds respectively, ending
earlier on clear ground. This veto survives dropped readings; an impulse that was never observed
can still be missed. The states are inferences, not game flags.

### Pairing yaw with pre-step movement

For interpolated simulator samples with a known yaw lead, pair yaw with vector velocity **one
tick earlier** on the movement clock. When yaw leads by more than one tick, use an older yaw
rather than extrapolating velocity. Scalar simulator positions integrate the end-of-tick XY
velocity, so use the preceding tick's displacement ending at that earlier time.

For recorded scalar HUD data, test a different hypothesis from the
[steady-turn fits](calibration.md#controlled-follow-up-violet). For a command displayed at `t`,
take the displacement centered at `t - phase - tick`, spanning two ticks. The extra tick selects
pre-step rather than post-step velocity. Compare phases of 20, 25 and 30 ms; use 25 ms for the
central estimate and include the endpoint deviations, rounding and a 2 u/s speed allowance in
the uncertainty check. This is an engineering margin, not a confidence interval. The apparent
phase is **not** subtracted from input timestamps and is not measured input or display latency.
The raw replay displacement remains a separate, uncorrected diagnostic.

### Provisional turn feedback

[StrafeAssessor](../src/StrafeTrainer.Core/Telemetry/StrafeAssessor.cs) consumes **every** estimate,
including frames without a direction. It only considers airborne, single-key left or right turns.
Both halves of the last 50 ms of yaw must agree, the latest view change must not reverse, and
the turn must average at least 15 degrees/s toward the held key. The entire estimated XY speed
interval must be within 200-430 u/s. Below the cap there is no lockout; insufficient movement,
unsettled input, an angular allowance over two degrees or an ambiguous zone also give no grade.

The model must agree across the angle interval at both ends of the speed interval, including
the predicted speed-loss edge. Entry requires an additional 0.5 degrees of clearance and 50 ms
in the same zone on the same side. Once confirmed, only the extra clearance is removed. A boundary
overlap, discontinuity, reversal or other loss of evidence immediately clears both cue and score.
Efficiency is `clamp(predicted gain / best modeled gain, 0, 1)` for that frame, **not** measured
net acceleration or a percentage of the jump. A sweet-spot cue need not mean maximum efficiency.

On opening a recording, [the review window](../src/StrafeTrainer.Windows/MainWindow.xaml.cs) runs
one fresh estimator and assessor in capture order on a worker thread. Sessions contain no hero
metadata, so review uses the provisional Default profile, not the hero selected in Angle Lab. Each
frame has one stored result. Cue navigation indexes the first frame of each uninterrupted graded zone.
Seeking never advances the estimator, and future observations cannot change an earlier verdict.
Starting a capture or loading another recording discards the review. Live capture remains diagnostic only.

## Measurements and limits

Local Release checks using the supplied full movement test, 2560x1440 at 120 fps, about 203 seconds:

| Check | Observed | Interpretation |
| --- | --- | --- |
| FFmpeg decoded video, native grayscale crop per frame | 20,127 accepted / 24,309 decoded; 4,182 rejected (17.2%) | Acceptance is **not** OCR accuracy. The longest accepted-to-accepted gap was 450 ms. |
| Reader only, including validation | 0.121 ms mean, 0.226 ms p95 | Excludes decoding, capture, rendering and input. |
| Straight motion at 370.08 u/s | 216 differences, +0.028° mean error, 0.087° RMS | Compared XY heading with displayed yaw (plus 180° for back). Not a turning test. |
| Native WGC against a controlled borderless window displaying the movement fixture | 180/180 matched position X, yaw and speed | Exercises GPU copy and readback, not Deadlock or overlay latency. |

The straight windows (seconds by decoded frame index / 120) were 5.60–6.26, 8.40–8.96 (back),
10.40–10.86, 13.00–13.80 (back), 20.25–20.58. Both adjacent accepted readings had to show 370.08,
equal Z, displacement >=2 units and time difference <=25 ms. At about 21 s, A was lit and XY heading
was turning left, but the uncorrected angle was near 76° while estimated horizontal speed increased.
That conflicts with a simple 80 u/s lockout model at this speed. Do not infer cap or yaw lag from this alone.

In the [first numeric session](calibration.md#first-numeric-session-violet), a short multi-frame
baseline increased replay's available uncalibrated angles from 4,483 to 14,144 of 17,187 readings
with stable directional input. For A or D alone, availability rose from 2,454 to 7,271 of 8,684.
All 5,336 original adjacent motion estimates were unchanged. Availability is not accuracy: the
displacement averages past movement and is not paired to the engine's pre-step command.

[Synthetic tests](../tests/StrafeTrainer.Core.Tests/Telemetry/MotionEstimatorTests.cs) at constant
500 u/s with 2-decimal rounding, 35 ms common latency, 1.5 ms frame jitter and a yaw wrap gave
0.055° RMS for scalar 120 fps with a known 25 ms yaw lead, 0.040° for scalar 240 fps without a
lead, and 0.003° for vector 120 fps with a known 10 ms lead. Each absolute bias was below 0.03°.
These test the estimator with known timing, **not** the game or the provisional HUD phase.

Replaying the two Violet sessions with the Default profile gave the following coverage. Feedback
columns count readings, not ticks; a cue can span several readings, and a jump can have several cues.

| Session | Readings | Turn faster | Maintain | Turn slower | Distinct cue starts |
| --- | ---: | ---: | ---: | ---: | ---: |
| Mixed | 21,248 | 41 | 252 | 65 | 26 |
| Controlled | 26,642 | 12 | 294 | 111 | 28 |

All nine fixed-view controls and all four [suspected second launches](calibration.md#controlled-follow-up-violet)
in the controlled session remained neutral. The latter check covers 55.43-56.75, 58.13-59.45,
92.72-94.06 and 110.43-111.75 seconds from the first reading. These are checks on when the trainer
withholds feedback, not independent labels for the turns it grades.

**Not established:** <=1° bias and RMS during turns at 500 u/s, <=50 ms p95 input-to-display latency,
and actual game CPU/GPU impact. On the controlled window, WGC `SystemRelativeTime` occasionally led
the callback's performance-counter time by about 7 ms. Keep the clocks separate; subtracting them
directly is not an end-to-end latency measurement. Verify against synchronized game data before
presenting these estimates as calibrated coaching.

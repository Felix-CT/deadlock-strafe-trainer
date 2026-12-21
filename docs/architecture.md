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
one fresh [OverlayPipeline](../src/StrafeTrainer.Core/Overlay/OverlayPipeline.cs) in capture order
on a worker thread. Sessions contain no hero metadata, so review uses the provisional Default profile,
not the hero selected in Angle Lab. Each frame has one stored result. Cue navigation indexes the first
frame of each uninterrupted graded zone. Seeking and playback never advance the pipeline, and future
observations cannot change an earlier verdict. Starting a capture or loading another recording
discards the review.

### Coaching overlay

[OverlayPipeline](../src/StrafeTrainer.Core/Overlay/OverlayPipeline.cs) chains the estimator, the
assessor and the jump review. Replays, the simulated demo and live capture all use it, so a replayed
frame shows exactly what the live overlay would have shown. Each
[OverlayFrame](../src/StrafeTrainer.Core/Overlay/OverlayFrame.cs) carries only that frame's verdict.
Tone, highlight, score and cue text all derive from the current assessment. There is no hold or fade
of an earlier cue; a neutral frame shows the dial and needle in grey with its reason.
[CoachingText](../src/StrafeTrainer.Core/Overlay/CoachingText.cs) holds the wording for both the
overlay and the replay details.

**Live path.** With the overlay enabled, [PracticeMonitor](../src/StrafeTrainer.Windows/Capture/PracticeMonitor.cs)
runs a Default-profile pipeline on the capture thread for every accepted reading. It publishes the
frame and a QPC timestamp as one immutable volatile record. Jump reviews copy their samples before
publication. The [overlay window](../src/StrafeTrainer.Windows/Overlay/OverlayWindow.cs) polls once per
WPF frame and applies [OverlayFreshness](../src/StrafeTrainer.Core/Overlay/OverlayFreshness.cs):

| Age of last accepted reading | Shown |
| --- | --- |
| up to 50 ms | the frame as published |
| over 50 ms and under 250 ms | the measurement, with the cue withdrawn ("Waiting for fresh HUD data") |
| 250 ms or more, unknown, capture failed, Deadlock not focused | nothing |

Rejected HUD reads never refresh the timestamp. The 50 ms limit matches the assessor's continuity
limit. It is applied by age rather than per read because single rejections are common: 17.2% of
decoded frames in the full movement test below. The capture sequence still counts rejected reads,
so the estimator sees the gap. Replay playback applies the same rule, measuring age as the playback
time since the reading shown; a paused or scrubbed reading is shown as recorded. In the two recorded
sessions no graded reading was followed by a gap longer than 28.6 ms, so the withdrawal has only been
exercised by removing readings from a recording.

**Window.** A topmost layered WPF window with `WS_EX_TRANSPARENT | WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW`
added before it is first shown, `ShowActivated = false` and `SWP_NOACTIVATE` on every move. It cannot
take focus or receive clicks. It is sized in device pixels from the game's client rectangle:

- height `0.28 × client height`, with width set by the panel's 440:414 aspect ratio;
- centered horizontally, with its top `0.09 × client height` below the client center.

At 2560x1440 that is 428x403 pixels at (1066, 850). A `Viewbox` scales the panel, so Windows display
scaling does not affect its size. The window is hidden by content opacity rather than
show/hide, and is placed again only when the client rectangle changes. Windows Graphics Capture records
only the game window, so the overlay cannot enter the OCR crop. A headless harness confirmed:

- the extended styles;
- placement over a moving window;
- hiding when minimized or without data;
- that showing and moving the overlay never changed the foreground window.

It does not test Deadlock itself: whether a topmost window changes the game's presentation mode or
latency has not been measured. Exclusive fullscreen is not supported.

**Jump review.** [JumpReviewBuilder](../src/StrafeTrainer.Core/Overlay/JumpReview.cs) opens a segment
on the first airborne frame. It closes the segment on:

- grounded or sliding;
- time going backwards;
- a gap of 0.1 s or more between accepted readings;
- inconclusive readings continuing more than 0.3 s past the last airborne or impulse evidence.

The segment ends at the last airborne or impulse frame, and impulse tails are kept. It is published
only if the airborne span is at least 0.15 s. Graded time is credited only between consecutive
capture sequences at most 50 ms apart and in the same zone at both ends. Over-strafing and predicted
speed loss both count as over. View turn-backs are reversals of unwrapped yaw beyond 1.5° of
hysteresis; the initial turn direction is not a reversal. A key switch (left alone to right alone, or back)
is timed at the midpoint between the last reading on one side and the first on the other, with half
that span as its uncertainty. Yaw rises while turning left, so a switch to the right key belongs to a
yaw peak and a switch to the left key to a trough. In both recorded sessions the view turned toward the
held key in 98% and 99.96% of 100 ms windows. Each switch, in time order, takes the nearest unmatched
turn-back toward its new side within 0.3 s. Pairs never cross, and a turn-back nearer the next switch
toward the same side is left for that switch, so a small aim correction cannot shift later pairs.
Unmatched counts are kept. Unread frames count every missing capture sequence inside the segment. The median offset and the start and end speeds are **observed HUD and key timing**,
which includes capture and recognition delay, not the engine's command timing.

**Simulated demo.** [PracticeDemo](../src/StrafeTrainer.Core/Simulation/PracticeDemo.cs) scripts four
jumps (under, sweet spot, over and mixed), each after a short ground run, with 200 fps readings, 2-decimal
rounding and timing jitter. It is deterministic and used by the tests. The UI labels it
**SIMULATED / NOT GAME DATA**; it shows what the cues look like, not how accurate they are.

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

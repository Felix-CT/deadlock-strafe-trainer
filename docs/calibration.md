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
   motion estimates are expected at rest, at a key change or after a gap. Replay prefers two adjacent
   readings. If the latest XY movement is nonzero but below two units, it looks back up to 20 ms for
   two units of travel without crossing missing frames, stops, uncertain inputs or key changes.
   The observed angle uses a recent displacement, not a calibrated pre-tick measurement.

Logs are opt-in, local and unencrypted under `%LOCALAPPDATA%\StrafeTrainer\Recordings`. The app shows
the file path. Each `.session.jsonl` contains numeric HUD readings, clocks, a sequence number, match
score, input uncertainty and movement flags (forward 1, back 2, left 4, right 8). No names, audio, images, mouse movement
or typed text are recorded. The game console and chat are not reliable focus boundaries; stop first.
To share a run, copy just that file to the repository's ignored `media` directory and provide the hero,
game build if available, any changed settings and the order of the maneuvers. Do not commit raw sessions.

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

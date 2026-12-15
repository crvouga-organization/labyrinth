# Reviewing changes in motion

Keep media local until publication is authorized. Reuse matching evidence
from a stable local directory outside disposable worktrees. Send the owner
paths, seeds and limitations only for material new results. Bundle related
changes. Skip duplicate comparisons and presentation-only work. Include
the relevant evidence in the PR description when opening a PR.

Check natural coastlines before the port. Compare the same geographic
frame and scale before and after choosing a landing, recording all rejected
sites and the most similar pair of islands. Compare consecutive IDs,
0 against 32, 1 against 33 and independent high IDs. Then hold the geology
fixed and alter one input to settlement. Trace effects on migration, trade,
vacancy, roads and the people encountered on an ordinary walk. Mark modeled
history, physical interactions and purely visual details separately.

| Change | Minimum useful comparison |
|---|---|
| Materials, camera, levels | Same gameplay position, heading, time of day, preset and seed before and after |
| Interaction, motion | 15 to 30 seconds including approach, contact and consequence |
| Sound | Stereo capture of the actual live mix and a note about the listening device |
| Multiplayer | Shared cause and replicated result in independent clients |
| Performance | Same route and hardware, frame and tick p50, p95, p99 with capture overhead labelled |

Record commit, dirty tree status, seed, input source, OS, GPU, preset and
resolution. For a new milestone reserve two fresh seeds before editing. Mark human play, bots, generated stimuli, physical microphones,
local loopback and hosted sessions separately. A still or frame comparison
cannot sign off motion, sound or comfort.

## The Haven and escape

The player knows only **Find a way out.** Review a first attempt without
directions, markers or the developer survey. Can the player recognize home,
read the motion of a gate and find a familiar place again the next day?
Watch one person go about their work, change one condition and come back.
Look for reasons to stay and for different attitudes to leaving. Call out
repeated animations and places where a sound has no visible cause.

Compare the developer surveys at the same scale after free play. Verify
substantial connected habitat, offset, five uneven regions and different
conditions at the outer wall. A shallow shortcut can be useful. Keep the
outer openings beyond the first two regions without requiring a sequence
of visits. Test an outward bearing, an unanticipated detour, a late join
and a checkpoint during motion. Check escape under
real input and collision for every page. A solver certifies feasibility
only. It does not certify navigability, pleasure or ambition.

- Run `python3 tools/studio.py basin 7` for an overview. Change the pose
  to `forest`, `pond`, `plain` or `farm` for player height.
- Run `python3 tools/studio.py film 7 farm` to stand still beside the crop.
  Pre-roll advances an ordinary quiet room by 238 seconds. A different
  survey, demand or disturbance can leave the field empty.
- Replace `farm` with `inner`, `outer` or `dawn` for real gate motion from
  a known starting time and location. Use `escape` for a full synthetic
  walk, or `last-turn` for its end. The latter verifies the whole walk
  first, then restores a checkpoint 12–24 seconds before the crossing.
  Disclose cuts, pre-roll and silent or missing portions. Keep routes,
  locations of openings and comparisons out of player-facing material.
- Set `LAB_FRAME_COST=1` during a native run to record CPU and GPU spans.
  They overlap. Do not add them or equate one pass with total frame time.

## Local capture on Linux

Use a private Weston compositor with GL and XWayland, plus FFmpeg with X11
capture and libx264. Build the server and client separately with
`cargo build --locked -p server` and `cargo build --locked -p client`.
Run `python3 tools/record.py 7 home` and repeat with `watch` and `interrupt`. This starts a new
loopback server and a Bevy player. Only the travel runs add a companion. The recorder only
opens its own private display. It captures the player view and the generated
stereo mix to .local/review, with a log and JSON metadata. Inspect the actual
walk at speed. Confirm that the clip includes the moment claimed. Keep a
separate run without recording for frame-time comparisons.

For short capture jobs run `LAB_SECONDS=270 python3 tools/studio.py film 7 watch`
and `LAB_WATCH_FROM=250 python3 tools/studio.py film 7 watch`. The second
command checks 306 seconds of stillness with normal inputs, then restores
the checkpoint at 250 seconds. The new client has fresh camera settling,
a new audio engine and a separate recording clock. Keep the overlap for
comparison. Label any splice and report the two sets of timings separately.

Use seeds 7, 118 and 241 for the comparison sheet. Review the sloping market,
bridge, open field, crest, first turn, scale and return. Compare lit
and unlit scenes. Document the weakest moment, the underlying change and the
new capture. Record gaps explicitly, especially Mac hardware and real voice.

## Immersion review

Judge integrated play against the single minimum of The Legend of Zelda:
Twilight Princess. Inspect light and material detail at arm’s length and at
the horizon, acting in the face and hands, audible work in the street, the
musical phrase across thresholds and contact sounds against exact motion.
Rate each as below, unverified or ready for the user's review. A standout
image cannot compensate for a lifeless action. Preserve original designs.

Use the same criteria for every treatment. At walking speed, pause and watch
the street long enough for a task or greeting to finish. Change something the
world can sense. Return through the same street. Look for a fixed face, missed
footfall, recurring pose, unmotivated light, silent mechanism, musical seam or
hitch. Rank the most distracting break irrespective of discipline. Fix it and
repeat the capture before moving to a new area. Test free play separately from
the repeatable input walk.

On Linux run `python3 tools/studio.py entry 7`, `python3 tools/studio.py sheet`,
and `python3 tools/studio.py film 7 day` or substitute dusk. The sheet pairs ten
locations under both lights. Studio keeps the last files in .local/review/previous.
Archive important studies separately before a third run.
Check builds with the same preset and without competing captures. Share the
shortest useful clip with synchronized sound early. Ask someone who did not
author the change to review it. Separate what was seen, what was heard and on
what device, what was measured and what could not be verified. Record dissent.
No automated score or agent vote approves the work.

The authority must finish the p99 tick inside its 30 Hz interval. The local
four-client probe also rejects over 16 KiB/s of payload per player excluding
handshake, framing and media. These are regression alarms. Inspect smaller
changes against matched runs. Aim for 16.67 ms at 1280 × 720 on the native
client. Record the adapter and p50, p95, p99. Report still capture latency
separately from the uninterrupted walk. Keep the impact of recording visible.

## Before extending the district

1. Capture an ordinary player view before changing the weakest passage.
   Match seed, light, camera, controls and preset after each iteration.
   Record a discarded candidate and its visible defect. A sheet is diagnostic.
   Select for composition and readability in motion after technical rejection.
2. Run `python3 tools/studio.py film 7 home`. Follow the companion over uneven
   land and the spur to the oak. Check the close pickup, the hoist, first
   turn, reverse view and night return. A studio run is synthetic input at
   player speed. Dusk is an initial clock choice. No later clock changes.
3. Run `python3 tools/studio.py film 7 watch` for five stationary minutes
   and repeat with `interrupt` for one minute with one call. The authoritative
   flock can respond to approaching workers before anyone shouts. Compare
   `quiet` and `call` for an exact fork. The photo client holds tick 81.
   Use `cargo test --locked -p sim --test life -- --nocapture` for delayed
   work. Note silence and repetition as carefully as surprising events.
4. Run `python3 tools/studio.py sheet`. Inspect ordinary corridors with the
   two unfamiliar seeds. Mark issues that repeat across seeds for a recipe fix.
   Ask a fresh player, when available, to find a landmark, deduce the gate
   and find shelter before the closing without coaching. Document confusion directly.
   Measure on the intended Mac and test four actual voices before sign-off.
   An automated walk cannot satisfy those human checks.

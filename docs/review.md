# Reviewing changes in motion

Keep media local until publication is authorized. Reuse matching evidence
from a stable local directory outside disposable worktrees. Send the owner
paths, seeds and limitations only for material new results. Bundle related
changes. Skip duplicate comparisons and presentation-only work. Include
the relevant evidence in the PR description when opening a PR.

Before accepting a port, inspect the five-ring reservation. Compare its
area in connected, cargo-width bays to the unbuilt island. Report the
narrowest usable join, the depth of the accessible branches and separate
room for machinery and a second opening in every region. Show the worst
case and failures alongside consecutive and new seeds. A reserve measures
capacity only. Demonstrate the actual first ring with a player solving the
lock, entering an inaccessible place and carrying cargo home through the
second passage after reloading. Record the real walking gap from town.

Run `cargo run --release --locked -p tools --example approaches` to sample
the road every four metres with its actual bearings. The `islands` example
uses the same observer at the walking player's position after physics.
Both follow the [terrain horizon method of Wang, Robinson and White](https://www.asprs.org/wp-content/uploads/pers/1996journal/oct/1996_oct_1157-1164.pdf#page=1).
The observer subtracts the angular intervals covered by foreground trunks,
crowns and boulders. It measures the inner 78 degrees at a 1.6 m eye. A
glimpse requires three distinct courses at least 0.005 radians high along
five rays, three adjacent. Keep missing views in the survey. Verify them in
the native game because simplified leaves, light, haze and stride change
the result. Never move a camera, cut trees or choose a seed to pass it.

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

## The voyage and the first ring

Start aboard the cutter. Check that looking around feels responsive and
the empty cradle makes sense after the return. Step off the road, encounter
a working resident, then locate the distant works without an instruction
marker. Watch, change one cause and revisit the same place. Notice any
gaze that fails to follow a visitor or sound without a visible source.

Check that the player can glimpse somewhere worth unlocking. Try two
solutions, a partial load, obstruction, withdrawal and a later arrival.
A solved puzzle gives access to a substantial new place and a second
route that still works in both directions after saving. Follow the
creature independently of the player. Carry the Tideglass past the same
obstacle on the way back. Locate home by the bell or lighthouse and
secure it aboard. Only the loaded cradle should award the voyage.

- Run `cargo run --release --locked -p tools --example islands` for the
  public-input voyage and control retrace. Compare ticks and distance.
  These prove traversal. Creative acceptance still needs actual play.
- Compare matched harbor, off-trail, ridge, first lock and return views.
  A checkpoint excerpt needs the time, actual progress and cuts labelled.
  Keep survey routes and possible solutions out of player-facing material.
- Set `LAB_FRAME_COST=1` during a native run to record CPU and GPU spans.
  They overlap. Do not add them or equate one pass with total frame time.

## Local capture on Linux

Use a private Weston compositor with GL and XWayland, plus FFmpeg with X11
capture and libx264. Build the server and client separately with
`cargo build --locked -p server` and `cargo build --locked -p client`.
Use `python3 tools/studio.py film 7 ramble` for an off-road round trip.
Use `crew` for four independent sockets. The full voyage records to six
seconds past the actual payoff, with a 670 second timeout. The final check
uses the room's cargo grip and moving deck instead of a world coordinate.
Use `home` for a late departure. The review tool measures a rehearsal to
the return crossing and starts a fresh room with that much daylight plus
eight seconds. It never corrects the clock along the way.

Repeat with `watch` and `interrupt`. Each starts a new
loopback server and a Bevy player. The recorder only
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

Run a fresh player seed through [creation](content.md#world-by-seed).
Report the ID before looking at the land, cold and cached times, any rejected
sites, the guest’s restored state and the loaded return. Confirm an independent
repeat, a different number and damage handling. Use consecutive installed
IDs and the worst measured island. Review the market,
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
2. Run `python3 tools/studio.py film 7 home`. Follow the marks of traffic over
   uneven land. Check the close pickup, the hoist, first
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

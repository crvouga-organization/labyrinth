# Reviewing changes in motion

Keep media local until publication is authorized. Show early milestones in
the task conversation. Include the relevant evidence in the PR description
when opening a PR. Keep a matching capture from the base commit before editing.

| Change | Minimum useful comparison |
|---|---|
| Materials, camera, levels | Same gameplay position, heading, time of day, preset and seed before and after |
| Interaction, motion | 15 to 30 seconds including approach, contact and consequence |
| Sound | Stereo capture of the actual live mix and a note about the listening device |
| Multiplayer | Shared cause and replicated result in independent clients |
| Performance | Same route and hardware, frame and tick p50, p95, p99 with capture overhead labelled |

Record commit, dirty tree status, seed, input source, OS, GPU, preset and
resolution. Mark human play, bots, generated stimuli, physical microphones,
local loopback and hosted sessions separately. A still or frame comparison
cannot sign off motion, sound or comfort.

## Local capture on Linux

Use a private Weston compositor with GL and XWayland, plus FFmpeg with X11
capture and libx264. Build the server and client separately with
`cargo build --locked -p server` and `cargo build --locked -p client`.
Run `python3 tools/record.py 7 day` and repeat with dusk. This starts a new
loopback server, the Bevy player and a companion client. The recorder only
opens its own private display. It captures the player view and the generated
stereo mix to .local/review, with a log and JSON metadata. Inspect the actual
walk at speed. Confirm that the clip includes the moment claimed. Keep a
separate run without recording for frame-time comparisons.

Use seeds 7, 42 and 93 for the comparison sheet. Review the entry, both bends,
the weight, the latch, the hill beyond the wheel and the way back. Compare lit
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
and `python3 tools/studio.py film 7 day` or substitute dusk. The sheet pairs six
locations under both lights. Save the base files before repeating in a checkout.
Check builds with the same preset and without competing captures. Share the
shortest useful clip with synchronized sound early. Ask someone who did not
author the change to review it. Separate what was seen, what was heard and on
what device, what was measured and what could not be verified. Record dissent.
No automated score or agent vote approves the work.

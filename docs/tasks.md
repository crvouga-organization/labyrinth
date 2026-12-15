# Working on the first expedition

Start from the agreed green commit in a separate T3 worktree. Read the
[ownership map](owners.md), [art guide](art.md), [current audit](systemic-audit.md)
and [review practice](review.md). These briefs are independent ways to test
the same trip. Keep original work at the Twilight Princess quality floor,
including inhabitants, sound and movement.

For every brief, name the physical cause, the person or system that can
change it, and the observation that would prove it wrong. Compare consecutive
installed islands and unseen histories. Keep the worst failure alongside
the ordinary case. A validation walker belongs in `scenario`. Keep decisions,
events, scenery and seeds independent of what a review camera will see.

## Freight at a busy crossing

Work in [the village](../domain/src/village/README.md). Trace a delivery
from a staffed address to the mill and along the worn route to unloading.
Observe the same morning twice, once with a clear crossing and once with
actual traffic in the way. Compare who yielded, who still ate, where the
grain fell and what the birds did. A person needs a local reason to pause,
give way, change plans or resume. Keep their place in the world across a
checkpoint. Test both travel directions, a late arrival and no players.

Run `cargo test --locked -p domain village`, the flock fixtures and
`cargo test --locked -p sim`. If a crossing fails, trace the bad sightline,
clearance or decision before changing movement.

## Finding a way through the first ring

Follow the [compiled approaches](../wire/generators/tracks/README.md) from
both the settlement and open country to the [first lock](../wire/generators/valley/README.md).
At walking height, find what points to a place beyond reach. Check the
actual pan, load, chain and both shutters. Try removing the load before
the catch seats. Compare a single traveller moving ballast with two people
standing together. Verify that moving the catch grants access to a real
district and that it also opens a faster route home.

Run `cargo test --locked --release -p sim --test first_ring -- --ignored --test-threads=1`. Use the extended
`python3 tools/verify.py --release --sweep` separately for every installed
world. Log the new area, detour and loaded seconds saved. Check both ways
after restoring a moving mechanism. Keep future ring capacity distinct
from what a player can actually explore today.

## Voices and stone

Use [the existing resident voice](../client/src/sound/residents.rs) and
[measured overhead surfaces](../client/src/sound/rib.rs). Compare a
resident's reaction during work with a quiet passage. Keep lips, sound
onsets and effort together. A repeated snapshot or reconnect should never
repeat a greeting. Trace a footfall from the port to a cut and under an
arch. Check that moving the source or changing the height changes what
the listener hears, with no route cue. Keep the original live mix and
verify headroom, perspective and quiet gaps. Run
`cargo test --locked -p client sound`. Document licenses and reproducible
conversion for any new sources.

Use [the native protocol](performance.md) for matched, optimized trials.
The target is sustained 60 FPS on the player's M5 MacBook Air. Keep
offscreen and proxy results separate. Share only material visual changes
in the local review gallery. Report what was actually seen, heard and
tested, with any remaining gaps.

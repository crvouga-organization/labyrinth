# From the arriving boat to the Tideglass and back

This is a working audit of the first island expedition. Keep the **actual round trip**
as the test of a world. Only securing the physical Tideglass in the cradle completes
the voyage. Preserve player control, peaceful returns, unexpected physical solutions
and a world that continues without a visitor.

## What determines what

| Source of truth | Current consequence | Remaining limit and a test that can disprove the model |
|---|---|---|
| [Installed worlds](../wire/generators/worlds/recipe.json) and [identity](../wire/src/worlds.rs) | The release lists 38 full-width seeds. Installed pages support new games and repeat visits. Reject a missing ID at admission. Older save readers translate their original draw once. | An arbitrary new number needs a complete offline build. Compare 0 with 32, 1 with 33, consecutive islands and independent large IDs. Reorder pages in a scratch release and compare by identity. |
| [Natural survey](../wire/generators/inlet/README.md) | Folds, rock resistance, inundation, downhill flow and plant potential precede land claims. Evaluate the whole coast and preserve geographic north when aligning the arrival. Power, crossing demand and marine sightlines constrain the mill, bridge and light. | Drainage still favours grid directions. Compare north-up silhouettes before and after siting, the closest pair, unsuitable shores and the worst accepted offer. Close a reach or reduce discharge on identical relief. Keep failures. |
| [Upland reservation](../wire/generators/reserve/README.md) and [ring](../wire/generators/valley/README.md) | Reserve connected, dry, graded bays before siting the port. Test countryside reach with the reservation blocked. A solved counterweight opens a district and a second passage. A physical catch keeps both open across saves. | Five rings are a capacity study. One district is playable. A 6.4 m planning allowance does not prove that a loaded player fits a particular opening. Test the moving catch, both carry directions after reload, jammed gates and attempts to bypass the lock. |
| [Growth](../wire/generators/town/README.md), [freight](../wire/generators/tracks/README.md) and millrace | Eight generations determine employment, trading, vacancy, reuse, lane wear and door demand. Trunk positions, shelves and water constrain travel. The wheel and paddle sounds share the surveyed channel and drive. | Boats use a common local pier orientation. The fine town survey and building kit set hard limits. Vary fleet prices against unchanged geology. Compare the addresses, unloaded alternatives and freight clearance, including the most repetitive frontage. |
| Basin, haven, [grove](../wire/generators/grove/README.md), [fields](../client/generators/cropland/README.md) and [regrowth](../client/generators/regrowth/README.md) | The ground diagonal supports actors, soil, tree roots and wind-bent stems. The pond shore, wet feet and dry walk use the same water stage. Rocks and trees with solid footprints enter the collision survey. | The word haven survives in the habitat pack name. Tree cohorts and soil are compiled snapshots. Check the worst dry reachable interior, closures after planting, tile boundaries and contact with the outermost wind-blown leaves. |
| [Village](../domain/src/village/README.md), lanes and [flock](../domain/src/flock/README.md) | Twelve residents pursue needs and remember contact. Seven birds react to local risk and the finite supply left by unloading. A claimant needs perception, motivation and physical access to the dropped treasure. | A census represents many more people than the authority currently follows as individuals. Compare five quiet minutes with blocked unloading from the same checkpoint. Trace deliveries, grain, feeding and departures. Test a changed call with a stationary observer. |
| Interior life, [physics](../physics/src) and [authority](../sim/src) | The first lock responds to supported mass. Two people can leave the ballast in place. The inner sluice uses the hungry grazer, apple, pressure and latch. A dropped, passed or recovered object keeps one owner. The expedition pays participants once. | The inner yard, gate axis, lever arms and mechanism family remain shared constraints. The same lock appears in different spatial settings. Test removing the apple, changing audible disturbance, holding an opening, losing a carrier and recovering a checkpoint in motion. |
| [Wall bedding](../client/generators/bedding/README.md), [climbers](../client/generators/climbers/README.md), [estuary](../client/generators/estuary/README.md) and [winch](../client/generators/winch/README.md) | Building bearings, damp joints, channel velocities and moving loads drive visible and audible detail. Steps under a rib use the height of the rendered soffit. | Upper masonry stays above the playable volume. Fine leaves, rivets and surface relief are cosmetic. Compare both detail levels, real swept volumes, the earliest and latest echo, pitch transitions and unexpected clipping on foot. |
| Network, checkpoints and [delivery](deployment.md) | Protocol 12 separates crew seats from inhabitants. Native clients and the authority share the compiled release. Check build identity, signatures, staged activation and return to a compatible room. | A local update trial cannot show that a public signed channel is live. Reconnect with an older save and check ownership, old completions and failed-launch rollback. Keep secrets, saved rooms and hosted resources out of content builds. |

## Working rules for every change

1. Identify the shared cause, its units, owner, offline product and runtime consumer.
   Change the rule at its source. Keep cameras, example walkers, chosen seeds and
   review counters out of simulation decisions. Record the project-specific
   approximations and the research used.
2. Add a deterministic fixture plus a changed-cause control. Include the ordinary
   and worst results, with the original inputs and any rejections. Compare checkpoint
   continuation and replay. Preserve the raw graded observations beside the gallery.
3. Bake affected products in dependency order with [the content tools](content.md).
   Fast checks consume existing products. Keep generation and bulk analysis out
   of launcher startup, ordinary builds and frame work.
4. Run the focused checks, then queue extended coverage independently. Keep the
   full first-district trip and its sound intact. Inspect unfamiliar islands on
   foot. A successful geometry check cannot judge beauty, discovery or fun.

```sh
python3 tools/boundaries.py
python3 tools/content.py check
python3 -m unittest discover -s tools -p test_systemic.py
cargo test --locked --release -p physics
cargo test --locked --release -p sim --test interactions --test yard --test first_ring
cargo test --locked --release -p client --features remote
python3 tools/verify.py --release --sweep
```

Static dependency checks can miss a generator rewritten inside a renderer.
Inspect new runtime loops, macro inclusions and build scripts. Follow
[review practice](review.md) for motion and the live mix, and
[the performance protocol](performance.md) for matched native trials. The
60 FPS floor requires sustained play on the M5 Air. Keep proxy results separate.

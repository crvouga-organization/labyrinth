# The first disjoint merge

The playable base was 1179c7e386cc702c7cdc5a9a3c7f661e22a1e649.
It includes the generic sensory, grip, pressure and motion rules, an example
district and ceramic fixture, and a weight-only walker. Seed 7 took 1,207 ticks.
The empty branches had no goat definition or fruit stimulus.

Three separate T3 worktrees branched directly from that commit. Each ran
three focused tests using only its own definition. Each changed pack.json
and fixture.rs in the directory below. The feature changes were data and
contract tests. New engine behavior was outside this exercise.

| Head | Directory under domain/packs/brook | Isolated check |
|---|---|---|
| b683edd | goat | cargo test --locked -p domain goat |
| c7b8434 | apple | cargo test --locked -p domain apple |
| b2f2ec1 | sluice | cargo test --locked -p domain sluice |

Three local merges ended at 956895d69bf1607356286ffc049ccbe4e81fcad0.
There were six added files, no overlapping paths and no shared edits. Inspect
with `git diff --name-status 1179c7e 956895d`. Compare each branch against
1179c7e with `git diff --name-only 1179c7e b683edd` and the other two heads.

The merged encounter on Linux produced the following full checkpoint hashes.
The traces include each ordered input and are regenerated under .local.

| Command | Ticks | Final BLAKE3 |
|---|---:|---|
| cargo xtask sim 7 | 1209 | a5f88b758af8c26976b123eb6e40c13f0794874716f6c488810c2bab17b000c2 |
| cargo xtask sim 7 fruit | 1339 | 3ccd08bf6bd4f8d8790f5658781009afc319fa22ed3b7283021b61bb22cc8ea4 |

Run `cargo xtask replay 7` immediately after either scenario. In both cases
the client inputs latch the gate, recover the seal and return to the village.
The post-merge test in sim/tests/interactions.rs checks actual supported
mass with the player and barrel clear, then branches a checkpoint. Removing
the apple keeps the gate closed. Leaving it lets the grazer return and load
the platform again. No conditional checks a goat identity in the mechanism.

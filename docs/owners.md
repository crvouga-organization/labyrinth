# Write boundaries

| Path | Owner and public contract |
|---|---|
| wire | integrator, versioned value types and stable coordinates |
| domain/packs/<namespace>/<name> | content author, pack.json and local fixture.rs |
| domain/src | rules owner, typed definitions, layout, sensory choices and mechanical response |
| physics | contact owner, Rapier insertion, mobility and supported mass |
| sim | integrator, fixed schedule and checkpoint. Interactions and inhabitants submit commands here |
| scenario | test owner, reads replicated views and emits only legal inputs |
| net | network owner, binary codec and client transport |
| server | session owner, membership, fixed deadline and durable storage |
| client | presentation owner, Bevy schedules, lighting, generated art and mix |
| tools | verification owner, replay runner and dependency enforcement |

Cargo metadata enforces the direct edges in tools/boundaries.py. A negative
control is available with `python3 tools/boundaries.py --forbidden`. Rust packages
build into each checkout's target directory. The OS assigns a port. Save,
trace and ticket files are under .local in the checkout.

## Copy for one task

Start from COMMIT in a separate T3 worktree. Write only PATH. Use CONTRACT
with INPUT to produce OUTPUT. Copy FIXTURE without dependencies on peer tasks.
Do not change NON_GOALS. Run CHECK. Commit only these paths when CRITERIA pass.
Report the commit, checks, integration order and any limitations.

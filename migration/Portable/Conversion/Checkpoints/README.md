# Expedition checkpoint handoff

This offline .NET 10 tool reads one **inner expedition** at a time. Keep this
directory and [its comparisons](../../Checks/Restore) outside Unity and the
shipping authority. The format boundary ends at [CheckpointTransfer](Transfer.cs).
The receiver needs schema 1 and the immutable chart. No saved engine handles,
spatial indices, serialized solver or source revision enter the gameplay record.

## Caller contract

[The delivery reader](../../../delivery/LegacyAuthority.cs) owns the authority
envelope, original generation, seat tickets and pending claims. Its caller can
pass the enclosed read-only memory directly. The following is integration code
for that caller. The two projects build independently.

```csharp
Receipt receipt = CheckpointConverter.Stage(
    authority.Checkpoint, expectedCheckpointSha256, ResolveChart, generationRoot,
    state =>
    {
        authority.ValidateClaimRuns(state.Run);
        VerifyReservations(authority.Accounts, state.Crew);
        VerifyReconstructedScene(state);
    });
CheckpointTransfer expedition = CheckpointConverter.Reopen(generationRoot, receipt);
```

- Inventory the original under a fenced writer. Pin the SHA-256 of the exact
  enclosed bytes, including any terrain envelope. Keep the envelope digest,
  accounts, generation and pending claims separately. A claimant may have
  relinquished a seat. Never retarget a claim or issue an award during import.
- Supply a trusted `Func<ulong, CheckpointChart>` for the exact seed. It returns
  the SHA-256 of the verified immutable chart (or a pinned catalogue identity),
  the 88-byte survey signature, landing, market, initial supply count and a
  placement check for each rock. Both strings use lowercase hex. Reject a
  missing chart or signature mismatch even if another survey has the same ID.
  The [fixture resolver](../../Checks/Restore/FixtureCharts.cs) checks shipped
  banks and their ordered digests. It only serves the sanitized tests.
- `Decode(bytes, resolveChart)` returns provenance and a copy of the logical
  data for inspection. It cannot detect an arbitrary plausible bit change.
  `Stage` requires the independent inventory digest, validates the copied input,
  round-trips its JSON and calls the required side-effect-free validator with
  an isolated projection. Throw on failure. This also runs on retries.
- Use a dedicated empty **0700** local directory per fenced generation with
  trusted ancestors, on Linux or macOS. The process must own this tree.
  The local file lock coordinates cooperating writers. The caller still owns
  any remote or cross-generation fence and deletion checks.
- The writer flushes two **0600** files in a unique private directory, verifies
  them, syncs the directory, renames it to `checkpoint-v1` on the same volume
  and syncs its parent. Only that published name counts. After interruption
  retry from the original inventory. Never promote a leftover `.partial-*`.
  Identical bytes reopen, while conflicts, links, extra files and damage fail
  closed. Retire abandoned directories only under the caller's exclusive fence.
- Pin the returned [receipt](Publication.cs) outside that tree. It covers source
  and transfer lengths and SHA-256 digests, source revision, draw, effective
  seed, survey identity, run and schema. SHA-256 supplies integrity given that
  trusted receipt. Reading a replacement receipt beside the data would defeat
  the check. This step publishes isolated files only. Durable room storage,
  switching the active generation and issuing claims remain with delivery.

## Reading schema 1

`expedition.json` is UTF-8, camel case, with named enums and unsigned 64-bit
integers as decimal strings. Points are in metres, +Y up and +Z towards shore.
Actor heights are at the feet. Body transforms are at body origins. Rotations
are XYZW quaternions, angles in radians, velocities in m/s and rad/s, mass in
kg. `Tick` counts 30 Hz solves, `Clock` is time of day and `Run` selects the
voyage. The chart supplies climate and relief. [Weather](../../../../wire/src/weather.rs)
uses the recorded calendar fraction, air seed, front and gust. No time or
random stream advances during conversion.

| Saved fields | Transfer rule |
| --- | --- |
| All revisions | Keep each seat's independent reservation, fate, participation, trophy, acknowledgement, inventory, controls and timers. Keep the layout and measured rules. Recover body roles by complete handles and gameplay tags. |
| 1–5 | Preserve victory and the timer separately. The standing crop starts at one day. Use fractional clearance and latch for a kinematic sluice or revisions 1–3. |
| 1–8 | Keep every available resident and memory. Revision 1 has no village. Revisions 2–8 save four residents, with speed and work deadlines from 5. Fill only missing households. |
| 4–8 | Retain seven flights and seed missing appetite without advancing the saved stream. Only exact end after residents permits the omitted v4 flock. Earlier revisions also require bird initialization. |
| 6–7 | Keep the seal and victory independently. Through 7 initialize one physical prize without a new win, display entry or claim. |
| 8–12 | Preserve physical grip, owner and cargo body. A secured prize already earned its display. Restore one entry without re-awarding. Default the crossing to the saved outward station, lid open and initial stores. |
| 9–12 | Preserve twelve households, needs, nine stores, spills and bird memories. Trips and basket custody begin at 10. The town uses the fixed market through 10 and the surveyed inlet from 11. Initialize absent livestock only for an inhabited village. |
| 1–11 and 12–13 | Resolve the original draw modulo 32 only through 11. From 12 use the full ID and verify the saved signature. The receipt retains the original draw. |
| 13 | Keep directed crossing phase, coffer, remaining stock, individual provisions, coins, effort ticks, lifetime count and up to five recent display IDs in chronological order. An absent herd remains absent. |

[Placement](Placement.cs) retains reference points alongside exact saved world
poses. World, water and field positions stay in world coordinates. Landing and
market offsets are local to their sites. Deck positions follow the launch,
home fitting or pier, with height relative to deck. For a resized pier scale
the planar offset by the ratio of new to saved half extents. A held item's
offset is relative to its owner's feet. A pristine coffer item uses the prize
footprint. Other heights are absolute. Loose fruit has no saved height.
Disconnected passengers use the reserved position even when the disabled
rigid body was left behind. Apply town displacement to local attention,
interruption and object memories, birds, aims and spills. Preserve field
carriers' world positions and directions. Never apply a shift twice.

[Mechanisms](Motion.cs) include body and target poses, velocities, inertia,
forces, contact materials, limits, drives, travel, speed and impulses. A hinge
uses radians about its own pin. The ballast keeps both rail and vertical motion.
Support loads count each enabled body once on an active upper-face contact
with positive normal impulse. Preserve the displayed district load separately.
Shape parameters are sphere radius, box half extents XYZ, capsule endpoints
XYZ and radius, or cylinder half-height and radius. Rounded shapes append a
bevel radius to their core dimensions. Attached shapes use a local pose.
The chart supplies immutable ground, walls, plants and mesh geometry.

Rebuild against the bound chart in an isolated scene before accepting it.
Check resting support, contacts, opening clearance, reach, owner identities,
obstruction and reconnect reservations before advancing a tick. The converter
checks saved consistency and records the inputs for those tests. It cannot
certify a new solver, select substitute sites or replay the next tick.

## Limits and evidence

Hosted input and the destination record each have a 1 MiB ceiling. Local
callers may explicitly bound the source up to 32 MiB before reading it.
`LROCK001` runs are parsed only at complete collider shape boundaries. A
conservative 192 KiB charge per reference fits within 32 MiB including input.
No expanded mesh buffer is allocated. Sequence lengths are checked against
remaining bytes and independent caps, including 256 bodies and joints, 8,192
colliders, walls and active bearings, and 1,048,576 height samples. Unsupported
shapes, sensors, custom mass properties, multibodies, unknown extensions or
over-budget saves require separate review. Keep the original untouched.

Run `./lab verify --contracts` from the root. With
`["restore"] = RestoreChecks,` registered in the portable command table, run
`dotnet run --project migration/Portable -c Release -- restore`. The comparison
extracts the [frozen inputs](../../../reference/README.md) privately with
Python, verifies each original digest, stages, retries and reopens all twenty
records, compares discrete summaries and the two return observations, and
interrupts child processes on each side of the rename. Only the four-seat v7
example is a historical deployment sample. The numbered revision shapes are
synthetic. These checks do not establish coverage of every historical build,
a power loss or a live room.

Format references at `4df38544ff5f5e661dcd310b4c503804f9bf8c7c` include
[expedition](../../../../sim/src/lib.rs), [site rules](../../../../sim/src/migration.rs),
[body transfer](../../../../physics/src/transplant.rs),
[terrain](../../../../physics/src/regrowth/archive.rs),
[mechanisms](../../../../physics/src/mechanism.rs) and
[households](../../../../domain/src/village/legacy.rs). Field order was checked
against the locked sources for [bincode 1.3.3](https://docs.rs/crate/bincode/1.3.3/source/src/),
[Rapier 0.26.1](https://docs.rs/crate/rapier3d/0.26.1/source/src/),
[Parry 0.21.1](https://docs.rs/crate/parry3d/0.21.1/source/src/) and
[nalgebra 0.33.3](https://docs.rs/crate/nalgebra/0.33.3/source/src/).
No packages or binaries from those sources are required to run this tool.

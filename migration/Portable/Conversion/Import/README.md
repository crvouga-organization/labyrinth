# Offline checkpoint handoff

`Labyrinth.Migration.Import.CheckpointImport` runs only in the portable
conversion tool. It has no installation paths, live authority, chart
generator or network side effects. [The fixture checks](../../Checks/Import/README.md)
exercise both writers and both production readers.

## Inputs and publication

1. Establish the exact source generation, original simulation SHA-256 and
   chart provenance in the delivery layer. Preserve the complete original
   envelope, payload, immutable chart and any pending award records. Keep
   the old version usable until a separately authorized handover succeeds.
2. Supply the converted `RoomChart`, its independently expected SHA-256,
   the verified old chart SHA-256 and a fresh contacts factory to
   `CheckpointImport`. The digest covers the entire ordered room chart.
   A generated pair must also carry the exact source chart hash in its
   archive. An installed collection uses its authenticated directory and
   measured landing, market and initial stock. Never trust a fresh hash of
   arbitrary input as its own receipt.
3. Call `Stage(source, originalSha256, lookup, privateRoot, validate, byteLimit, awards)`.
   The source is the simulation slice. The lookup returns the verified
   [source binding](../Checkpoints/README.md) including the original
   signature and rock resolver. The side-effect-free validator checks
   external invariants such as run ownership. A private directory with
   mode 0700 belongs to one fenced generation on Linux or macOS.
4. Retain the returned `CurrentReceipt` independently. `Read(privateRoot, receipt)`
   verifies both stages, opens the current expedition with a fresh
   production village, and requires byte-identical reserialization.
   The caller can now build and verify its own candidate room envelope.
   `ConvertState` provides the same conversion and production round trip
   in memory for an owner that already has a durable transaction.
   `Open` returns a disposable expedition.

The existing typed transfer lives under `checkpoint-v1`. The verified
production bytes and receipt are staged separately and renamed together
to `current`. Writes flush files and containing directories. Retrying the
same validated input rechecks the result. Damaged, partial, conflicting and
unmatched records never authorize replacement. Externally rejected accounts
produce no publication. An incompatible simulation may leave only the
typed transfer as evidence. Neither directory activates a release.

## Honors, seats and recovery

A pre-ship seal, a victory, a persistent seat honor, a banked physical
Tideglass and a pending payment are separate facts. The version-seven
simulation awarded the escape to the players online when an awake explorer
crossed the boundary. A confirmed old achievement needs an independent
account record keyed by source generation, account, original run and kind.
It cannot mint a physical display or trigger a second payment.

At a physical deposit the original voyage awarded the occupied participants.
The seat bit could survive many voyages. A one-bit history cannot establish
a multi-run total. Supply an externally reconciled `AwardLedger` with the
original payload digest, run, mask at this deposit and four seat counts.
A pending CLM1 entry alone cannot establish these. Validate the original
account for every seat before supplying totals. A departed recipient can
have an outstanding payment and a different current occupant. Keep that
payment associated with the original account. In the absence of a ledger,
the importer accepts a positive bit only for the single recorded physical
deposit in run zero. Ambiguities remain in recovery.

## What is mapped

- Preserve the run, crew tick, day clock, occupations, online state,
  individual acknowledgements, fates, bleed and effort timers, inventory,
  facing, eye controls, purchases and reserved feet. The inactive passenger
  follows the launch using the seat reservation. The obsolete disabled
  rigid body can still be at the original berth.
- Preserve cargo grip and owner, moving item pose and linear velocity, actual
  load-bearing contacts, hard catches, ratchet stops, gate speeds, hold
  count and ordered display IDs. A permanently attached prize may outlast
  its original contact manifold. It must still be fixed, stationary and
  physically seated in the measured home socket with a matching display.
  A resident's cargo belongs to the grip owner, separate from ordinary
  trade goods. Historical revisions with no directed
  phase can carry an actual stationary launch at the home dock. Prefer that
  verified station to a tick-derived estimate. Tiny solver penetration at
  a mechanical stop may be projected onto that stop within the production
  bevel. No solve or reward runs during import.
- Preserve measured household and animal positions, loads, major errands,
  personal needs, random streams, stores, remaining crop, spills, bird
  habits, livestock and per-patch capacity, grams and growth. The market
  shift applies only to town-local data. Field carriers remain in world
  coordinates. Missing historical populations use current initial state
  only for the omitted records.
- Current checkpoints own a smaller vocabulary. Full rigid-body rotations,
  angular impulses, old contact caches, obsolete path legs, historic work
  destinations, some time budgets and aggregate village counters remain
  available in the typed transfer. The new runtime uses its own search and
  steering, upright bodies, rederived contact material and calendar rules.
  Never promote an unsupported physical state by inventing a position.
  Treat skipped records as open recovery work. Physical parity remains unverified.

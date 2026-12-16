# Private conversion rehearsal

This is one-shot tooling. It has no live service connection, release
selector, fallback generator or installation discovery. Tests use
synthetic roots and independently observed checkpoint and chart bytes.
Keep all stages private and outside the installation. The inactive
candidate, the immutable backup and the old active installation serve
different purposes. Retain all three through review.

## Starter boundary

The caller holds the exclusive old session lease. Prepare a separate
0700 output directory on Linux or macOS. Use an authenticated, frozen
inventory to construct `DesktopRehearsal` with that directory, a
`RehearsalRegister`, reviewed destinations, fresh contact factory and
independently registered hosted reservations. The entry point is an
in-process callback.

```csharp
Func<string, string, ulong, ulong, string> convert = rehearsal.Prepare;
string batchSha256 = convert(originalRoot, stateSha256, activeBuild, activeProfile);
VerifiedBatch batch = CheckpointConverter.ReopenBatch(privateRoot, batchSha256, contacts);
```

The return value is the lower-case hex SHA-256 of the complete durable
manifest. Keep it with the authorized transition record outside the
stage. The manifest binds the exact installer state digest, eligible
build and profile, full input inventory fingerprint, source identities,
chart and ticket digests and converted generations. Failure throws. The
caller must never advance a pointer on an exception. A retry against
the same untouched snapshot verifies the existing publication and
returns exactly the same digest. Never send private paths, credentials
or profile bytes on a command line, in telemetry or in status text.

The callback checks the old launcher's exact ready marker. It visits all
canonical numeric slots and each nested island independently, including
inactive histories. Missing referenced slot directories, unknown save
files, aliases, links, partial sets, changed charts and unresolved
reservations stop the batch. No build number can be recovered from a
dormant slot that the old installer no longer names. A reviewed orphan
at or below the old sequence can carry zero as the explicit unknown
build. It stays inactive. A slot above that sequence remains in recovery.

The desktop register must include an independent assignment for every
nonempty original save. Empty slots still contribute to the inventory
digest. The frozen slot and seed identify the old files. A destination
profile and a history each have their own stable GUID. Never derive
either from just a seed, a slot number or the order of enumeration.
Treat the copied source as private input throughout. The callback also
retains each authority under `originals/<scope>/original.save`. The
independent backup must include the old launcher and state, tickets,
charts, account ledger and other files outside these authorities.

A hosted return requires a trusted mapping from the previous canonical
endpoint and BLAKE3 key to the new SHA-256 endpoint key, original
48-byte file, account fingerprint and assigned room history. A complete
pending write can be verified without finishing its rename in the old
tree. Unregistered, torn, extra or conflicting records stop the batch.
A held prior receipt never grants a new seat or a new owner cookie.
No network join is used to test account ownership.

## Room boundary

The caller supplies separately verified original bytes, identity and
ledger evidence for one private batch. Preserve each original with
`CheckpointConverter.PreserveAuthority`, then call
`CheckpointConverter.RehearseRooms` with the checked destinations and
registered source heads. An independently signed or otherwise authorized
inventory remains a prerequisite. Calling `ReviewedHead` on an arbitrary
candidate cannot establish provenance.

Each `AccountReview` binds a scope, owner and writer to one generation,
source digest, chart and destination. The four ordered account rows
carry departure times and the SHA-256 of each original little-endian
ticket, with null for an empty account. Record one grant per verified
physical recipient. Sort by run and then by ordinal player digest.
Recorded and queued can both be true after a lost acknowledgement.
Compare every queued key against CLM1. Reconcile each physical voyage
with the hold and each currently reserved account with its own grants.
A vacancy or new occupant cannot absorb a departed recipient's award.
Unknown, duplicate and historical escape keys stay in recovery.

The register models source liveness and compare-and-swap in memory.
The coordinator checks the whole registered set before staging and
again under the register lock at publication. A new writer, changed
owner, later generation, deleted room or altered ledger invalidates the
attempt. The mock register never contacts D1, a Worker or a running room.
A live rollout must supply the actual atomic service boundary under
separate authorization.

## Publication and limits

The coordinator writes charts, private tickets and authority records
inside a random 0700 directory with owner-only files. It flushes files
and directories and reads every candidate through current format and
game readers. It rechecks the old input and atomically renames the whole
directory to `verified-v1`. A process stopped before the rename leaves
no visible verified batch. After the rename only the same verified
manifest can succeed on retry. A damaged or foreign publication blocks
replacement. Keep unmatched temporary names isolated for inspection.

Eligible solo profiles live under `profiles`, other histories under
`inactive`. A hosted batch uses `rooms` for its separate authorities.
In a desktop batch `rooms` carries private hosted tickets for the shared
account store. Keep these independent of solo rollback. Each history
has the exact converted room or a separate authenticated catalogue
snapshot for an unseeded save. `ReopenBatch` needs only the verified
folder, trusted receipt and a fresh contacts factory. It does not need
the previous installation or an old chart reader.

Rehearsal bounds are 128 histories, 128 remote reservations, 256 items
per scanned directory, 512 MiB per desktop inventory pass and 1 MiB
for the candidate manifest. A source exceeding a rehearsal limit remains
untouched and requires an explicitly reviewed larger conversion. No
truncation, reallocation or silent exclusion is allowed. These tests
use portable survey contacts and do not establish Unity Physics parity,
physical certification, signed delegation or permission to activate.

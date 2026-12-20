# Creation time and repeatability

One observation starts with a decimal unsigned seed and ends with **both**
landfalls. The worker owns creation. The room owns the sealed bytes. Neither
the player nor a guest should build a survey. This offline check has no role
in choosing a seed, a landing or a gameplay event.

## What to measure

* Time the candidate by calling [Chronology](../../Assets/Labyrinth/World/Chronology.cs)
  twice in the order used by the authority. Include every scale, failed fit
  and proof. The default mode ends there. With `--archive`, pass those same
  islands through the layered chart constructor, copy and reader. Separately
  time the public [Surveyor](../../Assets/Labyrinth/World/Surveyor.cs) path
  in a fresh process.
  `Create` includes sealing. `Chart.Encode` copies the bytes. `Read(bytes, seed)`
  mounts them and repeats the applicable proofs. Show each cost and apply a
  strict 20,000 ms ceiling to their sum in each full path. Retain the same
  upper bound on the survey-only pair for early diagnosis.
  Check elapsed ticks before rounding. A failed fit or an overrun stays in the
  sample. Finish the series and return failure if any pair fails.
* The first pair is cold for that process, including first-use compilation.
  Keep it and report the remaining warm pairs separately. This excludes
  launching .NET, networking, persistence and player startup. Wall time
  includes GC and scheduling. Record host, revision, runtime and contention.
  These measurements cannot establish browser frame rate or M5 performance.
* Use [Stopwatch timestamps](https://learn.microsoft.com/dotnet/api/system.diagnostics.stopwatch.gettimestamp)
  at entry, progress callbacks and return. Attribute the interval to the last
  reported phase. Include repeated phases and keep their call counts. An
  interval may cover several operations, including recovery after a rejection.
  For instance, when one inlet serves several shores, a failed proof and the
  next attempt can share the last proof marker. Use the fit history to count
  rejections. A progress callback counts entries into its phase.
  The independent replay also measures individual producers at the accepted
  site. Those samples exclude discarded attempts and have a different scope.
  Track [managed bytes allocated by the calling thread](https://learn.microsoft.com/dotnet/api/system.gc.getallocatedbytesforcurrentthread)
  over the same intervals. This includes progress reporting and excludes
  native memory, other threads and later audits. It measures allocation
  pressure. It cannot measure retained or peak memory.
* Use the project's [nearest-rank convention](../performance.md) for p50
  and p95. Keep the maximum and its seed. Include counts, failures, rejected
  sites, reasons, scales, offers and actual sealed bytes. Estimate uncompressed
  atlas storage by counting scalar field bytes, list lengths, sites and
  colonies. Keep this separate from the chart size limit and heap usage.

## What must agree

Run at least twenty consecutive starts, then repeat in reverse order. Every
second island overlaps the next first island. A different predecessor, slot
or evaluation order must leave every cell, placement, cause, colony and
district unchanged. Exercise starts 0 and 32, both sides of the signed and
unsigned integer boundaries and the wrap to 0. Keep seed IDs as decimal
strings throughout the report.

Outside the timed spans compare [atlas](../../Assets/Labyrinth/Contracts/Atlas.cs)
banks independently, including both successions and both populations.
Rebuild the accepted scale from scratch and fingerprint each predecessor
before its consumers run. Compare with the completed island. A rejected fit
must leave the next fit the same bare survey. Reconstruct the ancient inlet
from the survey bearing. Record the resulting walls, mechanisms and occupied
ground before selecting the later settlement by its exact site ID. Verify
those originals again after founding. Compare the new ground, district and
households with the original accepted result. Keep the exact order of list
entries. Write scalar fields in a stable order using
[BinaryWriter](https://learn.microsoft.com/dotnet/api/system.io.binarywriter.write),
including the exact single-precision coordinates. Hash only these bytes with
[SHA-256](https://learn.microsoft.com/dotnet/api/system.security.cryptography.sha256.hashdata).
Compiler padding and process hash codes have no part in the comparison.
Check the mounted facts, the bytes returned by the public API and a fresh
encoding of the decoded islands. When the authority uses the issued recipe
its atlas is absent. Compare physical facts only within the same recipe.

Check each geographic root against its half-open 64 m square. Use independent
east and north bounds, all 4 m grid nodes and both sides of every chunk seam,
including [adjacent representable floats](https://learn.microsoft.com/dotnet/api/system.mathf.bitdecrement).
The southwest corner at (−704, −704) belongs to chunk 0, (0, 0) belongs to
253, and the last east and north samples at +704 have no owner. An extent or
source cell crossing a seam must not move a root. At each 2 m midpoint
between consecutive nodes, check the nearest sample on each side while
holding chunk ownership fixed.

## Reproduce

Use a private export of the revision and the pinned .NET SDK. Build once and
run each path separately. Retain both JSON Lines files, including any failing
rows. Use a fresh output directory for the next revision. From the project root
run the following commands on a committed tool and world.

```sh
tool=$(git rev-parse HEAD)
world=$(git rev-parse "${WORLD:-$tool}")
mkdir -p .local/budget
out=$(mktemp -d "$PWD/.local/budget/run.XXXXXX")
mkdir "$out/src"
printf 'world %s\ntool %s\n' "$world" "$tool" > "$out/revisions"
git archive "$world" global.json Assets/Labyrinth/Contracts Assets/Labyrinth/World \
  tools/checks/NuGet.Config | tar -xf - -C "$out/src"
git archive "$tool" tools/budget | tar -xf - -C "$out/src"
export DOTNET_PROCESSOR_COUNT=1
dotnet build "$out/src/tools/budget" -c Release -m:1 --disable-build-servers \
  --artifacts-path "$out/build"
exe="$out/build/bin/Budget/release/Budget.dll"
dotnet "$exe" --archive --seed 0 --count 20 --edges > "$out/archive.jsonl"
dotnet "$exe" --release --seed 0 --count 20 --edges > "$out/authority.jsonl"
```

Set `WORLD=7b176e2` before exporting to compare with the original public
recipe using this same tool. Use `--release` for that comparison. It always
calls the public path at the selected revision, which can change over time.
Before the layered codec, omit `--archive` to measure the candidate surveys.
For a single diagnostic pair use `--seed 7 --count 1 --passes 1`. Use `--grid`
to isolate survey ownership without generating an island. Short runs cannot
establish the repeat or overlap guarantees of the full series.

The `run` line lists the requested starts once, appending only missing edge
cases. Each `pair` records both island IDs, the pass, phases per slot, complete
rejection text and per-bank hashes. Slot zero covers chart-wide work.
`rejectedByScale` counts physical rejections from scale zero onwards, including
the inlet failures counted separately in `rejectedInlets`. If the search is
exhausted, `failedFits` preserves its complete ordered history and the
repeated run checks that history too. For the candidate, still try the other
landfall. A failed public call can stop before either island is returned.
`summary` reports all pairs, the consecutive series without additional edge
cases, and the cold and warm subsets. For each phase, sum both landfalls and
their retries within a pair before ranking pairs that reached it. Fit counts
include repetitions and exhausted searches. Missing size measurements are
null. Keep the final `end` row to distinguish a complete series from an
interrupted run. Exit 1
marks a failed check or overrun. Exit 2 marks a tool or argument error.

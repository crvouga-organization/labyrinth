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
  Split phase totals at each basement survey, including scales abandoned
  before a first fit. `scaleCosts` ranks individual island surveys by
  scale and separates accepted and abandoned scales. Acceptance is null
  when a failed public call returns no history for that island. Entry,
  sealing, copying and reading stay outside the scale costs.
  The independent replay measures individual producers at the accepted
  site. Those samples exclude discarded attempts and have a different scope.
  Track [managed bytes allocated by the calling thread](https://learn.microsoft.com/dotnet/api/system.gc.getallocatedbytesforcurrentthread)
  over the same intervals. This includes progress reporting and excludes
  native memory, other threads and later audits. It measures allocation
  pressure. It cannot measure retained or peak memory.
  `auditMs` and `auditAllocatedBytes` separately count the verification
  work before writing the row. Audits can affect cache state and GC timing
  for the next pair.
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
strings throughout the report. Reject signed text and unsigned overflow.

Outside the timed spans compare [atlas](../../Assets/Labyrinth/Contracts/Atlas.cs)
banks independently, including both successions and both populations.
Rebuild the accepted scale from scratch and fingerprint each predecessor
before its consumers run. Compare with the completed island. A rejected fit
must leave the next fit the same bare survey. Reconstruct the ancient inlet
from the survey bearing. Record the resulting walls, mechanisms and occupied
ground before selecting the later settlement by its exact site ID. Verify
those originals again after founding. Compare the new ground, district and
households with the original accepted result. Where quarrying follows
founding, require that every original town cell and site survives in order
before any new records. Recheck every earlier bank at the end of replay as
well. Write scalar fields in a stable order using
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
interrupted run. Exit 1 marks a failed check or overrun. Exit 2 marks a tool
or argument error.

## Fixed comparisons

On 20 December 2026 UTC the offline worker ran on an AMD Ryzen 9 9955HX,
Ubuntu 26.04.1 x64, .NET 10.0.14, Release, one logical processor visible to
.NET. Each row includes all 54 pairs from the commands above, including
failed searches. Times are milliseconds, sizes are decimal MB. Other builders
shared this machine. The first run of the original public path peaked at
2,419 ms and a later run at 4,443 ms with identical chart bytes. Compare
allocation and retry counts alongside wall time.

| World and path | Cold | p50 | p95 | Worst | Start | Max allocated | Max sealed | Failed pairs |
|---|---:|---:|---:|---:|---:|---:|---:|---:|
| `7b176e2` public | 1,627 | 408 | 2,391 | 4,443 | 7 | 602 | 4.33 | 4 |
| `7b176e2` survey only | 1,387 | 355 | 2,023 | 2,588 | 8 | 1,434 | — | 4 |
| `0732d20` layered land | 1,805 | 517 | 1,573 | 1,805 | 0 | 1,297 | 10.52 | 0 |
| `3ef0c9c` layered land, plants, works and ruins | 5,682 | 1,543 | 4,304 | 5,682 | 0 | 734 | 16.19 | 2 |
| `7eac17a` with both animal populations, before town history | 4,073 | 2,589 | 5,669 | 9,677 | 4294967295 | 1,192 | 17.69 | 0 |
| `b3d0d6b` all six layers | 3,756 | 2,960 | 9,364 | 10,968 | 1 | 1,212 | 19.84 | 0 |
| `b3d0d6b` public | 4,197 | 731 | 3,174 | 4,197 | 0 | 422 | 4.29 | 0 |
| `9f871a2` layered with town quarries | 6,204 | 1,866 | 6,204 | 8,780 | 1 | 1,331 | 19.80 | 0 |
| `9f871a2` public | 2,428 | 539 | 1,852 | 2,428 | 0 | 422 | 4.29 | 2 |

* Before `d9d7581`, translating a point by 704 m in single precision
  sometimes rounded it into the next chunk. The public baseline put island
  15's landing just south of zero into chunk 249 instead of 227. Both slots
  failed twice. The separate grid check also failed on `0732d20`. After the
  correction, all 131,966 probes passed. On `3ef0c9c` all 554,868 roots
  passed, including 34,182 with a source in another chunk.
* On the slowest original public pair, island 8 entered the freight
  phase 51 times in 99 fits. Those intervals took 3,001 ms. Thirty-five
  failures reported a lost road shoulder. With `7b176e2`'s candidate
  survey, the weathering phase alone allocated 7.80 GB across the series.
* At `0732d20` the pair starting at 7 rebuilt the late stages 187 times.
  A private trial checked the ungraded hull, mill and market footprints
  before building the works. Across 54 pairs, entries into weathering fell
  from 2,062 to 564 and total allocation from 21.04 to 12.69 GB. All 32
  accepted physical results agreed but six rejection histories changed.
  Later shore ranking depends on the aged land and renewed wildlife. Group
  shores by ancient bearing to reuse those facts without moving settlement
  ahead of them.
* On `3ef0c9c` island 4294967296 exhausted all 96 attempts at each of three
  scales on both passes. An isolated trial splitting the remaining fits
  evenly among the remaining bearings found site 5721328 after 244 rejections.
  The trial passed all 54 pairs but changed four other sites, increased
  entries into weathering from 340 to 490 and raised worst allocation to
  1,142 MB. Increasing the fit count alone risks exceeding the chart reader's
  diagnostic limit. Keep this edge in the comparison when the town or
  animal model changes.
* With the original search order on `7eac17a`, the same island passed after
  188 rejected fits. Drainage, weathering, plants and animals all changed
  between those builds. All 27 chart pairs repeated byte for byte, 22
  islands occurred in both slots, and all 32 accepted sites matched their
  isolated rebuilds. A separate two-start run from 16491380748609205773
  also passed both ways, peaking at 7,765 ms.
* On `b3d0d6b` the same edge pair took 5,840 and 6,577 ms. The second
  island found site 7712824 at the first scale after 26 rejections. Across
  the full series 1,630 fits failed, 106 at the inlet and the rest at a
  particular bank. Island 20 needed 85 retries. The survey checked 1,318,036
  roots including repeats. On island 7 the fifth land record sits at
  (512, −132) m, on the west edge of chunk 195. Its source node 51136
  belongs to chunk 217. All 27 charts and 32 independent rebuilds agreed.
* Although the public paths at `7b176e2` and `b3d0d6b` both report
  generator 2, all 27 public charts, 32 terrain digests and 32 selected
  sites differ between revisions. Pin the source revision for comparisons
  and retain the original bytes for returning crews.
* On `bd31540` the fourth scale allows up to 383 rejected fits and three
  scale summaries before acceptance. The reader still allowed 300 records.
  In a private test, adding 301 short synthetic diagnostics to an otherwise
  valid island caused the reader to reject its chart in either slot. Derive
  this bound from the fit and scale limits. Keep the issued chart's scale
  limit in step with its own creator.
* On `9f871a2`, run `--release --seed 2147483647 --count 1`. Island
  2147483648 lacked connected dry bays on its first three surveys. The
  public path sealed 4,234,742 bytes, then rejected its own scale 3 chart
  on both passes. The layered path mounted both times at scale 3 with
  site 12396479 after 25 rejected fits. Across all 54 layered pairs,
  1,316,698 roots passed. Verification added 452 ms at the median outside
  the creation interval.

### Cost of rejected towns

An isolated `45a0c92` export with extra markers in the settlement and
road builders took 20,305 ms cold and 12,555 ms warm on start 4294967295.
Both charts mounted. The cold pair failed the budget. Fitting 226 towns
took 5,976 ms, searching 153 country roads took 5,949 ms and rebuilding
the wildlife of 19 inlets took 2,737 ms. Only 25 towns reached the final
map pass. Each attempt allocated a 124,609-element town grid up front.

In a second export, record only touched cells by index during fitting.
Read unstamped traffic as zero and fill the dense grid once at finalisation.
Total allocation fell from 3,011 to 2,764 MB for this pair, from 593 to
509 MB for start 7 and from 429 to 409 MB for start 11. Every chart,
rejection and bank matched the control in both passes. Elapsed time moved
in both directions across the three starts. This trial supports deferring
the allocation. It does not establish a wall-time improvement.

A separate `bd31540` trial read only bed and water for route shoulders,
retaining wear for the walking cost. It preserved charts, placements and
rejections on starts 1, 4294967295 and 7. Across both passes the road and
route intervals fell from 12.04 to 9.04 s, but the remainder fell from
35.03 to 25.90 s too. The share of time in those intervals went from 25.6%
to 25.9%. The shared machine makes that speed comparison inconclusive.

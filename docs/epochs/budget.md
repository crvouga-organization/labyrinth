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
* The first pair is cold for creation in that process, including first-use
  compilation. Seed parsing and the grid probes have already run.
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
encoding of the decoded islands. Compare the proposed and the fitted bridge
on every repeated creation. On mount, [the district reader](../../Assets/Labyrinth/World/ChartDistrict.cs)
reconstructs the offer using the fitted span recorded in the port. Require
that exact span in both places on the decoded island. The earlier survey
proposal stays in the creation comparison. When the authority uses the
issued recipe its atlas is absent. Compare physical facts only within the
same recipe.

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
calls the public path at the selected revision. From `93e75e0` the public
path runs the same layered survey as `--archive`. Before the layered codec,
omit `--archive` to measure the candidate surveys.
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
null. `repeatedCharts` counts matching encoded bytes even when a read fails.
Keep the final `end` row to distinguish a complete series from an
interrupted run. Exit 1 marks a failed check or overrun. Exit 2 marks a tool
or argument error.

To keep only failures and totals for a quick review, use

```sh
jq -c 'select(.type == "pair" and (.errors | length) > 0) | {seed, pass, ms, errors}' "$out/authority.jsonl"
jq -c 'select(.scope == "all") | {pairs, failed, overruns, ms, worstFit, scaleCosts}' "$out/authority.jsonl"
```

When both paths use the same recipe, compare the complete pair sequence
and all bank hashes. Keep the two runs' pass order identical. This compares
facts and sealed bytes independently of progress messages and timing.

```sh
(
set -e
for mode in authority archive
do
  jq -e 'select(.type == "end") | .failed == 0 and .gridFailures == 0 and
    .pairs == 54 and .acceptedReplays == 32 and .repeatedCharts == 27' \
    "$out/$mode.jsonl"
  jq -cS 'select(.type == "pair") |
    [.pass, .seed, .successor, .chartHash, .first.banks, .second.banks]' \
    "$out/$mode.jsonl" > "$out/$mode.facts"
done
cmp "$out/authority.facts" "$out/archive.facts"
)
```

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
| `07ef524` competing plant cohorts | 2,460 | 781 | 3,009 | 3,109 | 11 | 1,018 | 15.55 | 6 |
| `34b9233` fitted courts | 2,742 | 1,221 | 3,847 | 4,551 | 10 | 740 | 15.93 | 14 |
| `3ef0c9c` layered land, plants, works and ruins | 5,682 | 1,543 | 4,304 | 5,682 | 0 | 734 | 16.19 | 2 |
| `7eac17a` with both animal populations, before town history | 4,073 | 2,589 | 5,669 | 9,677 | 4294967295 | 1,192 | 17.69 | 0 |
| `b3d0d6b` all six layers | 3,756 | 2,960 | 9,364 | 10,968 | 1 | 1,212 | 19.84 | 0 |
| `b3d0d6b` public | 4,197 | 731 | 3,174 | 4,197 | 0 | 422 | 4.29 | 0 |
| `9f871a2` layered with town quarries | 6,204 | 1,866 | 6,204 | 8,780 | 1 | 1,331 | 19.80 | 0 |
| `9f871a2` public | 2,428 | 539 | 1,852 | 2,428 | 0 | 422 | 4.29 | 2 |
| `06a28b3` layered | 4,125 | 2,394 | 6,145 | 8,071 | 1 | 1,291 | 19.80 | 0 |
| `06a28b3` public | 3,665 | 895 | 3,665 | 4,501 | 4294967295 | 422 | 4.29 | 2 |
| `93e75e0` public, now layered | 5,802 | 2,226 | 5,802 | 7,258 | 4294967295 | 980 | 19.76 | 0 |
| `93e75e0` direct layered archive | 5,015 | 3,397 | 6,783 | 7,383 | 4294967295 | 980 | 19.76 | 0 |
| `736e3b2` public with fitted bridges | 4,641 | 3,140 | 7,635 | 8,202 | 19 | 1,033 | 19.80 | 0 |

### Public creation with all six layers

On `93e75e0` the 40 consecutive samples had a p95 of 4,236 ms. Across
all 53 warm pairs p95 was 5,787 ms. The median across all pairs was
2,125 ms for `Create` including sealing, 2.7 ms for the copy and 128 ms
for `Read`. These are independent medians. Verification added a median
829 ms outside those intervals. The largest atlas pair needed about
27.52 MB of scalar data. The largest chart used 19,761,135 bytes.

The worker tried 136 scales across 108 landfalls and recorded 1,296
failed fits including 44 at inlets. Island 7 exhausted 67 shores on
scale zero. The slowest pair instead started at 4294967295. Its two
islands rejected 12 and 31 fits. Of 7,258 ms, settlement intervals
accounted for 2,844 ms, proof intervals for 1,897 ms and weathering,
regrowth and wildlife together for 1,209 ms. Across the complete series,
settlement and weathering intervals took 26.8% and 26.6% of wall time.

In 32 isolated rebuilds, the median cost of ageing the works was 17.7 ms,
the second plant pass 5.0 ms and the renewed animal population 112.8 ms.
These three calls share the weathering marker during creation. The
watershed stage took 74.6 ms and includes the geology computation.
`Geology.Measure` then returns the completed survey.

Both public reads of start 2147483647 now passed. The second island had
three surveys without enough connected land, then 26 rejections at
scale 3 before site 12351039. The chart was identical on the return pass.
Public and direct creation agreed on all 54 chart hashes, 108 sets of
13 bank hashes and every rejection in order. The two processes ran at
different times under shared load. Their timing difference cannot
isolate the cost of the public wrapper.

All 32 distinct islands matched their isolated rebuilds. The two slots
shared 22 islands. Of 1,311,908 geographic roots, 126,608 belonged to a
different chunk from the source. All passed the independent bounds check.
Between `06a28b3`'s direct survey and `93e75e0`, 19 sites changed. The
terrain and land banks changed on only two islands, 2 and 9223372036854775807,
both of which selected a different scale. These revisions span several
changes to the simulation.

Two additional public starts deserve a separate regression check. Run
`--release --seed 16491380748609205773 --count 2` with both passes.
At `93e75e0` the first pair used **18,213 ms cold**, leaving 1,787 ms
under the ceiling. The same bytes took 9,000 ms on return. Peak allocation
was 1,017 MB. The shared island 16491380748609205774 lost its first
scale and rejected 61 physical fits on the next. Settlement accounted
for 6,264 ms, weathering and its two renewal passes 5,082 ms, and proof
intervals 2,761 ms of the cold pair. A second fresh process starting at
6996905090718642318 with `--count 2` peaked at 9,189 ms. All eight
additional observations passed and are outside the 54 samples.

On `736e3b2` all 27 charts repeated and 32 accepted rebuilds agreed,
including the proposed and fitted bridges. The 22 shared islands and
1,321,848 geographic roots passed, including 127,700 roots outside the
source chunk. Of 140 surveys, 32 were abandoned. Island 20 rejected 81
fits on scale zero and 16 on scale one. On the slowest pair, starting at
19, weathering and renewal took 2,934 ms and settlement took 2,389 ms.
The 40 consecutive samples had a p95 of 5,511 ms. All 54 observations
include the copy and read. Audits cost an additional 1,083 ms at the median.

### Earlier failures and changes in the search

* In private negative tests the checker caught a cell changed after its
  handoff, a town site's year changed during quarry replay, a mounted
  land record that differed from the original and a change confined to
  one landfall slot. On island 56, separate faults moved the mounted
  deck by 1 cm, changed only its reconstructed proposal and changed
  only the generated proposal on the second pass. All three failed.
  A simulated overrun and a thrown fit error both produced failed rows.
  The series still reached the following healthy pair. These tests are
  excluded from the timing table.
* Before `d9d7581`, translating a point by 704 m in single precision
  sometimes rounded it into the next chunk. The public baseline put island
  15's landing just south of zero into chunk 249 instead of 227. Both slots
  failed twice. The grid check failed on `0732d20` even though every
  pair passed. On `07ef524`, the same rounding affected island 17's
  landing at 255.99997 m north. On `34b9233` it also affected ancient
  structures on 6 and 33. Both series exhausted island 4294967296.
  After the correction, all 131,966 probes passed. On `3ef0c9c` all 554,868 roots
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
  An isolated trial let `Reservation.Find` revisit neighbouring origins
  from scale 2 onward. The fallback had moved to scale 3 when the last
  permitted scale changed. The trial recovered the exact 4,230,011 public
  bytes from `b3d0d6b`. It also changed the layered site's scale and
  physical result. The subsequent public switch to layered creation
  closed this read failure without that search change.

### Check usable land before growing plants

`Reservation.Find` reads terrain alone. In a separate `9f871a2` export,
moving this check and its failure branch just after `Geology.Measure`
skipped the first plant and animal passes on unusable scales. On start
2147483647, those calls fell from ten to four and pair allocation fell
from 805 to 745 MB. On 18446744073709551615 it fell from 386 to 366 MB.
Start 7 still ran both producers on all three surveys. Both passes on all
three starts preserved every chart byte, bank and rejection. The original
54 pairs had ten surveys without connected dry bays.

On `93e75e0`, ten of 136 surveys had no reserve and eight had no shore.
The first plant and animal passes on these 18 surveys used 3,077 ms and
360 MB. A private trial checked `Reservation.Find` and `Coast.Rank`
immediately after geology. It kept the failure reason for an empty coast,
and left `Approach.Find` and all site decisions after both ecology passes.
The pair starting at 5 ran two full ecology passes per producer instead of
four, saving 40 MB. Start 2147483647 went from five to two, saving 60 MB.
Start 7 retained all three. All six charts, banks and rejection lists
matched the public control.

### A failing start beyond the signed boundary

Run `dotnet "$exe" --release --seed 2147483648 --count 1 --passes 1`
in a fresh process. The standard series covers 2147483648 as a second
landfall. This additional start exposes 2147483649. Keep both checks.
In a private cancellation fixture the separate cold public controls
**failed the 20 s budget** on both `55af9d8` (29,088 ms, 1,913 MB) and
`88f8a7c` (25,322 ms, 1,853 MB). The first island lacked a reserve on
three scales. The second rejected 96 fits on scale zero and seven more
on scale one, including 60 disconnected 2 m freight searches. Settlement
on its first scale alone took 14,227 ms on `55af9d8`. These observations
were under shared load. Neither the 54-pair series nor a faster rerun
establishes that every pair meets the ceiling.

Both versions cancelled before work, on measuring the reserve, on a
resurvey, at the first plant and animal phases, at ancient access, on
entering the second island and before sealing. Each raised cancellation
with the caller's token and no further callbacks. The two retries and
the two independent controls returned the same 19,593,732 bytes. All
banks and ordered rejections agreed. On `88f8a7c` each initial ecology
producer ran three times instead of six. The reserve interval now also
includes coast ranking. Cancellation at a callback does not test a
cancellation arriving after the final terrain check during exhaustion.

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

A simpler trial on `93e75e0` made the dense `TownCell` array in
`TownLedger.cs` allocate on first access. The full control series had 640
rejections before the first grid write, mostly at the mill. Start 7
avoided 50 allocations and saved 62.3 MB. Start 19 saved 36.1 MB on
29 and start 1 saved 1.25 MB on one. The six charts and all bank and
rejection hashes matched. On start 19 the cold run fell from 9,469 to
7,725 ms while the warm run rose from 4,321 to 6,018 ms. The measured
benefit is lower allocation pressure.

A separate `bd31540` trial read only bed and water for route shoulders,
retaining wear for the walking cost. It preserved charts, placements and
rejections on starts 1, 4294967295 and 7. Across both passes the road and
route intervals fell from 12.04 to 9.04 s, but the remainder fell from
35.03 to 25.90 s too. The share of time in those intervals went from 25.6%
to 25.9%. The shared machine makes that speed comparison inconclusive.

### Isolating dry route cost

On `5b3b09f` use `--release --count 1 --passes 2` in a fresh process per
start for 3, 7, 19, 89, 4294967295 and 16491380748609205773. In private
exports, time field construction and search with the Linux calling
thread CPU clock. Include reverse search and bench fitting once in the
country road interval. Leave the accepted replay outside creation.

Across 12 pairs the control used 15.31 CPU seconds for routes, 8.93 of
them for country roads. A trial reused a cleared frontier inside each town
attempt, skipped neighbours with a positive cost no greater than the current
cost, separated cached visits from first visits and sampled bed and water
while retaining wear at the centre. It deferred reverse search until a
forward bank qualified. Route CPU fell to 11.37 s, country roads to 6.39 s,
and pair allocation from 9.15 to 8.45 GB in total. Whole-pair CPU fell from
72.77 to 70.77 s. All chart bytes, banks, rejections and 22 successful
benches agreed. Only two of 82 reverse searches were avoided.

To isolate the changes, rotate eight versions of the search on each of
the 75 two-metre fields from starts 4294967295 and 89. Compare every
cost, predecessor, state, height and effort before bench fitting. All
6,872,569 cells agreed. The original searches used 2,231 ms of thread
CPU. Checking the cost and separating cached visits used 1,772 ms.
Sampling just the natural levels and keeping the full occupation overlay
at centres, with only levels at shoulders, used 1,589 ms alone and
1,158 ms combined with the visit changes. Specialising integer centres
saved only another 2 ms. Keep the shared interpolation rule. These are
isolated CPU measurements. With eight extra searches per field and
comparisons enabled, start 4294967295 took 31,023 ms and failed the
wall-time ceiling. The ordinary instrumented control took 15,664 ms cold.

A further private trial reused cleared arrays for short walks, jobs and
the freight lane. Reverse search shared the forward survey's height,
effort and passability while retaining separate costs and predecessors.
On starts 19, 89 and 4294967295, two passes each, total pair allocation
fell from 4.47 to 3.95 GB compared with the first trial. All six charts
and histories agreed. Start 19 still **failed** at 20,682 ms cold. These
changes reduce allocations without guaranteeing the time limit.

The sealing interval on `736e3b2` allocated a median 43.43 MB beyond the
returned array. All 54 charts exceeded the initial 14,473,306-byte stream.
A 16 MiB layered allowance in addition to both natural banks would fit all
54 and avoid the first doubling. The estimated net saving is 22.66 MB per
pair. This is a capacity calculation. The modified codec was not timed.

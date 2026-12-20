# What can a later survey reuse?

## Start from the rejection

Island 20 had 81 failed fits at the first scale and 43 at the next.
Those included 39 earlier piers, 28 bridge seats and 23 spans without
traffic. These [route measurements](routes.md#keep-the-misses) explain
where to look. They do not establish that the same offers would fail
before weathering. [Settlement order](../../Assets/Labyrinth/World/Approach.cs)
depends on the renewed [landing score](../../Assets/Labyrinth/World/Landfall.cs).
Removing a blocked pier before scoring can change which offer spends a fit.
The freight trip can itself supply a bridge's first traffic. Keep every
inlet, offer, failure and phase in order, including work on rejected sites.

## Compare the facts behind each movement link

[Chronology](../../Assets/Labyrinth/World/Chronology.cs) gives the first
population and each subsequent regrowth on one survey scale a shared
search workspace. A standalone [population](../../Assets/Labyrinth/World/FoodWeb.cs)
gets its own. All claims, edible stores, prey budgets, homes and trails
start empty. Published [animal banks](animals.md) own their results and
remain readable after the next search. The worker, chart and live owners
are unchanged.

Use the dependency and storage principle from Acar, Blelloch and Harper's
[Selective Memoization](https://www.cs.cmu.edu/~blelloch/papers/ABH03.pdf#page=1).
Read the [new surface](../../Assets/Labyrinth/World/AnimalGround.cs) first.
For each of six modes, a link between 4 m samples depends only on the
passage flags, bed and depth in centimetres. A cardinal step needs both
ends. A diagonal needs its rise and all four sides of the square. When
any input changes, mark the sample and all eight neighbours. Rebuild
cardinal links before diagonals using the same rise and clearance tests.
The outside ring never opens. Reuse only completed graphs from the
immediately preceding surface. Drop pending work on entry. A changed
salt reading alone can remove a spring without changing a single link,
so start the entire drinking field again.

In the [queue](../../Assets/Labyrinth/World/AnimalPaths.cs), keep the
first equal arrival and allow a shorter route to reopen a cell, as in
[queue-based relaxation](https://algs4.cs.princeton.edu/44sp/index.php).
Each source starts with every direction available. After a step, its
reverse cannot improve the prior label. A direct 400 or 566 cm step
from the previous cell beats even two 400 cm steps. A neighbour already
offered directly, or dominated in turn by an earlier offer, cannot improve
by taking that detour. A missing direct link still allows a turn. Apply
this rule to drinking as well as feeding. Remove [the lowest set bit](https://graphics.stanford.edu/~seander/bithacks.html#CountBitsSetKernighan)
at each visit to preserve cardinal, then diagonal order. Keep the feed
list in first-visit order and clear those labels before the next search.

A treeless refuge cannot score above its cover. Slope and both travel
costs only subtract. Keep the tree offset and full cover allowance
where there is a trunk. Check shelter only for a strict improvement.
A failed refuge cannot change the incumbent or consume food.

## Reproduce the comparison

Use two fresh source archives and separate Release builds as in the
[authority budget](budget.md). Set `DOTNET_PROCESSOR_COUNT=2` for both.
Run one process at a time. Keep the first pass, the reverse pass and
every row above 20,000 ms. Alternate build order between process pairs.
Each start includes the next island, including zero after the unsigned
maximum. The time includes every rejected fit, sealing, encoding and
reading the chart. The subsequent bank audits run outside the timer.

```sh
export DOTNET_PROCESSOR_COUNT=2
mkdir -p .local
out=$(mktemp -d "$PWD/.local/fit.XXXXXX")
dotnet build tools/budget -c Release -m:1 --disable-build-servers --artifacts-path "$out/build"
exe="$out/build/bin/Budget/release/Budget.dll"
measure_start() {
    name=$1
    shift
    status=0
    dotnet "$exe" --release "$@" > "$out/$name.jsonl" || status=$?
    printf '%s %s\n' "$name" "$status" >> "$out/status"
}
for id in 20 2147483648 43 89 104 18446744073709551615 series 19 7 4294967295 \
          16491380748609205773 489490099004888585 3565110853030160422 3490321550624811704
do
    if [ "$id" = series ]
    then measure_start series --seed 0 --count 20 --edges
    else measure_start "$id" --seed "$id" --count 1 --passes 2
    fi
done
cat "$out/status"
jq -c 'select(.type == "pair" and (.errors | length) > 0)' "$out"/*.jsonl
./lab check world --epochs --seed 8 --count 1 --archive
./lab check world --epochs --seed 20 --count 1 --archive
```

The [pond check](../../tools/checks/World/LayerAnimals.cs) closes the
water beside an inland reed bed, opens it and closes it again in one
workspace. The other pond still feeds midges. Compare every home,
site and cell with the first result for each condition. The ordinary
island check also closes a busy step and replays the accepted bank
with a different caller seed and fresh storage.

## Keep elapsed time and CPU separate

On a shared Linux x86-64 Ryzen 9 9955HX host with .NET 10.0.14, the
first unmodified run of `e49b3ee` took **20,763.603368 ms** on cold
start 2147483648. That miss stays in the sample. Rebuild `1f276f3`
with and without the animal changes to isolate them from later town
layouts. In that comparison both builds passed the ceiling across 80
observations, 36 distinct starts and 48 islands. Both preserved 3,296
ordered rejection entries and all 2,080 bank records, including repeats.
Of the 171 scale and bearing combinations reaching a settlement attempt
on the distinct islands, ten failed only at the first hull or pier tests.
Every one of those ten had multiple attempted offers to put in order.

| Uninstrumented pair measurement | Original | Shared animal paths |
| --- | ---: | ---: |
| All 80, elapsed seconds | 314.286 | 292.190 |
| Median, ms | 3,155.795 | 2,700.902 |
| p95, ms | 7,788.977 | 7,909.374 |
| Cold start 20, ms | 7,334.638 | 6,167.925 |
| Cold start 2147483648, ms | 15,462.480 | 12,188.246 |
| Warm repeat of 2147483648, ms | 12,034.620 | 13,679.629 |
| Creator allocation, decimal GB | 36.456 | 31.611 |

Only 42 of 80 observations were faster. All 80 allocated less. The
cold median and overall p95 rose. Contention and first use affect the
elapsed time. Preserve those increases when reporting the worst start.

For a separate private comparison, mark every progress callback and
both sides of population construction with Stopwatch ticks, allocated
bytes and the Linux [thread and process CPU clocks](https://man7.org/linux/man-pages/man3/clock_gettime.3.html).
Include workspace creation in the first population. End timing after
the chart read. Outside the interval compare callback strings, rejection
text, sites, scales and bank hashes. Save each encoded chart once per
build, compare subsequent passes to those bytes and use `cmp` between
builds. Run the unmodified budget separately to check the probes.

All 695,498,579 distinct chart bytes agreed. There were 4,234 matching
progress intervals including entry, encoding and reading. Across these
80 instrumented pairs the creator used 247.029 and 225.217 CPU seconds,
respectively. Process CPU was 268.310 and 244.305 s. The original cold
2147483648 exceeded the budget at **23,170.754389 ms**. With shared
paths it took 14,815.534036 ms. The creator used 13.699 and 11.944 CPU
seconds for those two calls. Clocked builds ran at different times on a
shared machine. Treat the CPU costs as observations of this run.

| Population construction | Calls | Original thread s | Shared thread s | Original MB | Shared MB |
| --- | ---: | ---: | ---: | ---: | ---: |
| First | 184 | 19.064 | 16.067 | 2,506 | 2,547 |
| Regrowth | 596 | 59.591 | 42.148 | 8,092 | 3,207 |
| Both | 780 | 78.655 | 58.214 | 10,598 | 5,754 |

Reserving a full first-visit list raises initial allocation slightly.
A later surface can reuse the movement arrays. Keeping whole feeding
fields from the first population also saved CPU in a private trial but
required storage proportional to all successful and failed searches.
Keep only one feeding field per workspace.

## Try to break the reuse

Cancel before entry and at each individual callback on starts 4 and 5.
Their 81 interruption points cover all 27 distinct progress messages
when the two landfall slots count separately. Require the same prefix,
the [caller's token](https://learn.microsoft.com/en-us/dotnet/api/system.threading.cancellationtoken.throwifcancellationrequested?view=net-10.0)
and no later progress. Retry, read the chart and re-encode. Both builds
passed, including a wider resurvey and the final sealing callback.

In a private archive compile the original and changed food webs together.
Give each the same predecessor maps. Compare each queue removal, its
next cell and centimetre cost, all movement masks and water labels and
every feeding field in discovery order. Compare every emitted cell,
site and colony, then the canonical bank hashes. Run this on rejected
and accepted histories. Recompute each accepted first and renewed bank
with fresh storage and a different caller seed. On 8, close the busiest
step with a 300 cm wall. Wear fell from 56 to zero at cell 48557. Reopen
it and require the old bank. Try an empty crop, salting one spring,
raising one bed, flooding a corner and two touching walls. Interrupt
link comparison, graph construction, water and food searches, each time
checking a clean retry in the interrupted workspace.

Across the 36 starts, direct comparisons matched on 339 maps inside
creation, 144 standalone replays and 18 controlled cases. That included
2,994 movement graphs, 988,899,446 queue removals, 1,178,739 feeding
fields, 776,000,085 ordered visits, 62,429,109 emitted cells, 1,450,950
sites and 247,898 colonies. The comparison held one population's search
stream at a time. It checked 24,564,843,132 bytes of records in total.

Four independent mutations failed the private check on 8. Dropping
diagonal neighbours from repair or retaining old drinking labels changed
the first renewal. Losing a source direction changed the initial search.
Leaving pending work in the queue changed the first removal after an
interrupted drinking search.

Keep failures from deliberately instrumented comparisons separate. A
detailed first profile exceeded 20 s on 2147483648 at 20.514 s. Three
trials running several alternative food webs per map exceeded 20 s on
both 20 and 2147483648, reaching 44.504 s. Those trials measure individual
choices on common maps. Use the single-implementation runs for the
creation budget.

## Walk only strips that can still change the choice

The [holding search](../../Assets/Labyrinth/World/Holding.cs) runs
inside each eligible [founding attempt](../../Assets/Labyrinth/World/Founding.cs).
Keep the landing, household order, well apron, water cells, bearings,
offsets, field axes and ties fixed. Apply Hellerstein and Stonebraker’s
rule for [ordering expensive predicates](https://db.cs.berkeley.edu/jmh/miscpapers/sigmod93.pdf#page=1)
only to pure tests on the same input.

* Measure pasture forage and check shelter clearance before walking the
  strips to the drinking place and fold. Either order rejects the same
  meadow before it is counted.
* For a candidate field, measure [five crop rows and gate cost](../../Assets/Labyrinth/World/TownSurvey.cs)
  in the original order. Include the same distances to the landing and
  pasture. These reads have no side effects. Outside the survey a row
  has zero yield and a gate has infinite cost, so a previously unpriced
  candidate is safe to measure. Round in hundredths before comparing.
  Clearance and grade can only disqualify a bid. Once a dry field wins,
  skip them for an equal or worse bid. Every new winner must still pass
  the full walk on the centre line and both shoulders.
* Without a winner the failure message counts **all** physically dry
  fields, including barren ones. Keep testing and counting until the
  first winner. The tally can stop being exhaustive only then. No
  winning score ever becomes vacant. Only the final choice can grade
  the shelter, add to the harvest, stamp the field or alter a later route.

The [plan](../../Assets/Labyrinth/World/SurveyedIsland.cs) owns the
bare level query previously local to [travel](../../Assets/Labyrinth/World/Travel.cs).
Apply the same geographic transform and request bed and water from
the same [terrain facet](../../Assets/Labyrinth/World/Terrain.cs).
The bank search and strip tests read only those levels and their
difference. Their quarter-metre outward steps, five bisections, metre
grade samples and endpoints stay fixed. Walking and [freight](../../Assets/Labyrinth/World/Freight.cs)
still apply the existing occupation changes where required.

For a private disproof, rotate the original and revised searches on
each unmodified attempt. Compare the water cell, integer score, farm
bits and all counters used in a failure. On a copy of the land layer
remove only the rooting soil. Keep the well, plans, water, regrowth
and animals. Forage can still support pasture, but crop yield is zero.
Compare the complete refusal text and require a nonzero dry-field
count. Separately compare the bits of bed, water and depth at every
bare level query against the full sampler.

## Repeat after the well and lantern moved

Freeze `919b173` as the common base. Build the original, the animal
change alone (`f75fb73` on that base) and both changes. Use the same
starts above and add 10000000000000016 at the end. Rotate which
build goes first after each group. In that sample every build had
82 observations, 37 distinct starts and 50 distinct islands. All
matched on 3,512 ordered rejection entries, 2,132 bank records and
the digest of every sealed chart, including repeat passes.

| Ordinary authority run | Original | Animal paths | Both |
| --- | ---: | ---: | ---: |
| Total elapsed, s | 215.939 | 201.451 | 182.425 |
| Median, ms | 2,229.244 | 1,921.461 | 1,841.229 |
| p95, ms | 6,033.360 | 6,047.523 | 5,060.313 |
| Median of 15 cold starts, ms | 3,570.827 | 3,750.723 | 3,620.403 |
| Cold 20, ms | 6,033.360 | 9,491.218 | 5,060.313 |
| Slowest, cold 2147483648, ms | 10,645.655 | 9,508.378 | 8,154.191 |
| Warm 2147483648, ms | 8,801.044 | 8,239.435 | 7,079.256 |
| Creator allocation, decimal GB | 37.414 | 32.438 | 32.437 |

No ordinary pair exceeded 20 s in this comparison. With both changes,
71 of 82 finished earlier than the original, 61 earlier than animal
paths alone. Over 0 through 19 in both directions the p95 rose from
3,037.846 ms with animal paths alone to 3,187.814 ms with both.
The cold median stayed above the original. Avoid extrapolating these
elapsed times to another host or to every possible island.

To isolate the cause, rotate the search implementations on the same
input before committing a winning farm. Across 287 attempts from the
six hard starts and 10000000000000016, the old search took 3.071 s
of thread CPU. Changing only the sampler took 2.454 s. Moving only
the bid before the field walk took 0.975 s. Combining the level
sampler, earlier pasture checks and the bid before clearance took
0.738 s. Strip walks fell from 789,549 to 184,352. These comparisons
exclude applying the winner. The private trial that skipped barren
fields from the start lost all 1,169 dry fields from the refusal on 8.

Instrument three independent builds again. Include both sides of
`Holding.Find` in a `try` and `finally` so a refused holding counts too.
Compare 715,093,935 distinct chart bytes directly. All matched, as did
4,308 callback intervals, 802 population builds and 1,908 holding calls
by start and ordinal. The instrumented charts matched the ordinary
digests. No timed pair missed. All three builds stopped and retried
correctly at 97 interruption points on 4 and 5.

| CPU seconds in those builds | Original | Animal paths | Both |
| --- | ---: | ---: | ---: |
| Whole process during creation | 247.292 | 246.534 | 225.698 |
| Creation thread | 227.739 | 228.279 | 206.696 |
| Population construction | 73.777 | 61.337 | 59.569 |
| Settlement phase | 64.436 | 70.616 | 53.368 |
| Holding inside settlement | 21.446 | 23.301 | 6.208 |

The animal change alone saved CPU in its own phase but whole creator
CPU rose slightly in this run. Even the unchanged holding search varied
by 1.855 s. Adding the holding change saved 17.093 s inside a settlement
phase that fell by 17.248 s. The holding call includes grading and
recording the winner here. Compare each cause on the same input before
attributing the whole difference in elapsed time to it.

## Retest each new road constraint on both builds

Use two fresh builds and the same 82 observations on each layout.
The control already has the animal change. Add only the holding bid
and level sampler to its partner. Compare chart bytes within each
layout, since new reservations can change routes and which port wins.
For the trunk layout, include the [budget caller correction](../../tools/budget/Evidence.cs)
from `f694e4e` in both archives of `6bf98b0`. Its unmodified build
failed with CS7036. A lodged trunk refers to its parent in the first
plant bank. Replay must check both supports with that same bank.

| Layout | Elapsed s, before → after | p95 ms, before → after | Faster pairs |
| --- | ---: | ---: | ---: |
| Guardian refuges, `82988cc` | 256.925 → 249.194 | 8,810.531 → 6,759.996 | 43 |
| Lodged trunks, `6bf98b0` | 303.616 → 313.215 | 10,901.567 → 8,526.203 | 37 |
| Bridge rails, `7e1d426` | 241.189 → 223.069 | 6,222.689 → 5,621.514 | 55 |

None exceeded 20 s in these ordinary runs. The median rose on the
first two layouts. With trunks, settlement fell from 98.037 to 83.766 s
but total elapsed time rose. Weathering alone took 12.191 s longer.
On the bridge layout, cold 2147483648 fell from 11,468.042 to 9,755.827 ms
but its repeat rose from 9,109.690 to **11,831.690 ms**, the slowest
observation for that layout. The p95 on 0 through 19 also rose from
4,415.084 to 4,738.210 ms. Keep the full distribution.

On the first two layouts, compare 715,056,099 and 715,027,752 distinct
bytes respectively. Every byte matched. Both pairs of builds passed
97 cancellation points apiece on 4 and 5. Holding calls used less
creator CPU in **all 82** measurements on each layout.

| Creator CPU, seconds | Refuges | Refuges + bid | Trunks | Trunks + bid |
| --- | ---: | ---: | ---: | ---: |
| Complete pair builds | 221.970 | 206.665 | 232.954 | 228.147 |
| Settlement | 68.882 | 52.299 | 71.568 | 57.669 |
| Holdings alone | 22.678 | 6.221 | 23.398 | 7.064 |

On the bridge layout the 82 ordinary pairs matched on 3,512 ordered
entries, 2,132 bank records and the hashes of all 37 distinct charts.
Two later instrumented runs stopped with process status 143. Keep the
unfinished groups and compare their completed traces before repeating
each whole group. The first 27 distinct files already matched directly
across 521,789,876 bytes, including the unsigned wrap. A completed
chart without its subsequent audit does not count as a budget pass.

## Price the doors of a house before surveying its footprint

Freeze the layout at `3cbafb3`. This includes the animal and holding
changes. Compare it to a second archive with only the
[Settlement.Build](../../Assets/Labyrinth/World/Founding.cs) change.
A later river mouth can move a landing, even on 20. Never compare
the original house search on one river with the new search on another.

Apply the [lower bound pruning rule](https://web.stanford.edu/class/ee364b/lectures/bb_slides.pdf#page=10)
from Stanford’s *Branch and Bound Methods* to the existing order of
door bids. The cheapest eligible door wins. If two prices round
to the same hundredth, the earlier door keeps the address.

1. Read the same [site cost and crop yield](../../Assets/Labyrinth/World/TownSurvey.cs),
   [traffic](../../Assets/Labyrinth/World/TownLedger.cs), distances to the
   well, market and job, and the frontage requirement. These are pure
   reads. A centre outside the survey costs infinity. A door beyond
   the grid has zero traffic and yield. A door still needs the original
   contact and bank access before it can win.
2. The [nine soundings](../../Assets/Labyrinth/World/Settlement.cs)
   measure relief in metres as the highest bed minus the lowest. The
   least possible value is zero. A qualifying lot has at most 2.45 m
   of relief. Multiply by five, add all remaining terms in their original
   order and [round](../../Assets/Labyrinth/World/Geometry.cs) only at
   the end. On this map, distances are bounded by the survey and
   its margins, and traffic by one. A finite bid in hundredths stays
   inside the integer range. With these inputs the price cannot fall
   when relief rises. Use the very same rank function at zero
   and at actual relief. Never subtract an estimated saving from an
   already rounded bid.
3. Defer clearance and the nine soundings until an axis can beat the
   current winner on flat ground. A losing door rules out only
   that axis. The four doors share the same centre and half extents.
   If the lot fails, no door on it can win. Once measured, its actual
   relief prices every remaining door. The [81 floor samples](../../Assets/Labyrinth/World/HousePads.cs)
   depend on the occupied ground and footprint alone. Check them once
   when an otherwise eligible door could win. They remain valid only
   through this footprint in this call.
4. Keep every row cancellation check and the same search order. Only
   after a winner survives clearance, lot, door and floor checks may
   it update the bid. Failure still names the original job. Foundation,
   address and occupation history change only after the search ends.
   A later household must read the resulting ground and traffic afresh.

Use the same Release commands and 37 starts as the bridge comparison.
Include 10000000000000016 after the last individual start. To check
first use separately, run 20, 2147483648, 43, 89, 104, the unsigned
maximum and 10000000000000016 with `--count 1 --passes 1`. Run each
build in its own process. In four rounds run the control first, then
the candidate first twice, then the control first. Keep those runs
separate from the original distribution.

For an independent proof, run the two searches in rotating order on
the same unmodified town before applying either result. Compare the
ordered list of every improving integer rank and the exact bytes of
every improving plot. Include unsuccessful jobs. Cancel on entry to
each of the 47 rows of a search. Check the caller token and the list
of improvements up to that row. As a negative control, let a later
door win a tie, then separately use zero relief for the final price.
Both alterations should fail this comparison.

### Standalone authority costs

Across 82 observations the two ordinary builds agreed on the chart
digest for each of 37 distinct starts, all 50 island histories,
3,512 ordered entries and 2,132 bank records. Each pair includes both islands,
sealing, encoding and reading. No ordinary pair missed 20 s here.

| Same observations | Original house search | Door bound |
| --- | ---: | ---: |
| Total elapsed, s | 249.056 | 233.340 |
| Settlement elapsed, s | 70.270 | 58.876 |
| Median, ms | 2,272.490 | 2,229.358 |
| p95, ms | 6,854.964 | 7,283.829 |
| 0 through 19 both ways, p95, ms | 4,282.942 | 3,797.058 |
| Median of 15 cold starts, ms | 4,464.908 | 4,469.940 |
| Cold 20, ms | 6,854.964 | 8,918.752 |
| Cold 2147483648, ms | 11,243.856 | 7,526.225 |
| Slowest, repeat 2147483648, ms | 11,894.084 | 9,797.422 |

The whole pair finished earlier 48 times out of 82. Total elapsed
fell 6.31% but p95 rose. The change won 6 of the 15 cold starts.
First use and host load affect both builds. Rotating ten trial
implementations on a single input exceeded the budget on 2147483648
at 21,398.326557 ms. Keep that separate from the ordinary results.

In the clock builds the same 715,032,568 distinct chart bytes matched
directly. Compare 4,298 callback intervals, 802 population builds,
1,908 holding attempts and **11,722** house searches in order.
The latter include 94 refusals. Time each full house call through
grading and registration or a refusal, using the same clock method as
above. House calls allocated 22,336,072 and 22,339,112 bytes respectively.

| CPU seconds in clock builds | Original house search | Door bound |
| --- | ---: | ---: |
| Whole process during creation | 215.834 | 208.849 |
| Creator thread | 197.011 | 188.637 |
| Settlement | 55.899 | 49.784 |
| House calls | 15.494 | 7.881 |

House CPU fell in 80 of 82 pairs. It rose on cold 3565110853030160422
and the repeat of 489490099004888585. Whole creator CPU rose on the
15 cold starts together, from 62.597 s to 64.741 s, even though the
house portion fell from 6.306 s to 3.628 s. The main comparison uses
the ordinary builds for the elapsed limit.

On the first pass of each group the private comparison found 5,861
paired house searches, including 47 refusals and 2,121 ties in the
original search. All 185,993 improving ranks and plot records agreed
in order. Checks for lot relief fell from 5,634,275 to 1,441,328.
Direct door samples fell from 17,007,232 to 639,801. In 2,348,455
cases a door appeared cheaper on level ground but lost when priced
with its real relief. Excluding work to grade the winning lot, the
two searches with counters took 7.202 and 3.378 s of thread CPU.

The first search in each of 15 processes kept the same prefix at
every row, 705 stops per implementation. On 20 the later tie and
missing relief controls changed that prefix at zero-based rows 2
and 1 respectively. In the full creator, stop at entry and every
progress callback on 4 and 5. Both builds passed 95 stops each
covering 27 distinct stage and island combinations. Retrying gave
the original chart bytes.

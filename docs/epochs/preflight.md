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

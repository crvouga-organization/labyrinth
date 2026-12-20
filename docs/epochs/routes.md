# Dry routes during island creation

## Rules and evidence

The [search](../../Assets/Labyrinth/World/Travel.cs)
uses [Dijkstra for multiple goals and A* for one][search].
Keep a path only on strict improvement and test arrival when removing
the vertex from the queue. Travel cost starts at one, with zero reserved
for unreached cells. Each edge costs at least one level metre per
horizontal metre. Deck effort is one and wear can at most remove the
extra cost of rough ground. Grade and rise add nonnegative costs before
rounding to thousandths. Even a diagonal costs at least `1000 × step`.
Skip a reached neighbour if its cost is already at or below the current
cost plus that minimum. The four cardinal checks still precede the
diagonals, so both corners have a known state by the time each is used.

The shared [frontier](../../Assets/Labyrinth/World/Geometry.cs) orders
vertices by signed priority in the upper 32 bits and vertex index in
the lower 32. This keeps beds below the datum ahead of higher ground in
drainage and breaks ties the same way for reservation, masonry, ancient
access and town routes. Grow the heap with the number of pending bids.
A dense position table still supports lowering an existing bid. The
[queue check](../../tools/checks/World/RouteFrontier.cs) compares removals
with a tuple sort across growth, repeated bids and an early stop. It
also checks that fields stay independent and that a measurement beyond
the edge of a shorter walk cannot reappear on a later, longer walk.
In a private copy, breaking the priority sign, queue clearing or resizing,
aliasing two fields or dropping any one array clear failed the check.

Work in boat-frame metres. The [survey](../../Assets/Labyrinth/World/Terrain.cs)
owns the rotated 4 m bed and water interpolation and the 1 m occupation
overlay. Walking and the cart lane use 1 m nodes, country freight 2 m.
Keep the 0.54 m walking radius, 1.30 m load radius and four shoulder
samples. The bridge, steps, obstacles, diagonal clearance and quarter-metre
footing checks still decide passage. A deck node takes its level from the
span. Elsewhere, request only levels from the same terrain facets. Apply
occupation changes to bed and water. The centre also needs occupation
wear for [access](../../Assets/Labyrinth/World/TownSurvey.cs), which charges
for local growth, flood, debris, ruins, the seed tree and animal risk.
A disconnected country road may join reached banks only through the existing
[bench fit](../../Assets/Labyrinth/World/Freight.cs). Keep the full attempt
order, slope limits, rejection text and cancellation checks.

On foot, use the four post centres, manger centre and radii from
[Farmstead](../../Assets/Labyrinth/Contracts/Farmstead.cs) as soon as the
holding is sited. Obstacle rasterisation still uses square extents around
each support. A cart still keeps clear of the entire fold.

Each [island survey](../../Assets/Labyrinth/World/Chronology.cs) lends
its [buffers](../../Assets/Labyrinth/World/Travel.Buffers.cs) to one
[landing attempt](../../Assets/Labyrinth/World/Landfall.cs) at a time.
Standalone town studies get private storage. The bank field remains
readable during founding walks and the market field during work trips.
The two sides of a disconnected freight search remain separate. The
forward queue has emptied before the reverse search borrows it.
Short walks, jobs and the cart lane use a fifth set of arrays in turn.
Grading, traffic or new walls can invalidate surveyed nodes before the
next walk. Clear every active range on reuse, including at a different
landing, scale or frame. Read only the current rectangle even if the
previous one was larger.

The accepted chart keeps journeys, road, wear and cuts. No heap or field
survives creation. The authority and residents consume the same chart.
This search adds no state to a frame, guest, checkpoint or later voyage.

## Test the change

Hold the seed, frame, land, town inputs, search extent and runtime fixed.
Change only the work done during fitting. Compare the entire cost,
predecessor, passability, height and effort grids, including unreachable
cells. Check the selected site, every rejection, predecessor banks and
sealed chart independently. Report timing separately from instrumented
checks. The [creation budget](budget.md) includes both landfalls, sealing,
copying and mounting, with a strict 20 s ceiling. A faster search alone
cannot establish that ceiling or the player's frame rate.

Run `./lab verify --contracts`, `python3 -B tools/assemblies/check.py`,
`./lab check world --epochs --seed 0 --count 20` and both portable
journeys with `./lab check journey --seed 7 --actions --replay --overnight`
and seed 8. Build [the budget tool](budget.md) in Release mode in each
source export. Use one logical processor for .NET. Keep the failing
output if an invocation exits with status one.

```sh
export DOTNET_PROCESSOR_COUNT=1
dotnet "$exe" --release --seed 0 --count 20 --edges
for seed in 2147483648 19 7 82 89 104 4294967295 16491380748609205773 18446744073709551615
do
    dotnet "$exe" --release --seed "$seed" --count 1 --passes 2
done
```

The series runs the list in both directions. The nine extra
processes give each diagnostic start a cold and a warm pair. There are
72 observations of 32 starts and 41 distinct islands. The usual edge
list reaches 2147483648 as a second island. Starting there separately
exposes 2147483649. Count both islands and repeat appearances when
totalling rejections and allocations.

## Same land, different search

In two exports of `8dc41a8`, change only the route search, signed queue
and storage lifetime. For the trial use the route files and frontier
from `e0ecb16` with the workspace passed into landfall as in `f4d4f3a`
and `a64236f`. Keep the original farm coordinates in both.
On a shared Ryzen 9 9955HX with Ubuntu 26.04.1 x64 and .NET 10.0.14,
all 72 pairs matched their charts, 13 bank digests per island, sites,
scale and offer counts, and 2,330 ordered rejected fits. Both builds
met 20 s in those runs. The 54-pair series moved from 3.01 to 2.67 s
at the median and 5.69 to 5.19 s at p95. The slowest in this series, start 19
on the second pass, rose from 7.89 to 8.00 s. The 72 pairs allocated
40.37 GB before and 31.23 GB after on the calling thread.

Start 2147483648 went from 17.25/12.89 s to 11.53/8.14 s cold/warm.
Its first pair allocated 1,801 MB before, 1,214 MB with only local
town reuse and 878 MB with one workspace per island. The successor
still exhausted 96 fits at scale zero and rejected seven more at
scale one, including 57 disconnected freight attempts across the
two scales. Both builds returned 19,593,562 bytes.

In private diagnostic copies, write the active rectangle of every
array in row order as raw bytes on each exit from search, including
rejections, and again just before each terrace search. Write the
origins and targets, returned paths, reach queries, sorted links,
proposed benches and outcomes, then the full encoded pair. Compare
these streams byte for byte with the same settings for each build.
One pass per distinct start matched 10,912 searches covering
138,998,156 cells, 121 additional pre-terrace snapshots, 19,028 paths,
4,284,855 reach queries, 14,328 links and 13,504 bench attempts. Both
accepted 12 benches. Keep the dump and the independent accepted-site
audit out of the production path.

## Check the changed banks and quay

Use two fresh exports of `48c598b` so both builds follow the same
measured channels, pier margins and towns. For the control, restore
`Travel.cs`, `Freight.cs` and `Geometry.cs` from `8dc41a8`. Remove
`Travel.Buffers.cs`, the optional workspace parameter and assignment in
`Landfall.Occupy` and the workspace local and argument in
`Chronology.Survey`. Omit the workspace fixture from the control. Keep
the new shared farm dimensions in the optimized build. Compare across
the two builds on this land, separately from the earlier survey.

All 72 observations agreed on the charts, sites, banks, scale and offer
counts and 2,646 ordered rejections. The 54-pair series got slower at
the median, from 3.91 to 4.07 s, and at p95, from 10.34 to 11.46 s.
The slowest in that series was again 19 on pass two, at 11.78 and
12.55 s. The table covers the series and all nine additional starts.
Use nearest ranks. Times include the copy and mount.

| Sample | Original p50 / p95 / max (s) | Optimized p50 / p95 / max (s) |
| --- | ---: | ---: |
| 10 cold | 12.92 / 30.18 / 30.18 | 11.14 / 18.37 / 18.37 |
| 62 warm | 4.75 / 11.78 / 15.69 | 4.64 / 11.46 / 14.70 |
| All 72 | 5.36 / 15.69 / 30.18 | 5.89 / 15.03 / 18.37 |

The calling thread allocated 41.25 GB before and 31.68 GB after.
The highest resident sizes reported by `/usr/bin/time -v` were 960,312
and 908,036 KiB in the series. These process peaks include the audits
and vary with collection timing.

Start 2147483648 still chose sites 11671133 and 11307459. Its successor
rejected 96 fits on the first scale and seven on the next, including
52 disconnected country roads. Both builds returned 19,589,656 bytes.
The first pair took 30.18 s in the control and 18.37 s with the route
changes. The repeat took 15.69 and 14.70 s respectively. Cold allocation
fell from 1,690 to 855 MB. These processes got 56% and 71% of a CPU
over both passes and the audits. Scheduling affects the elapsed times.

### Extend through the pier case on 45

Also run `--release --count 12 --passes 1` starting at 20 and at 34.
Together with the earlier runs these cover every start from 0 through
45. The full 96 pairs agreed on all 56 charts, 64 islands and 3,424
ordered rejected fits. Total allocation fell from 52.34 to 40.70 GB.
The control exceeded 20 s twice. The optimized build exceeded it once.

Run the diagnostic capture once per distinct start. Full byte
comparisons matched 18,767 fields and 220,387,400 cells, 128 extra
snapshots before terrace fitting, 31,665 paths, 8,945,780 reach queries,
15,064 links and 13,084 bench attempts, with 15 accepted.
An independent readback checked all 41,154,565 reached vertices with
predecessors. Every edge met the minimum cost. Two fields could not
find a legal shoulder.

The first 20 islands had 20 distinct sites. Planar road lengths ran
from 328.23 to 1,378.24 m, with a median of 617.26 m. Island 17 had
both the longest road and the longest recorded trip to work at 198 m.
All 288 home distances in these 20 islands agreed. The roads to the
works on 7 and 8 stayed at 636.46 and 785.92 m. The portable journeys
starting at 7 and 8 passed with action replay, reloads and the night,
as did the 20-island epoch checks, contracts and runtime assemblies.

### Isolate field cost

In a private copy, run three searches for each field of the nine extra
starts. Rotate their order within each kind of field. Use the same
landing, current earthworks, obstacles, wear and stops for all three.
Measure from field construction to search exit with the Linux calling
thread CPU clock and allocation counter. Stop the copies before fitting
a terrace. The original still fits the benches and creates the reverse
field. Count each direction once. Compare the five arrays by bits and
the failure messages outside these intervals.

All 6,729 fields and 89,819,188 cells agreed across the three copies.
The country column includes both directions. CPU times are seconds and
allocations are decimal MB for the measured field operations.

| Search | All fields | Country | Allocated |
| --- | ---: | ---: | ---: |
| Original | 13.91 | 7.93 | 2,609 |
| Local reuse for short walks and the queue | 9.28 | 5.03 | 990 |
| Five cleared buffer sets per island | 9.18 | 5.00 | 159 |

Start 2147483648 accounted for 2,151 fields. Their CPU cost fell from
3.99 s to 2.60 s and allocation from 845 to 18 MB. Most of the CPU
saving was already present with town-local reuse. Reusing storage
between towns mainly reduces allocation. The diagnostic process with
three additional searches per field exceeded the 20 s ceiling on five
of nine starts, reaching 44.40 s on 2147483648. Time the public path
separately without these probes.

A separate timing pass measured each implementation alone with thread
CPU markers. Include fitting and reverse search once in country time.
Across the same nine starts, cold and warm, all 13,458 fields took
26.53 s before and 18.68 s after. Country time fell from 15.23 to
10.51 s and whole-pair CPU from 125.94 to 117.01 s in total. The
optimized cold run on 2147483648 spent 2.70 of 13.06 CPU seconds on
fields. It took 28.71 s of wall time. The cold run on 19 also exceeded
the ceiling at 20.38 s. The instrumented control had three overruns.

### Keep the misses

The extended cold start at 20 **failed the ceiling** at 23.79 s before
and 24.23 s after. Island 20 rejected 81 fits at scale zero and 43 at
scale one. These included 39 earlier piers, 28 bridge seats and 23
spans without traffic. No disconnected 2 m freight search occurred.
The same island passed as the second landfall of start 19. At start 20
the two scales spent 7.43 s on settlement and 5.77 s on weathering
in the slower run. These are progress intervals and may include
recovery from rejected sites. Both 12-start processes got about half
a CPU including audits. A fresh optimized process with no other route
tests running took 17.51 s on 20 with the same 19,471,055 bytes and
rejection history. This repeat leaves the original failure in the sample.

On earlier land, an initial route trial took 25.82 s on 2147483648.
With `f4d4f3a` town inputs the same cold start also failed with both
town and island storage lifetimes at 24.75 s and 22.07 s. The full
array capture on `48c598b` exceeded 20 s on 20, 2147483648 and
16491380748609205773 in both builds. Keep instrumented runs separate
from the ordinary ceiling checks. No observed speedup establishes a
guarantee under shared load.

[search]: https://www.redblobgames.com/pathfinding/a-star/introduction.html

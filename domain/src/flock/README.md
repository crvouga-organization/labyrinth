# Grain in the market

The authority owns the seven birds and the loose grain in one saved `Flock`.
Call `spill(at, grams)` once when a load actually sheds grain. Use the carrier's
ground position in metres. The market stall itself is solid. Failed deliveries
add nothing. New flocks and saves from before spills start without grain.
Saves with spills keep their kernel counts. A legacy bird keeps its identity,
random state, pause, flight and aim. An old aim has no food value.
The integrator reads the old bincode tail as `LegacyFlock` and converts it with
`.into()`. The existing `birds()` observation drives motion and sound.

## What a bird can know

Birds search near the road by the market. Between hops, hunger extends sight
from 3 to 7 m. Visible feeding neighbours can draw attention another 2 m.
Distance, crowding and the amount left determine the choice among visible
spills. An interrupted bird remembers its departure site for five seconds.
It can approach again when the threat has passed. An unsuccessful search
leads to a wider flight, including when hunger has stopped increasing.
Each bird observes the preceding flock. The first settled bird to take the
last kernel exhausts that patch. No caller, worker or delivery addresses a
bird directly.

The lane compiler places distinct dry starting spots around each market
frontage. It also stores a conservative trunk footprint at half-metre
resolution. A bird steers around buildings and avoids trunks in flight.
It can cross open water but touches down only on dry support, including
the deck of a bridge or pier. Grain must lie within 42 cm in three dimensions
and within a 17 cm change of level. A ground bird checks for intervening
crests at intervals of at most 25 cm.

When the old market moves, the save reader translates birds and grain with
the stall and projects blocked positions to connected ground. The old survey
is no longer present. The flight target height or the remaining hop time
estimates clearance on the new ground. This adjustment runs once during
migration. Resuming a current expedition keeps the measured flight state.

Local steering follows [Reynolds](https://www.red3d.com/cwr/steer/gdc99/).
[Social discovery](https://doi.org/10.1038/s41598-017-00929-8) and
[interference at food patches](https://www.sciencedirect.com/science/article/abs/pii/S000334720600039X)
inspired the attraction and crowding rules. The numerical choices below
are approximations for the game's compressed day.

* One 40 mg kernel offsets seven seconds of hunger. Flying accrues hunger
  twice as fast. Hunger saturates at eight kernels. A bird starts looking
  for a meal at three kernels and continues while it can eat another.
* A 42 cm radius represents the scatter of kernels around the drop point.
  Drops less than 21 cm apart share a site. `grain_grams()` rounds up the
  combined mass, so zero means empty. Individual kernels stay in the save.
* The fixed 16 sites reuse exhausted patches first. A seventeenth distinct
  live deposit displaces the smallest remnant. A site saturates at
  `u32::MAX` kernels. This approximation bounds storage and work even after
  many voyages. The simulated grain is separate from carried cargo.

## Repeat the headless observations

```sh
cargo test --locked -j 1 -p domain --lib flock -- --test-threads=1 --nocapture
cargo test --locked -j 1 -p domain --release --lib flock::trials -- --ignored --test-threads=1 --nocapture
```

The paired fixture gives the birds 1 g to exhaust, then forks the same
state. A single 10 g spill four metres up the road is the only change.
Count grounded bird-seconds within 1.25 m for five minutes. The blocked
branch receives a late 1 g spill to test recovery. This isolates the
arrival event from the carrier's route. A separate test runs the village
for five minutes and checks continuous movement and landing clearance.
The extended survey covers every installed world. Unseen surveys are
compiler experiments and must be installed before a runtime observation.
The timed fixture surrounds the flock with moving actors, fills all spill
sites and injects calls. It measures only `Flock::step` on the host CPU.
Full authority timing and native Metal performance need separate runs.

## Current integrated check

Run `cargo test --locked --release -p domain market_supply_changes_the_flock_and_the_inns_meals -- --nocapture`
for a paired five-minute village run. On island 7, four unloading trips
spilled 51 g. Birds spent 1,839 bird-ticks by supplies. Closing the stall
removed both the deliveries and that activity. The same households consumed
29 kg with trade open and 3 kg with it blocked. The fixture changes access
and leaves the birds to perceive food for themselves.

## Historical inlet survey before whole-island generation

The following measurements describe previous catalogues. Use the commands
above for a new census on the currently installed worlds.

With twelve residents, the seed 7 five-minute watch recorded 20 to 24
landings per bird. A call during a meal reduced foot contact within 1.25 m
from 823 to 226 bird-ticks over the following five seconds. In the paired
market watch, three delivered loads shed 60 g. Birds spent 581 bird-ticks
feeding nearby. Closing the stall prevented both delivery and feeding.

The first fixed-distance trial on page 8 left 5 g after five minutes.
The drop was walkable but hidden over a crest. The visible-delivery trial
now measures line of sight from the stand before placing the comparison
spill. A separate trial checks both visible ground and hidden slopes.
Across 32 inlets and two held-out seeds, the visible spill gained a median
775.78 grounded bird-seconds over the empty location. The smallest gain
was 668.10 on page 5. These are unpaced headless observations.

## Observations on the four-resident base

In the paired seed 7 run the birds spent 7.1 grounded bird-seconds at the
empty drop point and 762.6 when supplied. The 250 kernels ran out after
6,446 ticks (214.9 s). Average occupancy dropped from 3.48 birds while grain
remained to 0.18 afterwards. A separate call during feeding reduced time on
the ground there from 819 to zero bird-ticks over the following five seconds.

All seven ate in each of 34 paired runs. The median gain was 787.7
bird-seconds. The smallest gain was 729.2 on seed 144887796. The longest
time to clear the 10 g spill was 225.3 s on seed 27. Every late 1 g delivery
was consumed. The first survey exposed a descent within 13.3 cm of a settled
bird on seed 20. Birds now check for an occupied landing during descent
and make another pass. The repeated survey cleared the 14 cm minimum.

In an additional five-minute probe, both flocks started at creation and
observed the same four residents on their ordinary rounds. Only one branch
received the 10 g spill. On seed 7 the count rose from 37.8 to 496.4 grounded
bird-seconds. The smallest gain in 34 runs was 399.7 on seed 26. Every spill
ran out, and the closest pair on the ground stayed 18.2 cm apart.

An optimized headless run on Linux x86-64 (Ryzen 9 9955HX, four synthetic
players and four residents) measured 5.9 / 15.8 / 24.2 µs at p50 / p95 / p99
for the flock step. After 15 simulated seconds of warm-up, zero of 9,000
steps reached 3 ms. This was an unpaced CPU probe with no rendering or audio.
A separate harness compiled the same flock and probe with a 12-slot resident
array. Its p50 / p95 / p99 were 2.9 / 11.1 / 18.9 µs, also with no steps over
3 ms. This checks capacity only. The harness did not simulate 12 workers'
decisions or measure the rest of the authority.

The bincode 1.3.3 fixture used the previous flock from `5aa57a6` in flight.
Seeds 7, 20, 118, 241, 2567723531 and 144887796 each consumed exactly the
350-byte legacy tail and left a sentinel trailer untouched. A truncated tail
failed. After a spill the new 647-byte payload round-tripped and matched
the uninterrupted state byte for byte after another 9,000 ticks.

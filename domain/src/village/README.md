# Households at the start of a voyage

The town census describes the last trading season. The lane compiler matches
the twelve live residents to occupied addresses. Their body, carrying
capacity and appearance retain the same identity in a save. The compiler
prefers separate homes and a familiar trade. It breaks ties using the
surveyed walk to work and the number of trips last season. Where adults
share an address, each has a separate reachable standing place within
1.5 m of its door.

One live kitchen garden represents the busiest occupied garden frontage.
The field basket still has to travel to the outlying farm. The mill and inn
use the occupied operators' doorways. The market uses its shared counter.

The farm trail starts at the town exit. A detour through a point can fit
the 440 m survey limit only if the distances from that point to the exit
and the farm add up to 440 m or less. This bounds the search on any shore.
The compiler checks dry ground and clearance at half a basin step, avoids
the existing works, and charges more for slopes in both directions.

A worker deciding whether to take the basket counts the surveyed trail
and the street walk between the mill and exit in both directions. The
return estimate uses the person's full carrying capacity. The worker
leaves 45 seconds for bends, climbing, harvesting and unloading. A long
route or late visit can leave the mill short of grain for the day.

The following conversions approximate a trading season in one short day.

* Release one kilogram from each surplus sack, up to one per working adult.
  The household trade determines which local counter holds it. A vacancy
  supplies nothing. Water must be fetched from the well.
* A household that went without all its meals adds 24 seconds to the worker's
  initial hunger. A partial shortfall adds the same fraction of that time.
  A family that ate its last sack can have an empty pantry and no hunger
  penalty.
* Deduct water trips from the last season's journeys. Each remaining trip
  per adult adds one second of initial interest in returning to the nearest
  relevant workplace, up to 15 seconds. This changes the choice of errand
  without prescribing its start time or order.

These starting balances and needs apply only to a new village. A checkpoint
keeps the actual stores, trades in progress, field basket, hunger and memories.
Pages without a census use their original assignments and opening stock.

## From a turning wheel to a meal

A paddle entry meters up to one kilogram of grain into meal, subject to
available grain and room in the store. `Stores::grind` counts crossings of
the blade pitch using the same fitted drive, phase and saved tick as the
visible wheel and its sound. A full hopper and a stopped wheel can leave the
inn short of food. The carrier still has to reach the counter to unload.

Run `cargo test --locked --release -p domain settlement_sweep -- --ignored --nocapture`
for five minutes of ordinary activity on every installed island. The
lowest observed delivery count was two on island 4. The shortest measured
resident separation was 590 mm. Compare a blocked counter using the
[paired flock observation](../flock/README.md#current-integrated-check).

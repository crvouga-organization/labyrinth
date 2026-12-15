# Provisioning the arriving crew

`wire::commerce::site(seed)` reads one port by its full installed ID.
The compiler follows the [eight town censuses](../town/README.md), the
[climate almanac](../biome/almanac.rs), the [walking fields](../lanes/compile.rs)
and the [farm assignment](../../src/husbandry.rs).
The authority owns purchases, remaining stock and the trader's live position.

## The last trading years

For each of the next six years, sample one lean trading season. The last
census supplies the households, stored food, catch, harvest and milled
grain. A sack feeds one person for that season. Half of the previous
shipping relationships survive each generation. The fishing and farming
labels require a majority of both workers and usable production. A split
between those signals gives a mixed economy. Neither ancestry nor the
expedition route enters the calculation.

The crop model weights occupied parcels by their last harvest. The island
contributes a quarter of the soil sample to represent the wider growing
region. Compare two dry months and one average month with estimated water
demand of 50 mm plus 2 mm per degree above freezing per month. A rain
index of 50 replaces those losses. The sea model measures how far waves
can travel before a shoal interrupts them, up to 50 m along 16 bearings.
Cloud and rough weather reduce fishing trips and freight at exposed ports.
Each weather stream combines a three-year tendency with an annual anomaly.
These are game approximations. The underlying census retains its own
[stock, household and journey models](../town/README.md).

Keep four fifths of new production after seed and handling losses, and
two thirds of last year's reserves. Pay for imports with old credit and
proceeds from spare fish. Freight capacity falls with actual loaded
walking distance from quay to market. One handling cycle costs as much
as walking 100 m. In every recorded season the following quantities balance.

```text
carryover + catch + harvest + imports + shortfall = demand + exports + stores
```

Three consecutive shortages of at least one eighth of household demand
end settlement. Keep the last economy, buildings, addresses and road as
history. For example, island 15 lacked 26, 21 and 30 of its 114 required
sacks in years four through six. A visiting boat now serves its pier.

## A reachable seller

A permanent shop needs a working market household and enough reserves
and sales to cover its customers and haul. A visitor supplies the other
ports. Sea trade is preferable after departure, for net importers or
when a round trip to market costs a full handling cycle. A shallow
approach leaves a travelling seller on the freight walk. Every supplier
keeps an expedition allotment separate from the household ledger, with
at least one parcel for each of four crew members.

`point` is the seller's position, `stand` the customer's approach and
`yaw` the seller's heading toward it in radians. Both positions use game
metres. The compiler checks a low sightline, a connected walking field
and a 1.9 m reach including height. The +z skiff measures 1.75 × 4.50 m.
Sample its swept footprint every 0.25 m out past the expedition berth.
Allow 0.37 m draft and 0.13 m beneath the keel. The three candidate
openings on each side follow the [pier pile spacing](../../../client/generators/harbor/coast.rs).
This local check ends at the crew boat's stern. It does not simulate an
ocean voyage or a moving obstacle.

## Making room on the street

The [frontage survey](frontage.rs) reserves the entire freight walk for
a turning carrier. The load centre sits 0.89 m forward and 0.19 m to the
side and the Tideglass has a 0.30 m radius. Keep the table and the seller
outside that sweep. Trace each pair of street destinations in both
directions, including a walker's short look ahead around bends. Leave
room for a basket, the approaches to the houses and the way to the
fields. A buyer must be able to walk between the counter and either the
quay or the market, even with the seller present.

The shop and the rover share the [table dimensions](../../src/commerce/format.rs)
with the client. The swept segment check projects onto the table axes
and the segment normal. It reserves square corners around the walker.
The moving crowd and temporary obstacles still require live steering.

`attendant(seed)` favours a market household, then the nearest existing
workplace. The farmer keeps the field assignment. `to_counter(seed)`
starts at the assigned doorway's street approach and ends at the seller's
feet. Both are empty for visiting boats and deserted settlements. The
[walk compiler](route.rs) traces the route home, then reverses it. Its
[A* search](https://www.redblobgames.com/pathfinding/a-star/introduction.html)
uses the half-metre lane grid, avoids cutting corners and applies the
lane survey's grade and deck limits. Deviating from the usual homeward
heading costs one extra street step. Removing only the table in a test
keeps the same address, terrain, workplace and other obstacles in place.

## Reproduce the survey

```sh
python3 tools/content.py bake commerce
python3 tools/content.py check commerce
cargo test --release --locked -p wire --example commerce -- --nocapture
```

The `MILLC101` bank uses 189 bytes per world plus a 40-byte envelope.
The `WALKv001` suffix adds 11 bytes per world for the full island ID,
worker and step count, then one byte per homeward heading. The reader
also accepts the original ledger alone and supplies no walk in that case.
The total budget remains 32 KiB.

The initial 38-world survey used 7,222 bytes before the walks. The
survey with walks used 8,786 bytes. Freight walks ranged from 16 to 76 m
and the longest reach was 1.758 m on island 8.
The sample contained 33 farming, one fishing and four mixed economies,
served by 30 shops, five travellers and three boats. These are observations,
never admission criteria.

All 35 resident sellers had a walk from home. The longest was 30.364 m
on island 10. Island 11 had the steepest step at 25.3% grade. Installing
the table diverted 11 walks and left 24 unchanged in the controlled
comparison. These checks cover the surveyed lines. A person pushed off
the line by a neighbour can still need to steer around a corner.

Holding ground and homes fixed, closing imports increased unmet demand on
11 islands and spared 27. Island 15 lost 36 sacks before departure.
Halving rainfall reduced harvests on all 38 and emptied one additional
port. Catch, freight capacity and haul remained unchanged through the
common years. The replay fixture also samples unseen weather histories
on the installed geography. It makes no claim about uncompiled islands
or gameplay frame rates.

# Walks to the inland field

The bank connects the actual town sill to the central aisle in the main
Haven parcel. The two ends of the aisle compete on walking cost. The
middle work stop is the harvest contact. The near and far stands are
eleven metres from it along the working lane. Kitchen holdings, including
unused plots in the town ledger, keep their own gates and stay out of
the new paths. The roster gives the first claim on farm work to the
grain household with the shortest street walk to the sill, breaking ties
by trips per adult. The runtime still owns availability and departure.

## Survey

The half-metre survey includes the town bridge deck, its rails, the
wheel and shaft, buildings, garden plots, active works, masonry, grove
trunks and regrowth collision envelopes. A centre and four corner samples
test dry support. The centre clears solids by the sheep body radius plus
the half-cell diagonal. A crossing needs both free cardinal neighbours
on a diagonal. Each half-metre step is limited to a grade of 0.68.
This approximation uses the game's triangulated floor and static clearance
disks for rocks. It cannot certify a moving obstruction.

Reverse Dijkstra fields charge effort in millimetres. For run *d* and
absolute rise *h*, the base equivalent walk is *d + 3.8 h²/d + 0.64 h*.
Unworn ground adds up to 25% of the run. Stock and carrier journeys then
share shoulders around the least-cost paths. A local search can lead
around a newly occupied cell. In a narrow aisle the traveller must wait.
The approach follows the [town pedestrian fields](../lanes/compile.rs)
and the grade cost used for the [cart track](../lanes/cartway.rs).

Pasture candidates compete on effort to the field and fresh water, local
relief and grass potential. The grass estimate combines root-zone damp,
flooding, fertility, woodland and projected canopy shade. It approximates
light under crowns without simulating daily shadows. A neighbouring dry
site must support the lean-to, leave the aisle clear and avoid the through
road. Its open end faces the grazing patch. The same post and manger
positions drive path clearance and the shelter mesh. A drinking site needs
dry feet, a wet river or pond bed within 0.68 m, and a water surface no
more than 0.14 m below the feet.

The compiler measures the complete round on the actual sparse network
before accepting a holding. When returning repeatedly through the field
gate costs too much daylight, it first connects town to fold, bank to
near drill and far drill to town directly. These links use the same
clearance and effort field, with their wear charged to the stock round.
If necessary it tests every half-metre footing between the usual two-metre
basin vertices and considers the other end of the field. A second survey
can shift toward the mapped grassland, keeping the sill and the full crop
in bounds. Neither survey moves the field, farmer's house or waterways.

If the ten-centimetre walking check finds a wet step between dry samples
or a corner that cannot carry a turn, the next search excludes that
footprint, including body clearance. Each replacement must again fit both
the stock round and the loaded delivery before dusk. An impossible field
returns a rejection to the earlier settlement survey.

Household journeys and stock trips accumulate in both directions on each
used edge. Pressure follows *n / (n + 5)*. Each square-root step in the
passage count widens the base 40 cm half-width by 7 cm up to 1 m. Use
the highest local pressure at a junction, with the same smooth shoulder
as the existing tracks. The constants are design estimates of relative
compaction. They do not predict soil loss.

## Reproduce

Run `python3 tools/content.py bake husbandry` after all the prerequisite
banks are current. Every page checks the route on foot in both directions
with 10 cm steps, both ends of the aisle, six grazing positions, shelter
clearance and real drinking reach. The report lists horizontal metres for
the town to field trip, pasture to water, town to shelter to drink through
the three row stops and back, and the same circuit from home. The separate
loaded estimate allows 45 s for work and turns, 1.08 m/s walking pace and
a 26% return penalty for a 10 kg load. Live motion and delays still need
the authority's full-day trial.

The workday fixture holds the terrain, households and all stops fixed
while connecting the livestock round directly. It checks that the new
walk fits between dawn and dusk, the field haul stays the same length
and an overlong grain delivery still fails independently.

Run `cargo test --release --locked -p wire --example husbandry` to check
a blocked route, crop exclusion, independent changes in livestock demand,
repeated compilation, incorrect IDs and truncation. The release budget
is 3,000,000 bytes for all installed pages, including checksums.

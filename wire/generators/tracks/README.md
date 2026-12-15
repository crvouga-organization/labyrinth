# The track beyond the last houses

The town supplies a real street end. The masonry supplies the first rising
gate. The path finishes on the dry side, three metres short of the sill.
The compiler knows nothing about the prize, player progress or which turns
lead through the works. It never changes a height or chooses another page.

The inlet supplies flooded ground and potential cover. The basin supplies
retained water and drainage. The Haven supplies established woodland, pasture,
fields and pond banks. The town and valley supply the actual solid footprints.
Only after compiling these walks can the grove fit trunks to the verges.
The authority has no live road simulation.

## Fitting a loaded walk

The search visits a two-metre lattice with 16 headings. Each arrival heading
is a separate state, so a long traverse can beat alternating diagonals up a
hill. Costs are equivalent metres on dry, level ground. Climbing, braking,
cross-slope, turning, soft ground, runoff and clearing brush cost extra.
The fall line matters, even between points of the same elevation. The
coefficients are design estimates for comparing walks, not calorie counts.

Coarse site scores only nominate a path. Check each segment against the
post-settlement `region::height` triangles at intervals of at most 0.125 m
on the centre and both shoulders, 0.65 m either side. Reject longitudinal
grades above 48% on any of the three lines and cross grades above 55%.
This bounds a single sampled vertical change to 6 cm. Check dry support
also at the outer margins. Ground and water are sampled approximations.
The masonry check uses continuous segment intersection with each rectangle
expanded by the hand offset, cargo radius and 6 cm clearance. That envelope
is 1.25 m on either side, compared with a 0.31 m player radius.

Failed edges are removed in both directions. If the failures persist the
search checks every new approach before expanding it. When a ridge spans
the local search, look two more 32 m tiles beyond the original rectangle
at the same spacing, then retry narrow ground with one-metre spacing.
A disconnected page rejects the complete bank.
Shorten a line of travel only if its clearance and measured effort permit it.
Round the remaining corners by moving them partway towards the midpoint of
their neighbours, checking both new spans after each move.

## Why two paths can survive

Estimate weekly traffic from a 12 km equivalent walking budget. A path for
light foot traffic can split from the trade route and rejoin it. Keep only
the most useful distinct branch. It must save over 4% of the distance and
2% of walking effort while costing over 2% more under load. Divert at most
30% of through traffic. Nearby standing crops, grazing or timber can pay for
a service spur. Those trips increase wear only up to their turnoff.
These are historical estimates, independent of current residents.

## Release and review

Run after the inlet, town, basin, Haven and valley packs are current. The
example shares the format by path so it can produce the first pack before
the reader is registered in `wire`. Keep the grove downstream.

```sh
export CARGO_BUILD_JOBS=1
python3 tools/content.py test tracks
python3 tools/content.py bake tracks --rebuild
python3 tools/content.py check tracks
cargo test --locked -p wire tracks::
cargo test --release --locked -p wire --example tracks -- --ignored --nocapture
cargo test --release --locked -p wire tracks::tests::warm_tile_queries -- --ignored --nocapture
```

The bake reports each page's horizontal metres, ascent, effort, ratio to
straight-line distance, maximum longitudinal and cross grades and branches.
Review median and worst pages in both directions. The closure fixture adds
one obstruction, compares the new pass with the original and removes it to
check identical bytes. Independent synthetic catchments use full-width
seeds. The runtime replay walks the installed IDs in both directions. Only a native walk
can verify the final contact, grove, visual, audio and frame-time result.

The `MILLr010` bank is limited to 384,000 bytes including the BLAKE3 trailer.
Each page contains up to three polylines, each at most 512 points. Each point
stores world x and z as little-endian f32, normalized pressure as a byte and
half-width in centimetres as a byte. A baked 12 m grid indexes nearby spans
using 16-bit offsets and IDs. No allocation, search or fitting runs per query.
The closest-point test treats each span as a segment, saturating at 25 m.
Queries include side paths. The legacy latitude adapter returns the first
outbound crossing of the main track. It cannot describe forks or switchbacks.

For the 38 installed islands the main track ranges from 119.47 m on
island 32 to 375.38 m on island 11. The median is 189.70 m. These are
horizontal polyline lengths from town exit to gate approach. Thirty-three
islands sustain only the main road, four have two traces and one has three.
The second entrance into the puzzle district is a separate mechanism.

## Methods

* [Galin et al., Procedural Generation of Roads](https://perso.liris.cnrs.fr/egalin/Articles/2010-roads.pdf)
  informed the heading neighbourhood, slope, curvature and obstacle costs.
  This workshop leaves the underlying land intact.
* [GRASS GIS r.walk](https://grass.osgeo.org/grass-stable/manuals/r.walk.html)
  informed the separation of directional elevation cost from surface friction.
* [Helbing, Keltsch and Molnár, Modelling the Evolution of Human Trail Systems](https://arxiv.org/abs/cond-mat/9805158)
  informed the link between shared journeys and ground traces. The bake
  approximates traffic in aggregate without simulating individual walkers.

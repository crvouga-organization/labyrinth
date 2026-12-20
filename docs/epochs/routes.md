# Dry routes during island creation

## Rules and evidence

Start from `8dc41a8`. The [search](../../Assets/Labyrinth/World/Travel.cs)
uses [Dijkstra for multiple goals and A* for one](https://www.redblobgames.com/pathfinding/a-star/introduction.html).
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
access and town routes. Only queued keys occupy heap slots. A dense
position table still supports lowering an existing bid. The
[queue check](../../tools/checks/World/RouteFrontier.cs) compares removals
with a tuple sort across growth, repeated bids and an early stop.

Work in boat-frame metres. The [survey](../../Assets/Labyrinth/World/Terrain.cs)
owns the rotated 4 m bed and water interpolation and the 1 m occupation
overlay. Walking and the cart lane use 1 m nodes, country freight 2 m.
Keep the 0.54 m walking radius, 1.30 m load radius and four shoulder
samples. The bridge, steps, obstacles, diagonal clearance and quarter-metre
footing checks still decide passage. The centre also needs occupation
wear for [access](../../Assets/Labyrinth/World/TownSurvey.cs), which charges
for local growth, flood, debris, ruins and animal risk. A disconnected
country road may join reached banks only through the existing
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

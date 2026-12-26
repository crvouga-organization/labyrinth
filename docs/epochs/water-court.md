# The water court

A rain collector belongs in the open. Give the keeper a dry, shaded place to
work above the draw point, a sight opening through the enclosure and a way to
haul a loaded cask back out. Let the earlier island decide where each belongs.
Preserve both ways of raising the leaf, the permanent latch, and the two
independent exits. Test a departure carrying the physical Tideglass.

## Design references

* Historic Environment Scotland's [Rani ki Vav survey](https://www.engineshed.scot/about-us/our-work/the-scottish-ten/sites/rani-ki-vav-india/)
  explains how lower landings offered both water and shade. The design
  principle here is to put a roof and a landing in relation to the water.
  All plans, geometry and decoration in this game are original.
* FAO's [rainfall-runoff analysis](https://www.fao.org/4/u3160e/u3160e05.htm)
  and [catchment design model](https://www.fao.org/4/u3160e/u3160e06.htm)
  distinguish capture area, design rain, recovery and losses. The game's
  monthly water budget is a stylized estimate. It supplies a design stage.
  Actual wet extent and depth must be read from the fitted survey.
* FAO's [water lifting devices, section 2.1.4](https://www.fao.org/4/ah810e/AH810E04.htm)
  describes the difference between a level pool and a gradient along an open
  channel. Use the local fall to limit cuts. Measure water and bed separately.
  A static grade does not determine discharge.
* Amit Patel's [grid pathfinding notes](https://www.redblobgames.com/pathfinding/grids/algorithms.html)
  describe representing turning points in open space and the extra distance
  imposed by grid directions. Compare builders' estimates of hauling distance
  with actual loaded trips. Keep those trips outside the compiler.

## First controls

At revision `181d332`, the survey of islands 0 through 19 puts every coffer
18 m beyond and 12 m across from the inner leaf. The two load strokes are
6 m and 4.2 m. In the portable two-island replay starting on 93 the lock
takes 1,766 ticks for 224.5 m and the service exit takes 1,624 ticks for
207.3 m. At 30 ticks per second the shortcut saves 4.73 s.

## Measured works

* The landing, sluice and ridge come first. Inside the existing four
  12 m bays, the builder tries both rear benches. Compare the cost of
  dressing a store seat with the cost of carrying its two roof plates.
  Local resistance, soil, flooding, the first woody stand and the original
  slope all matter. Both supports have to be whole. Closing the joint
  across the hill gives access up the side. Closing the joint in front
  of the store brings the last turn round its flank. The other three
  joints remain open.
* Three soundings across each rear bay set the bench height. Limit the
  rise on the approach to 4.6 m and the difference between benches to
  1.28 m over 4 m. The fitted water can tighten both limits. The final
  14 cm course under the coffer has a two-metre shoulder. A terrace
  record, worn ground, fitted plinth and covered hall share that seat.
  The highest sampled interior point sets the soffit. Size each retaining
  wall from the higher of the hall and its own footing. Later weathering
  can still bring down a roof if a plate fails.
* Fit the intake along the fall or across it. Price the mismatch to
  the natural six-metre fall, cut, catchment, bearing, clearance and
  flood exposure. Round the grade to whole percentage points between
  4 and 14. The intake, channel and tank share one source cell. The
  two-metre channel carries the measured grade in parts per thousand
  in its subtype. Its centreline has a thin wet bed. The tank has a
  level water surface above a recessed floor. Restrict the exposed
  slopes beside the lining to a rise of 0.42 m per metre and grade the
  stair to the near draw edge.
* The monthly allowance is the rain in metres times 24 m² times
  0.55–0.80 recovery, divided by 9 m² and capped at 0.85 m. The
  metre-grid lining and interpolated slopes change the wetted area.
  Sample the actual bed and surface for depth. This estimate supplies
  neither a discharge rate nor a measurement of stored volume. The
  unoccupied flow field stays intact. The chart bakes the stage.
  Live rain and gate movement do not change this water level.
* The full-height jamb beside the moving leaf keeps 1.5 m of solid
  bearing. Set two thinner, overlapping blocks into the return. They
  form a 14 cm throat in the plane of the wall. Light can reach the
  vestibule through the opening. The blocks themselves stop a body or
  an 18 cm apple. The same fitted walls serve collision and visibility.
* Leave the loading edge that faces the gate clear. Compare the original
  foundation under the parked load, the runner, the operator and both
  shoulders. A metre of carrying from an open supply bay costs six
  times a metre of sliding in this estimate. The resulting sled moves
  4.50, 5.25 or 6 m, the cask 3, 3.60 or 4.20 m. A transverse berth
  must also leave room to handle the weight against a side wall. Keep
  the full 1.30 m turning radius about the middle of the opening, even
  with both weights parked. The mechanism records point down the
  actual strokes. Positions in Works remain the authority for motion.

* A retaining run is built tall, then worn for 3,200 years to a bearing
  course. That course used only the ground under the run's own centreline.
  The court grades its dry shoulder against a wall by as much as 4.6 m, so
  the fill can end up level with the survivor. The bearing course now also
  clears made ground within 0.31 m of the run's footprint on the half-metre
  mesh, but only inside the court's graded footprint. Natural slopes and the
  other bays' benches keep the earlier rule. On 68 → 69 a long run stood
  226 mm above the fill, under the survey's 310 mm body radius, and the
  closed gate could be walked round. The wall is now 2.93 m higher. The
  focused check in `CheckWaterCourt` fails on the earlier generator and
  passes on this one. Of 7,095 runs on 28 charts, 19 changed.

There is one pressure latch and one physical coffer. A crew can load
the pan together or bring the sled down its runner. The cask and the
feeding animal remain independent ways to raise the inner leaf. The pawl
holds only after a person reaches it. No sightline, instrumented walk or
cue sets the state of a door. Older charts retain their own walls and
strokes.

## Controls for the first build

Run `./lab check world --seed 0 --count 20 --epochs` for the consecutive
survey. Repeat on 7 and 8 with `--stone-art` for the finished bearing,
paving and light. The epoch check measures the actual control axes, room
beside a parked load, dry stance, usable shade, opening width and a clear
ray from standing height. The ordinary passage proof checks the closed
wall and both loaded returns. Keep all these checks out of site selection.

* On these 20 islands, measure depth along the leaf normal and transverse
  distance towards the wider side of the court. There were 11 distinct
  coffer positions in this frame, 16 including the hall axis, six tank and
  intake arrangements and 12 pairs of parked load positions relative to
  the pans. The four bays, leaf position, throat and two rows of seats
  at 18 and 20 m remain fixed. The floor at the coffer ranged from 3.03 m
  below the sill on 7 to 2.91 m above it on 4. All 20 stores kept their
  roofs with at least 3.19 m of clearance over the seat.
* In a private same-island test on 7, put the local 13.99 m tree into
  preoccupation cell 46148 at the chosen coffer. Repeat the works on the
  original ground. The coffer moved 4.47 m. The intake, water level,
  gates and both load berths held. Across 0 through 19, clear an existing
  tree or shrub at one selected cell, otherwise insert a tree already
  present on the island. This moved 17 seats. Separate trials under
  the sled and cask moved 15 and 16 berths. Changing the stand at the
  intake moved 13 tanks, and at the draw point moved 15.
* In a separate geometry study sample dry, clear standing places on a
  25 cm grid between 0.5 and 10.5 m outside the closed leaf. From a
  1.60 m eye, test the water against terrain, fitted walls and the leaf
  plane. Every island admitted a ray, with 18 through 266 of 1,477
  stances per island. Six islands admitted a ray to the lid and none
  to the pawl. Removing the leaf increased the water counts to 392
  through 1,089. Moving gear and foliage can obstruct these rays.
  In the offscreen study a central eye saw no water on 10 where a
  step towards the pier did. On 3 the shutter side gave the clearer
  view. These are sight opportunities and still require review on foot.

Use `./lab check journey --seed 7 --actions --replay --overnight` and
repeat with `--crew 4 --room`. Both trips passed. A private single-seat
run also crossed both ways, passed the second dawn and reproduced 143
checkpoint digests on replay. Its loaded returns saved 28.73 s and
37.33 s. In paired trials over islands 0 through 19 the smallest saving
was 23.93 s on 16. The separate 93 control still saved only 4.73 s.
These measurements use portable contacts. Hardware frame time, sound
and the in-game view have separate acceptance checks.

## A roof lost over time

The communicating water chambers and repeated masonry supports of
[Piscina Mirabilis](https://www.mdpi.com/2571-9408/7/8/208)
informed the gallery. Its dimensions come from this island. The canal
and tank in the ancient survey supply the axis and centre. Only stone
courts within one and a half bays of the tank are candidates. Turn across
the flow first. Keep the arena free for the chains, and leave daylight
in front of the main carving in a blind court.

On mounting a second-edition run, fit two spans per candidate to the actual
12 m wall grid. A wall must be solid from joint to joint. Each ring is
620 mm deep in a 1.30 m thick wall, leaving room for the back of a ring
from the next court. Keep 650 mm of the wall above the spring before
dressing the coping. Each surviving rib clears the highest sampled floor by
at least 4.91 m at the spring. Test the travel and rise of the later
timbers and the sweep of each ladder. The absence of a gallery is legal.
Removing an abutment never creates ground, adds a step or relocates an exit.

The 23 blocks in each ring meet along radial beds. Fracture widens the
recess at the joint. The damp map darkens the haunches, while local bedrock
sets the stone colour. These are surviving overhead ribs. The lost roof
supplies no shelter, dry footing, room tone or barrier for a thrown object.
The wall still supplies all four where appropriate. This is a geometric
fit, with no calculation of mortar strength or progressive failure.

Use `./lab check run` for the paired wall removal, unchanged route,
headroom and deck bearings. `tools/studio/maze7.cams` includes the
cistern approach at walking height. The gallery and other fittings share
the ordinary court budget and the same camera-independent fit.

# Drawing water from a village well

## What a person can reach

A raised headwall surrounds the shaft. The apron outside it supports the
person collecting water. A windlass above the opening lifts a dedicated
bucket, so people can approach from different directions but only one can
draw at a time. See the [WHO technical fact sheet, figures 1 and 2](https://cdn.who.int/media/docs/default-source/wash-documents/water-safety-and-quality/water-safety-planning/sanitary-inspection-packages/2.-dug-well-with-a-windlass_web.pdf#page=7).
These relationships inform a fictional port. We do not model groundwater
quality or certify a water supply.

Walking clearance depends on the body and the load. Expand each obstacle by
the moving body's radius and test the whole segment of travel, including
its endpoints. This follows the [configuration space construction in
Robotic Systems](https://motion.cs.illinois.edu/RoboticSystems/GeometricMotionPlanning.html).
A point on the far side of a solid is no evidence of a clear approach.

## Dimensions and ownership

The existing art at `a3405c2` measures 0.944 m in maximum radius at 0.84 m
above the surveyed ground. Its lip is 0.93 m above ground. The axle extends
1.112 m east and west in the boat frame at 1.789 m height, with a radius
of 0.109 m. Preserve the chart's well centre in metres. The 4 m by 4 m dry
lot is a siting constraint. The 0.315 m loaded shoulder radius leaves room
for a stance on the apron. Measure the reach to a working edge. The shaft
axis remains the surveyed address.

- Contracts owns the dimensions and the relation between a dry stance and
  a usable reach. Art, survey, resident movement, player contacts and
  journey checks consume the same geometry.
- Founding chooses a fresh bank and records the well and actual traffic.
  Reserve the well only after choosing it. Test the approach over terrain,
  including the return under load, and keep other journeys out of stone.
- Life owns the people, their intentions, work in progress, carried kilograms
  and deliveries. Arrival, obstruction, interruption and departure determine
  access to the bucket. Waiting alone cannot transfer water. The surviving
  checkpoint must retain that evidence without a new save layout.

## How the rule works

The source link points to the freshwater bank that supported settlement.
Depth comes from the water table at the **well cell**. `AfterTime.HeadCm`
estimates its elevation in centimetres relative to the terrain datum.
Subtract that elevation in metres from the occupied surface at the axis.
Clamp a flooded result to zero. The same unrounded depth contributes to
siting cost. For new charts the well's existing subtype byte holds the
depth in decimetres, rounded to nearest, plus one. Readings therefore cover
0 to 25.4 m below the ground. The inspector displays metres. Zero in the
byte means an older, unmeasured well. Only the work estimate uses a
nominal 1 m below ground in that case. The recorded dimensions, terrain
and site addresses on an issued chart are left intact.

The first survey prices the bare bank. Once built, the well occupies a
4 m square lot. House foundations, the mill, the market, bridge seats and
the fold must leave its samples alone, including the slopes at the edges
of their earthworks. The bank search runs again with the headwall in place.
The pier, first households, garden and market wear paths to the same dry
working edge. The route search takes a conservative rectangular envelope.
It tests the final connector and each reduced segment against the round
shaft and axle, including 1.3 m of clearance on freight routes. A second
walk checks the grade onto the apron.

The working side is selected from ten directions between the uprights
using relative height and distance from the landing. A worker stands
1.44 m from the axis, within 0.055 m of that point. The handhold is
0.89 m from the axis and 1.18 m high. Check dry support under the loaded
shoulders, line of sight, facing within about 14 degrees and at most
0.82 m of reach from working height. Space at the grip admits one worker.
The 0.30 m handhold has a 0.036 m radius. The approaching worker lifts
both palms clear of the stone before reaching forwards. Others see the
occupant, try a clear flank and wait or give up. There is no reserved turn
for a particular trade. Before setting out, a carrier allows time for
the walk to the well, the whole draw, a loaded walk to the garden or inn
and a walk home. The walk planner measures all three paths when there is
little daylight left. On a walk of at most 18 m a half-metre grid can skip
a narrow ford and find only a distant bridge. If that adds over 7 m with
no crowd present, spend at most 640 nodes on a 0.125 m grid. Retain the
previous route unless the new one fits the short detour budget. Use the
same sweeps and 55 mm wading limit for both walks.

The lift includes the 0.93 m curb. Divide by the circumference of the
0.109 m drum for turns. Model two turns per second on the empty descent,
0.75 s for filling and a return rate of 1.24 turns/s times the person's
tempo divided by (1 + 0.045 per kg of intended load). These rates and the
hand reach are gameplay estimates. Saved work remaining drives the arm
phase through lowering, a pause and raising. A call can interrupt the
motion and a visitor can deny access. The sound of starting work comes
from the grip. Collection and delivery use the existing inventory in kg.
A hemp loop connects the hand roller to the drum. The windlass and cords
are fixed scenery. There is no simulated rope, bucket body, changing
aquifer or separate collision for the small grip.

Sight, sound and body sweeps test the heights of the cap, uprights, axle
and pitched panels. The broad cylinder fills the covered shaft and
slightly overestimates the tapered masonry. Unity uses 24 sides on the
cylinder. The rotated Unity boxes have the same face slopes as the
drawn panels, with a crest 15 mm lower at the cut ends. Registration
accounts for those faces, the 55 mm bevel of the Tideglass and the
rounded ends of a sailor. Testing the inscribed radii with a 0.5 mm
allowance preserves tangent support on reload but can admit about 11 mm
of overlap at a vertex. The portable solver uses flat ends and square
margins around blocks.

If a saved sailor or Tideglass intersects a new fitting, only that well
waits for clearance. Both contact providers install all parts together
once clear. A falling Tideglass can land on the cap at 0.942 m, the axle
or the roof. A resident saved inside the former opening can walk strictly
outwards without approaching the axle. After leaving, ordinary sweeps
prevent re-entry. No extra save field or relocation is needed.

## What would refute the fix

1. In audit F14, seed 0 at revision `1854e89`, the innkeeper's centre came
   within 0.608 m of the shaft at tick 1580. Test the centre, both diameters,
   oblique crossings, a graze at an axle end, a clear bypass, and high and
   low sight lines. Reject even one body or carried load crossing the well.
2. For consecutive seeds 0 through 19 and unseen seeds, record the full day
   to the next dawn with crew idle aboard. Count draws, waits, delays and
   deliveries. Check work at a dry, reachable edge, no simultaneous draw,
   and the carried load on an actual outbound walk. Retain misses and the
   worst observed case. Abandonment must remain possible.
3. Replay from a checkpoint before a collection. Obstruct the approach with
   one body and repeat. Expect a wait, detour or missed visit and no gain
   while blocked. Remove the obstruction and allow recovery. An unchanged
   replay must reproduce the outcome. The freshwater source and distant
   terrain must stay fixed.
4. Mount historical and pinned charts without rewriting their bytes. Verify
   reload, the two landfalls beginning at 7, and the existing owner tests.
   Portable contacts and timings cannot establish Unity Physics, sound,
   appearance or sustained frame rate on a player's machine.

## Measured comparisons

The portable day checks ran through dawn with crew idle aboard. Each
step swept the complete shoulder or basket radius against the 0.944 m
curb and projecting axle. The audit day checks used `48aa3b9` with the
ford correction. A paired run on `5fdd413` confirmed the same deliveries
and missed visits. Pinned charts and extra pairs ran on `5fdd413` and
fresh 0–39 on `1fa9051`, after the pier and ancient road corrections.

| Chart set | Residents | Draws delivered | Water (kg) | Loaded walk (m) | Waits | Missed visits |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| 24 audit charts | 361 | 443/443 | 2,647 | 8,671 | 636 | 48 |
| 38 pinned charts | 444 | 558/558 | 2,879 | 11,682 | 524 | 21 |
| Fresh 0–19 | 273 | 305/305 | 1,755 | 6,694 | 410 | 19 |
| Fresh 20–39 | 304 | 365/365 | 2,168 | 8,303 | 411 | 25 |

- F14 counted residents within 0.815 m of the axis with feet below the
  lip. Across the original 23 occupied villages, 238 entered the stone
  before the fix and zero did over 701,448 ticks after it. On 0 the
  innkeeper at tick 1580 stood 1.453 m from (−192, −377), formerly
  0.608 m. The lip stayed at −3.2335 m. The centre and both diameters
  failed the walk test.
- Holding all other changes fixed at `5fdd413`, 237 of the same 361
  residents entered before the fix and zero did afterwards. Water
  deliveries fell from 496 to 443 and meals from 509 to 498. Misses
  across all errands rose from 15 to 66. All 361 still slept. At the
  busiest well, 16, there were 136 waits and 14 missed visits. In all
  14 cases someone occupied the space within 0.65 m of the stance for
  at least 148 of the preceding 150 ticks. A carrier still has to walk
  away after taking the water.
- On fresh 0–39, 19 was abandoned. All 577 residents worked. The last
  sleeper reached bed 86 ticks after dusk on 33. Loaded walks ranged
  from 4.178 m on 3 to 82.329 m on 8. The longest wait was 303 ticks
  on 17. A nearby call delayed collection by 79 to 98 ticks. Occupying
  the stance for three seconds prevented all collection. After release
  the next load took 134 to 247 ticks. Unchanged replays matched the
  saved bytes.
- Two unseen seeds starting at 16242009621865559258 delivered 38
  loads. Starting at 18446744073709551615 and wrapping to zero delivered
  27. Both pairs passed the archive and day checks.
- On fresh 0 the occupied height was −1.23951 m and the head at cell
  79937 was −219 cm. The result was 0.95049 m below ground, a stored 11,
  an inspector depth of 1.0 m and a lift of 1.93 m. The water source
  remained cell 79232. From the same checkpoint immediately before work,
  lowering just the reading by a metre delayed the same 4 kg load by
  61 ticks. The same test on 1, 3 and 7 added 67, 64 and 63 ticks,
  preserving the worker, place, load, work start and underlying land.
  From dawn instead, earlier visits could change who arrived first on 1.
- On 0 the isolated harvest fork preserved the well and earlier charter.
  Halving rain from 275.4 to 137.7 mm reduced field potential from 19.63
  to 15.67 sacks and wheel power from 24.53 to 17.36 kW. Labour limited
  grain to 64 sacks in both cases. Repeating the whole settlement survey
  with that change took the population from seven occupied homes to none
  and kept three measured trees in place.
- A separate check on 0–79 and the three high IDs above tested all
  83 wells, including a loaded route back to market and landing. Work
  walks for 1,210 homes cleared the fittings. Before the pier correction,
  15 work segments on 2, 8 and 11 crossed a pile. Reserving the piles
  also affected port choice. On 5 the old bank lost its road shoulder
  and on 35 an earlier bank became usable. The later correction to
  ancient doorstep grades moved 34 after a failed shoulder check.
- The homeward walk on an earlier survey of 3 exposed a second failure.
  A late replan took a 79.628 m route to a door under 8 m away. A
  quarter-metre search clipped 57 mm water. The finer route measured
  7.928 m and stayed within 38 mm on 2 cm samples. The measured path
  with 0.315 m loaded clearance changed from 79.810 m to the same 7.928 m.
  Replaying tick 17737 reduced the remaining walk to bed from 82.392 m
  to 10.718 m. The resident slept at 19200 instead of 20116. On mirrored
  test channels a loaded walk fell from 38.518 m to 7.972 m. Flooding
  the ford retained every bend of the original longer walk.
- All 24 two-island archives round-tripped byte for byte. All 48
  recorded wells showed unmeasured depth and kept their spring link.
  The historical base differed from the occupied ground at 15 of those
  addresses, by up to 0.95 m on 22. The inspector preserves the survey
  record. Live fittings use the actual ground. All 38 earlier pinned
  pages also retained their bytes and the nominal 1.93 m lift.
- In 23 earlier saves a resident was already inside the well. Each
  walked out in 19 to 81 ticks. Continuing to dawn with a second reload
  after ten seconds showed no re-entry. All 440 draws arrived and all
  361 residents slept. Six earlier voyages on 0 and 7 resumed with a
  held load, loose load or sailor inside. Each recovered the Tideglass
  and retained the solid after leaving and reloading.
- Eight separate household checkpoints replayed 600 ticks and
  delivered all 20 outstanding loads, including
  68 kg of water over 207.426 m. All 147 resident states reached bed.
  A fresh survey of the same seed failed the old survey identity check.
  Restoring with the checkpoint's own chart succeeded.
- On the audit and pinned charts the offline 60 Hz hand test used 434
  observed workers and their real stances. During a standard draw each
  palm came within 83 mm of the grip axis. Low palms stayed at least
  1.091 m from the shaft axis. Across the same 62 charts, 2,096
  placements per chart tested registration at tangency, 25 mm inside
  and 30 mm outside the curb, axle or roof.
  None delayed installation on a touch or missed the deeper overlap.
  This tests the equations for the physics shapes, with no Unity solver.
- Portable 7 and 8 both banked the Tideglass and crossed again after
  dawn. The action replay matched 34,474 steps. Loaded shortcuts saved
  28.03 and 37.17 seconds. Both the two-seat and four-seat replays
  paid each connected sailor twice.

## Offscreen cost

On a shared Ryzen 9 9955HX Linux host, three paired Life runs on pinned
0 used four simulated seats, 450 warm-up ticks and 9,000 timed ticks
per run. The median p50, p95 and p99 were 0.070, 0.401 and 0.733 ms on
`5fdd413` and 0.084, 0.419 and 0.752 ms with these changes. Neither
allocated managed memory during the timed ticks. Of 27,000 ticks each,
35 before and 34 after exceeded 16.67 ms. The worst measured 35.536 and
35.162 ms respectively. These CPU timings include scheduling stalls and
do not measure rendering or establish sustained frame rate on the M5.

## Reproduction

Run from the project root with the installed catalogue pinned by the
repository.

```sh
./lab check world --epochs --seed 0 --count 20 --day
./lab check world --epochs --seed 20 --count 20 --day
./lab check world --epochs --seed 16242009621865559258 --count 2 --day --archive
./lab check world --epochs --seed 18446744073709551615 --count 2 --day --archive
./lab check life --survey 0 --pairs 10
./lab check life --survey 20 --pairs 10
./lab check life --occupations
./lab check life --sweep
./lab check journey --seed 7 --actions --replay --overnight
./lab check journey --seed 7 --crew 4 --actions --replay --overnight
index="content/islands/$(cat tools/catalogue/islands.sha256)/islands.index"
./lab check foundations --index "$index"
./lab check life --index "$index"
./lab check life --index "$index" --seed 0 --profile
```

# Where a bed meets daylight

## Principles

* [USGS Professional Paper 1693, chapter 1](https://pubs.usgs.gov/pp/pp1693/pp1693.pdf#page=15)
  relates the profile of a coastal cliff to the strength of the exposed
  units, the erosion of their neighbours and the removal of debris at the
  toe. Follow a hard unit along the face. A local maximum of slope alone
  says little about where that unit ends.
* [Colorado Geological Survey, Booth Creek](https://coloradogeologicalsurvey.org/wp-content/uploads/woocommerce_uploads/HAZ-1983-01.pdf#page=10)
  describes peeling along face-parallel joints and loss of support where
  a weaker underlying bed retreats. Use the exposed section to distinguish
  the bearing surface, a projecting cap and a cross-joint. A loose block
  has already left this structure.
* [Introduction to Karst Aquifers, section 3.5](https://books.gw-project.org/introduction-to-karst-aquifers/chapter/conduit-drainage-patterns/)
  distinguishes openings developed along bedding contacts from narrow
  fissures enlarged along joints. Compare the available width and cover,
  stream gradient and slopes of the two banks before cutting the section.

These are method references. The geometry and code are original. No
outside data, imagery, models or code from those publications are shipped.

## Evidence to keep

Use the bare land survey in geographic metres. Read elevation, material,
resistance, gradient, removed cover and upstream area before occupation.
Preserve each source, root, direction and extent in the chart. The fitted
rock must meet the occupied bank and the same section must serve excavation,
sight, support, motion and daylight. Earlier charts keep their original
planes. These structures have no separate clock or changing state.

Change resistance at one source on a fixed survey. Follow the resulting
exposure and the independent heights. Change the cross slope at one
limestone cut. Recheck both sides, the ceiling and the route back out.
Measure profile similarity, gaps, alignment in any direction, maximum
support error, clearance and cost. Inspect the worst case beside a
consecutive run at walking height. A pass on the sampled heights alone
cannot establish that the cliff looks natural.

## From a bare scarp to a standing face

The reference run had four nearly identical basalt projections over
35.7 m on 7. Their centres lay within 6 mm of one line. The same steep
gradient was selecting a local maximum repeatedly, and its saturated
response put each block at almost the same offset from a sounding.

* `RockSites.Expose` compares eight neighbours on the 4 m grid. Weight
  the two sides of the slope by the cube of their alignment with the
  fall. Use the grade change, difference in resistance and metres of
  original rock removed at the toe. Apply the same weighting along the
  strike to trace shear. Compare the two cardinal and two diagonal
  second differences of height. A sharp diagonal edge can have curvature
  **across** the rim without any **along** it. Treating every section
  as a parabola made that error visible on 63.
* A resistant contact, local spur or unsupported shoulder supplies the
  relief. Subtract deposition and soil. Retreat toward the bearing and
  turn along the difference in wear between the ends of the section.
  `Join` braces a moving core against exposed neighbours of the same
  lithology. Its height follows the adjoining rise and available relief.
  Keep the existing tests for dry limestone, transported fragments and
  channel deposits. They record separate causes and can occupy a cell first.
* `JointBlock.MeasureBed` constructs the convex footprint and records the
  farthest joint and highest crest. Each free edge stays inside its 4 m
  square. Across a shared boundary, intersect both blocks' permissible
  spans and shorten the bearing with joint deflection and differential
  retreat. Store the same break points in geographic metres on both
  sides. The buried ends of a quarried neighbour still explain the shape
  of the surviving cut. The shorter of two caps bounds their common edge.
* `JointBlock.Slab` fits the exposed face to the occupied ground after
  rotation. A supporting plane through the crest, sloping shelf and
  bevelled toe meets each neighbouring plane along the edge used by the
  contact mesh. Use double precision for the sidedness of near-coplanar
  points. The bank carries the normal and pigment up to daylight. The
  faces retain separate mineral, weathering and scouring above that line.

The fitted radius stays below 2.18 m from the shifted centre. That leaves
room for a ballast corner inside the smallest 3 m moving terrain window.
Quarry and foundation tests use the projected polygon. Walking and animal
travel index each centre with its recorded span. A moving body sweeps
against the supporting planes. First growth and regrowth must both clear
the projected edge. The clipping planes and the list of neighbours are
fitted once. Neither the mesh nor the player needs a field of random
offsets to place a joint.

## Inside a dry limestone opening

`RockSites.Dissolve` and `Capture` retain the original catchment, head,
sill, approach, roof thickness and drainage competition. The fitted
`Cavern` reads the grade across the lip and again beneath the headwall.
Their difference moves the seam and spring line to opposite sides as the
channel turns. The radius and headroom in the chart bound the available
section. The strength of the cap, square root of catchment in cells
and longitudinal grade control how much remains as a fissure and how
much opens along bedding. These responses and the coefficients above are
procedural approximations, without a calibrated erosion rate or time scale.

Six vertical planes enclose the side cuts and rear corners. Three roof
planes per side intersect two more at the lip. At the shoulders the higher
of two scree planes and the central sill carries a load. The bank can
fall below the sill outside the covered section. A cut lowers that bank
only where the surviving profile intersects it. This prevents a thin
standing fin of earth or a step through empty air at the entrance.

The mesh is split at the same changes of grade used to trim sight
segments. Expand the floor up and roof down by the horizontal load
radius times each plane's gradient. `IslandRelief` uses the local bank
height when testing a body on the daylight edge. Escape recovery uses
the floor below the centre of the Tideglass. The focused recovery
trial holds the other contacts fixed and tests the resting load, then
the numerical escape threshold on both sides of 1.5 m below that floor.

## Falsification and cost

Use `./lab check world --epochs --seed 0 --count 25 --archive`.
Repeat with `--seed 14 --count 1 --coast` for three opposed sections
of limestone. The archive check covers both islands, including a guest
decode and re-encode. A new chart sets `BeddedRock` at survey creation.
Previously issued jointed and earlier charts retain their own fitting
rules. Test those by reading and re-encoding the original bytes as well
as comparing mounted profiles.

* The synthetic diagonal rim yields no separate teeth. Weaken one
  underlying cell and just the measured contact above it stands proud.
  At an occupied site, change rock strength and require a new width at
  the original position and elevation. Check each corner before and
  after rotation, both ends of every surviving seam, every roof facet
  against its support and all isolated four-block rows at arbitrary
  bearings between 11.5 and 48 m.
* At each dry opening change one lateral sounding by 3.6 m. The two
  cross sections must differ with the sill and extent unchanged. Split
  a grid of 0.5 m terrain triangles, measure covered area and check
  floor and roof against the numerical section. Probe the loaded centre
  line, both shoulders, reverse sight, the rear stop and the numerical
  escape threshold.
* In a paired survey of 43 IDs on `955b107`, including 0–24 in order,
  the same 832 rejected candidates and accepted frames survived the
  change. ID 20 had 125 rejections. There were 726 mounted attached
  sections with 313 shared bearings, down from 1,335 isolated projections.
  Their contact mesh used 19,206 triangles in total against 60,593.
  All 1,384 transported shapes matched. Among the original four sources
  on 7 only one still exposed a face. The largest observed roof residual
  was 0.269 mm on 67. A separate set of 18 surveys with the final shoulder
  calculation included 29 dry sections, with 1.870 m minimum swept
  headroom on 14.

The daylight studies use software Mesa at 960 × 600. Hold position and
aim in geographic metres when a different landing rotates the island.
Check the walking positions for a dry 0.315 m footprint, a clear 0.38 m
step and a 1.57 m eye height. Keep the flying views for silhouette
diagnosis. These checks do not measure Metal frame time. The underlying
4 m terrain can still show a row of teeth along a steep diagonal, even
where there are no exposed blocks. On `3e70404` the separate open-country
test on 63 found a fitted bank 1.674 m below the survey at mounted
(355.07, 64.03) m. Keep that control alongside the rock studies.

## Detached blocks at the break in slope

[Repeated releases in the field](https://www.mdpi.com/2076-3263/8/3/88)
show why both the starting position and the relative lengths of a
block's axes matter for runout. [Caviezel et al. (2021)](https://www.nature.com/articles/s41467-021-25794-y)
distinguish lateral spread and distance travelled down the slope.
A thin stone can topple onto its side or keep moving on an edge. These
are method references. No field data or outside assets are included.

The older detached rule measured only the source and toe. Two different
routes could deliver a slab to the same place with the same side up.
At a 1.57 m eye the result on 168 was a row of four nearly identical
sandstone blocks at intervals of 8.86, 9.04 and 9.06 m. On 32 another
four centres lay within 12 mm of a single line over 35.55 m.

Retain the source, steepest connected descent and first candidate
arresting grade. Measure the work against each reach and the losses on
turning. Within that toe compare travel across the change in slope
with the next edge the stone could roll over. A fresh chart stores the
rest point and the exposed span of the remaining clast. Historical
charts already contain their resting profiles and never retrace the fall.

Raise one intermediate bearing while holding the scar, toe and volume
fixed. Check runout at that toe and the independent neighbouring fall.
Challenge a repeat along any bearing. Examine both ends of the row at
walking height. Record every lost source alongside surviving contacts,
traffic and rejection counts. The model approximates impact and rolling
from 4 m soundings. It cannot resolve individual strikes or predict a
real rockfall hazard.

### Resting on an edge

The first paired survey above isolates the bed and cavity work. The
later detached pass changes where a fresh chart places a falling stone
and which face carries it. The wet bars keep their previous transport.

* At the scar, measure the thickness stripped off the central sounding
  and the loss halfway to either neighbour along strike. The centroid of
  the two tapered sections gives the release offset. A thin removed
  layer limits the short axis even when the intact rock is strong.
* Follow up to four downstream edges. Available head is the drop above
  a resisting grade of 0.36. At a bend keep the squared projection of
  the incoming direction onto the outgoing grade. Reduce it again for
  rebound and soft soil. At a flattening toe use the intersecting
  gradients to place the break inside the last reach. Integrate the
  transverse fall separately.
* Estimate rolling contact by projecting the horizontal travel onto
  each bed. A quarter turn advances by one long and one short half
  axis. The final edge tips when the weight passes its bearing. A narrow
  edge also topples on a steep toe. Carry the last bearing, exposed
  height and span into the chart. Constrain the resting footprint to
  the receiving cell. A clast without four dry bearings can slide up
  to a diameter down the same bank. A failed trial leaves no stone.
* Where two slips compete, keep the existing comparison of energy,
  confinement and lateral room. A chip expelled to the side can keep
  the thickness of its parent layer up to its own diameter. Later
  surveying still sees the changed ground, so a road or a tree can move.

Challenge all pairs of centres 11.5 to 48 m apart in plan. Measure how
far the nearest two neighbours lie from the two exact thirds of the
segment. A miss below 0.15 m at both positions identifies a repeated
interval. On 187 unoccupied maps at the previously accepted scales,
including 0–180, the original 5,497 falls produced 12 such rows. The
5,521 new falls produced none. Of the old sources 737 lost their clast
and another 761 sources now leave one. The median common displacement
was 0.836 m. Mean height fell from 0.661 to 0.422 m. The smallest
protrusion measured at the roof vertices increased from 45.5 to 61.5 mm.

On another 96 unseen bare maps at the initial scale, 2,791 falls and
eight rows became 2,838 falls with no row closer than 0.293 m to those
thirds. These are measurements before occupation. The tests cannot
exclude repetition on an unseen island. From some angles on 15 and 35
a series of low plates still follows a straight cliff.

### A short crease can affect the whole cap

Two chips and a rim can fall almost exactly on one 3D line. Rounding
that line to world metres sometimes makes a thin, steep plane. The
lowest plane bounds a loaded crossing, so a sliver can cut away support
at a distant corner. Check newly fitted bedded falls for a reversed
edge or a point within 0.05 mm of the chord between its neighbours.
Rebuild a reversed horizon with the signed volume test. Remove the
middle chip only when its actual plane misses some corner by more
than 0.2 mm. Keep the crest, every bearing and all earlier jointed
and pre-jointed rules.

Rotate two plate sizes across a transverse grade in the runout test.
At each roof triangle check orientation and every height within
0.5 mm. In a separate study of 360,448 placements at eleven distances,
the earlier method reversed faces twice and exceeded 0.5 mm four
other times. Rechecking after the correction left no reversal and
a largest measured error of 0.187 mm. Include 164 in the archive check.
On its affected stone the residual fell from 0.288 to 0.021 mm. The
horizontal envelope of a 0.315 m load changed by up to 3.1 mm. The
footprint, crest and 39,936 sampled steps at ground height agreed.

### A standing stone can turn back one root

A tree can keep a broad root fan even when the trunk stands next to a
cliff. On 32 a slab travelled 1.35 m across its receiving cell. The new
position intersected a type 10 tree in the previous cell. A root only
42 mm above the bank entered 144 mm into the visible face. Both ends
of a buttress can have sound earth beneath them while the middle meets
upright rock.

The canopy fit checks each fan within reach of mounted stone. Sweep
from the foot to the bend and from the bend to the toe. The carried
radius narrows along each length, ending at a point on a solid rib.
Using the full bend radius all the way to the toe needlessly removed
one arm on 21 and one on 168. Rise and change in radius, both in
metres, affect clearance at each roof plane. A stilt tests the
underside of each leg, including its hanging spur. A blocked leg
stops growing without moving the trunk or breaking an unaffected arm.
The full planned fan still reserves space around the tree.

Run `./lab check world --epochs --canopy --seed 32 --archive` to check
the mounted bark independently. Sample all exposed rib triangles beside
stone. A buried skirt can meet earth below grade. A sample more than
10 mm above grade cannot enter a face rising at least 50 mm from the
bank by more than 1 mm. Reverse a rising sweep through a loose crest,
then raise the entire sweep clear while keeping its width fixed.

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

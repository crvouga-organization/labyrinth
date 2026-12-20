# Rock, bank and water at walking height

Start with the geographic survey. Each 4 m sample records bed and water
level in centimetres, grade as rise per thousand, the dominant rock,
soil thickness and the downstream cell. The two velocity components are
in steps of 0.025 m/s. Wind, salt, light, moisture and resistance are
fractions of 255. A point moves into the landing frame with the survey
origin. A current or fracture bearing rotates without that translation.
Keep the same geographic root and its 64 m owner across the move.

## What a visitor should see

* Ridges, a volcanic vent, ravines, valley floors and headlands inherit
  the surveyed profile. Thin soil reveals rock. Jointed cooled lava and
  layered sediment split differently. [The National Park Service account
  of columnar jointing](https://www.nps.gov/subjects/volcanoes/columnar-jointing.htm)
  explains why a cooling front can give basalt a pronounced grain.
  A basalt sample alone is insufficient evidence of a colonnade.
* An exposed break in the bank supplies angular fragments below it.
  [Yosemite rockfalls](https://www.nps.gov/yose/learn/nature/rockfall.htm)
  illustrate how the parent cliff and the accumulation at its foot
  belong together. Only a recorded outcrop or boulder and its source
  can authorize a discrete block. Poor fertility by itself explains none.
* [Coastal erosion](https://www.nps.gov/articles/coastal-processes-erosion.htm)
  depends on both breaking waves and the material they attack.
  [Sediment transport and deposition](https://www.nps.gov/articles/coastal-processes-sediment-transport-and-deposition.htm)
  require a supply and a place for it to settle. Reserve pale dry sand,
  the dark wash line and shell deposits for a surveyed beach. Let
  exposed banks keep their rock, darkening below the reach of spray.
* [River channel classification](https://research.fs.usda.gov/download/treesearch/63526.pdf#page=20)
  relates bed material and turbulence to slope and confinement. Use
  downstream velocity and the fall of the water surface to carry the
  glint and break up a rapid. A pond or lake has no downstream streaks
  across its open surface. Its ripples can follow wind. A saturated,
  poorly drained margin can retain fine wet soil outside the open water.
  [Wetland types](https://www.epa.gov/wetlands/classification-and-types-wetlands)
  distinguish this support from the vegetation that grows on it.

## Fit and responsibility

The authority owns the bed, the water, the source and dimensions of
each site, and every traversable opening. Art measures the final terrain
triangles after grading. A foot needs a supporting face at that location.
Check the footprint as well as the centre and reject conflicts with
routes, fixtures, buildings and occupied roots. The surface under a reed
must use the actual water diagonal and the ground triangle at the same
point. Wave motion is a small optical displacement around the mean stage.
Retain the older survey fit on charts without these layers.

Use the final occupied surface at every vertex. A channel or flooded
depression requests the full support of its rotated four-metre survey
triangle on the finer two-metre grid. Waterworks, blocks and the cavern
lip request half-metre beds. A shared edge keeps every sample on both sides, including
the fan that meets a coarser cell downstream. Record water triangles
before trimming the bed to a jamb or a pier. Structural cuts in stone
can end at the wall, but a wet edge always needs its opposite. Both
a plant and the displayed sheet use that triangle's interpolated mean
stage. Distant open water retains the eight-cell fans.

A rotated channel can pass between all four corners of a terrain patch.
The grid of the old town can place a metre-wide strip beside the
lantern while its other axis crosses 32 m of hillside. A straight
join from the endpoints to one central vertex formed a false shelf
in open country. On charts with measured joints, keep the same four
metres as the survey in broad cells. Resolve an edge that misses by
180 mm or a diagonal that misses by 145 mm at its midpoint. On the internal edges
of an already subdivided two-metre strip the threshold is 38 mm.

On a narrow strip, measure each long side every two metres, including
the shallows between two deep endpoints. Recursively retain the largest
height discrepancy over 110 mm. This adapts
[Douglas and Peucker's line simplification](https://doi.org/10.3138/FM57-6770-U75U-7727)
to vertical error measured at the same horizontal distance. Both faces
of a seam read those measurements in increasing coordinate order.
Retain one row of edge cuts and the last vertical profile during
preparation. Each neighbouring patch can reuse the measured cuts
when its starting vertex matches. Connect both sides of a strip
in order of increasing station. A shared water edge
must follow every retained station. A vertex on the original surface
is never moved, and the player keeps the occupied survey as authority.

Even four submerged corners cannot rule out a dry spur in the
middle of a patch. Where all four depths exceed three metres, pass any
emerged station from the geographic survey through the same contact
fit used by the rivers. Its occupied elevation must still reach the
sea. This retains an islet or folded headland without extending the
high-resolution ground bed to the horizon.

A patch can also bridge the ground beneath a den, even if both ends of
the trail have support. During preparation, `Soundings` measures each
inland gauge, each flowing reach in sixteen intervals, each tree root
and each occupied surface route in both directions. The reach includes
its actual downstream receiver, even when that lies in the sea. The
route supplies positions. Only the occupied survey supplies heights.
Every added corner resamples that survey, preserving the original
chart and the consequences of subsequent earthworks.

Split a patch where the measured height differs from its plane by
more than 15 mm on land, 8 mm on water or 0.45 mm at a fixed station.
These are refinement thresholds. They do not bound interpolation error
between samples. To preserve [a common edge on both adjacent faces](https://www.cg.informatik.uni-siegen.de/sites/www.cg.informatik.uni-siegen.de/files/data/Publications/2008/schmiade08terrain.pdf#page=31),
both inspect all routes crossing that edge. A station moves by at most
0.7 mm horizontally on a binary grid. A new point on an edge must lie
exactly on its segment at mesh precision. Leave room to split again
where another crossing would otherwise span two slopes. Prepare the
cuts once, before stone, timber and foliage take their bearings. The
player does no work per frame to refine this surface.

The same four attachment bytes used by a dry vertex carry velocity X
and Z, wind fetch and agitation on a water vertex. X and Z retain
0.025 m/s steps after turning to the boat frame. Flowing water carries
the existing ripple pair downstream, overlapping two 1.6 second intervals
so that each can restart at zero weight. This follows the two-phase
advection in [Alex Vlachos's SIGGRAPH 2010 presentation](https://advances.realtimerendering.com/s2010/Vlachos-Waterflow%28SIGGRAPH%202010%20Advanced%20RealTime%20Rendering%20Course%29.pdf#page=39).
Agitation follows speed and the square root of the fall to the receiver.
It approximates whitewater, with no new simulation of turbulence.
Lakes retain wind ripples. Inland fetch limits heave to 5 mm and a
raised stage beyond 3 cm further shelters an occupied pool.

The two water palettes each determine red from green. A surveyed corner
uses the redundant red byte for signed bed depth at 1/64 m per step,
clamped from −2 to 127/64 m. Interpolating through zero keeps a thin
sediment wash against the actual bank. The original water and movement
levels remain full precision. Flow, drop and depth require no additional
textures, vertex storage or wave samples. Charts predating these layers
retain their original water colour bytes and wind motion.

A bank inherits the occupied water stage at each retained earth
vertex. On charts with measured joints the mesh keeps one byte per
corner until upload. Visibility sections retain the same byte. Earth
has no wind response, so the shader can read it in the existing wind
slot. A reading of 128 is at the water. Every step corresponds to
1/64 m below it, saturating near two metres in either direction.
The pigment, elevation, normal and packed vertex size stay fixed.

[Rendering of Wet Materials](https://graphics.stanford.edu/~henrik/papers/egwr99/egwr99.pdf)
informed the combination of darker earth and smoother reflections.
Reduce dry grain and roughness nearest the surface and keep a broken
deposit line 106 mm above it, disturbed by local substrate variation.
The effect tails off at 335 mm plus the variation. It reuses the current
soil sample. These distances describe a finish at the occupied stage.
There is no independent simulation of capillary rise or shifting silt.

Each outcrop or boulder keeps the lithology of its parent at
`site.Source`, including after fall or transport. [Jointed rock](outcrops.md)
uses one set of support planes for sight, footsteps and the visible block.
`Atlas.Exposed(i)` excludes stone removed by a recorded quarry. Older
charts retain the eight-sided profile, its shoulders and buried ring.

For a jointed block, fit the occupied bed at its centre, corners and
each crossing of a four-metre survey facet along a skirt. A bend can
change the diagonal. Check both directions. A contact can fall only a
few millimetres from a crease. Round both ends of each joint and every
intercept along it on a 1/2048 m lattice, keeping horizontal movement
below 0.35 mm. Retain the original 1/1024 m lattice on ordinary routes,
streams and earlier charts. Each supporting ground
vertex receives a small shade from the exposed joint above its tangent
plane. [Bunnell’s treatment of ambient occlusion](https://developer.nvidia.com/gpugems/gpugems2/part-ii-shading-lighting-and-shadows/chapter-14-dynamic-ambient-occlusion-and)
informs the use of orientation and distance. This approximation reduces
the static ground tint by at most 44%. It fades over 15 to 26 cm of
clearance depending on rock height. At adjacent blocks use only the
stronger shade. Daylight, rain and lanterns still light this ground.

A moving reach can break against a protruding crest. Measure the
waterline along each joint from crest to shoulder. Keep a second
sample 135 mm beyond it and join the samples around the block so
interpolation stops at this ring. At the crest and the
contact require water over the bed, current above 0.08 m/s and a
crest higher than the water. Weight the upstream side more strongly.
Reach full strength at 0.70 m/s and 120 mm emergence, fading out at
74 mm clearance from the block. These thresholds control appearance
only. The shader reuses the moving ripples to break up the foam.
Water pigment blue starts at 69. Reserve 0 through 63 for these
measurements, recovering blue from green only there. Preserve the
signed sounding, fetch, velocity and agitation. This optical response
does not deflect the current or change swimming.

[Solution caves](https://www.nps.gov/subjects/caves/solution-caves.htm)
require a soluble formation and a water path. A survey flag can describe
those conditions. A walkable mouth needs a surveyed lip, clear throat,
floor, roof and side spans shared by movement, sight and the render cut.
One bed elevation cannot represent both a roof and the floor under it.
`Cavern` takes the geographic lower lip, outward direction, half-span,
clear height and distance to the supporting roof cell. Its open approach
blends the bank into a level floor. `Cavern.Cut` clips an upward triangle
once per plane, returning positions, barycentric weights and face type to
either a contact mesh or an art batch. It retains the bank above an intact
roof, exposes the floor where the rock runs out, and closes both flanks and
the rear along the actual intersection. A ceiling must overlie a floor of
the same projected area. The orientation check compares twelve rotations
near the survey boundary. The fitted fixture casts rays into the mouth,
back toward daylight, up, down and against both shoulders.

Each shoulder meets its measured span at a different depth. A folded
roof follows two inclined crowns and four flank planes. The outward
bearing relative to a common geographic strike controls their offset.
This is a section model for solution weathering. The survey does not
record individual fracture planes. A moving body's radius offsets each
plane conservatively and counts while its leading edge crosses the lip.
Rock bands divide the lining along its pitch with no change to clearance.
Weather stains on the intact bank depend on distance to the cut, seepage
height and daylight at the mouth. Neither effect adds a second skin.

## Falsifiable comparisons

The workshop raises two crosswise ridges and a single offshore
station. Confirm both grades, the emergent shoal and an unchanged
quay. On each new chart the coast check probes every dry geographic
station and its east, north and northeast half-steps against the
finished ground. Exclude measured cave openings and any position that
ends underwater. Report peak rise and drop. Reject a missing face or
a mismatch as large as standing eye height (1.6 m). The half-step test
looks for severe holes away from occupied routes. It cannot bound
every intermediate position. The tighter contact checks below remain
independent.

Hold the geography, water stage and road fixed. Turn the surveyed current
and check that its packed direction rotates with the chart, the rapid
responds to water drop, and the fitted bank stays put. Compare still
water with a channel and vary wind exposure independently. Hold elevation
fixed and change only the exposed lithology. Its colour and fracture
should follow the change while a distant terrace remains identical.
Remove a parent site and check that no detached copy survives. Cross a
shared chunk edge and both triangles of a wet cell. Measure the actual
support error, all rejected contacts and the cost of fitting an ordinary
island. Review from the launch and on foot in daylight, rain and darkness.
The controls and their camera positions belong only in offline checks.


Reproduce the measured bank survey with
`./lab check world --epochs --seed 0 --count 20 --coast`. The optional
check fits the bare bank, water and exposed rock on each island after
occupation. It rejects reversed faces, a wet edge without a neighbour,
an omitted block and more than 1 mm of stage or depth error at a wet
canal, cistern or flood root. Check every signed sounding within 8 mm
of the clamped depth and each drift vector within 18 mm/s of the
occupied surface. At each jointed skirt require a buried heel, no
more than 10 mm of support error at its corners and less than 50 mm
along the edge. Check every coded break against the occupied stage,
current and exposed roof. At quarter intervals on each edge a break
with at least one eighth of full intensity must stay within 200 mm of a
joint. An independent vertical projection checks wet reaches
with at least 30 mm of occupied depth. Require the stage to remain
above the bed and both heights to agree within 50 mm. Test the same
limit on dry foot height and on escape from the water column at every
surface waypoint and four samples per leg, including the return.
Flight and perch supports belong to the wildlife checks. The workshop
fixture adds a narrow stream through a rotated survey, checks the trough
at twice the fitting frequency, and verifies that a separate pool and
detached boulder stay fixed. The reported time covers the offline fit.
It omits gameplay, foliage, uploading and rendering.

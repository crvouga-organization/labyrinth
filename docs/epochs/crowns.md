# A crown belongs to its tree

## Field observations and references

The M5 forest flight at 12 and 18 seconds shows the same problem from
two sides. A few bright flat sprays appear to float beside the wood.
The lower branch stops at one pointed elbow. At 24 seconds the root
flare looks like thin spikes. From the deck a repeated outline survives
after the tips disappear. These are observations of the existing player.

* [Iowa State on tree anatomy](https://naturalresources.extension.iastate.edu/forestry/tree_biology/101.html)
  and [Thomas on the shape of trees](https://www.cambridge.org/core/books/abs/trees/shape-of-trees/9E82A51807BEB96A3AD5EAF3CFD5EFAB)
  describe the effect of apical dominance. Keep the spire and side
  whorls on a fir. Let a mature oak invest in several spreading limbs.
* [Palubicki and colleagues](https://www.algorithmicbotany.org/papers/selforg.sig2009.html)
  use competition for space and light in branch development. Fit a bounded
  approximation here. Shorten the shaded and windward side of the existing
  tree. Preserve holes between the tips where a low branch cannot thrive.
* [Broschat on palms](https://ask.ifas.ufl.edu/publication/ep473)
  describes a single bud, leaf bases and the difference between pinnate
  and palmate leaves. Fold the fronds from that bud. Carry mangroves
  on [prop roots](https://floridakeys.noaa.gov/plants/mangroves.html)
  through their surveyed tidal bed.
* [Chadwick's tree studies](https://ericchadwick.com/img/tree_shading_examples.html)
  use bent normals and vertex colour to suggest the volume and shade of
  foliage. [GPU Gems on wind](https://developer.nvidia.com/gpugems/gpugems3/part-i-geometry/chapter-6-gpu-generated-procedural-wind-animations-trees)
  separates the response of woody and flexible growth. Keep the existing
  gust and pin the base of each flexible shoot to its supporting wood.

All geometry and leaf masks are original Labyrinth work. These sources
inform the method. The proportions below are design estimates for the
fictional species in the [field guide](species.md).

## Inputs, owner and checks

[Succession](plants.md) supplies the species, root, support height, tip
height and spread in metres, plus a geographic direction toward open
sky. The ratio of tree height to species height is a vigour proxy. Age
in years is unknown. The 4 m land cells store wind exposure, moisture
and sun as fractions in bytes. The surrounding regrowth canopy records
intercepted light before town clearing. Fold that history into the
silhouette at load time. Fit a tree only where the installed chart and
[PlantCut](../../Assets/Labyrinth/Art/PlantCut.cs) agree.

The measured ground triangle supports the root. [PlantSupport.Perch](../../Assets/Labyrinth/Contracts/PlantSupport.cs)
owns the surface of the primary limb at 66% of tree height. Keep the same
bark for approaching animals and climbing plants, including a nest or
hollow while unoccupied. The survey owns collision and food. Wildlife
owns movement. Rendering consumes the fitted wood, leaf normals, tints
and gust weights. A 64 m tile owns the tree at its geographic root.
Keep trunks and crowns in the same two shadow batches at all distances.
Leave small details in the existing [understorey](undergrowth.md) batches.

## From the roots to the last leaves

[StandForms](../../Assets/Labyrinth/Art/StandForms.cs) fits a tapered
trunk to three polygon rings. Its lower end is buried under the bearing
triangle, including extra depth across the grade. The middle ring bends
with slope, species and weather. A rigid branch reaches the measured
perch. At an occupied fork retain the broad upper bearing, level
underside and fractured end of the existing support.

[Root flares](../../Assets/Labyrinth/Art/RootFlares.cs) use measured
ground again under the rib and toe. Keep the road margin clear. Discard
a root crossing a steep drop or missing its ground. A buttress carries
two skirts down from the collar. A prop root arches out over wet ground
and can fork into two feet. The wood and its shadow stay with the tree
through the understorey fade.

[Spreading crowns](../../Assets/Labyrinth/Art/CrownShoots.cs) measure
canopy beyond the drip line in the direction of each branch. A low
spreading limb on an old fig can carry an extra inside shoot. Only the
most open directions can support another fork near the outside. Fir
retains a deep series of whorls. Pine sheds the lowest tiers. The
[palm](../../Assets/Labyrinth/Art/PalmAndPine.cs) grows from one bud
with folded fans or long divided fronds, including the spent lower
bases. Flexible tips shorten about their attachment to keep the rest
corners inside the surveyed radius and height.

[Approach openings](../../Assets/Labyrinth/Art/CanopyFlights.cs) follow
the common first stretch of the real food and water routes. A folded
adult and its nest reserve space even when absent. Sweep the opening
wings over the first beat in intervals of at most 0.24 adult lengths.
Use [WildTrail](../../Assets/Labyrinth/Contracts/WildRange.cs) for the
unfolding fraction, reach in adult lengths and extended radius by
species. Check wood along the whole segment and shorten a flexible
shoot if its swept width would reach a resident. These are conservative
envelopes around the two departure paths on the tree itself. They do
not predict contacts with every leaf farther along a journey.

[Climbers](../../Assets/Labyrinth/Art/TrunkClimbers.cs) follow the actual
polygon faces through each edge and the changing taper at the waist.
The old chord could pass over 10 cm inside the wood even with both ends
touching. Keep the centre of an 18 mm ribbon 7 mm above the nominal
contact to clear the inside lip on a five-sided palm. Keep the old
leaf pitch and the same surveyed feeding sites.

The [district shader](../../Assets/Labyrinth/Rendering/Resources/LabyrinthDistrict.shader)
uses the face of the wood for bark projection. A twig or frond spans
leaves of many orientations. Reduce its shared highlight, taper thin
streaks at grazing angles and approximate the mask area with a rounded
outline once the last mip would replace it with a flat average. Use
the same coverage in the colour, shadow and depth passes. This also
covers twigs and ferns in the understorey. Their distance fade remains
at 55–74 m. The same original mask textures, vertex layout and wind
response are shared by the large and small plants.

## Repeatable checks

Run `./lab check world --epochs --canopy --seed 0 --count 20` in an
export. [Canopy checks](../../tools/checks/World/Canopy.cs) compare
all the installed trees with the singleton and full tile meshes. Change
only incident light on one broadleaf and require different leaves,
identical wood and an identical full tile after replay. Check every
perch, broadleaf twig pin and rest corner. Test each vine against the
planes of the actual emitted bark at seventeen points per span on the
centre and both edges. Reject inverted faces, wide tree batches and
more than 390 triangles on one tree. Average budgets are 284 triangles
and 20,100 bytes of vertex, index and gust data per tree before upload.

Repeat with seeds 32, 33, 45, 102, 111, 18446744073709551615 and an
unseen seed. Compare the busiest tile, the cost to fit, and the same
weather and lens at 1.60 m eye height, from the ship and on the move
beneath an old branch. Offline studies do not establish browser frame
time, the live mix or artistic acceptance.

## Climbing through stone joints

The [Northern Ireland masonry conservation guide](https://www.communities-ni.gov.uk/sites/default/files/publications/doe/dealing-with-vegetation-historic-masonry-monuments.pdf#page=5)
distinguishes a climber's roots from the wall that carries it. Keep that
distinction in the workshop. The original four metre observation owns
establishment, its species, moisture, height and feeding relationships.
An attached plant stays in that root's tile. The way up depends on the
exposed stone, including bevels and fracture planes in neighbouring
observations. The survey grid itself has no breaks in the rock.

A control on chart 7 at observation 40151 had 4.70 m of potential
growth and two 145 mm steps. The next block existed in 40150. Elsewhere
a straight chord from one exposed face to the next went through a raised
lip. For each shoot section, intersect a vertical slice with the fitted
triangles. Keep only the connected run starting at the previous contact.
At each change of plane, turn the stem to follow the stone. Stop at real
openings and keep clear of moving works. This is a local fitting problem
at load time. It must add no wall solids, observed plants, draw layers,
per-frame probes or navigation constraints.

Check a continuous face straddling an observation border and remove
the middle course with the root and upper stones held fixed. A runner
must cross the first and stop before the hole in the second. Check the
centre and both edges against the emitted triangles in the survey run.

## Who can walk underneath

A deer on chart 45 approached a bank and put a foot through the buttress
of a tree outside its range. Keep the stem on its measured site. Give the
[route owner](../../Assets/Labyrinth/Contracts/WildlifeRoutes.cs) the same
species and adult size rule as the bark renderer. Pass distances in
metres above that root. Keep animal width separate from the tree.

[PlantSupport](../../Assets/Labyrinth/Contracts/PlantSupport.cs) owns
the basal radius, nominal fan reach and clearances. The plan of each
[buttress or stilt](../../Assets/Labyrinth/Contracts/RootFan.cs)
has a bend, a toe and sometimes a second toe. Their horizontal positions
and widths in world metres are shared by travel and the fitted bark.
Prevailing wind, slope, moisture, the primary fork and relative maturity
all contribute to that plan. Use the broad radius to skip distant roots.
Measure passages between individual arms where room matters. Allow for
a heel that joins a leaning trunk. A lane, stone or a steep bank can
suppress an entire arm. Routes can conservatively reserve these planned
arms even then. Reserve extra space only when the animal is tall
enough to touch a low bough. A bird passing high above the fork needs
room for the central leader. The clearance for a trunk excludes side
branches in flight and the space occupied by swaying leaves.

To calibrate, intersect the actual bole and flares with horizontal
slices from 25 cm to 1.80 m above the fitted foot. Include the tall
upper stem in a separate measurement. In the first 27 charts the largest
lateral reach up to the fork was 0.372 crown radii or 0.180 tree heights.
The upper leader reached 0.461 crown radii. The low branches on a short
tree could extend to 0.746 crown radii. The lowest whorl on a ground
hugging conifer reached outside its roots just 0.069 tree heights up.
Treat these as observations with margins. Change clearance height on the
same rooted tree, check the fitted vertices and preserve fork position
and tree counts. A swept step also needs the moving body's own radius.

The first shoulder estimate missed 34 of 38,289 stems at 25 cm.
A butt sunk into a steep bank can already lean by the time it emerges.
For a tighter clearance between arms, intersect the wood with the foot
plane and check both ends of each projected edge. Distance to the tree
axis minus a linear allowance is convex on a straight segment, so these
checks cover the interior. Over 36 mounted and 27 fresh charts the
largest excess above 1.24 basal radii plus 0.25 m per metre of height
was 0.159 m. Allow 0.17 m and retain the full bole limit as a cap.

## Leaves under timber

A stem can stop just under a lintel and still put its last leaf
through the board. On chart 17, cell 51405, the longest intersection
with opaque foliage on that spray measured 50.45 mm. Keep the existing
root and every turn of the runner. Fit the full shape of each spray
against nearby stone, wood and metal, even where the texture is clear.
A bud pressed into a horizontal mortar joint can open along the seam.

[WallSprays](../../Assets/Labyrinth/Art/WallSprays.cs) uses repeated
half-space clipping as described by Sutherland and Hodgman in
[Reentrant polygon clipping](https://doi.org/10.1145/360767.360802).
In the local plane the blade grows from a narrow heel at zero to full
width at one. The two free corners can swing independently by up to
111 mm times their encoded flex. Movement at a point halfway up the
blade is bounded by half that amount. Project that growing allowance
onto both axes of the plane and its normal. Clip each triangle to the
resulting six planes. The test is conservative around the moving tip.
Reduce flex first, then turn or shorten a blade that still interferes.
The wind remains live. There are no per-frame contact probes.

Add lateral shoots at existing buds according to species spread,
moisture, available light and the direction back into the parent patch.
Check both triangles of each emitted spray at rest and with the tip
edge displaced towards and away from the supporting wall. Move one
bud's growing tip closer to a test beam. The first change should limit
movement while preserving the leaf, then the leaf itself should turn.

On the 51405 wall, adjacent vines with nearly the same moisture and
light reached their first grip about 0.19 m and 0.98 m above the local
land sample. Approximate the rotation accumulated on that climb with
the same 145 mm internode and phyllotaxis used for the leaves. A group
of adjacent buds can fill a side opening, older sprays trailing below
the younger ones. Vary moisture on a fixed face, then shift the assumed
grade beneath it. The side growth should change while all original
stem vertices remain in place.

## Folding a root into the bank

The broad roots on the bank in chart 45 showed long straight edges
through a walk around the tree. Give a solid buttress three transverse
sections. On the downhill side catch the leaning bole higher up. Let
the measured bend roll the next two crests in opposite directions.
Place the middle section 49 to 67 percent of the way to the bend and
interpolate the two widths. At each section bury both edges 16 to 47 mm
below the lower of the local ground triangle and the section centre.
Where a survey triangle is missing use the width plus 50 mm. End the
taper at one buried point at the measured toe. A mangrove keeps its
arch and second foot where supported.

An early trial carried trunk lean out into the skirts. A spider on
chart 2 brushed through one 7 mm above grade. Anchor the skirt centres
on the shared [RootFan](../../Assets/Labyrinth/Contracts/RootFan.cs)
segments. In a second trial the shoulder on a leaning tree in cell
37907 of chart 0 folded over the heel. Keep the shoulder within 53
percent of the heel radius and 10.5 percent of the reach. Where that
would leave the wood, join the same bole lower down. A root on a steep
ledge can enter the bole underground. Round its shading as its shoulder
emerges.

Check the shoulder against all the facets of the actual bole segment.
Check that every face points up. Check each section against its
measured width and ground, both crests against this arm's rise and the
tip against the planned toe. The footprint, root count, travel rules
and mesh budget remain the same. Each solid buttress still takes ten
vertices and ten triangles.

The six new edge samples need soil height. Keep the first eight
support triangles hit by this tree on the stack. Use the same
signed-area test on a later query and fall back to the measured
cell if it misses. No cache survives into another tree or frame.
The independent check still uses the full ground query.

On 36 mounted charts the middle trial folded 448 faces under leaning
trunks. The final fit left none folded on 150,408 solid buttresses.
The thinnest measured cover over a shoulder was 20.8 mm. On the bank
walk in chart 45, samples along all 24 skirt segments stayed at least
28 mm below grade. The full district remained at 574 batches and
1,475,766 triangles. In a separate alternating Linux check of the 36
charts, the median CPU time to fit all roots rose from 19.32 to
24.99 ms per island. This is offline fitting time. The browser frame
cost still needs a player measurement.

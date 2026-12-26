# From the field gate to the drinking bank

A household has to reach the grain without trampling every drill. A shepherd
has to carry an armful from the meadow into shade, reach the feed and still
leave the flock a way back to fresh water. Stand in that opening at 1.60 m.
The old symptom was an empty patch of turf that stopped a walker five times.

## What makes a working holding

* Put shade on dry footing. Keep the sides open for air and access. Raise
  feed clear of the ground where a muzzle can reach it. See FAO on
  [sheep housing](https://www.fao.org/4/s1250e/s1250e17.htm) and
  [the height and siting of mangers](https://www.fao.org/4/ah651e/AH651E13.htm).
* Follow the load from the weather skin through battens, rafters and tied
  frames down to the individual post feet. Brace the corners clear of heads.
  A projecting eave sheds water outside the beds. Local poles, crop straw and
  cut leaves can all earn a second use here. See FAO on
  [frames and bracing](https://www.fao.org/4/s1250e/S1250E0f.htm) and
  [roof coverings](https://www.fao.org/4/s1250e/S1250E0l.htm).
* Leave a worn approach, a place to turn at the row ends and a margin of
  unworked grass. Keep the farmer within reach of each bank of plants.
  A busy cross path takes ground away from the crop. See
  [Minnesota Extension on bed access and compaction](https://extension.umn.edu/agriculture/specialty-crops/vegetable-farming/reducing-tillage-intensity-in-vegetable-crops)
  and [USDA NRCS on field borders](https://www.nrcs.usda.gov/sites/default/files/2024-10/CroplandConservationPractices.pdf#page=2).
  This is a small hand-worked garden for grain. The dimensions are game
  assumptions. No machinery, measured erosion rate or structural certification
  is implied. All geometry and pigments are original.

## Ownership and units

The [town](town.md) owns the year-five grant, working addresses, grazing
stations and traffic. Read the mounted Farm in landing-frame metres. Follow
Near through Crop to Far for the tillage axis. The direction from the fold
to the water is a separate bearing. A new survey budgets a 22 m strip with
4 m of dry ground on either side and 3 m from the gate to the first drill.
Keep the old coordinates when mounting an earlier chart. A vacant port can
retain the history of a holding without hosting a working flock or crop.

The shared contract owns fitted dimensions. The four post axes are 2.80 m
apart across the fold and 4 m apart along it. Their walking radii are 0.11 m.
The manger axis is 1.24 m to the right of the centre, its radius 0.38 m and
its lip 0.43 m above ground. The opposite side belongs to three resting ewes.
The central strip leads through both ends. Match the farmer's 1.55 m reach
and the sheep's 1.07 m reach and sight over the lip. Keep the established
2.2 m drove to the bank and all six grazing stations usable.

Art fits the mounted landscape once. Read soil, moisture, flood pressure and
traffic at the actual roots, and seat fittings against the drawn triangles.
Keep tree roots, other plants, rock and doors out of the beds. Surface wear
records the journeys already made here. Life owns growth, harvest, the
measured load, bites, thirst, movement and their checkpoint. Static evidence
of husbandry cannot pay out grain, claim a full manger or move a resident.
The voyage and its portable checks consume the same hard contacts. A crop
or grass verge yields underfoot. Keep route probes and cameras in checks.

## What stays on the ground

* [Farmstead](../../Assets/Labyrinth/Contracts/Farmstead.cs) seats four
  posts independently and puts one plate 2.32 m above the highest post
  bed or centre. The ridge runs through both open ends. Two contact sheets
  follow a rise of 0.92 m per metre over each half span. Ties, lashings and
  individual thatch ends are detail within the frame and overhang. The
  martins reserve the air beneath the whole fringe for takeoff. People and
  sheep can see and walk through the gables.
* [FieldMargin](../../Assets/Labyrinth/Contracts/FieldMargin.cs) cuts each
  bank at roads, work walks, grazing sites, tree roots, dressed stone and
  homes. Leave the centre 1.36 m clear. The farmer can sidestep onto the
  yielding ridges. At a quiet gate, tie a woven hurdle open along a dry
  flank. It has its own 2.084 m by 0.126 m contact and stands 0.91 m above
  the high end. If both sides carry traffic, or an old chart lacks measured
  commutes, lift it out. Lay it flat on a clear headland or border, away
  from work and the opening. Where even that fails, leave just the two low
  sockets. Sockets, furrows and the stowed panel are within stepping height
  and carry no standing obstruction.
* The terrain pass keeps half-metre triangles around feet, browsed grass
  and the grant. Loose grass and scatter yield this ground. The field
  follows the actual wetness, fertility, grade, flooding and traffic of the
  strip. Layered charts add salt, soil depth, sun and cultivation. Local
  palm canopy in the renewed woodland changes the bound covering. The tub
  contains old chaff. Straw under the ewes and the clipped feeding stations
  show repeated use. All are static mount-time evidence. Wind uses the
  existing vertex weights. A vacant grant retains worked ground but receives
  no fresh grain, frame, bedding, hurdle or new contacts.
* [The drill](../../Assets/Labyrinth/Art/FarmRows.cs) makes four rows
  on each side of the aisle in the browser and the workshop. The first is
  1.02 m from the centreline. The next three are spaced 0.623 m apart.
  [Root conditions](../../Assets/Labyrinth/Art/GroundFacts.cs) govern both
  the stems and the distant colour on tilled soil. A crossing removes
  the mound. Exhausted soil leaves stubble on a raised bed. The grass
  renderer reserves both banks so a blade of marram cannot stand in for
  a grain head. The current room snapshot carries no standing crop mass.
  An ear in the field cannot tell a joining player how much has been cut.
* The [University of Minnesota guide to spring wheat](https://extension.umn.edu/agriculture/crop-production/small-grains/spring-wheat-growth-and-development-guide)
  informs the cluster of stems from a single crown. Each standing plant
  carries three or four ears as space and fertility permit. The number
  and widths approximate the stand at walking distance. The lower leaves
  lean over the furrow while the weighted tips respond to the wind. In the
  [district shader](../../Assets/Labyrinth/Rendering/Resources/LabyrinthDistrict.shader)
  the second surface byte carries a dye row on this foliage. Only rigid
  finishes use that byte to address the building material scans.
* [FarmContacts](../../Assets/Labyrinth/Simulation/FarmContacts.cs) binds
  the frame and its roof together, the tub separately and a standing hurdle
  separately again. A crew member or Tideglass occupying an old gap defers
  that unit until the bodies clear. The picture and town still show the
  whole holding during this interval. The portable test uses upright swept
  bodies with a square pad at hurdle corners. Unity uses round crew capsules
  and a straight load cylinder. A low tub is a single filled collision
  cylinder even though the staves enclose a visible hollow. A falling load
  bears on the lip and can slide back off it.

## Controls

On the same mounted chart disable only the working holding in the ground
query. The four 1.70 m sweeps through the uprights and the one through the
rack at 0.30 m radius must change. The clear aisle and unrelated trade
counter must agree. Probe geometry independently, including support under
each post, cover over the beds, sight over the rim and contact below it.
Check the gate in both directions and retain any obstruction, missed
delivery and delay through the next dawn and a replay.

[FarmArt](../../tools/checks/World/FarmArt.cs) casts against the fitted
faces, walks the openings both ways with the portable solver, rebinds an
occupied holding and exhausts just the crop soil. Count high moving grain
corners with and without fertility, holding the shelter corners and colour
fixed. Limit the isolated fit to 30,000 triangles and 3 MiB of raw vertex,
index and wind data. Measure the complete district separately to include
retessellation and removed scatter.

Run `./lab check world --epochs --farm-art --day --archive --seed 0 --count 20`
and `./lab check journey --seed 7 --actions --replay --overnight` from an
isolated export. Include the field auditor's 0 and vacant 19, older pages,
unfamiliar islands and the unsigned wrap. Compare the same bearings before
and after, including an occupied field and a vacant control. Keep local
triangle, page and fit costs separate from the four-player M5 Air test.
Only the packaged game can establish motion, the live mix and sustained
60 FPS at the target settings.

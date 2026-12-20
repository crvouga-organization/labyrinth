# From a root to a stand

[Oregon State University's account of basal buds and runners](https://forages.oregonstate.edu/regrowth/how-does-grass-grow/grass-types/bunch-and-sod-forming-grasses)
explains why some grasses rise in tufts and others make a connected turf.
A close group of tillers shares a crown. Shoots along a runner take root
at successive nodes. On the island, use the surviving cover and agreement
between neighbouring samples to decide how far a group can spread.
A tuft at a dry edge still needs a base.

[Barthélémy and Caraglio on plant architecture](https://pmc.ncbi.nlm.nih.gov/articles/PMC2802949/)
describe how the position, age and orientation of a shoot affect its
branching. Give a shrub low forks and unequal leaders. Let the oldest
wood support younger sprays above the soil and shorten the exposed side.
Leave gaps between the tips so the plant has depth as a walker passes.

The [cattail spike](https://plants.ces.ncsu.edu/plants/typha-latifolia/common-name/common-cattail/)
and the [reed panicle](https://plants.ces.ncsu.edu/plants/phragmites-australis/)
illustrate two ways to carry seed above a bank. Build the dense spike
around a continuous stem. Split the open panicle into smaller branches
which meet that stem at different heights. Keep the chaff and the tip
attached when viewed across the water.

[Boulanger, Pattanaik and Bouatouch on rendering grass](https://pubmed.ncbi.nlm.nih.gov/19363956/)
combine geometry and a coarser representation of lit vegetation. Here
the same population must read in the ground colour, the silhouette at
middle distance and the fine shoots close to the eye. Keep the number
of materials and the four existing batches per occupied tile. The masks
and geometry are original work. No external images or code are used.

## What owns the result

The [succession model](plants.md) and [field guide](species.md) own the
species, competition and resources. The [mounted fit](undergrowth.md)
owns the root on the rendered triangle, including the resting water depth.
Use geographic metres for the original 4 m sample and the owner of its
64 m tile. Rotate into the boat frame once. Read cover after clearing and
traffic, moisture, light and wind exposure as fractions of 255. Keep
height, radius and every clearance in metres.

Fit during loading. Preserve the cohort and its donor, field and doorway
exclusions, guardian sweep, pollination head and food values. The live
wind only bends the flexible tips. A cluster of blades represents many
shoots and interpolated colour approximates the shortest leaves and shade.
The model cannot resolve individual roots, seasonal growth or the movement
of a particular animal through the grass.

## From the bank to the hill

* `PlantBeds` mixes short growth into the ground from remaining cover,
  soil thickness, light, moisture and canopy shade. Live grass and herbs
  on deep soil contribute more. Rock, traffic, mulch and gaps in the
  survey still show through. This colour also carries the shortest
  growth beyond the range of detailed leaves.
* `FieldShoots` reads the four adjoining samples, including those in
  other tiles. Both patches find a common rooting pocket on the edge
  from the same geographic position and fertility field. Where cover,
  grade or the neighbours disagree, the runner ends closer to home.
  On fertile ground a second flush turns away from the older blades.
  A fan leans as a unit to keep its blades continuous across its two
  triangles. Sampling the fitted surface at the tips lets the whole
  fan rise over an uphill bank.
* `FieldLeaves` joins the woody forks to their leader. Age, exposure
  and habit change the spread and number of side shoots. The rigid
  stems and the strongest leafy leaders share the existing distant
  batches. Secondary leaves, short tillers and daughter flowers fade
  from 55 to 74 m in the existing near batch, culled at 75 m.
* `FieldFlowers` keeps a real pollen vertex at the shared contact and
  grows the stem towards it. Lower leaves and daughter shoots follow
  local light and the extent of the colony. The open rays, bells and
  funnels use different axes and whorls. A low herb whose bud lacks
  18 mm of headroom above the fitted soil can still carry basal leaves.
  A short unvisited flower covered by a flag must bloom in an open
  joint if there is one. The joint cannot move a visitor's destination.
  A fractured, unwalked rain apron can carry a low herb between its
  opposing bevels. Test the surveyed soil depth and moisture against the
  same species bands, then measure the groove above that soil. Allow up
  to 4 mm of contact fill and a collar 6 mm in radius. Both shoulders
  must rise 6 mm above the middle and leave 2 mm above the seated collar.
  On a sealed or walked slab an unsupported herb must find exposed soil
  in its own survey square. Only an unvisited head can move with it.
  These are fitting allowances. Soil continuity through a weathered joint
  is inferred from the two fitted surfaces and the measured fracture.
  A sealed plate or a single raised edge does not qualify.
* `FieldReeds` chooses the strongest viable bud on the bank from
  neighbouring growth, depth and soil. Check its position after the
  conversion back to the storage frame, with the same 13 cm bed margin
  used to emit the parent. Lily pads and flowers use the resting stage.
* `WindowGarden` uses the box's soil surface, window aspect and the
  household seed mix. A half-metre geographic address separates bays
  on the same wall. Seven flowering stems lean into the light above
  six leafy shoots in the 1.052 m by 0.170 m bed. Leave the back edge
  clear for the fixed casement. The petal rims share the shaded throat.
  Give the two sides of each leaf a common midrib and wind response.

The cutout baker traces each shoot from its foot. For grass and flowers
it adds a faint fringe below the clipping threshold so a narrow stem can
survive filtering. The workshop checks connectivity from the foot through
the 32 px mip. The colour and shadow shaders use the same opacity rule.
A projected area near zero suppresses an edge-on streak. It never chooses
where a plant grows. New masks occupy the existing grass and flower
channels, with the same four bytes per texel. The tiny blades and the
gaps between them eventually merge with distance.

## Openings

`FieldStone` follows the actual seated faces of the worn way and the
mounted soil edges beneath the whole root line. Test a lower sheath
against surviving paving through its wind sweep. A hole in the paving
can still support a shoot. Where the original node is blocked, look for
open soil in the same survey cell. The species depth limits, wall and
lane clearances, work areas, crop footprints and guardian sweeps remain
in force. A fern that requires bark or rock loses its support when its
tree is gone and there is no exposed stone.

Include the surviving top triangles of terraces, conduits and cistern
linings in this same index. The court cutter can leave a gap or a strip
of silt inside the original outline. In `Workshop`, `PavingTop` takes
the ends of a short segment in world XZ, a radius and a signed height
interval in metres. Equal ends describe a disc. One pass through the
overlapping bins returns the highest point of each qualifying face,
taking the maximum across faces. Its clipped footprint must meet the
height interval. The returned top can exceed that interval. Share this
level across the parts resting on one support.

A fallen blade keeps its pitch. Raise it just enough to clear the
highest point relative to its own plane. A fern starts along the face
normal. A cushion can hold an exposed lip beside a worn tread, even
downhill of a buried corner. Check the bed and water level at the lip.
A lily above a submerged lining keeps its pads at the resting stage and
grows from silt on the stone. Level the entire basal ring against the
lining so an oblique stem still meets the silt across its width. Test
the full sideways reach of a shrub or fern only up to the height of the
opposite course. A shoot can fold upright beside the course and still
grow out over it.
When a pool has no open soil, a rush
can still root over the lining if the water above the raised collar is
deep enough for its species. Its shorter basal leaves rise more steeply.
A low flower beside the end of a bridge
needs clearance on both sides of the bend in its stem.

For a tree, test the lower trunk and individual arms of the measured root
fan. This keeps spaces between the arms available to smaller shoots.
For a bridge, use the fitted timber axes and bounds, leaving room for
low shoots beneath. `PlantSupport.SeatFlower` acts after the tree fit
and is shared by the plant projection and the pollinator query. It
looks for a clear shoulder inside the original quadrat when a standing
flower would intersect a beam. It preserves the donor, vigour and feed
value. Flexible parts use a conservative sweep. Overlapping bounding
discs can make this test stricter than the visible leaf edges.

## How to challenge it

Run from a clean archive with the matching baked ingredients.

```sh
./lab verify --contracts
python3 -B tools/assemblies/check.py
./lab ingredients test
./lab check world --epochs --seed 0 --count 20 --meadow
./lab check world --epochs --seed 45 --count 1 --meadow
./lab check world --epochs --seed 18446744073709551615 --count 1 --meadow
```

The portable check changes exposure at a surviving shrub, holds the foot
and a distant bed fixed and compares the two outlines. It checks ground
samples along the pinned roots, wind bounds, a bridge with three heights,
the registered planting strip and measured feeding contacts. Four batches
per tile and fewer than 65,536 vertices per batch are the limits. A box
must fit 512 triangles and 570 vertices. Read the reported peaks as triangles per tile and
vertices per batch. The survey also reports packed plant bytes.

Review the same positions in still light and in motion. Include the
pepper shrub, dry grass and bank at 7, the row of moon trumpets on 13,
the lily pads on 11 and the long reed bank on 1. Compare bare rock,
a worked route and a 50–110 m retreat through the leaf fade. A gap
between bounding boxes measures reach. Check visible cover separately
with projected masked area and a view from the side. Software rendering
can reveal a folded blade or a discontinuity. Frame time still needs
the full Web player on the target machine with wildlife, crew and sound.

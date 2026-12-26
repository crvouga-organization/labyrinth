# The shore light, stores and moorings

## Cause and bounds

A beacon stands where a headland gives a view back along the deep-water
approach. A sailor can walk right up to its stone foot. That foot spreads
the weight of the walls and lantern over the ground and the masonry
narrows toward the top. The [National Park Service account of masonry
light towers](https://npgallery.nps.gov/pdfhost/docs/NRHP/Text/64500819.pdf#page=15)
informs the taper. The surveyed beacon and final bank supply the base
position and height. The existing limewashed tower supplies the dimensions.

The pier has a place for one closed cask near its landward end. The
cooper bends the staves and holds them under hoops. The middle of the
cask therefore needs more room than the head. See the [Fultz House
Museum's account of the cooperage](https://www.fultzhouse.ca/brochures/Cooper.pdf#page=2).
The outer hoop limits passing clearance. The berth sits inside the edge
of the planking, beside the gangway and clear of the nearest pile. It
represents fixed quay stores. It carries no count of cargo, market stock
or player rewards.

The outside piles carry both stringers. Their heads project above the
deck for the headrope and net. Two timbers continue up to carry lights
inboard of the rail. The loaded way has to stay clear all the way from
the launch to the bank. At the side a shoulder should meet the head,
an eye ray should clear an ordinary pile, and it should meet either
lantern post. A hanging lantern leaves walking room underneath. The
[coastal timber manual](https://assets.publishing.service.gov.uk/media/602bf1788fa8f5038238ea21/_Manual_on_the_use_of_timber_in_coastal_and_river_engineering_technical_report.pdf#page=207)
informs the timber construction. The lengths, collars and offsets
come from the existing wharf and its fitted span.

## Ownership

The port records the two anchors in metres. The contracts library resolves
the fixtures from these anchors at mount. Art uses the same section sizes
and location as the navigation, reach and contact providers. The ground
and player bodies use a conservative round envelope at walking height.
A section above that narrows with the tower. The acoustic estimate tests
the actual height of the ray at the obstruction. A section does not add a
landing surface or a door. Narrow trim, the bung and gallery railings
do not have separate bodies.

Before these fixtures had contacts, a crew could save a carried Tideglass
where a solid now stands. At restore only the overlapping fixture waits.
The authority tests the real bodies before each solve and installs the
fixture once clear. There is no relocation, fallback chart or new save
field. A shoulder-width lane on the pier must stay usable with a load.

## Walks and controls

On island 0 at `1854e89`, a 0.31 m sailor walked due east through the
centre of the light in 96 steps at 1.8 m/s. A second walk crossed the cask
in 44 steps. On 24 charts all 96 tower diameters and all 48 cask walks
passed through the visible solids. Trade counters stopped the same test.
The regression must stop these walks while still permitting passage just
outside each body. Raising the line above the hoop must restore sight.
Moving the landing must move only its own fixture when the lighthouse
and bank stay fixed. The portable drive is a fixture. Unity Physics and
the two-island journey require separate runs.

## Shore contact results

Use `./lab check world --epochs --seed 0 --count 60` and
`./lab check journey --seed 7 --crew 4 --actions --replay --room --overnight`.
The first four approaches to fail were on 4, 8, 15 and 21. In each case
a sailor striding downhill passed the horizontal test at the old height
and lost the top support on the next vertical step. The solver now accepts
the first supporting stone or cask head beneath a descending sole or load.

All 60 passed the contact trials on the `7438358` study. With the mill
drive on `e0acf5a`, repeated the four failures and 0, 7, 19, 45, 85 and 110
through both archive banks. An extra replay placed a saved boot 2 cm below
the cask lid, inside the portable cylinder but outside the rounded capsule.
The sailor walked clear, the hoop took effect, and a dropped load starting
6 mm above the lid stopped on it. Restoring a lower load kept the light
closed during recovery. The two-island trial replayed 33,810 ticks and
135,240 commands. Each of four sailors retained two trophies.

The pier cask uses the widest raised hoop. The tower uses four stepped
foundation sections and six conservative sections above, with inscribed
24-sided cylinders in Unity. A person can stand on a projecting ledge.
The resident grid stops at the broad base and observes the tower through
the shaft sections. It does not model climbing into the lantern room.
These measurements used portable contacts. Engine and browser results
belong to the matching player build.

## Pier edge

At 1.8 m/s the old seed 3 walk passed straight through both standards.
The left timber at (−179.902, −418.641) cut into the head and chest at
tick 30. The same 14 cm inset passed through both posts in both directions
on 1, 3, 19, 45 and 85. The new portable check on each of those islands
stopped the four walks on timber, passed the four matching centre walks,
and passed below the lamps. A high ray strikes the rising timber. A lower
sound can pass below the lantern. Seven earlier saves on 24 replayed
through dawn without changing their load bytes.

Five bays support each stringer. Each pile has a lower sleeve to the bed
and an upper envelope up to the collar, allowing for the lashing. The two
lamp uprights and the glass use their widest ring. The glass has its own
underside and support. Skinny brackets, pegs, loose ropes and nets have no
independent obstruction. One or more posts add a single light screen to
the sound estimate. Their axes, heel depths and heights come from the same
survey as the mesh. Removing a post from an old overlap never removes the
suspended lamp or the deck. The next clear frame restores that post.

The settlement searches reserve the walking sections before the first
houses have addresses. Use the actual landing when the rest of the port
is still unknown. The street and freight grids reserve the pile heads
and cask with shoulder room. Check the unsnapped approach to each stand
and repeat the segment checks after reducing the path. The independent
half-metre search also has to get past the piles.

On 8 the recorded walk of worker 2 cut across a pile between (499, −377)
and (496, −380). The live worker could detour around it. On the corrected
plan all 22 daily walks and both directions on each recorded leg passed.
The pier fixture in `./lab check life` catches a narrower case. A crossing
75 cm down the pier clears the nearest pile at both ends of a 24 cm step
but sweeps 3 mm into its shoulder allowance. It must stop both ways.
The adjacent level landings must stay open and a higher lip must still
require a detour.

## Receiving a cargo from the water

A sheltered landing can also support a warehouse. The offside fish
stage has opposing air bays above a 1.05 m splash sill. Its neighbour
needs a different opening. The taking-in doors and projecting jib draw
on the river warehouses in [Historic England’s Manchester study, page
17](https://historicengland.org.uk/images-books/publications/manchester-warehouse-legacy/manchester-the-warehouse-legacy/#page=17).
Keep both entrances off the loaded way down the pier.

On a new survey, `WorkingShore.Fit` tries both banks of the pier. For
each candidate, `Coast.FreightClear` tests the whole strip from the
warehouse apron to half a boat length beyond the pier toe. It uses the
same tide, hull clearance and terrain intersections as the launch
survey, with 15 cm beside each gunwale. A sampled control on 0 through
39 and the largest unsigned seed found 37 stores before this test.
On 17 a potential loading face had only 27 cm under water. Losing the
store or changing sides must leave the existing berth, stream, wheel
and dry grades in place. The chart already records the chosen side and
whether there is a store. Issued charts keep those values.

The opening and its 89 cm sill, stacked goods, braced lintel and jib
are fitted from `PierHouse` in metres at mount. Their envelopes feed
movement, carry clearance, sight, rain cover and acoustic screening.
The water already calms under the trestle footprint. The deck and
table remain in use by the actual village supply routes. The tackle
is shown belayed. It does not simulate a visiting lighter, lift goods
or create stock. Fine lines and hinge straps share the timber clearances.

Run `./lab check world --epochs --seed 7` and repeat on 17. The controls
reverse the wind, reduce shelter and raise the submerged bed separately.
One early frame showed a truss post right across the clear cargo ray.
The check now tests rendered faces against the load opening as well as
the walk through the store and hearing on either side of the block.

The full strip check at f205373b kept all 41 landing IDs. It allowed
34 stores. Sites 17, 18 and 36 lost the cargo berth, each retaining
its fish stage. On 17 the fishing side switched once the deeper cargo
approach stopped adding value. The clearance now includes the same
under-keel margin as the tender, 1.00 m from still sea to bed.

## The keeper’s way up

The approach sounding, the berth and both ends of the anchored schooner
constrain the headland. The base stays at the height that cleared those
rays. The founding crew cuts a bed out to the 2.18 m foundation radius.
After the shop opens, carrying lamp oil gives the keeper a reason to wear
a narrow path to the west door. This is historical traffic at year 16.
It does not recruit another resident or prescribe a live delivery.

On the first survey of 54 islands, the soft edge of a later house terrace
moved part of the bearing on 29 and 18446744073709551615. One corner sat
63 cm above the store. Restoring the fixed footprint after the last
terrace left all 54 beds seated. The terrain outside the foot still
carries the terrace. An older saved store without a level bearing keeps
its original bank and hatch. A legacy chart without side davits also
retains the old store, even if its ground happens to be flat.

The [Old Point Loma watch room](https://www.nps.gov/places/old-point-loma-lighthouse-watch-room-and-lantern-room.htm)
informed the lookout below the optics. Four turns rise 11.16 m. Each
turn has 18 timber treads on metal seats, and a curved wall rail. The
landing has a guard across the drop. The narrow arched lights pierce
the shaft. Broad watch windows face the actual anchorage. The lens
and outside maintenance gallery stay above the occupied room.

`LightStation` supplies the radial edges and rise to the carpenter,
the support mesh, the walking drive and the footstep mix. The treads
look stepped and bear weight on a continuous ramp through the nosings.
The contact mesh uses two radial bands. The portable solver follows
the analytic pitch at the foot. The upper glass admits daylight but
the closed wall still stops throws and muffles sound. Boots on the
lower pavement strike stone. Sound through the stair, hand reach
and the carried spear use the solid tread wedges. The rail at the
wall and individual iron brackets share the wall contact.

Run `./lab check world --epochs --seed 7` to compare the actual mesh,
headroom, material, occlusion, landing guard and a slow ascent with
restores on each turn. Then use `./lab check journey --seed 7 --light`
and the Edit Mode test `ClimbTheLightAndReturnToTheLanding` for the
complete crossing and climb. At walking speed the first oil stand
caught the boot on the way up, and an unsupported descent left the
stair on tread 70. Moving the stand under a higher tread and following
the pitch both ways gave a maximum vertical change of 7.5 cm per tick
on 7, 8, 29 and the maximum seed in the portable walk. Each walk
includes five checkpoint reloads. The measurements above are portable.

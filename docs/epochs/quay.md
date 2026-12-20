# The shore light and the cask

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

# District placement

Run the offline ingredient checks with the staged StreamingAssets directory
and the trusted index SHA-256. `DistrictChecks.Run(library, observe)` fits
the yard and one surveyed island. The optional observer receives that
island and its completed batches once. It can check a scene assembled
from the same data without building it again.

Run the [workshop staging example](../../ingredients/README.md) first.
In the same shell run `./lab check ingredients "$out/StreamingAssets" "$digest"`.
The complete portable suite also runs this test.

To price the static surfaces before culling, run
`./lab check scene --assets "$out/StreamingAssets" "$digest" --seed 7 --levels`.
The level totals show the cost of drawing every piece at that one level.
The buffer totals count all distinct levels uploaded, including the extra
index range for a mesh with several finishes. They exclude moving parts,
the separately assembled labyrinth and per-frame vegetation. Use a browser
trace for the passes and triangles actually drawn from the ship.

Mount and load the families on one loading worker before sharing them.
Treat the decoded arrays as immutable. Each district owns its scratch
pages, planting sites, surface lookup and colour choices. The ship shares
its baked indices and the launch stays in boat space.

| Survey input | Fitted result | Check |
| --- | --- | --- |
| Landing and deck | Two vessel frames | Compare with `Fleet` and check launch identity |
| Width, course height and waterline | Dressed piers and smaller courses, weathered quarry lifts | Recover cut-stone faces and preserve the working opening |
| Stem, branch tip and moisture | Paired crown tiers and buried root ends | Fit both tiers and test a rise narrower than a terrain cell |
| Ridge and eave positions | Reeds, slate, shakes and clay | Translate the hipped roofs from islands 8 and 15 across the chart and recover one apex with the same triangle order |
| Door, occupation and trade | Windows, shutters, hanging signs and awnings | Clear the entrance and close the shutters at an unoccupied plot |
| Moisture, shelter, rain and wear | Ground fronds, reeds and growth in stone joints | Remove rain, inspect the basal rings and intersect the actual support triangles |
| Surveyed height beside an accepted edge | A corner is refused where it would hang a wall steeper than four to one | Count folded faces on the surveyed ground |
| Shore, grade and water depth | Buried outcrops aligned with the bank | Recover fitted rock and keep the landing clear |
| Height before erosion, remaining bed, resistance and exposure | Broken ledges, gravel colour, ridge shelter | Change rock resistance on one slope and wind exposure in one grove |

The yard checks the indexed triangles after compaction. Four independent
corners recover a part's affine frame. Every source corner must land within
1 mm with matching material and a normal dot product of at least 0.9999.
Terrain, water, quay, wheel and launch retain identical vertex and index
bytes. The yard budget is 400,000 triangles and 24 MiB for packed vertices,
indices, coverage masks and wind weights.

### Serving rooms

Run `./lab check world --epochs --seed 7` for the survey, load, swept
approaches, blocked doors, fitted furniture and sound at the jamb.
An inn needs 10 by 8 m for a public room. A shop needs 9 by 7 m.
Earlier narrow lots retain the original single workbench. The lease
specifies the work, floor height, door and bed. The [room plan](../../../Assets/Labyrinth/Contracts/Workroom.cs)
puts the counter across the aisle from the bed. A guest and a server
stand 1.68 m apart. The resident, kin and loaded visitor use the same
footprints as the fitted furniture. Changing just the lease to a domestic
use removes the public fittings while the window, bed and door stay fixed.
The village owns the people and stock. Table settings and the patterned
wool hanging show the local staple, without counting inventory.

Where there is room, put a closed [iron stove](../../../Assets/Labyrinth/Contracts/CookingRange.cs)
on the end of the dresser farthest from the roof ties and window
openings. Keep one place setting per person and both shelves of stock.
The 486 mm stove and shortened dresser still fill one footprint. The
154 mm flue collar rises from that solid. Shorten the merchant’s wall
rack to leave 216 mm beside the hot plate. On island 7 the original
shelf reached 33 mm into the pipe. Polish the boards between the two
working positions. Sight, physical contact and spear clearance follow
the pipe axis. Seat the flashing against the lower
of the roof and hip planes, including thatch depth. Mirror the bed
and check the pipe at eye height and above the ridge. Lease the same
space for grain storage and both must disappear while the opening
and shelf footprint remain. The narrow rooms keep the water jug.
The [Hopewell stove castings](https://www.nps.gov/hofu/learn/historyculture/cast-iron-stove-production.htm)
informed the raised iron panels. The pot and rain hood are fixed
details. A closed range emits no invented light, heat or smoke.

The [service bay](../../../Assets/Labyrinth/Contracts/ServiceBay.cs)
takes the actual doorstep, inside turn, caller's aisle, staff turn and
counter from the same room. Reserve 350 mm on each side of the
specialist. Keep the household walk to bed, the working keeper's route
and the miller's spout clear. Test the loaded walk on both sides of the
counter in both directions. At 1.56 m above the boards there must be a
clear view from the inside turn and caller to the specialist. At 0.60 m
the counter must stop the same caller's reach. Any narrower charter
without room to serve keeps its earlier fittings.

The publican's partner stands 970 mm beyond the keeper, at the other
end of the counter from the tap. The [builder's board](../../../Assets/Labyrinth/Art/HouseStores.cs)
holds a coiled climbing line, a cold firepot and a loose snare. The
eleven-rung ladder and the planks on the ledge match the
[second shelf](../../../Assets/Labyrinth/Contracts/Run/RunPlan.IslandPages.cs).
These are workshop samples. The live plan owns offers and prices. Changing
the expedition can change the steel for sale without refitting the house.

On island 7 the old beam balance passed the contact test yet obscured
the seller's eyes. Test the actual mesh as well. Keep every triangle
bound out of a 310 mm wide strip 1.36 to 1.76 m above the boards,
from caller to seller. On 11, 17, 21 and 25 the first loaded rope rack
took the room over 3,600 triangles. Lay the coils flush on their supports
and omit their hidden backs. Keep the free-hanging outdoor coil closed
on both sides. Check both empty and full shelves in
`./lab check world --epochs --seed 11`.

The herb desk sits 710 mm past the inside turn. On island 12, reversing
wind put a bed behind the door leaf and moved that turn 390 mm inward.
The earlier fixed desk blocked a loaded caller. Test the changed wind in
`./lab check world --epochs --seed 12`.

An ironworker needs fuel and a clear workshop. The occupied forester's
source must still yield timber. A recorded family needs 7.10 by 9.15 m
or more, with bench and bed over 6.4 m from the door, a side window
and no cooking range. Fit the first qualifying lease in resident order.
Recheck the loaded routes, sight and standing places before admitting it.
The family keeps its timber work, bed and daylight. The seller, sign,
anvil, shielded rack and chimney belong to the new workshop. Keep mail
and leather on the room side of the stone partition. The matching floor
footprint supplies the sound of a boot landing on the hard paving.

The [National Park Service smithy](https://www.nps.gov/places/blacksmith-shop-interior.htm)
informed the hearth, hood and tools. The flue follows the hood through
the roof. The 166 mm deep rack stands against its forward cheek, 522
to 1,637 mm above the floor. Timber stands in for charcoal supply.
There is no simulated fire or metal heating. A mill with the dry bay
keeps a wet sharpening stone, with sales and repairs there if a separate
lease cannot be fitted. The [Shepherd Wheel workshop](https://sheffieldmuseums.org.uk/visit-us/shepherd-wheel-workshop/)
informed the wet grinding equipment. The local stone has its own hand
crank and stays at rest. River power still drives the grain machinery.

Run `./lab check world --epochs --seed 8 --market` to exhaust the supplying
cell and check that the sale moves, while the bed, road and mill stay put.
`./lab check journey --seed 8 --shops` buys at the working lease, restores
the transaction and leaves through the door. Try 7 for the mill counter
and 12 for an outdoor service.

On 13 the smith and healer share their doors with returning residents.
The release check follows an actual departing customer and compares
against the same customer staying at the counter. An approaching neighbour
who can see the conflict backs out to the approach, waits to one side
and tests both legs before re-entering. Reload on the side step. The
approach, wait and return are bends in the ordinary saved path. Outside
the jambs both feet must clear the street, including nearby buildings.

The approach to the inn on 21 exposed a different conflict. A cellar
rat once followed a customer over twenty metres from its stores into
the taproom. [Animal Diversity Web](https://animaldiversity.org/accounts/Rattus_norvegicus/)
informed the association with water, nest cover and local foraging.
The three striking distances for nest defence and fourth for pursuit
are gameplay choices. Measure them from the saved burrow. A concealed
visitor or one passing beyond the boundary loses the pursuit, even with
a singing relic. A lunge already committed still completes. Rats called
up with the treasure and hunters in the courts keep their own behaviour.
Run `./lab check run` for the isolated intrusion, withdrawal, bite and
mid-chase restore. Repeat `./lab check journey --seed 21 --shops` for
the ordinary straight walk, merchant exchange and exit.

The [cut signs](../../../Assets/Labyrinth/Art/ShopSigns.cs) carry the
partner's cup, the builder's square, the herbalist's mortar or the
ironworker's anvil. Match the device above the door to one panel facing
the caller. Reduce the relief to fit under the eaves. The low roof test
sets the plate at 2.61 m, checks the timber is let into the lintel and
leaves all 2.18 m of the opening clear. It also checks a home without a
fitted bay has no service sign.

The [Ulster County taproom](https://clerk.ulstercountyny.gov/archives/matthewis-persen-house-museum-phase-4-upstairs)
and [Vermont tavern exhibits](https://historicsites.vermont.gov/constitution-house/exhibits)
informed the public table, serving vessels and shared domestic work.
The dimensions, construction and artwork are original approximations.

A vacant chartered plot keeps the centred doorway one metre back from
its lane end. Fit the sill 65 mm above the highest of three soundings
across the entrance, then lay boards 28 mm higher. A vacant house has
closed windows and no bed, worker or trade stock. Keep the door open
for sight, sound and passage. `./lab check world --epochs --seed 4`
walks a body into each empty house and back to the lane. Previously
issued beds and offset doors keep their older passage.

The high inn borrows the side stair and timber gallery arrangement in
[Historic England’s account of the George Inn](https://historicengland.org.uk/listing/the-list/list-entry/1378357).
Here the gallery wraps inside the hall, behind the masonry flue. It takes
2.48 m of rise over a 3.86 m run and needs 2.21 m above the landing.
The fourteen visible steps share one continuous pitch for walking.
Shorten the counter for the stair and move the cupboard onto the rear
wall. Household surplus pays for the third guest pallet. The same bay
in a two-bed house takes a linen chest with its lid 566 mm from the
boards. The ewer and basin stand separately on that lid. Change only
the income and check their space becomes the third pallet while the
first partition and landing stay put. On a walk to the two beds check
for a clear ray over the empty end and blocked rays through both vessels.

The residents keep the beds downstairs. The authority offers voluntary
rest on each upper pallet or within 0.90 m of its foot. It checks the supporting
floor, a clear reach to the linen and the other sleepers, including
absent crewmates. A player keeps their standing contact at the access
point. The sleeping pose uses the actual mat and pillow. Both sides
read the berth from the same confirmed position and life state.

A collector drains the projected trapezoid between the eave and the
ridge. Fit a grooved stone to the lower outlet once the ground mesh is
available. Measure its shoulders on the actual triangles. Turn the cut
downhill, shortening it against a rise or a steep bank. Its rim is bedded
16 mm, its crown stands 29 mm above grade, and a heavier catchment widens
the stone without shifting the discharge. Rain darkens the groove. The
surface below it remains the walking and sound contact. The cut shows
wear from past rain, without simulating moving water.

The full hardware counter pays for a loading shade. Four brackets
support three sewn spans under the same high lights. The exposed edge
projects 1.047 m, the sheltered edge 1.364 m. Sample the loaded passage
under the whole shade before cutting its fall and valance. A short or low
front keeps the smaller brackets. Change only the stores. The rear rack
gains another course of timber and the shade stays put. A grain house
with stores takes a longer ventilator, bedded at the same height and
pitch. A thick reed coat raises its seat. These are static fittings.

The herbalist trains climbing herbs between the door and each shutter.
The sill and actual grade bound the laths. Light, moisture, soil and
stores set the climb. Remove stores on the same frontage and verify that
the growing tips fall, the frame and soil stay fixed and a loaded person
still clears both jambs. A fisher's mending rack hangs over the window
opposite the draining board. Moving the landing reverses both. Prevailing
wind brings the cork line from 334 mm to 191 mm off the wall. The sag
and lower edge fit the measured headroom. A sailmaker with a tall,
wide carrying lane supports a longer yard above the lamp. The same
plan under low eaves keeps the short one. These exterior fittings are
static. Inventory and incoming fish stay with the household.

The joists project 204 mm. Seat the outer frame 112 mm out, over the
joist ends, only where the inn has a real guest floor. The upper rooms
and their six casements share the same spacing. Check the jambs and
the clear light at each front window. Turn the wind through 180 degrees.
The deeper brow and overlapping boards must move to the weather face.
The window centres and the passage must stay put. Hang the porch lamp
beneath the tie only over measured headroom.

The upper window centres rise to 1.345 m above that deck. Fit the
headboard to the number of guest mattresses and run short lined
screens between their pillows. Hang one bundle per traveller on the
rear wall. Shorten the drops where the last partition meets it. Keep an
open end towards the common aisle. A sight ray 710 mm above the gallery
can pass between the uprights. The same ray meets timber when moved
onto a post, down to the foot rail or up to the cap. The chamber and
the taproom share the sound of conversation across this opening. Only the
heavy deck muffles the sound between these two floors.

A shielded lamp sits on the hall side of the middle hanger. The runner
spans the open ends of the actual guest beds and stops short of the
rear walk. A third bed adds 1.13 m of woven rushes. [RoomSound](../../../Assets/Labyrinth/Audio/RoomSound.cs)
matches a confirmed footfall to the sill, boards, steps, bed or runner
at that height. The same footprints fit the visible rushes upstairs
and under the public table. The stone lip and dry boards replace the
ground timbre. Approximate the fraction of an impact reaching the
timber as 0.61 through rushes and 0.38 through bedding. These are
mixing choices. Keep the measured pressure, source and timing intact.
Compare two rendered steps at the same distance and pressure with
`./lab check world --epochs --seed 7`. Check the boards directly
below the runner for unchanged transfer.

Run `./lab check journey --seed 7 --inn` in a populated port. Two sailors
cross on the launch and climb from the taproom in both voyage and hunt.
Request one pallet twice on the same tick, then change just the first
command. Check the confirmed guest prompt, free lodging, the crew’s
clothing on the mat, disconnect, reload, renewed claim and dawn. The
other player can keep watch. An abandoned port has no public bed.

In `world --epochs` a 315 mm shoulder radius has to make both turns
and reach each upper bed in both directions. Lowering only the eaves
removes the stair and restores the lost counter length. Sound crosses
one timber deck between floors. The fitted room retains its 3,600
triangle limit. Check the additional structural frame separately at
1,800 triangles and 3,800 vertices, inside the same district budget.

### Grinding floor

The [wheel train at Cobham Mill](https://www.cobhammill.org.uk/mill-machinery/)
and [Renfrewshire’s mill interpretation](https://www.romhc.org.uk/our-projects/renovation-of-the-old-mill/completion-and-the-interpretation-boards/)
informed the right-angle drive, covered stone and gravity feed. The island
sets the wheel immersion, river speed, wet bank and dry mill floor.
The pit wheel keeps 77 mm below the moving rim, up to a 668 mm radius.
Its hardwood teeth turn on the same shaft, in the same draw batch and
at the same angle as the waterwheel. River spray stops at the end journal.
At a fitted mill the shaft position divides the wall into unequal
drying bays. Fit louvres above a 2.2 m carrying lane. Keep the opaque
dust screens and their blades static. The two knee braces return the
journal to its footing outside the protected 360 mm half-width. Island 7
caught an early brace in this space. Check the whole turning section
again after reversing the wind. The painted wheel over the entrance
shares the interior tooth count. It is a pattern for the millwright.

The output gearing and runner are inside the case. Its wooden feed rises
to the ceiling beneath the loading hoist. The stock and departure ledger
belong to the village. A bag and filling at the hopper are dressing, with
no independent grain balance.

Run `./lab check world --epochs --seed 7` and repeat for abandoned seed 11.
Raising the floor without changing the race reduces the pit wheel and tooth
count. Check the full sweep and measure the screen through the stationary
case. The wheel has at most 700 moving triangles and the casing at most
850 fixed triangles. The mill stays within the district budget.

### Lane and low growth

Observed wear above 0.68 allows setts where the port is still in use.
Each crown sits 11 to 30 mm above its fitted tangent plane. Chipped edges
dip 4 to 25 mm into it. The vacancy control checks that these stones
disappear with the fitted ground held fixed. The fragments
beside cut slopes use the same grade, strength and measured loss that
change the colour of exposed soil. All are surface detail.

Rain and soil moisture allow short plants on the sheltered bank outside
the wall footings. A strip 0.74 to 1.30 m from the walls approximates
splash from the eaves. The wet yard carries more stems there than the same dry yard.
Plant tips at full wind stay clear of doors and the gate, with a
1.53 m margin either side of the road. Check for two distinct sprays on each stool, anchored to the
same fitted root. The workshop paints the grass mask in the second channel
of the leaf tile. Crossing sprays and flexible tips follow the
[GPU Gems grass method](https://developer.nvidia.com/gpugems/gpugems/part-i-natural-effects/chapter-7-rendering-countless-blades-waving-grass).
The existing one-byte ground shelter field takes the greater of the root
and head spans at load time. In the field check a wider head shades its
fringe with the root and adjacent wall held fixed. The ground shader reads
that field once in the fixed survey frame to blend turf and open soil.

### Surviving courtyard floors

The meadow chooses growth on half-metre samples. The cover shader still
places each root away from the sample, sometimes on a surviving flag.
At upload the workshop hands over the actual upper triangles from the
old roads and courts. Sector cuts carry each footprint with its face
even after the browser releases the mesh. The run adds the surviving
steps, boards, sills and broken slabs after fitting them to the ground.
A slab with sunken corners can still stand proud at its centre.

`CourtPaving` packs this union once, using a bit per 62.5 mm square. The
cell centre decides the contact. A joint under one cell wide may support
no roots. Rounding in world coordinates keeps the test independent of the
field's origin when a longer road survives. The blade and tuft shaders
read the bit at the displaced root. Wind can still bend a leaf across a
joint. The island survey, walking surface and roadside growth remain
unchanged.

The courts take their levels from the same occupied ground as a boot.
Fit a flag at its surviving corners, 7 mm in from the joint on stone.
Its high and low points against a faceted slope can fall on either
diagonal. Intersect the edges of both triangles with the metre grading,
the half-metre foundation lines and the older 4 m survey in its own
frame. A seven by seven sample still covers curved foundation verges.
Split a rocking flag or leave a break where even the smallest piece
cannot sit. A drip from an axe bearing takes its height from the same
triangle and stops at the joint.

The district checks compare the packed old courses before and after
sectioning. The court checks in `./lab check run growth` test the actual
cuts and sample breaks in open courts before the older layer is added.
They compare mark heights at triangle centres to within 0.5 mm and
check both drawn corners and an independent grid against the ground.
The six metres of headroom in the king’s hall also apply at the two
banks. A high bank can require recessing a projecting course or widening
the inside of the arch while retaining at least half its bearing.

### Swinging axe

The blade hangs from a split beam running between real columns or
returning to the wall at a crossing. A short timber can raise a low
pier to the bearing. The pivot stays at the recorded height above the
middle of the swing even where one side of the floor rises. The pins
either side of the shaft take their spacing from the throw and the arm.
The grease directly under each journal can darken a dry flag. The blade
never cuts a line across the floor.

The lowest point of the edge turns on the same radius used to test
a blow. Its 0.95 m clearance is relative to the middle of the court
mechanism. An individual stone may stand higher. The court checks
measure every tick on both journeys, the width and radius of the forged
head, both bearings and the braked pose.

### Exposed rock and woodland

An optional `IRockSurvey` reads the existing geographic triangle. Positive
loss in metres means removal before settlement. Resistance and exposure
are fractions. The older charts with only surviving soil use fertility,
cover and slope to estimate stripping and shelter. The presentation fits
an approximate 7.2 m bedding interval dipping in geographic space. It
places broken sections along exposed contours and checks that the rear
and foot sit below the rendered surface at each section and midpoint.
Loose fragments and colour follow the same weathered banks. The contact
height, sound, routes, archived chart and fitted walls stay fixed. These
small features have no separate collision or acoustic screen.

Where the optional survey is present, the stored prevailing wind points
downwind. Resolve its geographic east and north components along
`Frame.North.Right` and `Frame.North` to recover a unit vector in the
boat's frame. No origin offset applies to a direction. Live weather owns
the current breeze in metres per second. The trunk records persistent
exposure and prevailing direction. The fixture reverses the wind on
an exposed stem and its sheltered twin and checks the same root ring
and height in metres.

Neighbouring canopies compete once during fitting. The shorter member of
each overlapping pair bends farther toward open sky. Their combined reach
is capped at 12 m. Windward shoots shorten and the leader bends leeward,
constrained by the distance to stone. This approximates the response to
light described by [Pałubicki and colleagues](https://www.algorithmicbotany.org/papers/selforg.sig2009.html)
and the loss of windward growth described by the [National Park Service](https://www.nps.gov/romo/bora_winds.htm).
The checks cover an unequal pair, a distant control and a wall close
enough to catch the unconstrained branch.

Under each surviving stem, lower wind exposure favours taller shoots.
The test compares the same roots within a centimetre. Check the growth
of individual shrubs because a taller shoot can lose a planting site
when its wind sweep would reach bare rock. The cover and wind buffers
remain attached to their woodland batches. Ground herbs cull separately.

Wind uses one byte per packed vertex on batches with flexible leaves.
An empty channel means stationary. Roots stay at zero. Clearance includes
the shader's 85 mm and 26 mm harmonics at the vertex's maximum response.
The farm check covers the drill and oriented shelter footprint. These are
mesh measurements. Collision, moving contacts and final lighting still
require a player review.

The fitting uses [inverse-transpose normal transformation](https://pbr-book.org/4ed/Geometry_and_Transformations/Applying_Transformations).
[Müller et al.](https://www.peterwonka.net/Publications/pdfs/2006.SG.Mueller.ProceduralModelingOfBuildings.final.pdf)
informed the division of façades into bays. Historic England's
[North Stoke loading bay](https://historicengland.org.uk/images-books/photos/item/MCF01/01/0092)
informed the clear fall of the sack line under its winch. The
[upper timberwork at Little Moreton Hall](https://historicengland.org.uk/listing/the-list/list-entry/1161988)
informed the close framing and contrast around the gallery windows.
The [Harwich shopfront study](https://historicengland.org.uk/content/docs/advice/bcd-2021-awnings-and-canopies/#page=3)
informed the sewn strips of the shade above the hardware counter.
[Dorsey et al.](https://graphics.stanford.edu/papers/flow/) informed the
use of wetting and exposure to place and tint deposits.
[Galin et al.](https://cs.purdue.edu/homes/bbenes/papers/Galin19CGF.pdf#page=9)
informed the separation of terrain relief and local weathering.
The [Bryce Canyon geology report](https://irma.nps.gov/DataStore/DownloadFile/660312#page=29)
illustrates differential weathering of resistant beds and joints.

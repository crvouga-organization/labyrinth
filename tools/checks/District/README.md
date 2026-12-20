# District placement

Run the offline ingredient checks with the staged StreamingAssets directory
and the trusted index SHA-256. `DistrictChecks.Run(library, observe)` fits
the yard and one surveyed island. The optional observer receives that
island and its completed batches once. It can check a scene assembled
from the same data without building it again.

Run the [workshop staging example](../../ingredients/README.md) first.
In the same shell run `./lab check ingredients "$out/StreamingAssets" "$digest"`.
The complete portable suite also runs this test.

Mount and load the families on one loading worker before sharing them.
Treat the decoded arrays as immutable. Each district owns its scratch
pages, planting sites, surface lookup and colour choices. The ship shares
its baked indices and the launch stays in boat space.

| Survey input | Fitted result | Check |
| --- | --- | --- |
| Landing and deck | Two vessel frames | Compare with `Fleet` and check launch identity |
| Width, course height and waterline | Dressed piers and smaller courses, weathered quarry lifts | Recover cut-stone faces and preserve the working opening |
| Stem, branch tip and moisture | Paired crown tiers and buried root ends | Fit both tiers and test a rise narrower than a terrain cell |
| Door, occupation and trade | Windows, shutters, hanging signs and awnings | Clear the offset entrance and close an unoccupied plot |
| Moisture, shelter, rain and wear | Ground fronds, reeds and growth in stone joints | Remove rain, inspect the basal rings and intersect the actual support triangles |
| Shore, grade and water depth | Buried outcrops aligned with the bank | Recover fitted rock and keep the landing clear |
| Height before erosion, remaining bed, resistance and exposure | Broken ledges, gravel colour, ridge shelter | Change rock resistance on one slope and wind exposure in one grove |

The yard checks the indexed triangles after compaction. Four independent
corners recover a part's affine frame. Every source corner must land within
1 mm with matching material and a normal dot product of at least 0.9999.
Terrain, water, quay, wheel and launch retain identical vertex and index
bytes. The yard budget is 400,000 triangles and 24 MiB for packed vertices,
indices, coverage masks and wind weights.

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
informed the division of façades into bays.
[Dorsey et al.](https://graphics.stanford.edu/papers/flow/) informed the
use of wetting and exposure to place and tint deposits.
[Galin et al.](https://cs.purdue.edu/homes/bbenes/papers/Galin19CGF.pdf#page=9)
informed the separation of terrain relief and local weathering.
The [Bryce Canyon geology report](https://irma.nps.gov/DataStore/DownloadFile/660312#page=29)
illustrates differential weathering of resistant beds and joints.

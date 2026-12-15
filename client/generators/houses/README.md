# Fishing town house workshop

The moment to check is the walk back downhill. The streets should be
recognisable from their working elevations and changing roof profiles.
Look under the lowest wall, at a service hatch from the side, then over the
roofs from the uphill return. The island's building grammar and colours
combine original work with fitted exterior parts by Quaternius.

## Source credit and optional reimport

**Quaternius** created the [Medieval Village MegaKit](https://quaternius.com/packs/medievalvillagemegakit.html).
The artist's [Standard edition on OpenGameArt](https://opengameart.org/content/medieval-village-megakit)
and its included `License_Standard.txt` specify [CC0 1.0 Universal](https://creativecommons.org/publicdomain/zero/1.0/).
The SHA-256 of [the free ZIP](https://opengameart.org/sites/default/files/medieval_village_megakitstandard.zip)
is `58c3e1b9713ee85749ade230c36e1195af5d96951435532b4411e993b46387bd`.
[The importer](quaternius/import.py) also pins the license and five OBJ files.
It reads these members directly from the archive. No third-party textures,
engine packages, collision models or source archives are bundled.

The house compiler consumes the small checked-in cuts. Only an author
repeating the extraction needs the ZIP and Python 3.11 or newer. From
the checkout root, run the first command to download once into
`.local/houses/megakit.zip` and compare every byte. Run the second to
regenerate all cuts from that cache. An optional positional path selects
an existing archive. Ordinary builds, bakes and play require no network.

```sh
python3 client/generators/houses/quaternius/import.py --download --check
python3 client/generators/houses/quaternius/import.py
```

| Original model | Local treatment |
|---|---|
| Window_Roof_Wide | Five irregular boards and twin struts span the shop jambs. A batten under the noses carries a cut edge of sailcloth at the fish and sail shops. |
| Roof_Support2 | Five samples of the knee curve form each carved corbel beneath the stall board. |
| Window_Wide_Flat1 | Recessed glazing bars and twelve lights reuse the house's sill and reveals. Wide workroom windows get paired casements. |
| WindowShutters_Wide_Flat_Open | Slats and battens rest close to the wall. Omit a leaf if it would cross the next bay or corner post. |
| Roof_Modular_RoundTiles | The outer section replaces the sharp ridge with a rounded cap over both pitches. |

The three quad files hold one local part tag and four XYZ triplets per
face. The two profiles hold five pairs each, ZY for the knee and XY for
the ridge. All coordinates are signed little-endian 16-bit millimetres.
The workshop remaps them into local bays, assigning the existing material
families and vertex pigments before writing the ordinary house bank.
Interior trim and concealed backs are omitted. The cladding approximates
wear through a common roof repair and runoff position, with a paler crown
and damp lower laps. The palette and wear do not require live weather.

## Sources and rules

- Historic England's [Clovelly fish cellar](https://historicengland.org.uk/listing/the-list/list-entry/1164714)
  records a change of storey against a steep bank. Its [Porthmeor survey](https://historicengland.org.uk/listing/the-list/list-entry/1390857)
  relates fishing work, cooperage, curing rooms and upper net storage. This
  study puts a working opening on the street and a dry, vented loft above.
  On a bank, the uphill end can disappear into the slope while retaining
  masonry remains exposed downhill.
- The [Bassetlaw shopfront history](https://www.bassetlaw.gov.uk/media/5725/spd-shopfronts-signage-approved-1st-july-2014.pdf#page=11)
  and [Building Conservation's shopfront study](https://www.buildingconservation.com/articles/shop/shopfronts.htm)
  informed the paired shutter arrangement. Upper boards shed rain. The
  lower one carries the tray on knee braces, keeping goods in the recess.
- Historic England's [stone slate guidance](https://historicengland.org.uk/images-books/publications/stone-slate-roofing-technical-advice-note/stoneslate/#page=21)
  informed the heavier lower courses and staggered lap. Each pitch gives
  the rafter tails, decking, verges, covering and flashing their positions.
  Slate sizes are exaggerated for legibility. Only the exposed edges get
  full depth. Scale the full pitch, including its verge, as one plane so a
  narrow survey cannot pull the slate through the boarding. The lower shed
  follows the span between tie and plate. A test samples slate centres
  against the transformed deck. This construction study omits structural
  simulation and interiors.
- [Müller and colleagues](https://doi.org/10.1145/1141911.1141931) informed
  the split from mass to bays to joinery. [Dorsey, Pedersen and Hanrahan](https://graphics.stanford.edu/papers/flow/)
  informed the wash under projecting ledges. This is a bounded approximation
  using shading at the sheltered head, runoff at the corner, a localized
  roof patch above the damp course, a pegged repair at a wet post and wear
  at the latch, sill and lower door. There is no particle solver.

## Reproduce and inspect

From the checkout root, use the existing locked Rust toolchain. All of these
commands work without Bevy, a graphics device or a running authority.

```sh
export CARGO_BUILD_JOBS=1 RUST_TEST_THREADS=1
cargo test --locked -p houses -- --nocapture
python3 tools/content.py test houses
python3 tools/content.py bake houses --out .local/house-release
python3 tools/content.py bake houses --out .local/house-release --rebuild
python3 tools/content.py check houses --out .local/house-release
cargo run --locked -p houses
cargo run --locked -p houses -- 404801890966149 375096214037096
```

Open `.local/review/houses/index.html` after either gallery command. It
reads the same quantized face records and applies the shipping fit on a
synthetic slope. The release construction key is the default. Each row
contains two trades, with both styles shown. The first pair compares the
mill bodies. Inspect every pair and include the least convincing one in
review. The depth-buffered CPU images omit the game shader, cast shadows,
fog, motion, inhabitants and audio. They give no Metal frame-time evidence.

The release has twenty shared shells, each with an authored distant mesh.
A construction seed changes detail streams within a bank. A world seed
chooses among already compiled records. The explicit example checks the
envelope. The sweep compares every style across 32 construction seeds,
the release and four additional seeds. It checks winding after quantization,
degenerate triangles, malformed records, size and triangle ceilings. The
fit fixtures vary cardinal approach, lateral offset, grade and dimensions.
One eroded cell at a wall midpoint must lower support without moving the
door. Raising the ground on one return lifts its openings and preserves
the other three elevations. Changing only road wear may change a shop
assignment while preserving its construction variant. The distance check
compares support in 96 directions per shell. It measures envelope changes,
leaving material transitions and interior silhouette changes for visual review.
The fitted survey test decodes both levels on all town pages and two extra
world seeds. It checks face bounds against the 0.36 m approach radius up to
2.03 m above the ground and measures the mill sweep on the actual lots.

The mill regression encloses the existing bucket tips in a 1.94 m radius
square about the 2.23 m axle at `WHEEL`, extending 0.41 m back towards
the mill. It checks both house meshes against this conservative sweep.
The bucket dimensions mirror the rim and moving wheel in the client.
The axle itself enters the bearing. Live water, bearing hardware and
the projecting headrace remain part of the integrated review.

## Contracts

The planner owns `terrain::plots(seed)`, `terrain::door(seed, index)` and
`terrain::wear(seed, point)`. All points are in world metres. Width and
depth in `Fit` are half extents. The axis-aligned Block remains the solid
volume. Its top is the plate height. The approach, 1 m beyond the facade,
fixes its outward normal and the centre of a 1.132 m door. A level sill
sits 65 mm above the higher of the threshold samples. The inner 1.52 m
stays fixed while the adjoining bays take up the remaining width. On a
compound grade the dressed opening is mirrored onto the more accessible
side. The stone backing reaches below every vertex of every ground triangle
touching the perimeter. This conservative bound may bury extra stone.
Whole decorative courses below the grade bound are omitted. The first
1.95 m retains its natural coursing. A deeper cut reveals continuous backing.
Each return can raise low hatch and window sills by up to 1.17 m, reducing
their opening below the fixed tie. Extreme grades can still bury details.

The mill and inn are planner-owned special uses. Remaining trade selections
approximate demand using the clear work span, available loft height, height
above the sea, access to landing and market, and wear beyond the doorstep.
The carry cost adds 2.7 horizontal metres per metre climbed to straight-line
distance. This proxy does not solve routes.

The bank supplies a closed shell. At a resident's assigned address,
[`thresholds`](../../src/thresholds.rs) separates the near door leaf and
panes. The resident's passage drives the hinge and their presence, sleep
and the shared twilight control the hearth glow. The sill, private floor,
mat and pillow use the same [dwelling](../../../wire/src/lanes/home.rs)
as the resident's walk and reclining pose. The plot remains solid for
other travellers. Distant boards cover the opening beyond the near shell.

The [client finish](../../src/hamlet/care.rs) combines the last town census
with the port's subsequent trading years when it uploads both meshes.
An individual lease can lapse in a working port. A whole port can also
lose its tenants after consecutive shortages. A visiting boat alone says
nothing about occupancy. With less upkeep the wood silvers towards the
sun, cloth fades towards flax and damp stains accumulate on shaded lower
courses. These are estimates from the baked repairs, soil moisture,
island humidity and recorded storms. The finish adds no geometry, draws
or per-frame work and leaves fitted openings and mill motion intact.

`MILLh002` has the usual eight-byte header and trailing BLAKE3 digest.
The payload holds each trade in `kit::TRADES` order with both styles,
each with the near and then the distant record.
A little-endian u32 byte count precedes each record. Each face begins with
a control byte, then three or four vertices. A vertex is three signed
little-endian i16 millimetre coordinates followed by three sRGB bytes.
The low nibble is a surface ID and bit 4 denotes a triangle. Bits 5–7
select one fitting frame. Values 0–3 mean whole shell, door-centred,
main pitch and lower shed pitch. Values 4–6 select right, rear
and left returns. Value 7 is reserved. The
reader rejects unknown flags and materials, incomplete or trailing data,
folded or out-of-range faces, empty records, more than 3,200 near or 420
distant triangles per shell, and banks above 2,000,000 bytes. Surface IDs
are plain 0, slate 1, lime 2, masonry 3, long timber 4, end grain 5,
cloth 7 and vertical timber 8.

Code 6 is a house-only tag for fish on counters and curing lines. A working
house restores plain 0 before assigning materials. An empty house omits
those faces, retaining the cords, boards and supports. Older banks have
untagged displays and keep them intact. The display conveys the last
tenancy. Live provisions and sales belong to the trading simulation.

The fixtures, gallery and client share the pure decoder and fit in
`client/geometry/src/house.rs`. The independent compiler writes only the bank.
The release owner rebakes the pack and receipt centrally. Ordinary checks
and launch only read the compiled bank. Each surveyed plot has one near
and one distant shell with a shared range origin.

The compiler checks both styles of each trade for the exact catch count.
The client tests change only final departure on a fixed lot and compare
the surviving vertices at both distances. They also check every installed
tenancy, the two-way door sweep and contact with the mat and pillow.

```sh
cargo test --release --locked -p houses independent_batch
cargo test --release --locked -p client hamlet::
cargo test --release --locked -p client thresholds::
cargo test --release --locked -p client locals::pose::bed::
```

The integrated study still needs the moving axle and watercourse in game,
the inn at the landing, an unobstructed return with cargo, and the native
four-player voyage.
Compare matched daylight, lantern and rear views in motion with the live
mix. Measure sustained optimized Metal frame intervals, missed frames and
stalls on the target M5 MacBook Air. The creative director decides acceptance.

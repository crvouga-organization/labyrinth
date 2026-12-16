# Island conversion study

Run from the repository root. The conversion is a portable .NET tool. It does
not run in the Editor, player or authority. These commands read local input
and never change the installed app, saved voyages or hosted rooms.

```sh
./lab verify --baseline
dotnet run --project migration/Portable -c Release -- legacy --export
dotnet run --project migration/Portable -c Release -- landing
```

The first command includes the frozen survey comparison. The second also
writes and remounts each page under `.local/reference/converted/<index SHA-256>/`.
The third runs the recorded input sequence on a newly encoded and reopened
page. It writes the landing study to `.local/review/landing.json`. Its 552
camera poses start at tick zero. The pose uses the new crew and platform
motion with a four-substep friction estimate on the level supports. It has no
Unity rigid body, capsule sweeps, collision impulses or live sound.

## An isolated room pair

Run `python3 migration/reference/capture.py chart` to reproduce the real,
independently validated 1082 and 1083 chart. Run
`python3 migration/reference/capture.py wrap` to create the upper-bound
chart. The first ID is 18446744073709551615 even though its successor
zero sorts first. Use each printed private directory for `CAPTURE`.

```sh
python3 migration/reference/capture.py survey --room "$CAPTURE/first/island.pack"
dotnet run --project migration/Portable -c Release -- legacy --export --room "$CAPTURE/first/island.pack"
```

The observer mounts a private copy and checks both surveys through the
original room APIs. The importer independently compares the two normalized
pages to those observations, including their land masses, groves, complete
road points, 30 surface samples and six voyage draws. Both commands require
the exact SHA-256 and starting ID from the frozen chart fixture.
For another independently verified revision 1 chart, append
its decimal starting ID and the trusted SHA-256 of the entire original
chart. The digest must come from a trusted receipt bound to a successful
original validation. Computing a fresh hash of an unverified input would
defeat this check. The portable tool does not independently authenticate
BLAKE3 trailers. It validates the complete SHA-256 before decoding any bank,
checks the 24 tags and lengths in order, checks both IDs, then rereads the
original to check for modification. Missing banks or IDs never consult
bundled data. A converted page does not replace the historical chart.

The frozen Linux conversion receipts in
`migration/reference/conversion-v1.json` cover the shipped collection and
both room samples. The explicit conversion checks require byte-for-byte
matches with those destination digests before writing an export. The
receipts are independent of the staging pin. Runtime consumers mount the
precomputed bytes and never rerun platform-dependent trigonometric fits.

## Current archive

The `Labyrinth.Persistence` assembly has no dependencies on the conversion
tool, former bank formats or a generator for these readers. The archive has
one `islands.index` and one `<decimal seed>.island` per ID. All numeric
fields are little endian. Distances are metres, horizontal axes are X and Z,
positive Y is up, velocities in the field are millimetres per second.
Coordinates and heights are binary32. Each file ends with a 32-byte SHA-256
of its preceding bytes. A digest detects damage. Signing and binding the
trusted index to a save or room remain responsibilities of delivery and
persistence.

- `LABIDX02` stores the requested first ID, source revision, source hash and
  2–128 strictly ascending entries. Each entry binds a u64 ID to a positive
  byte count and SHA-256 of its complete page. A pair includes the requested
  ID and its wrapping successor. The ordered collection retains the original
  unbiased draw among all other islands. The 2 MiB bounded index has a
  second table in ID order for the measured wheel drive, farm trailhead,
  six grazing sites, twelve occupied dwellings, seller and counter walk.
  The geometry hash remains independent of these settlement records.
- `LABPR001` bundles the complete two-entry index and both geometry pages
  in requested voyage order. `ArchivePair.Read(bytes, expectedSeed)` checks
  the 64 MiB envelope, both identities and every nested digest before
  returning either occupied page. `--export --room` writes `room.chart`
  alongside the index and pages. The two independently verified pairs use
  9,442,937 and 9,401,722 bytes including their index and envelope.
- `LABISL01` stores the u64 ID, source revision, source hash, geographic
  frame, port, capped lists of plots, walls, stems and road points, followed
  by the works, farm, starting climate and field. A page is capped at 12 MiB.
  The schema tag and the provenance revision have separate meanings.
- The field stores two separate 577 × 577 elevation layers on two-metre
  centres, potential soil coverage, stage and velocity at wet stations,
  the measured pond extent, the half-metre town, court and yard, and at most
  8,192 pressure and width segments for permanent wear. The sampler uses
  the southwest to northeast diagonal for contact and display. Pond
  corrections belong to the coarse vertices before interpolation. Detailed
  ground takes precedence over coarse heights inside each patch. The
  footway index is rebuilt from the recorded segments once at load.

Mount the verified index through `IslandIndex.Read(indexBytes)`, select the
exact ID, check its size before reading and call `index.Mount(pageBytes, id)`.
`index.Next(previous, run)` uses the recorded catalogue order.
`IslandArchive.Read(pageBytes, id)` reads geometry alone without the index,
settlement details or proof of membership. `IslandArchive.Write` requires an
`IArchivedSurvey` with an immutable field. An arbitrary generated island cannot
stand in for missing historical data.

## Coverage and limitations

The portable verifier compares every reloaded page with independent Rust
observations. It compares all 12,651,302 undisturbed height vertices, all
occupied two-metre heights outside the works, the complete town and district
geometry represented by the fixture, road points, and every grove stem by
SHA-256. The settlement digest covers all 456 assigned homes, measured
crossings and beds, the farmer's trailhead, grazing points, seller walks
and signed wheel drive. The verifier also checks rotation and both paddle
phases at three times, starting climate, supplier, stock and prices.
Fifteen points per island include the wheel, bridge, pond, farm tread,
inland road, court and cistern. Each surface channel must agree to 0.0001
in its own units. The court uses trigonometric functions at import time and
the yard samples the straight ramp on the half-metre mesh. These fine
heights are checked by tolerance. Mounted pages require no trigonometric
terrain synthesis. Re-encoding must first produce the exact same page bytes.

The scope is the stable facts in `IIsland` and `ISettlement`. The room
source retains all 24 original banks. Thirteen banks supply this projection.
It does not carry the full town history, lane and farm routing tables, all
seasonal records, land-use masks, catchment channels, individual wickets
and bay topology, resource regrowth, secondary path labels, detailed
mechanism or decoration records. Grove IDs retain the original growth and
tile identity. They cannot be used to look up islands. The separate live
authority state, account payouts and checkpoint conversion are outside this
format. This evidence cannot establish complete migration or release parity.

## Retiring the remaining source data

These are Linux x64 byte counts for all 34 pinned input files. The size
probe verified each published SHA-256, applied Brotli quality 5 with
window 22 to each complete file in memory, recorded lengths and discarded
the compressed bytes. This is a storage estimate for the source material.
It does not estimate final meshes, textures, audio or player installation
size. The staging tool accepts current-format pages only.

| Inventory | Raw bytes | Probe bytes | Durable representation |
|---|---:|---:|---|
| Thirteen projected spatial banks | 165,004,203 | 38,638,410 | Expand the island field and site records where facts remain missing |
| Eleven outstanding spatial banks | 93,909,068 | 43,555,434 | Add typed, versioned records by stable island and site identity |
| Ten reusable banks | 45,997,425 | 22,532,301 | Bake reusable models and materials once per content release |
| All inputs | 304,910,696 | 104,726,145 | Retain historical originals in immutable backup storage |

The normalized projection itself is 29,765,827 compressed bytes and a
43,140-byte index. It omits facts and cannot be compared as a lossless
replacement for the first row. The largest present page is 4,726,666
bytes expanded. The 1082 and 1083 pair uses 9,440,681 bytes plus its
index and the upper-bound pair uses 9,399,290 bytes plus its index.
These are two measured pairs. Test actual maximum pair sizes
against the 64 MiB room limit after each schema change.

| Source responsibilities | Missing work before retirement |
|---|---|
| worlds, inlet, basin, haven, biome | Preserve the current ordered catalogue, geographic frame and both elevations. Add watershed channels, original habitat masks, pond saturation, full monthly seasons and census. |
| town, commerce, husbandry, tracks | Carry the full town census, seller boat, transaction history, field goals, headings, labelled secondary paths and their link identities. |
| valley, grove | Bind bay topology and individual wicket clearances. Validate every grown crown from the recorded stem identity and its reusable visual recipe. |
| millrace, lanes | Retain the measured drive and occupied approaches. Extend coverage to all resident navigation fields and compare visible and audible contact in the player. |
| reserve, regrowth | Retain measured connected area and resource sites. Check those against the corresponding simulation and presentation owners. |
| daylight, bedding, climbers, cropland, estuary, harbor, meadow, mill, winch | Keep site-dependent lighting, plantings, water, construction and mechanism placement tied to the same occupied survey. Compare contact, motion and appearance in a running player. |
| ashlar, bower, cumulus, flagship, glazes, houses, leafage, people, pigments, skerries | Preserve licensed originals and attribution separately. Bake reusable assets under a shared release identity and bind the references from each page. |

Use the index and per-page digest for immutable geographic data. The signed
release must also bind reusable content. A changed authority chart needs
its own sealed pair, carrying the requested ID, schema and generation.
Keep those bytes with the room and checkpoints. Transfer only the verified
missing parts and mount the same bytes after restart. The current collection
can remain in Git as separate compressed page blobs. If content later moves
to an authenticated object store, the clean build must still receive a
complete verified offline snapshot. A missing object must stop publication
without changing the previous release. Never package an opaque old payload
as a purportedly converted asset.

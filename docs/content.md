# Building and fitting an island

Two kinds of data reach the player. A build supplies the same verified island
collection and reusable art to every target. Starting a new seeded expedition
asks its authority to survey a pair of landfalls once. Returning players and
guests use the saved chart bytes. Keep generation out of frames, joins and
save recovery.

## Assemble the shared build input

Run from the project root with Git, Python 3 and the .NET 10 SDK. Commit the
build inputs first. Use a new destination outside the project and keep the
revision fixed during the bake.

```sh
work=$(mktemp -d)
./lab content "$work/content" --rebuild
digest=$(python3 -c 'import json, sys
print(json.load(sys.stdin)["Ingredients"]["ingredients.index"])' < "$work/content/receipt.json")
./lab check ingredients "$work/content/StreamingAssets" "$digest"
```

[The builder](../tools/headless/streaming.py) stages both sets, repeats the
assembly with an independent ingredient cache and compares the records before
renaming the complete directory. A failed comparison or occupied destination
stops publication. Keep `receipt.json` alongside the output. It records the
revision, content inputs, combined identity and file hashes. Compare against
a trusted build receipt before distribution. A digest read from the same
local output checks consistency only.

| Output below `StreamingAssets/` | Input and consumer |
|---|---|
| `Labyrinth/islands.index` and 38 `<seed>.island` pages | [Catalogue staging](../tools/catalogue/README.md) verifies the pinned index and bounded Brotli expansion. [IslandIndex](../Assets/Labyrinth/Persistence/Archive/IslandIndex.cs) binds page membership, geometry, homes, wheel and farm records. Mount through the index. |
| `Ingredients/ingredients.index` and hashed family files | [Workshop recipes](../tools/ingredients/README.md) bake reusable shapes, garments, pigments, surface tiles, timbres, trees and the bodies of the foes, and collect the [scanned materials and leaf pages](../tools/ingredients/Materials/README.md). [IngredientLibrary](../Assets/Labyrinth/Art/Ingredients/IngredientLibrary.cs) checks the index and selected payloads before fitting. |

Run `./lab ingredients test` for recipe and budget checks. The
[district checks](../tools/checks/District/README.md) exercise actual placement
against the survey. Keep caches, galleries and source libraries outside the
player package. Share a single verified set across the server and clients.
Keep the previous signed set available for rollback.

## Survey the requested seed

[Surveyor](../Assets/Labyrinth/World/Surveyor.cs) accepts the full unsigned
64-bit range. It creates the requested island first and its successor second.
The maximum wraps to zero. A generated pair and a shipped page can have the
same decimal ID. Preserve their chart, generator revision and digest with the
room or profile. Never infer which bytes to load from the number alone.

1. Build relief and drainage before occupation. Preserve geographic north
   through the rotation into the boat's frame. Let soil, moisture and exposure
   support mixed habitats, including humid jungle. Reserve connected dry uplands
   for irregular rings and their bypasses before ranking coastal sites.
2. Fit a landing, mill drive, dwellings, supplier, holding, waterworks,
   freight route and woodland. Check doors, grades, loads and water. A failed
   site records its reason. The search examines up to 96 ranked fits at each
   of three scales on the same fault system. Exhaustion fails that seed.
3. Seal both landfalls before admitting a crew. Report creation progress and
   honor cancellation. Refuse a damaged, incompatible or mismatched chart
   while preserving the last usable save. A guest must agree on the exact
   authority bytes before taking a seat.

## Compare the same ground

```sh
./lab world --seed 7 --count 2 --stage coast
./lab world --seed 7 --study --sight
./lab world --seed 7 --mount --sight
```

The first command writes north-up bare surveys. Use `--stage water` for
drainage alone or `--stage reserve` to include uplands before ranking ports.
These stages share the same `<seed>-bare.json` name under `.local/survey/`.
Save each observation before the next run. A single-seed study writes the
first occupied island and a paired chart. Mounting rereads that chart and
checks its bytes. Record any change of scale before comparing the masks.

Compare outlines at equal metres per pixel, then compare the closest pair,
denied sites, occupied footprints, usable joins, actual walking distances
and missed sightlines. Repeat on consecutive and unfamiliar seeds. See the
[causal checks](systemic-audit.md) and [review procedure](review.md).

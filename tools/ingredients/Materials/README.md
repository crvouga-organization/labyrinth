# Scanned materials and leaf pages

Photographed and scanned surfaces for everything a player walks on, touches or
looks at, and the leaves, fronds, blades and flowers that grow there. All
inputs are [CC0 1.0](https://creativecommons.org/publicdomain/zero/1.0/) under
the [ambientCG](https://docs.ambientcg.com/license/) and
[Poly Haven](https://polyhaven.com/license) licences, which permit changes and
redistribution. Credit is voluntary and given here. The archives stay outside
Git and outside the game. [materials.json](materials.json) and
[foliage.json](foliage.json) pin every file by URL, version and SHA-256.

## What is kept

`Coded/` holds 28 materials and `Foliage/` fourteen leaf pages, each a pair of
1024² pictures in one `.surface` file. The colour picture carries sRGB colour
and height, or coverage on a leaf page. The relief picture carries the slope
along U and V, roughness, or the light a leaf lets through, and open sky.
`Contracts/Surfaces.cs` gives the order and the metres of a repeat.
`Contracts/Leaves.cs` gives the cells of the leaf pages and their size in life.

`SurfaceWriter` codes a picture as an integer wavelet pyramid with context
modelled rANS. `Art/Ingredients/SurfaceStream` reads it back from the coarsest
level, so every mip comes from the file and none is made in play. Each level
has its own gain and lift per channel. Averaged normals widen the roughness of
the coarser levels after Neubelt and Pettineo, *Crafting a Next-Gen Material
Pipeline for The Order: 1886* (2013). A leaf page hides the same share of the
background at every level, after Castaño, *Computing Alpha Mipmaps* (2010).
`SurfaceBlocks` then packs BC7 modes 4, 5 and 6 on the player's machine.
Both projections use the same sixteen expanded texels. The chosen
[BC7 mode](https://learn.microsoft.com/en-us/windows/win32/direct3d11/bc7-format-mode-reference)
gives the bit positions in two little-endian words. The workshop compares
the result with the old bit writer's bytes, including the shared endpoint
bits and both index orders. Where BC7 is missing the 512² level is used as it is.

In the browser, `Rendering/Engine/SurfaceWeb.jslib` does the same work in
page workers. When a picture or its encoding changes, compare the C#
digests from `./lab check ingredients ROOT INDEX_SHA256` with
`tools/checks/Presentation/surfaces.txt`. Check every size on both paths
with `SURFACES=all node --test tools/checks/Presentation/surface-web.test.mjs`.
The tests also cover damaged input, cancellation and worker failure.

## Materials

Each scan is brought to one light, saturation and contrast, and broad stains
that would show the repeat are taken out. The values are in the table file.
Metres with a star are art decisions. The others come from the publisher.

| Name | Source | Author | Version | Repeat |
| --- | --- | --- | --- | --- |
| sand | [Ground054](https://ambientcg.com/a/Ground054) | Lennart Demes, ambientCG | 2022-05-15 | 3.5 m |
| ripples | [Ground055S](https://ambientcg.com/a/Ground055S) | Lennart Demes, ambientCG | 2022-10-02 | 1.5 m |
| shingle | [Gravel022](https://ambientcg.com/a/Gravel022) | Lennart Demes, ambientCG | 2021-07-04 | 1.5 m |
| stones | [ganges_river_pebbles](https://polyhaven.com/a/ganges_river_pebbles) | Amal Kumar, Poly Haven | 2023-07-11 | 2.16 m |
| leaves | [dry_decay_leaves](https://polyhaven.com/a/dry_decay_leaves) | Amal Kumar, Poly Haven | 2025-08-14 | 2 m |
| cliff | [Rock030](https://ambientcg.com/a/Rock030) | Lennart Demes, ambientCG | 2020-03-29 | 2.4 m * |
| oak | [Bark001](https://ambientcg.com/a/Bark001) | Lennart Demes, ambientCG | 2018-01-15 | 0.8 m * |
| turf | [Grass004](https://ambientcg.com/a/Grass004) | Lennart Demes, ambientCG | 2021-03-28 | 1.4 m |
| gravel | [river_small_rocks](https://polyhaven.com/a/river_small_rocks) | Rob Tuytel, Rico Cilliers, Poly Haven | 2022-03-31 | 2.9 m |
| mud | [brown_mud_03](https://polyhaven.com/a/brown_mud_03) | Rob Tuytel, Poly Haven | 2018-06-18 | 1.3 m |
| moss | [forest_leaves_02](https://polyhaven.com/a/forest_leaves_02) | Rob Tuytel, Poly Haven | 2021-06-23 | 3 m |
| soil | [brown_mud_dry](https://polyhaven.com/a/brown_mud_dry) | Rob Tuytel, Poly Haven | 2018-07-06 | 1.3 m |
| path | [Ground079S](https://ambientcg.com/a/Ground079S) | Lennart Demes, ambientCG | 2024-08-18 | 1.8 m * |
| hay | [withered_grass](https://polyhaven.com/a/withered_grass) | Charlotte Baglioni, Poly Haven | 2023-09-07 | 2 m |
| strata | [Rock023](https://ambientcg.com/a/Rock023) | Lennart Demes, ambientCG | 2019-09-29 | 2.4 m * |
| mossrock | [Rock063](https://ambientcg.com/a/Rock063) | Lennart Demes, ambientCG | 2026-02-22 | 2 m * |
| granite | [Rock046L](https://ambientcg.com/a/Rock046L) | Lennart Demes, ambientCG | 2021-10-31 | 2 m |
| masonry | [castle_wall_slates](https://polyhaven.com/a/castle_wall_slates) | Rob Tuytel, Poly Haven | 2019-09-19 | 2.5 m |
| cobbles | [mossy_cobblestone](https://polyhaven.com/a/mossy_cobblestone) | Sơn Nguyễn, Poly Haven | 2023-06-24 | 2 m |
| plaster | [PaintedPlaster006](https://ambientcg.com/a/PaintedPlaster006) | Lennart Demes, ambientCG | 2019-09-27 | 2.78 m * |
| planks | [old_planks_02](https://polyhaven.com/a/old_planks_02) | Rob Tuytel, Poly Haven | 2018-11-17 | 2 m |
| paint | [blue_painted_planks](https://polyhaven.com/a/blue_painted_planks) | Rob Tuytel, Poly Haven | 2018-07-20 | 1 m |
| thatch | [ThatchedRoof001A](https://ambientcg.com/a/ThatchedRoof001A) | Lennart Demes, ambientCG | 2023-03-23 | 2 m * |
| shakes | [roof_slates_02](https://polyhaven.com/a/roof_slates_02) | Rob Tuytel, Poly Haven | 2019-07-18 | 3 m |
| pine | [pine_bark](https://polyhaven.com/a/pine_bark) | Dimitrios Savva, Poly Haven | 2023-09-05 | 2 m |
| beech | [chinese_hackberry_bark](https://polyhaven.com/a/chinese_hackberry_bark) | Charlotte Baglioni, Poly Haven | 2025-07-15 | 1.8 m |
| cloth | [hessian_380](https://polyhaven.com/a/hessian_380) | colormass, Rico Cilliers, Poly Haven | 2025-09-05 | 0.3 m * |
| iron | [Rust004](https://ambientcg.com/a/Rust004) | Lennart Demes, ambientCG | 2019-01-30 | 1 m * |

## Leaf pages

`Foliage.cs` cuts single leaves, blades and petals out of the scans and grows
sprays, fronds, tufts and flowers from them at their real size. The same name
always grows the same picture. No scan of a palm or of bracken under these
terms was found. The palm uses long grass blades as leaflets, and the bracken
the twice divided leaves of a jacaranda. The last page, `clipped`, repeats. It is
a square metre of the face of a hedge, with gaps that a shader can look into.

| Source | Author | Version | Use |
| --- | --- | --- | --- |
| [LeafSet002](https://ambientcg.com/a/LeafSet002) | Lennart Demes, ambientCG | 2018-06-26 | hedge, and its clipped face |
| [LeafSet008](https://ambientcg.com/a/LeafSet008) | Lennart Demes, ambientCG | 2018-12-23 | pale fallen leaves |
| [LeafSet009](https://ambientcg.com/a/LeafSet009) | Lennart Demes, ambientCG | 2019-07-24 | alder |
| [LeafSet011](https://ambientcg.com/a/LeafSet011) | Lennart Demes, ambientCG | 2019-10-23 | fallen beech |
| [LeafSet012](https://ambientcg.com/a/LeafSet012) | Lennart Demes, ambientCG | 2019-11-09 | fallen oak |
| [LeafSet016](https://ambientcg.com/a/LeafSet016) | Lennart Demes, ambientCG | 2020-05-10 | oak |
| [LeafSet017](https://ambientcg.com/a/LeafSet017) | Lennart Demes, ambientCG | 2020-05-10 | ivy |
| [LeafSet022](https://ambientcg.com/a/LeafSet022) | Lennart Demes, ambientCG | 2021-06-06 | laurel shrub, holm oak |
| [LeafSet024](https://ambientcg.com/a/LeafSet024) | Lennart Demes, ambientCG | 2021-12-19 | beech |
| [LeafSet030](https://ambientcg.com/a/LeafSet030) | Lennart Demes, ambientCG | 2025-12-09 | red fallen leaves |
| [Foliage001](https://ambientcg.com/a/Foliage001) | Lennart Demes, ambientCG | 2019-01-03 | grass and reed blades, palm leaflets |
| [Foliage002](https://ambientcg.com/a/Foliage002) | Lennart Demes, ambientCG | 2019-07-06 | seed heads and reed plumes |
| [Foliage003](https://ambientcg.com/a/Foliage003) | Lennart Demes, ambientCG | 2019-08-27 | flowering grass |
| [Foliage006](https://ambientcg.com/a/Foliage006) | Lennart Demes, ambientCG | 2020-10-18 | fine meadow blades |
| [PineNeedles001](https://ambientcg.com/a/PineNeedles001) | Lennart Demes, ambientCG | 2019-01-27 | fallen needles |
| [fern_02](https://polyhaven.com/a/fern_02) | Rob Tuytel, Rico Cilliers, Poly Haven | 2022-05-27 | fern |
| [fir_tree_01](https://polyhaven.com/a/fir_tree_01) | Rob Tuytel, Rico Cilliers, Poly Haven | 2023-06-16 | fir |
| [pine_tree_01](https://polyhaven.com/a/pine_tree_01) | Rob Tuytel, Rico Cilliers, Poly Haven | 2023-06-23 | pine |
| [jacaranda_tree](https://polyhaven.com/a/jacaranda_tree) | Rob Tuytel, Rico Cilliers, Poly Haven | 2022-10-12 | pinnae of the bracken |
| [grass_medium_02](https://polyhaven.com/a/grass_medium_02) | Rico Cilliers, Poly Haven | 2024-02-06 | straw and dune grass |
| [dandelion_01](https://polyhaven.com/a/dandelion_01) | Rob Tuytel, Rico Cilliers, Poly Haven | 2022-08-03 | dandelion, daisy leaves |
| [celandine_01](https://polyhaven.com/a/celandine_01) | Rob Tuytel, Rico Cilliers, Poly Haven | 2022-10-07 | celandine |
| [periwinkle_plant](https://polyhaven.com/a/periwinkle_plant) | Amal Kumar, Poly Haven | 2025-08-06 | periwinkle |
| [nettle_plant](https://polyhaven.com/a/nettle_plant) | Rob Tuytel, Rico Cilliers, Poly Haven | 2022-09-28 | nettle |
| [shrub_sorrel_01](https://polyhaven.com/a/shrub_sorrel_01) | Rico Cilliers, Poly Haven | 2022-04-08 | sorrel, thrift heads |
| [weed_plant_02](https://polyhaven.com/a/weed_plant_02) | Rob Tuytel, Rico Cilliers, Poly Haven | 2022-09-23 | dock |
| [pachira_aquatica_01](https://polyhaven.com/a/pachira_aquatica_01) | Rob Tuytel, Rico Cilliers, Poly Haven | 2022-05-20 | broad shrub |
| [searsia_lucida](https://polyhaven.com/a/searsia_lucida) | James Ray Cock, Jenelle van Heerden, Poly Haven | 2024-10-08 | twigs in the litter |
| [shrub_02](https://polyhaven.com/a/shrub_02) | Rico Cilliers, Poly Haven | 2024-02-06 | willow shrub |
| [flower_heliophila](https://polyhaven.com/a/flower_heliophila) | Jenelle van Heerden, Poly Haven | 2024-10-08 | daisy petals |
| [shrub_01](https://polyhaven.com/a/shrub_01) | Rico Cilliers, Poly Haven | 2024-02-06 | berry shrub |

## Reproduce

The bake needs only the coded files. To make them again, use .NET 10, Python 3
and FFmpeg on Linux x64, from the repository root.

```sh
work="$(mktemp -d)"
cd tools/ingredients/Materials
python3 fetch.py materials.json "$work/materials"
python3 fetch.py foliage.json "$work/leaves"
dotnet run -c Release -- import materials.json "$work/materials" "$work/Coded"
dotnet run -c Release -- pages foliage.json "$work/leaves" "$work/Foliage"
```

`pages` also writes pictures of what comes back out of each file, for review.
`show FOLDER OUTPUT` does the same for coded materials. `sheet Coded Foliage
OUTPUT` draws every material on a ball and on the ground at its real size, dry
and wet under one sun, and the leaf pages against the sky, with an `index.html`.
`outline Foliage ../../../Assets/Labyrinth/Contracts/Leaves.cs` measures the
corners in that table again after a page has changed. `blocks FOLDER OUTPUT NAMES` packs BC7 for an offline renderer.

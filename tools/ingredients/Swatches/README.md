# Material inputs

Created using six assets by [Lennart Demes, ambientCG](https://docs.ambientcg.com/legal/).
The [ambientCG licence](https://docs.ambientcg.com/license/) places these
materials under [CC0 1.0 Universal](https://creativecommons.org/publicdomain/zero/1.0/).
Modification and redistribution, including commercial game use, are permitted.
Credit is voluntary. The source archives stay outside the game and repository.

| Source | Use | Fitted repeat |
| --- | --- | --- |
| [Rock051](https://ambientcg.com/a/Rock051) | Bedding and fractures on masonry and exposed slopes | 2.13 × 1.45 m on masonry and 4.26 × 3.23 m on slopes |
| [Wood049](https://ambientcg.com/a/Wood049) | Timber fibres and a narrow strand texture for hair | 1.54 × 0.75 m on timber |
| [Grass001](https://ambientcg.com/a/Grass001) | Turf | 1.40 m |
| [Ground074](https://ambientcg.com/a/Ground074) | Compacted gravel and short grain on worn hide | 1.80 m on the road |
| [Bark007](https://ambientcg.com/a/Bark007) | Vertical furrows of standing wood | 1.12 × 1.54 m |
| [Rock057](https://ambientcg.com/a/Rock057) | Lichen in damp, weathered joints | 1.82 × 0.91 m |

The road and turf repeats follow the published patch dimensions. The other
scales are art decisions. The 2∶1 rock input is stored in a square tile and
projected back at 2∶1. The loom, weather deck and wind spectrum are local
recipes. The baked linen repeat contains 32 threads and spans 11 cm on clothing.

## Reproduce the inputs

The ordinary bake uses only the checked-in swatches and .NET 10. The optional
[converter](Import.cs) pins each upstream ZIP by SHA-256 before reading any
map. To reproduce, use the .NET 10.0.403 SDK and FFmpeg 8.0.1 on Linux x64.
From the repository root run the following in Bash.

```sh
work="$(mktemp -d)"
for asset in Bark007 Grass001 Ground074 Rock051 Rock057 Wood049; do
  file="${asset}_1K-JPG.zip"
  curl --fail --location --proto '=https' --max-time 60 --max-filesize 16777216 \
    "https://ambientcg.com/get?file=$file" --output "$work/$file" || exit 1
done
dotnet run --file tools/ingredients/Swatches/Import.cs -- "$work" "$work/converted"
for input in tools/ingredients/Swatches/*.swatch; do
  cmp "$input" "$work/converted/${input##*/}" || exit 1
done
```

Only the colour, OpenGL normal, roughness and ambient occlusion JPEGs
enter the importer. The timber has no ambient occlusion map and uses full sky
visibility. The converter decodes one frame per map, area filters to 256²,
flips the rows to UV origin at the bottom, and stores seven byte planes in
Brotli. They contain green, signed red and blue differences from green,
normal X and Y, roughness and ambient visibility. No upstream model, script
or project is opened. Each source is at most 16 MiB and each JPEG at most
4 MiB. Each swatch unpacks to exactly 458,752 bytes. Only the `glazes` recipe
depends on these swatches. Its receipt contains the embedded hashes.

## From survey to light

[Surfaces.cs](../Recipes/Surfaces.cs) squares the colour samples to approximate
linear light, divides by the patch mean, and writes an RGB ratio with neutral
85/255. The fourth channel carries the measured ambient visibility. Rebuild
the normal's positive Z component after filtering and tune its strength and
roughness by material. Change the timber grain in `./lab ingredients test` to
exercise both timber tiles while every other surface stays byte-identical.
The bake checks normal length, average dry colour, contrast, wave slope bias
and wrapping. The portable weathering check verifies all array slots and
the 32-byte corner layout.

The [district shader](../../../Assets/Labyrinth/Rendering/Resources/LabyrinthDistrict.shader)
uses the district's surveyed colour for the local soil, trail wear and
damp joints. It blends in exposed rock as the sampled normal steepens.
The wetness ramp follows rain and immersion. Skin, eyes, hair and clothes
use the actor's joint-space coordinates, so a moving coat keeps its weave.
The key light, ambient sky and atmospheric extinction follow the shared day,
humidity and storm. Material ambient occlusion represents local cavities.
The colour and normal maps have no effect on collision or traversal.

The rough surface highlights and fabric sheen use the GGX, Smith and
Fresnel models described in [Physically Based Rendering in Filament](https://google.github.io/filament/main/filament.html).
Skin uses a wider diffuse lobe for red light. The wave split between
geometric swell and shorter slope trains follows [Mark Finch's water model](https://developer.nvidia.com/gpugems/gpugems/part-i-natural-effects/chapter-1-effective-water-simulation-physical-models).
The sea reflects the sky and moving clouds. Its shoal fraction comes from
the green channel of the depth-tinted water mesh, so foam approximates the
bank and does not track individual object contacts. The periodic bank and
fine erosion layers draw on the [SIGGRAPH 2015 cloudscape course](https://advances.realtimerendering.com/s2015/).
This sky approximates cloud thickness with a neighbouring light sample on
one advected deck. It performs no volumetric ray marching.

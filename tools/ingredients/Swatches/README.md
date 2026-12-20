# Material inputs

Created using eight assets by [Lennart Demes, ambientCG](https://docs.ambientcg.com/legal/).
The [ambientCG licence](https://docs.ambientcg.com/license/) places these
materials under [CC0 1.0 Universal](https://creativecommons.org/publicdomain/zero/1.0/).
Modification and redistribution, including commercial game use, are permitted.
Credit is voluntary. The source archives stay outside the game and repository.

| Source | Use | Fitted repeat |
| --- | --- | --- |
| [Rock051](https://ambientcg.com/a/Rock051) | Bedding and fractures on masonry and exposed slopes | 2.57–4.29 m across each cut, 2.13 × 1.45 m on unfitted stone and 8.93 × 5.75 m on slopes |
| [Wood049](https://ambientcg.com/a/Wood049) | Timber fibres and a narrow strand texture for hair | 1.54 × 0.75 m on timber |
| [Grass001](https://ambientcg.com/a/Grass001) | Turf | 1.40 m |
| [Ground074](https://ambientcg.com/a/Ground074) | Compacted gravel and short grain on worn hide | 1.80 m on the road |
| [Bark007](https://ambientcg.com/a/Bark007) | Vertical furrows of standing wood | 1.12 × 1.54 m |
| [Rock057](https://ambientcg.com/a/Rock057) | Lichen in damp, weathered joints | 1.82 × 0.91 m |
| [PaintedPlaster006](https://ambientcg.com/a/PaintedPlaster006) | Exposed aggregate and worn limewash | 2.78 m |
| [Metal015](https://ambientcg.com/view?id=Metal015) | Small pits and abrasion on metalwork | 41.7 cm |
| [Human Skin 001 by 3DTextures](https://3dtextures.me/2016/05/21/human-skin-001/) | Fine creases on hands and faces | 12 cm |

The ninth input is the displacement channel of **Human Skin 001**, published
21 May 2016 by 3DTextures under [CC0](https://3dtextures.me/about/), including
modification and redistribution. The [author's folder](https://drive.google.com/drive/folders/1X16HTgd2RPl65jwdx-pC9a0X4j419EVb)
provides `Human_skin_001_DISP.jpg`. The importer pins its SHA-256 and keeps
only a quarter-width single channel in `HumanSkin001.swatch`.

The road and turf repeats follow the published patch dimensions. The other
scales are art decisions. The 2∶1 rock input is stored in a square tile and
projected back at 2∶1. The loom, weather deck and wind spectrum are local
recipes. The baked linen repeat contains 32 threads and spans 14.5 cm on clothing.

## Reproduce the inputs

The ordinary bake uses only the checked-in swatches and .NET 10. The optional
[converter](Import.cs) pins each upstream input by SHA-256 before reading any
map. To reproduce, use the .NET 10.0.403 SDK and FFmpeg 8.0.1 on Linux x64.
From the repository root run the following in Bash.

```sh
work="$(mktemp -d)"
for asset in Bark007 Grass001 Ground074 Metal015 PaintedPlaster006 Rock051 Rock057 Wood049; do
  file="${asset}_1K-JPG.zip"
  curl --fail --location --proto '=https' --max-time 60 --max-filesize 16777216 \
    "https://ambientcg.com/get?file=$file" --output "$work/$file" || exit 1
done
curl --fail --location --proto '=https' --max-time 60 --max-filesize 2097152 \
  'https://drive.usercontent.google.com/download?id=1a8GJWCnsDpzLC5vwopB5tBkfSbJGczl2&export=download' \
  --output "$work/Human_skin_001_DISP.jpg" || exit 1
dotnet run --file tools/ingredients/Swatches/Import.cs -- "$work" "$work/converted"
for input in tools/ingredients/Swatches/*.swatch; do
  cmp "$input" "$work/converted/${input##*/}" || exit 1
done
```

Only the colour, OpenGL normal, roughness and ambient occlusion JPEGs
enter the ambientCG conversion. Timber and bronze have no ambient occlusion map.
Both use full sky visibility. The converter decodes one frame per map, area filters to 256²,
flips the rows to UV origin at the bottom, and stores seven byte planes in
Brotli. They contain green, signed red and blue differences from green,
normal X and Y, roughness and ambient visibility. No upstream model, script
or project is opened. Each source is at most 16 MiB and each JPEG at most
4 MiB. Each ambientCG swatch unpacks to exactly 458,752 bytes. The skin
swatch unpacks to 65,536 bytes. Only the `glazes` recipe
depends on these swatches. Its receipt contains the embedded hashes.

## From survey to light

A rubbed rail and an oxidized socket share a casting finish. The centred
green channel of the eroded bronze swatch supplies variation about the
alloy colour. Roughness and two surface slopes from the same patch travel
with the rigid part as the lock rises or the spear turns. The brighter
polished accents get up to 0.16 less roughness. This is an approximation
of prior use encoded by the maker of the part. The normal strength, size
and polish are art choices. The treatment of tinted reflections and
surface roughness draws on [Filament's material model](https://google.github.io/filament/main/filament.html).
There is one extra 256² RGBA tile with mipmaps, about 341 KiB on the GPU.
Distant parts use the mean roughness and skip the sample.

Fine skin folds use wrapped height differences and about 19 μm of height per
step, an art choice. Their troughs scatter the highlight. Adjacent fields of
warmer and cooler colour follow joint-space positions. The actor supplies
the base pigment and expression. A single linear RGBA sample carries normal
XY, relative brightness centred on 85 and roughness. Changing the mottling
seed must leave all slopes and roughness values untouched. The inspector
checks the average colour, normal range and variation after baking.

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

The [contact map](../../../Assets/Labyrinth/Rendering/DistrictShade.cs)
estimates how much of the sky is hidden at the base of each fitted structure,
tree and tuft. It follows the diffuse accessibility model in
[GPU Gems, chapter 17](https://developer.nvidia.com/gpugems/gpugems/part-iii-materials/chapter-17-ambient-occlusion).
The map approximates overhead cover from footprints, trunk heights and rooted
plant widths on the survey plane. A 1024² byte field is built once per landing.
Maximum coverage keeps an overlapping pair of sprays from doubling the shade.
The effect applies only to ground. It leaves the moving sun shadow independent.

At mesh upload each isolated four-corner panel gets its local cut direction
and a small texture offset. Narrow timbers keep grain along the long edge.
An upright block takes one of sixteen quarry cuts, which vary the grain
scale, dip and direction. A wrapped 7 × 7 filter attenuates the broadest
veins. The bake uses one depth field for the darkening, normal and roughness
of the small weather pits. The workshop checks their coverage, diffuse shade
and roughness. Finer limewash meets ashlar near the sill. Its
slight batter distinguishes the face from pale stone. The lower part of the
wall takes more damage where the wet bank rises toward it. Overlapping clay
courses follow the [SPAB account of pantiled roofs](https://www.spab.org.uk/advice/clay-pantiled-roofs).
The rolled lip breaks the eaves' silhouette while the pans higher on the
slope use shaded curvature to keep the mesh small.

The house fittings follow SPAB's guidance on
[ground moisture at the cill](https://www.spab.org.uk/sites/default/files/SPAB%20Technical%20advice%20note-Control%20of%20Dampness.pdf#page=18),
[timber casements](https://www.spab.org.uk/advice/timber-windows) and
[rainwater fittings](https://www.spab.org.uk/advice/rainwater-fittings).
The timber rests on courses cut to the mounted ground triangles. A
gutter falls one in 120 toward the lower corner. Each open shutter sits
on its own pins, propped further out where the glazing faces stronger
midday sun. The stays are static and the glass approximates sky reflection.
The walkable sill, passage and bed come from the household. Visits wear
the step, and establishment date, hardship and upkeep affect the paint.
The open door rests at 106 degrees. A mill shaft ends in a bearing inside
the wall when there is room clear of the household. The art adds no
doors to navigation and no new barriers to the walk.

The workshop keeps the gaff, boom and outer sail edges under tension,
curving the normal with the cut of the cloth. The bearing braces meet the
sampled bed and clear the turning paddles. The lamp glass uses the same
rain and dusk response as its point light. The tower's stepped lens follows
the [National Park Service account of lighthouse prisms](https://home.nps.gov/articles/fresnellens.htm).
Its fixed belt approximates reflected and transmitted colour. The light still
uses the measured glass bounds. The portable weathering check compares that
fit on the schooner and checks the Tideglass keeps its own radiance.

The [Historic Lighthouse Preservation Handbook](https://dahp.wa.gov/sites/default/files/HistoricLighthousePreservationHandbook.pdf#page=62)
describes sacrificial lime washes on coastal masonry. The painted tower
has a continuous curved skin. Four tapered faces share each turn of the
existing plaster sample. The two red bands weather at the edges. Humidity
and orientation toward the home ship approximate salt exposure. Flooding
and local moisture darken only the foot. The portable check follows every
paint seam with the same bank wet and dry, including where the texture
wraps. Geometry and both light volumes stay fixed.

The rough surface highlights and fabric sheen use the GGX, Smith and
Fresnel models described in [Physically Based Rendering in Filament](https://google.github.io/filament/main/filament.html).
Skin uses a wider diffuse lobe for red light. The wave split between
geometric swell and shorter slope trains follows [Mark Finch's water model](https://developer.nvidia.com/gpugems/gpugems/part-i-natural-effects/chapter-1-effective-water-simulation-physical-models).
Shorter waves spread farther across the wind. The workshop bends their
crests in a periodic height field before deriving slopes. Three superposed
waves displace the water by at most 7 cm. The wet line follows that height.
Wide triangle fans cover many crests offshore, so the fragment combines
filtered 10.8 m and 2.12 m tiles in the same wind frame to resolve the
reflected direction independently of triangle spacing. The coarser train
breaks up the finer one. Rain increases the finer slopes and attenuates
glitter from the key light. The sea reflects
the sky, moving clouds and the banks, following the height-map idea in
[Approximate Terrain Reflections](https://blog.uhawkvr.com/rendering/approximate-terrain-reflections/).
At island load the renderer fits just the exposed terrain to a 512²
RGBA8 map. Alpha records height in quarter metres up to 63.75 m. Two
filtered samples along each reflected ray approximate a low bank and
a distant hill. Thin islands can fall between them. Buildings, people
and mechanisms never enter the map. The green channel of the depth-tinted
water mesh supplies the shoal fraction. Foam follows the bank and
does not track individual object contacts. The periodic cloud bank and
fine erosion layers draw on the [SIGGRAPH 2015 cloudscape course](https://advances.realtimerendering.com/s2015/).
The sky projects the central differences of cloud mass toward the sun
to light the rim and toward the viewer to estimate relief. Six texels
span about 23 metres on the advected deck. A second, rotated sample
at ten times the frequency breaks up the wisps. Both tile axes wrap.

[Sébastien Hillaire’s sky model](https://doi.org/10.1111/cgf.14050)
informed the separation of the low air gradient from the glow around
the sun. This approximation uses one layer at 164 m and a finite optical
path through the bank. The overhead height stays exact. A reciprocal
interpolation limits the horizon to about 5.65 times that height above
the observer, keeping the distant sky, cloud shadows and reflection
in agreement. Daylight and rain drive the colour and opacity. The model
does not integrate scattering through a volume.

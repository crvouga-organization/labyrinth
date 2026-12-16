# District surfaces

Run `WeatheringChecks.Run(library)` on the preloaded workshop package. The
fixture checks the actual tile references, every dye, the packed hull and
all 256 leaf weights. It turns the wind at 4,000 seconds, pauses the clock,
rewinds and compares 30, 60 and 120 Hz observations in steady wind. The
change in direction must affect only subsequent cloud travel.

| Source | Mount | Live response |
| --- | --- | --- |
| Stone, timber and linen | Three linear RGBA32 layers with repeating mips | A metre of local geometry spans a tile. Relief and roughness stay with the launch, moving wheel and cargo. Soft skins have no rigid relief. |
| Fifteen dyes with 32 samples each | One clamped sRGB lookup without mips. Vertex colour stays intact. The nearest dry swatch selects a row. | The ratio between wet and dry samples modulates linear colour. Wind-facing surfaces catch more rain. The hull samples sea swell and the rotor uses measured immersion at its own axle. |
| Cumulus | One repeating linear map shared by sky and surface | Sky rays, sun or moon rays and water reflections intersect the same moving plane. The mass channel controls shade. Coarse cover and detail colour the clouds. |
| Stem attachments | The first normalized byte in UV0 preserves the supplied flex. Zero and absent weights pin roots. | Colour, shadow and depth passes share the same wind displacement. At full weight the bound is 111 mm. |

The transient upload page holds 16,384 corners of 32 bytes. A 4,096-entry
swatch cache occupies another 16 KiB. Both are released after upload.
The five tiles occupy 613,584 bytes of RGBA32 texels including mip chains,
before driver alignment. The library retains its decoded source bytes.

Wind at the first observation estimates past cloud travel. Rejoining after
a change of wind can shift the cloud phase. Rain exposure uses orientation
and wind. It does not trace shelter through overhead geometry. Spray and
the reflection of the sky are shading approximations.

## Native checks

In the packaged game compare the same deck and mill approach in dry weather
and rain. Inspect the hull stripe against the swell, a paddle entering the
race, roots at ground and stone, painted fittings, cloth and faces. Observe
the return in low sun and lantern light. Check that the same gust moves the
visible crown and its shadow. Switch islands and verify that old GPU
resources are released. Unity import, shader variants, actual motion,
sound and sustained Metal frame time require native review.

## Methods

Unity documents the [vertex layout](https://docs.unity.com/en-us/engine/6000.7/script-reference/unityengine/rendering/vertexattributedescriptor),
[partial buffer uploads](https://docs.unity.com/en-us/engine/6000.7/script-reference/unityengine/mesh/setvertexbufferdata),
[array slice uploads](https://docs.unity.com/en-us/engine/6000.7/script-reference/unityengine/texture2darray/setpixeldata)
and [release of texture CPU storage](https://docs.unity.com/en-us/engine/6000.7/script-reference/unityengine/texture2darray/apply).
Unity's [Metal sampling macros](https://raw.githubusercontent.com/Unity-Technologies/Graphics/6000.7/staging/Packages/com.unity.render-pipelines.core/ShaderLibrary/API/Metal.hlsl)
define explicit gradients for the texture array. All surface art comes
from the [Labyrinth workshop](../../../../tools/ingredients/README.md).

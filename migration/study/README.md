# Offline mesh and lighting study

This private review tool renders exported C# geometry with EGL and GLSL.
Label its output **offline study**. It gives no evidence of Unity import,
URP rendering, gameplay timing, Metal, device playback or artistic approval.
Keep exports and images in the local review area.

Run from the checkout root with the existing local Python environment.
Supply the actual mesh and camera export paths.

For the seed 7 landing place the C# exports `harbor.mesh`,
`harbor.wheel.json` and `landing.json` in `.local/review/`.
Capture the fixed views and inspect the frames at ticks 0, 139, 300, 409,
500 and 551 before encoding the full route.

```sh
revision=$(git rev-parse HEAD)
.local/review/env/bin/python migration/study/landing.py stills --revision "$revision"
# After reviewing the stills
.local/review/env/bin/python migration/study/landing.py clip --revision "$revision"
```

Both stages default to 2560×1440 internal sampling and 1280×720 output.
The clip preserves all 552 poses in 18.4 seconds. The runner verifies
the only stream is H.264, checks the rate and frame count, and preserves
the inputs' SHA-256 digests, renderer, hardware, output hashes and capture
times under `~/.local/share/labyrinth/review/unity/<revision>/`.
Keep using the original tested commit for both stages.

## Crossing audio and dock watch

Use a separate directory per export. The `crossing` command adds a stereo
mix to the 552 samples. The `dock` command also observes the village from
tick zero and can continue for up to 300 seconds at the last walking-height
camera. The following command runs the crossing and a 30-second watch.

```sh
revision=$(git rev-parse HEAD)
review=.local/review/dock
dotnet run --project migration/Portable -c Release -- dock "$review" 30
.local/review/env/bin/python migration/study/check.py "$review"
.local/review/env/bin/python migration/study/landing.py stills --inputs "$review" --revision "$revision"
# Inspect the crossing and the five-second watch samples.
.local/review/env/bin/python migration/study/landing.py clip --inputs "$review" --revision "$revision" --sound
```

For the shorter mix use `crossing .local/review/crossing` in the C# command
and set `review=.local/review/crossing` for both Python commands. Omitting
`--sound` gives a silent clip. The general renderer below is always silent.

[CrossingStudy](../Portable/Studies/CrossingStudy.cs) observes the resolved
seat and launch drift after each admitted input. It passes the current
eye, yaw, chart, surf and cover to the production SoundMix at 48 kHz.
BodyMotion supplies the passenger's planted soles relative to the support.
WheelSound observes the same rotating paddles as the renderer. The shorter
study has no weather or population. The dock watch also uses the village's
wind, rain, actual resident steps and bird calls. No device is opened.
The runner verifies the stereo PCM16 file against the exact route and
wheel hashes, encodes AAC without re-encoding the video and checks both
stream timestamps. The local gallery retains the WAV and contact log.

The dock watch holds the final eye and orientation with no new commands.
[DockWatch](../Portable/Studies/DockWatch.cs) steps Life with the observed
crew and clock. It records every resident, including those outside the view.
`harbor.cast` contains the Tailor panels and indexed BodyMotion joints at
each tick. The renderer applies the same matrices to shadows, reflections
and the visible bodies. `landing.life.json` includes the census, events,
displacements and digests. Tailor uses each person's face, age, height,
people, complexion and occupation. A greeting drives a visible gesture.
An observed step cue is the authority's stride crossing, so its timing
can differ from a cosmetic foot plant. The current study omits speech.

The check verifies audio emission times and paddle entry from the exported
angle. It validates every joint, removes the human meshes for one frame and
checks that the water depth stays fixed. Restoring those meshes at the same
tick must reproduce the original RGB and depth buffers exactly.

## A fresh survey

To compare a newly chosen seed with the same crossing inputs, run the
explicit survey command. It creates a paired chart, reads it back, verifies
its exact bytes, then replays the admitted commands on the first island.
The deck comparison uses displacement from the starting seat. The new
island supplies the coordinates and the final bank height.

```sh
seed=7
review=".local/review/shores/$seed"
dotnet run --project migration/Portable -c Release -- shore "$review" "$seed"
.local/review/env/bin/python migration/study/landing.py stills --inputs "$review"
```

`survey.json` records all rejected sites, the paired chart hash and the
shallowest of nine samples across the launch at every tick of the crossing.
This is a replay on level supports. It does not certify hull clearance
between samples, a player build or the full trip home.

For individual samples or a shorter excerpt use the general command.

```sh
review=.local/review
python="$review/env/bin/python"
"$python" migration/study/render.py "$review/harbor.mesh" "$review/landing.json" "$review/first.png" --width 1920 --frame 0
"$python" migration/study/render.py "$review/harbor.mesh" "$review/landing.json" "$review/crossing.mp4" --width 1280 --start 0 --count 300
```

Indices are zero-based. A movie emits one frame per supplied sample at
30 Hz with no smoothing or simulated input. Use consecutive ticks for
real-time playback. The default still uses 2× resolution on each axis
before filtering. A movie uses 1×. Pass `--scale 2` for a supersampled
movie or `--scale 1` to match the default movie in a still. Both use an
edge filter. Widths must be multiples of 32 for even 16:9 video dimensions.

## Export contract

The little-endian file starts with the eight ASCII bytes `LABMESH1` and
a u32 chunk count. Each chunk has a u8 group, u32 vertex and index counts,
ten f32 values per vertex and a u32 triangle index list. The values are
position in metres, normal, sRGB colour in [0,1] and material number.
Both windings render. Group 0 uses world coordinates. Group 1 uses the
sample's horizontal boat translation. Group 2 identifies water. Group 3
is the mill wheel.

The [C# exporter](../Portable/Studies/MeshExport.cs) writes a sibling
`<stem>.wheel.json` with the seed, mesh SHA-256 and the measured
[wheel mount](../../Unity/Assets/Labyrinth/Art/Waterfront.cs). The wheel turns
about that pivot and unit axis by `initial_radians + radians_per_second × tick / 30` in all
views and shadow maps. This extrapolates a constant flow from the export.
It cannot show a subsequent obstruction or change in river stage. A mismatched
sidecar stops rendering. Older meshes without it keep the static wheel.

The JSON array supplies `tick`, `x`, `y`, `z`, `yaw`, `pitch`, `boat_x` and
`boat_z` per observation. The exporter supplies full eye height. The view
uses +Y up, +Z forward at zero yaw, +X right, angles in radians, the
[baseline](../../client/src/main.rs) vertical field of 1.17 radians and
0.035 m near plane. The study far plane is 2,400 m. The material numbers
are matte surfaces (0), timber (1), metal (2), cloth and rope (3),
foliage (4), warm glass (5) and water (6).

## A recorded voyage

Use the matching chart and the completed portable JSON trace from a single
journey run. Preserve its input CSV alongside them in the private gallery.
The same seed number can describe different chart bytes or contact rules.
If a replay diverges, retain that failure and record a new matched pair.
Never replace the inputs of an existing gallery.

```sh
dotnet run --project migration/Portable -c Release -- watch-journey \
  .local/review/voyage "$chart" "$trace"
.local/review/env/bin/python migration/study/journey.py \
  .local/review/voyage "$gallery" --ticks 4185 5396 5397 9333
.local/review/env/bin/python migration/study/journey.py \
  .local/review/voyage "$gallery" --range 9195 9404
```

The example uses the measured seed 7 return, with inclusive first and last
ticks. Choose ranges from the actual recording. Each step contributes one
frame and 1,600 stereo sample frames. Join, leave and reload records
introduce no extra time. Repeat `--range` for chronological excerpts.
Set `--engine-revision` and `--revision` explicitly when observing an older
engine with a separately pinned study tool.

The observer reads the supplied chart through the room mount, replays the
recorded commands and verifies the public view against seat zero, cargo,
shutter travel, lid, clock, launch phase and award state. It exports
the original district and eleven local `Fittings` meshes with the resolved
transforms and visibility. A step stores one visibility byte and twelve
little-endian float32 values per part, a 3 by 4 world transform in row
order. Shadow and colour passes use the same transforms. The first voyage
starts with an empty display and ends after securing. No second island is
shown by this command.

The listener follows the recorded eye. The room's confirmed contact window,
gate movement and paddle crossings drive a continuous offline `SoundMix`
before any excerpt is selected. No output device is opened. The fixture uses
survey contacts, fixed sunrise and no body meshes in the voyage view.
The dock study separately observes the animated people and wildlife.

## Scope and methods

Directional light, drifting cloud density and height haze are study settings.
The two shadow maps use [percentage-closer filtering](https://developer.nvidia.com/gpugems/gpugems/part-ii-lighting-and-shadows/chapter-11-shadow-map-antialiasing).
Screen-depth samples add local contact shade and can miss occluders outside
the view. Timber grain follows local coordinates. Cloud shade and sky
share a moving field. Water at −6.18 m combines a reflected scene,
[moving wave slopes](https://developer.nvidia.com/gpugems/gpugems/part-i-natural-effects/chapter-1-effective-water-simulation-physical-models),
and [depth-checked screen refraction](https://developer.nvidia.com/gpugems/gpugems2/part-ii-shading-lighting-and-shadows/chapter-19-generic-refraction-simulation).
The elevated river uses its own pigment, surface height and sky reflection.
When the export provides only vertical normals, adjacent triangle areas
determine the river slope.
The waves never move collisions. Bloom and the
[Narkowicz filmic fit](https://knarkowicz.wordpress.com/2016/01/06/aces-filmic-tone-mapping-curve/)
(CC0 or MIT, 2016) operate in linear light before sRGB output.

The local runner uses [ModernGL 5.12.0](https://github.com/moderngl/moderngl)
and [glcontext 3.0.0](https://github.com/moderngl/glcontext) (MIT),
[NumPy 2.2.6](https://numpy.org/) (BSD),
[Pillow 11.3.0](https://github.com/python-pillow/Pillow) (MIT-CMU) and
the system [FFmpeg 8.0.1](https://ffmpeg.org/) with libx264.
No dependency, media, generated texture or study shader enters the Unity build.

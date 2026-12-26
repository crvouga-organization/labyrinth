# Offline pictures

Photograph any island without a Unity build. The scene comes from the game's
own `District.Build`, the light from `FrameFacts`, the pixels from the game's
own shaders, translated to GLSL ES 3 and drawn by a headless browser through
WebGL 2, the way the web player draws them. A picture takes seconds.

```sh
tools/studio/setup.sh                                          # once per checkout
tools/studio/shoot.sh look 7 tools/studio/standing.cams        # .local/studio/out/look/*.png
SIZE=1920x1200 ONLY=beach tools/studio/shoot.sh look 12 my.cams
NOBUILD=1 NOPACK=1 tools/studio/shoot.sh look 7 x '{"time":40}'  # milliseconds a frame, same scene
```

A camera is `name eye height look height [day] [rain]`, then optionally
`clip=6@30` (seconds and frames a second) and `to=eye;height;look;height` to
move while filming. `standing.cams` holds the views used for matched before
and after pictures. Cameras are placed by rule, so the same file works on
every island. `@mouth` is the test place: where the brook that turns the mill
reaches the beach, in metres along the shore and metres inland.

For a ship display study, set `TROPHY_HOLD` to a real checkpoint from
this chart and choose its landfall. Studio checks the chart digest and
restores the account without moving time. It mounts the last four earlier
Tideglasses and their maker's marks. A newly secured glass stays in the
cradle. This supplies the display only. Weather and actors still belong
to the study. With no checkpoint the shelf and cradle are empty.

Standing and seated bodies also leave their soles on the local contact
map. The packer writes only occupied rows for each picture. The viewer
reuses one texture and clears its binding when the view moves away.

The animal sheets and the surveyed wildlife mesh share the browser's
routes, supports and clock. A mouse in a clip takes its poses from the
undisturbed journey to its own crop. Studio has no live player encounters.
Each visible wildlife mesh belongs to one camera and one frame. For an
offline comparison of an animal approaching a meal, repeat one view at
the same hour before and after a clip. Check the bodies and triangle
counts in the packing log. With `NOLIFE=1` neither animal draw is present.

The sky is the one the game has at that hour of the first day, by its own
rule for fronts, and packing prints the cloud cover of every view. `FRONT=0`
leaves the front out, for pairs that must share one sky. `COVER=.3` sets the
clouds themselves.

Materials are read as plain pixels from `tools/ingredients/Materials/Coded`,
with the smaller sizes the game averages itself, so a CPU can draw them.
`BLOCKS=1` takes the BC7 blocks in `.local/studio/surfaces/surfaces.raw`
instead, as `air.sh` does.

| File | Holds |
| --- | --- |
| `Shot.cs` | arguments, camera anchors, the fixtures of a run |
| `Look.cs` | textures, meshes and what each camera sees. Parts add themselves through the `Add...` hooks in files of their own |
| `look/studio.hlsl` | stands in for Unity's includes. Only what the shaders use |
| `look/translate.py` | shaders to `.local/studio/look`, one program for every pass |
| `look/view.js` | the frame: three shadow cascades, solid, cut out, sky, water |

A mesh may carry placements (`placed`, 8 floats each: x, y, z, size, sine and
cosine of its turn, two free values) and is then drawn instanced. Vertex
layouts other than the game's 32 bytes go into `layouts` in `scene.json`.

A texture or mesh given a `cam` belongs to that camera only (maps and tiles
around the eye). `extra` on a mesh fills the constants a shader declares
outside the frame, in the order it declares them.

People share the shadow draw and bone texture. Each lit body has its own
`lampBox` offset into the scene, with four floats per frame. The pelvis
position and half of `BodyShape.DrawSize` in metres reproduce the game's
[renderer bounds](https://docs.unity3d.com/6000.0/Documentation/ScriptReference/Renderer-localBounds.html).
Studio ranks the lights reaching that box and keeps up to
[eight per object](https://docs.unity3d.com/6000.0/Documentation/Manual/urp/lighting/light-limits-in-urp.html).
This approximates Forward light selection. Check it in a crowd with more
than eight lamps in view and a fire beside one person, then at midday.

## Time it on a Mac

```sh
MAC=ssh-alias tools/studio/air.sh 7                                         # every standing view, 2560 x 1664
MAC=ssh-alias NOBUILD=1 NOPACK=1 ONLY=stone FRAMES=20 tools/studio/air.sh 7 tools/studio/standing.cams \
  '{"rounds":3,"without":"shadows,ground,part","tries":[{"scale":0.8},{"samples":4}]}'   # what each part costs
```

One silent headless Chrome with Metal draws the packed scene with the game's
BC7 blocks. `frame` is the time from one finished frame to the next with two
in flight, `gpu` the GPU's own clock with one, `cpu` the time to hand a frame
over. A fanless Mac slows as it warms, so every variant takes turns with the
plain view and its line gives the change and its spread. Never compare two
runs to judge a small change. `{"hold":20}` draws 60 frames a second for 20 s
instead and gives the GPU's time in each third, at the clock and heat a game
would settle at. `TRY=lines.json` times cheaper shader lines beside the plain
ones: `{"name": [["exact text", "cheaper text"]]}`. `without` takes passes (`shadows`, `cutout`,
`water`), shaders (`ground`) or the start of a mesh's name (`part`).
`shadows:court` leaves out only the shadows of such things, `solid:court` only
the depth laid down first and `colour:court` only the colour. Use the last for
walls: without them everything behind comes into the picture and the price.
`*prop` is any name that contains it.

The maze has its own views and list. This times every view, then takes apart
the cistern and the slowest others until it has three.

```sh
MAC=ssh-alias tools/studio/air.sh 7 tools/studio/maze7.cams "$(cat tools/studio/maze.json)"
MAC=ssh-alias tools/studio/air.sh 40 tools/studio/maze40.cams "$(cat tools/studio/maze.json)"
```

What the number is: this viewer with the game's shaders and meshes. It has no
simulation, Unity, interface, sound or display, so it is a floor for the game.

What it is not: Unity's own passes, the live game or a frame time of it. Label
its pictures as offline renders. When a shader, a vertex layout or a texture
changes, change the exporter in the same commit.

### Comparing one instant from multiple cameras

The village advances from dawn to each requested time. Each camera takes
its own checkpoint before warming the motion. A long clip between two
views leaves the second view at its requested instant, even during the
shorter or longer local night. To check this, put two identical shots
with different names around a clip at the same time, on a single chart.
Compare their PNGs on the same renderer. Repeat in the dark and check
the resident positions in the export log. This is an offline test.
The camera list never enters the live simulation.

### Checking ground cover on a walk

A moving view selects grass, undergrowth and scattered stones from its
resolved eye and lens. Each new half-metre cell brings in the entering
rows or columns of the wrapping 96 m map. A seek back replays from the
initial map. A fixed eye uses one selection for the whole take.

To compare both ends with stills at those exact positions, after setup run

```sh
NOLIFE=1 DRAW=0 ./lab turn verify -- tools/studio/shoot.sh cover 8 tools/studio/cover.cams
node tools/studio/look/cover.mjs .local/studio/out/cover/scene start walk end
```

The check compares every selected mesh and placement and the three cover
maps. It also accepts a different camera list with matching views at each
end. Studio allows the same planting queue to finish at every filmed
position. In play a sudden turn or long jump can spread work across frames.

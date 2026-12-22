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

What it is not: Unity's own passes, the live game or a frame time of it. Label
its pictures as offline renders. When a shader, a vertex layout or a texture
changes, change the exporter in the same commit.

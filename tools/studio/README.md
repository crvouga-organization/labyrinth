# Offline pictures

Photograph any island without a Unity build. The scene comes from the game's
own `District.Build`, the pixels from the game's own shaders, translated to
OpenGL ES 3 and drawn in software. A picture takes seconds.

```sh
tools/studio/setup.sh                                          # once per checkout
tools/studio/shoot.sh before 7 tools/studio/standing.cams      # .local/studio/out/before/*.png
SIZE=1920x1200 tools/studio/shoot.sh look 12 my.cams
```

`standing.cams` holds the views used for matched before and after pictures.
Cameras are placed by rule, so the same file works on every island. `@mouth`
is the test place: where the brook that turns the mill reaches the beach, in
metres along the shore and metres inland.

What it is not: a browser, a frame time or the live game. People, animals and
moving parts are posed, there is one shadow map instead of two cascades, and
nothing here checks Unity's own passes. Label its pictures as offline renders.
When a shader, a vertex layout or a texture changes, change `show.c`,
`proxy.hlsl` and `Shot.cs` in the same commit.

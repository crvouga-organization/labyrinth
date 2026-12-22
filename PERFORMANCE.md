# Building for a fuller island

For anyone adding trees, grass, animals, people, buildings, interiors or lamps.
[docs/performance.md](docs/performance.md) covers how to measure on the M5 Air.

## What costs time

Measured on an M5 MacBook Air, 2560 × 1664, High quality, seed 7.

1. **Coloured pixels.** The largest cost in both scenes. Solid surfaces are
   drawn twice: depth first, then colour only where it shows. A building
   behind another costs its triangles and draws, not its pixels.
2. **Draw calls.** The browser has one thread. The tenfold scene reaches about
   2,100 draws and still holds 60 FPS.
3. **Triangles.** Cheap until there are too many. A building is drawn up to
   four times: depth, colour and two shadow cascades. On seed 7 the tenfold
   town sends about 8 million a frame before the depth pass and holds 60 FPS.
   On seed 17 it sends up to 19 million with it, and does not: p95 21 ms.

The simulation runs in the room, not in the browser. The whole island is
mounted at once. Nothing streams in as the player travels, so crossing the
island loads nothing, and everything placed stays in memory.

## How to add things

**Scenery** goes into a `Chunk` from `District.Build`. Each chunk becomes one
mesh with its own bounds, culled for the camera and for each shadow cascade.

- Keep a chunk compact. One spread across the island is always drawn.
- Merge small props that stand together. Do not make a chunk per prop.
- There is no instancing of scenery yet. Each copy costs its own memory.
- Keep water, window glass, skin and wheel parts in their own chunks. A chunk
  without them gets the cheaper shader automatically (`DistrictCorner.Plain`).
  One pane of glass puts its whole chunk on the full shader.

**Leaves and grass** set `LeafCorners`. They are cut out pixel by pixel and
skip the depth pass, so stacked leaves cost more than solid shapes. Keep
trunks in a separate `Bark` chunk.

**Detail levels.** `PlantDetail` chunks are hidden past 75 m and must be fixed
and shadowless. Use it for meadow, stems and litter. Trees and buildings have
no simpler distant version yet. Detailed buildings are now the first thing to
run out of room, so a town much larger than today's needs one.

**Shadows.** Set `castsShadow: false` on anything too small to notice. The
sun's shadows reach 70 m on High.

**Lamps.** A lit lantern is made from `Material` 5 vertices. `DistrictMeshes`
places one shadowless point light for each. Do not add lights elsewhere. Only
the four most important lamps light any one mesh, so keep chunks near lamps
small. At night the tenfold town averaged 12.7 ms a frame, p95 15.8 ms, about
1.3 ms of it for 170 lamps. That is the tightest case, so spend lamps carefully.

**Colliders** belong to the room, in `Simulation/Engine`, built from the same
surveyed facts as the scenery. Add the shape there, never to a rendered mesh.

**People and animals** arrive in `PlaySnapshot.Actors`. Leave out of sight
actors marked not visible, and share meshes between individuals.

## Budgets

These are planning limits taken from what the tenfold scene sustained on seed
7. Seed 17 exceeds the solid triangles and misses the target. No check
enforces them.

| | Per chunk | In view at once |
|---|---|---|
| Solid triangles | 40,000 | 3 million |
| Leaf and grass triangles | 4,000 | 300,000 |
| Width | 60 m | |
| Draw calls | 1 to 4 (depth, colour, two shadow cascades) | 2,000 |
| Lamps | 2 | 170 on the island |
| People and animals | | Ten times today's cast |

Ground and water sheets may be larger.

## Check your change

```sh
./lab check scene --assets STREAMING_ASSETS DIGEST --seed 7
```

lists meshes, triangles, memory and lamps without a build. In the game, F3
opens the frame meter. For timings use the fixed flights in the
[browser profiler](tools/browser/README.md), with and without `--crowd`.

Never compare two separate runs to judge a small change: a fanless machine
slows as it warms. Use `--patch`, which alternates versions within one run,
and include a version called `same` that changes nothing.

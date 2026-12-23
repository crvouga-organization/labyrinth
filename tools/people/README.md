# People

`reduce.py` turns one free base body into everything the game needs to draw a
person: bare parts, clothes, hair, hats, bones and the differences between
builds. The result is `Assets/Labyrinth/Motion/Resources/LabyrinthFigure.bytes`.
Nothing here runs in the game.

## Source

| | |
|---|---|
| Work | MakeHuman base mesh, targets and default weights |
| Authors | MakeHuman team, Data Collection AB, Joel Palmius, Jonas Hauquier |
| Licence | CC0 1.0 Universal for the assets (`LICENSE.md`, section on assets) |
| Address | https://github.com/makehumancommunity/makehuman |
| Commit | `a8bc2d54ff0ac92e78ff71431b1023eda42bf482` |

The checkout is never committed or shipped. Only the reduced file is.

```
git clone --filter=blob:none --sparse https://github.com/makehumancommunity/makehuman mh
git -C mh sparse-checkout set makehuman/data/3dobjs makehuman/data/targets makehuman/data/rigs
git -C mh checkout a8bc2d54ff0ac92e78ff71431b1023eda42bf482
python3 -B tools/people/reduce.py mh Assets/Labyrinth/Motion/Resources/LabyrinthFigure.bytes
```

It needs numpy, scipy and a C compiler, and takes about 20 seconds.

## How it works

- `builds.py` mixes the average adult and 66 ways to differ from it: sex, age,
  weight, muscle, face. Moods are bones: brows and mouth corners move live. Heads, eyes and hands are a few percent
  larger than life.
- `pieces.py`, `garments.py`, `heads.py` and `skin.py` cut 68 pieces from that
  body. A piece is a function of a build, so it has the same corners in every
  build and the difference is its morph. Clothes fit whoever wears them.
- `sculpt.c` removes corners one at a time and never moves the rest. The far
  levels therefore use corners of the near one, and every morph still works.
- Ambient light, blood under the skin and the fine normals lost by the
  reduction are stored per corner. There are no textures.

## The file

Little endian, positions in 24000ths of a person's height, the left on -x.
Tag, counts, names, the points the bones turn about, their morphs, then each
piece: corners, fine normals (young, old), cloth coordinates, dye slot,
material, shade, blood, beard shadow, four bones with weights, three lists of
triangles, and its morphs in 127ths of the largest move.
`Assets/Labyrinth/Motion/Figure.cs` reads it.

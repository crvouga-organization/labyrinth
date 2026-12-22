# Forest: boughs on the far side of a crown left out, second cut

Offline pictures at 1600x1000, noon, even sky, drawn on a CPU. `before` is ca900425, the others are that commit with the
second crown cut on top, which is in no branch. `c1`, `d1` and `d2` share one scene and differ in one condition of
`LabyrinthTree.shader`, the least `treeTurn.z` from which boughs are left out:

| version | `treeTurn.z` |
|---|---|
| `c1` | > 9 |
| `d1` | > 1.5, as in the patch |
| `d2` | > .5 |

Files are `<seed>-<view>-<version>.jpg`. Seed 7 is round 0 without snow, `7-wood-snow` is run 36, seed 40 is round 0.
`7-wood-snow-lone-pine-before-c1.jpg` is a part of `7-wood-snow`, enlarged twice.

Pixels that differ by more than 3 of 255 in brightness, and what they look like before and after. Roughness is the mean
difference from the surrounding 9x9 pixels, so a lower number is flatter.

| view | step | changed | brightness | roughness |
|---|---|---|---|---|
| seed 7 `wood` | `c1` to `d1` | 1.31% | 83.2 to 84.9 | 13.4 to 12.5 |
| seed 7 `verge` | `c1` to `d1` | 1.90% | 88.1 to 86.8 | 11.1 to 9.9 |
| seed 7 `road64` | `c1` to `d1` | 1.44% | 83.4 to 85.7 | 13.0 to 12.4 |
| seed 40 `wood` | `c1` to `d1` | 3.27% | 84.6 to 83.7 | 11.4 to 10.1 |
| seed 7 `wood` | `d1` to `d2` | 9.35% | 62.3 to 66.2 | 13.4 to 12.6 |
| seed 7 `verge` | `d1` to `d2` | 4.53% | 76.9 to 77.9 | 13.2 to 12.0 |
| seed 7 `road64` | `d1` to `d2` | 11.94% | 63.5 to 68.7 | 12.8 to 12.2 |
| seed 40 `wood` | `d1` to `d2` | 0.48% | 70.5 to 72.9 | 14.2 to 12.6 |

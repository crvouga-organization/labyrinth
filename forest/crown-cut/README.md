# Forest: boughs on the far side of a crown left out

Offline pictures at 1600x1000, noon, even sky, drawn on a CPU. `before` is 51b0975b, the others are that commit with the
crown cut on top, which is in no branch. They differ in one shader line, `TreeBack`:

| version | `TreeBack` |
|---|---|
| `b1` | -.75, -.5 |
| `b2` | -.55, -.3 |
| `b3` | -.35, -.1 |

Files are `<seed>-<view>-<version>.jpg`. Seed 7 is run 36 (snow), seed 40 is round 0. `road64` is the same camera as
`wood`, so it is not here twice. `7-wood-lone-pine-before-b1-b2-b3.jpg` is a part of `wood`, enlarged twice.

Share of the picture that changed by more than 8 of 255, against `before`:

| view | b1 | b2 | b3 |
|---|---|---|---|
| seed 7 `wood` | 5.74% | 6.89% | 8.38% |
| seed 7 `verge` | 5.11% | 6.02% | 7.11% |
| seed 40 `wood` | 0.46% | 0.85% | 1.38% |

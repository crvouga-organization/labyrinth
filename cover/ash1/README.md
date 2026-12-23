# Low plants under ash, seed 7

Offline pictures at 1600x1000, seed 7, the ash theme, drawn on a CPU. `before` is f1539c00, `after` is cd134a76, each with its own bake.

- `7-ash-verge`, `7-ash-wood`: the two whole views.
- `7-ash-fern-before-after.jpg`: ferns and the berry bush at the left of `verge`, enlarged twice, before on the left.
- `7-ash-bush-before-after.jpg`: fern and bush at the right of `verge`, enlarged three times.
- `7-ash-woodbush-before-after.jpg`: the low bush at the left of `wood`, enlarged three times.

| view | largest difference of 255 | pixels over 8 |
|---|---|---|
| `verge` | 81 | 3.29% |
| `wood` | 68 | 0.76% |

Share of strongly green pixels (green is the highest channel, saturation over 0.45) in a box around the plant:

| plant | before | after |
|---|---|---|
| large fern, left of `verge` | 15.8% | 23.8% |
| fern by the road, `verge` | 10.6% | 23.9% |
| berry bush, left of `verge` | 13.5% | 31.7% |
| bush, right of `verge` | 2.9% | 30.7% |
| fern, right of `verge` | 5.4% | 18.5% |
| low bush, left of `wood` | 7.1% | 16.3% |

Camera lines (name, place, eye height, target, target height, time of day):

    verge @road0.30 1.6 @road0.34 1.6 .30
    wood @road0.55 1.6 @road0.60 1.4 .34

## The repair, c08e8e68

Drawn again from the same two cameras, with its own code, shaders, bake and scene: both pictures are the same as
`before`, byte for byte. So no new files here; the counts in the table are those of `before` again.

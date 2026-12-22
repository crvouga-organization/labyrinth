# The evening beach of seed 40

One pack of commit 42fb6185, seed 40, 1600x1000, 4 samples, drawn offline on the CPU under the game's own weather for the hour. Positions are pixels from the top left.

    beach-dusk @mouth-16/-1 1.6 @mouth8/14 1 .655
    shallows-dusk @mouth-30/-14 1.3 @mouth-4/10 .4 .655
    beach @mouth-16/-1 1.6 @mouth8/14 1 .32

## `beach-dusk` drawn five ways, shaders of 42fb6185

| Picture | Bright wedge on the water, edge (1465, 660) to (1585, 995) | Orange tufts, x 590 to 995, y 730 to 875 |
|---|---|---|
| 1, as it is | A straight edge with small steps, the largest at (1502, 781) | There |
| 2, `skip: shadows` | Gone: all the water is lit, with a soft glint round (1400, 750) | Gone as a patch: the whole slope is lit in the same orange |
| 3, `skip: shadows:tree` | Not one pixel changed | Not one pixel changed; only the crowns above y 325 are lighter |
| 4, `skip: shadows:part,shadows:fixtures` | Moves and splits: lit right of about x 1430, and left of a dark band. The band has a thin bright slit, (1365, 670) down to (1320, 1000) | Stay where they are and grow to the right; the slope's lower edge is lit too |
| 5, `with: atlas 4096` | Stays in its place, the small steps are gone | Stay, a little narrower and sharper |

## Before and after: folders `42fb6185` and `986bdc7a`

| Camera | What changes |
|---|---|
| `beach-dusk` | Only the wedge's edge: torn into tongues along the ripples, and softer. 4242 pixels differ by more than 8 of 255, all within (1442, 653) to (1600, 1000) |
| `shallows-dusk` | Nothing to see: 37 pixels differ by more than 8 |
| `beach` | Nothing to see: 35 pixels differ by more than 8 |

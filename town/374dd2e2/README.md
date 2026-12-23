# Town: post joint, garden figure, fountain water and hall figures, 374dd2e2

Offline pictures drawn on a CPU. `before` is 96acc81c, `after` is 374dd2e2, each with its own code, shaders and bake.
Posts at 2560x1664, everything else at 1600x1040. The first number of a name is the seed.

- `7-post`, `7-post2` and the two `joint` pictures (enlarged twice, before on the left): the joint of the corner post.
- `21-statuef`, `21-statueeve` and the two `head` pictures (enlarged three times): the garden figure by day and in the evening.
- `21-face-day-evening.jpg`: the face enlarged ten times: day before, day after, evening before, evening after.
- `21-fountain`, `21-fountaineve`, `21-bowlnear` and the two `water` pictures (enlarged twice): the water.
- `12-court-day`, `12-halls1`, `12-halls2`: only after; at most 0.03% of the pixels differ by more than 8 from before.

Joint, pixels under 14 of 255 in a strip along it, and how often a column of the strip changes between dark and not:

| view | dark pixels before | after | changes before | after |
|---|---|---|---|---|
| `post` | 1459 | 1358 | 1171 | 99 |
| `post2` | 2167 | 2261 | 1946 | 50 |

Mean colour of the water (red green blue, of 255):

| place | before | after |
|---|---|---|
| day, basin near the rim | 97 96 89 | 72 69 42 |
| day, basin near the foot | 78 79 77 | 24 23 15 |
| day, dish near the rim | 116 117 108 | 79 75 42 |
| day, dish middle | 128 128 126 | 33 29 12 |
| evening, basin near the rim | 57 73 91 | 61 59 37 |
| evening, basin near the foot | 56 69 85 | 25 25 19 |
| evening, dish near the rim | 95 115 129 | 77 72 39 |
| evening, dish middle | 81 108 136 | 29 25 10 |

Camera lines (name, place, eye height, target, target height, time of day):

    seed 7
    post 392.3,-176.4 1.62 391.4,-175.6 1.55 .30
    post2 392.2,-174.9 1.62 391.4,-175.6 1.55 .30
    seed 21
    fountain -49.26,48.00 1.62 -51.86,48.00 .7 .33
    fountaineve -49.26,48.00 1.62 -51.86,48.00 .7 .55
    bowlnear -50.2,46.4 1.62 -51.86,48.00 .85 .45
    statuef -50.02,50.02 1.62 -51.86,51.86 1.9 .33
    statueeve -50.02,50.02 1.62 -51.86,51.86 1.9 .55
    seed 12
    court-day -12.00,-61.20 1.6 -12.00,-76.80 1.6 .33
    halls1 -18.4,35.5 1.62 -28.0,36.0 1.75 .36
    halls2 -42.4,-12.5 1.62 -52.0,-12.0 1.75 .36

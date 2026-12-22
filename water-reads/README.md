# The cheaper sea

Seed 7, 1600x1000, 4 samples, the game's own weather. Left B = 0930ed91, right C = e2a8211f (the two smallest sizes of ripple drawn as one). Both are drawn from the same packed scene. `*-near` are cut-outs at full size.

A = 00919ab8 (the sea as merged) against B: no pixel differs in any of the eight views.

B against C:

| View | Largest difference | Pixels over 8 of 1,600,000 |
|---|---|---|
| `arrival` | 85 | 79,304 (4.96%) |
| `beach` | 66 | 28,960 (1.81%) |
| `brook` | 0 | 0 |
| `dusk` | 66 | 37,459 (2.34%) |
| `feet` | 118 | 565,121 (35.32%) |
| `feet-rain` | 52 | 338,153 (21.13%) |
| `rain` | 22 | 4,636 (0.29%) |
| `shallows` | 172 | 369,114 (23.07%) |

Cameras: the standing views, and

```
feet @mouth-22/-9 1.6 @mouth-23/-13 0 .36
feet-rain @mouth-22/-9 1.6 @mouth-23/-13 0 .36 1
```

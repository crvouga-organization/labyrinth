# 6ec2f31d: what is left out behind the hills, against everything drawn

Each picture shows the 640x480 piece of the view that differs most, at 2560x1664, seed 7.
Left: as the game draws it (hidden surfaces out, land without a visible shadow out of the shadow maps).
Right: the same frame with everything drawn (`"hills":0`).

| view | most | pixels over 8 |
| --- | --- | --- |
| road64, time .64 | 109 | 0.70% |
| out69, time .64 | 118 | 16.58% |

In both, sunlight falls on the left where the right lies in shadow.

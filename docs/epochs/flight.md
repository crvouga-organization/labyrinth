# Observe the occupied island

Start from a seated sailor in the private validation Web player. The flight
shows what survived on the island that was admitted. Only the existing survey
book shows earlier states. A flyover cannot prove a route is walkable.

| Chapter | Look for | Source in the admitted chart |
| --- | --- | --- |
| 01 Land | Relief, a waterline and a rock face | Exposed rock, its supporting slope and the water surface |
| 02 Plants | Crown, trunk and the understory it shades | Surviving trees and renewed communities |
| 03 Animals | A refuge and ordinary movement near it | Occupied ranges and their real occupants |
| 04 Ancients | How the courses meet a hillside and frame an opening | Built works, wall extents and portals |
| 05 Ruins | Missing material, a fallen trunk or wet stone | Surviving remains and measured damage |
| 06 Town | Arrival by water, then the wheel and the working bank | Landing, wheel, holdings and trade |

Keep north-up site coordinates in metres until the island frame transforms
them into the same XZ plane as the fitted district. Y is height in metres.
Choose a short approach with room to descend and inspect detail. Keep a
level horizon, lead the turn and ease into and out of the close views. Use
[Perlin’s quintic blend](https://developer.nvidia.com/gpugems/gpugems/part-i-natural-effects/chapter-5-implementing-improved-perlin-noise)
for smooth endpoints and [perspective projection](https://www.scratchapixel.com/lessons/3d-basic-rendering/perspective-and-orthographic-projection-matrix/perspective-matrix-in-practice.html)
to check framing at the player's field of view. A moving animal is free to
leave the frame. Never summon, relocate or pause it.

The player owns the temporary review lens. The authority still owns the seat,
clock, contacts and outcomes. No new charts, scene dressing, commands,
service endpoints or save fields. Exclude the pilot and its controls from
release. Keep the HUD and the survey book's hosted visibility rules. Compare
all eight pages in order, including regrowth and returning wildlife. Full
resolution after a voyage requires an actual bank.

Replay the same chapter with different frame intervals. At equal elapsed
seconds expect the same lens pose. Raise an obstruction in the pilot fixture
and require it to clear the view or reject the path. The surveyed subject,
seat and chart must stay fixed. Check consecutive seeds 0–19, retain
rejections and separate mathematical projection and clearance evidence from
actual browser motion, live sound and M5 frame measurements.

## Record a chapter

Use the private [M5 Air setup](../../tools/browser/README.md#profile-the-web-player-on-a-linked-m5-air)
and a matched non-release Web and Linux pair with a newly admitted layered
chart. The controller needs the matching checks decoder. Each run creates a
fresh room. Give it a new output directory. One seat is the default.

```sh
python3 -B tools/browser/air.py macbook-air "$PAIR_SOURCE" 7 flight01 "$gallery/flight01" --mode movie
python3 -B tools/browser/air.py macbook-air "$PAIR_SOURCE" 7 timeline "$gallery/timeline" --mode movie
python3 -B tools/browser/air.py macbook-air "$PAIR_SOURCE" 7 voyage-timeline "$gallery/voyage-timeline" --mode movie
```

Use `flight01` through `flight06` for the table above. The rig holds J and
the chapter digit during admission, releases them at the seat and taps J
after the ordinary deck warm-up. A second tap, lost focus or leaving play
returns to the seat. The camera holds the last pose of its 32 s path for
another 1.5 s. The controller marks the approach at 0 and 6 s, the details
at 12, 18 and 24 s, and the departure at 29 and 32 s. The lens, wildlife
view and stereo listener move together. The HUD still belongs to the sailor.

`timeline` opens the actual survey with Shift+I and advances with keys 2–8,
holding each page for two seconds. On a fresh hosted voyage the last five
pages show regional evidence. `voyage-timeline` first completes the usual
trip and verifies the bank. It checks all eight detailed pages while still
on the first island and checks the crew's balances again afterwards.
A missing atlas or review marker fails the run. Full controls and records
stay with the [existing rig](../../tools/browser/README.md).

Use `--mode stills` for PNGs or `--mode timing` for frame intervals without
video readback. The driver also accepts `--mode detail` and `--crew 4`.
The camera trace in `review.json` uses the same page clock in ms as
`measurement.json`. A successful preparation has mark −1. Flight marks
0–32 carry elapsed seconds, eye XYZ in metres, yaw and pitch in radians.
Book marks 0–7 carry the regional flag. A mark records the client decision.
Use the captured frame timestamp for the picture. The usual shot coordinates
are the sailor's. The rig checks that input acknowledgements advance during
the take and every observed frame keeps the same sailor position, heading,
inventory selection and boat phase. On failure, consult
`failure-review.json` alongside the normal diagnostics.

## Check without a browser

```sh
export DOTNET_PROCESSOR_COUNT=2
node --test tools/browser/flight.test.mjs
./lab check controls --flight --seed 0 --count 20
./lab check controls --flight --seed 7 --bank
```

The default mesh study fits the standalone recipes. To include the staged
ingredients, street grouping and occupied shelters used by the Web player,
run this in a private checkout.

```sh
mkdir -p .local/flights
study=$(mktemp -d "$PWD/.local/flights/check.XXXXXXXX")
dotnet run -c Release --project tools/ingredients -- stage "$study/assets" --cache "$study/cache" > "$study/receipt.json"
digest=$(python3 -c 'import json,sys; print(json.load(open(sys.argv[1]))["sha256"])' "$study/receipt.json")
./lab check controls --flight --seed 0 --count 20 --assets "$study/assets" "$digest"
```

The pilot measures a 160 m square once before upload. Each half-metre cell
stores the highest corner of any overlapping triangle bounding box. Reserve
space for the fitted launch along its entire crossing, the radial sweep of
the wheel and the gate leaves. Score sixteen bearings for an open approach.
In the woods and ruins, try both directions to avoid looking straight down
after clearing branches or walls. Sample at 24 Hz with a one-cell margin and
0.9 m of lift over obstructions. Spread climbs in both directions before
smoothing. The camera retains the subjects, direction and lift curve. A
dense canopy can force a high pass. The height field treats overhangs as
solid. It cannot guarantee that moving creatures, cloth or windblown leaves
never enter the view.

The check projects the subject through the 1.17 rad vertical lens at 120 Hz,
checks the measured surface and water, repeats at different display rates
and raises a two-metre obstacle above one detail eye. Transform the launch
and rotating wheel vertices at five phases to check the reserved volume.
The wildlife check projects posed vertices within 12 m across four arrival
times. Visibility inside the frustum precedes occlusion. `--bank` adds the
two-seat portable journey, decodes public snapshots before and after both
banks and checks that opening the maps leaves checkpoint bytes unchanged.
These offline checks cannot establish input focus, beauty, audio sync or
frame time on the linked Mac.

## Offline study at `6e7d91e`

The staged ingredient digest was
`6983cfea7043c4483224793d5e31b161e07b404e5693efff4b0707f59106fcb6`.
All 120 paths on seeds 0–19 passed, including the obstruction and cadence
checks. The 460,800 samples cleared the fitted surface by at least 0.90 m
and sampled ground or water by at least 1.23 m. The shortest path covered
66.1 m and the longest 118.5 m. The town approach on seed 10 peaked at
12.17 m/s and 19.2°/s. The steepest view looked 59.2° down onto the
wildlife range on seed 16. Check that approach for readability.

A nearby posed body entered the frustum in 530 of 560 samples. Seed 7
had 28 of 28. Seed 2 had 14 of 28. Watch for occlusion and quiet periods
in the recording. The portable journey observed eight pages before and
after stow on islands 7 and 8. The last five pages returned to regional
detail on the second departure until that crew banked again.

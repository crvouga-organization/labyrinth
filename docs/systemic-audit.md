# Trace the voyage from cause to consequence

For each change record the source measurement and units, where it is baked,
who owns the live state, who consumes it and what is approximate. Start from
the same seed and checkpoint. Change one input. Predict a consequence and an
unrelated fact that should stay fixed. Replay both runs, including any failure.
A camera, a test walker and a progress counter must never steer the world.

## What to try to disprove

| Source and consumer | Experiment | Evidence to retain |
|---|---|---|
| [Watershed](../Assets/Labyrinth/World/Watershed.cs) supplies drainage, soil, cover and usable shores | Halve rainfall after weathering. Keep the fault system and seed fixed. | Rock and bed heights, flow, wet land, use of fields and downstream trade. Mark any missing connection. |
| [Reservation](../Assets/Labyrinth/World/Reservation.cs) protects land before the port is founded | Restrict an interior connection while retaining the outer outline. Measure the new bottleneck. | Dry area, minimum join, depth and distance to the last homes. Capacity for five rings is a planning check. Prove one playable district first. |
| [Coast](../Assets/Labyrinth/World/Coast.cs), settlement and mill drive place the port | Remove a viable berth or alter discharge. Inspect alternate offers on identical geology. | Rejected sites, power, bridge demand, actual homes and paths. Check a shop, merchant or trading boat can supply a crew even when homes are empty. |
| [Village life](../Assets/Labyrinth/Life/README.md) resolves routes, food and observations | Obstruct an errand from a saved morning. Repeat a quiet watch with one audible call. | Who could sense it, route and delay in ticks, grazing grams, missed work and sleep. Check people, livestock and birds beyond the intervention too. |
| [Families](../Assets/Labyrinth/Life/Kin.cs) follow from the mouths each house was charted with | Live one day with and without them on the same seed. Reload at midday. | Householders at founding and the town stay the same. Beds, distance between people, who went where, waiting, last to bed and the cost of a tick. |
| [Mechanisms](../Assets/Labyrinth/Simulation/Mechanics.cs) respond to supported loads | Change ballast, try two people, remove food or obstruct the latch. Reload during movement. | Physical support, opening, obstruction, permanent catch and independently usable shortcut. Test a closed bypass attempt and both loaded directions after dawn. |
| [Cargo](../Assets/Labyrinth/Simulation/Cargo.cs) and crew state own the single Tideglass | Interrupt a reach or handoff. Drop the load, lose a carrier, disconnect and reconnect. | Who holds it before and after, hand and hull clearance, recovery, cradle contact and the display on the following voyage. |
| [District fitting](../tools/checks/District/README.md), motion and sound consume the same facts | Change moisture, occupancy, material or one support. Leave the camera and weather otherwise fixed. | Root and foot contacts, doorway clearance, wear, gust response, hand timing and the corresponding stereo strike. |
| [Room authority](../Assets/Labyrinth/Session/RoomAuthority.cs) owns admission and durable progress | Interrupt chart transfer and checkpoint publication, resend a command and try a fifth guest. | Exact chart identity, retained seats, previous readable checkpoint and one award per participant. Check an absent or dead crew member. |

These are review questions. Report each as observed, failed or untested.
A portable check alone cannot establish a physical solution, perceived
quality, hosted continuity or performance.

See [the woodland house and lost load](epochs/country.md) for the land, movement, trade, sound and reload checks between the port and the first gate.

## Choose the smallest useful check

From the project root run `./lab check life` or select another suite from the
[check guide](../tools/checks/README.md).

| Suites | Scope |
|---|---|
| `world`, `foundations` | Generated and mounted terrain, repeatability, rejection, placement, grades and sightlines |
| `life`, `voyage` | Daily work, sensed incidents, a measured puzzle yard, supplies, handoffs, survival and rescue |
| `journey`, `bridge`, `room` | Two landfalls with survey contacts, profile and session restarts, loopback guests and transport |
| `controls`, `presentation` | Commands, views, prompts, motion, fitting and acoustic observations |

For the route and sensing experiments, compare the observed trajectories with
[Reynolds' local steering model](https://www.red3d.com/cwr/steer/gdc99/).
Keep the blocked walk and any missed deliveries in the report.

Follow the [reproduction sequence](review.md) for the recorded route. Time the
long and short paths while carrying. Require meaningful new space, a faster
return and no access through the unsolved mechanism. Let players choose
shelter. Test a peaceful night, rescue, desertion and a genuine party wipe.

For an extended day and terrain check on the [shipped catalogue](content.md),
read the pinned index directly from the project root.

```sh
index="content/islands/$(cat tools/catalogue/islands.sha256)/islands.index"
./lab check foundations --index "$index"
./lab check life --index "$index"
```

In separate generated surveys cover consecutive IDs,
0 against 32, 1 against 33, the maximum unsigned seed wrapping to zero and
at least two unfamiliar seeds. Follow a complete day and night on each
installed island. Keep every failed route and the most repetitive coastline.
Repeat the trip in the engine and with a real crew. Lifting the Tideglass or
reaching the pier pays nothing. Only securing it in the home ship's cradle
awards the expedition. Reload on both sides of the transfer and verify the
display and account cannot pay twice.

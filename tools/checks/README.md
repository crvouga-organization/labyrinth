# Labyrinth checks

Build from the repository root with the .NET 10 SDK. Run one command per
process. A failed assertion returns 1. Missing or unknown commands return 2.

```sh
export DOTNET_PROCESSOR_COUNT=2
dotnet build tools/checks/Checks.csproj -c Release --disable-build-servers -m:1
checks=tools/checks/bin/Release/net10.0/Checks.dll
dotnet "$checks" contracts
```

The project compiles the engine-independent game sources under
`Assets/Labyrinth` and the shared journey driver in `Tests/Journey/Shared`.
It excludes Engine, Editor and the Unity test assemblies. Restore uses an
empty package source list. The build checks the [measured fixtures](Fixtures/README.md)
and embeds them in the executable. The game never reads these observations.

## Commands

Pass each command after `dotnet "$checks"`. Run the default checks separately
from longer surveys. Some options select a different check.

| Command | What it exercises |
|---|---|
| `contracts` | Unsigned seed identity and wrap, coordinate frame, command bounds, launch stations, input acknowledgments and empty-room pause |
| `world` | Survey generation, chart damage and cancellation, repeat builds, rainfall, settlement, mill and crossing geometry, connected districts and shortcuts |
| `foundations` | Contact height, seam and grade measurements on generated landfalls. Use `--seed ID`, `--extended` or `--index PATH`. |
| `life` | A normal day, an obstructed walk from the same checkpoint, market and rack calls, deliveries, sight, loads, pasture, weather and trade. Use `--trace` for individual events, `--families SEED` for whole households and `--benches 1 5 7 8 15 16 19 22` for the walk home, tool contact, a blocked stool and a visitor’s greeting across a reload. |
| `voyage` | Measured landing and command traces, two bankings and wrap, save damage, alternative mechanism solutions, night, recovery, handoff, supplies and swimming |
| `island` | Run sites, inventory, sight and footing. Add `--seed ID --count 1 --lookout` to climb a surveyed timber lookout in both directions. Use `--gear` for the full trip with its chart, including a mid-crossing pickup, or `--charts DIRECTORY` to replay saved surveys. |
| `journey` | Two generated islands with the shared driver, carried shortcut both ways, reloads, departure, two crew accounts and display |
| `room` | Four concurrent loopback guests, refusal of a fifth, interruption, reconnect, ordered commands, deltas, save and chart bounds, local storage callbacks and payouts |
| `room --mount` | Real socket deadlines. An idle player must disconnect by 22 seconds. Guests loading their first island or restarting after a wipe must still be able to walk after 65 seconds. |
| `browser-frames SEED` | Reads length-prefixed public room data on stdin for the [paired browser test](../browser/README.md). Never pass private handshake or ticket data. |
| `bridge` | Independent profiles, cancellation and damage, local authority, public snapshots, four loopback seats, restart and guest cache repair |
| `controls` | Launch, document and invitation handling, activation, photos, delayed replies, camera, deck motion and interaction feedback. `--print FILE` writes an SVG. |
| `cover` | Rocks keep clear of roads, paths, trunks and the places a run needs. Painted plants are the size they claim and grow coarser with distance. Nothing the renderer strews by itself stands above a knee. Grass keeps off slabs, floors and traps in the courts, the drawn ground stays under the paving that a run lays on it, and the sums for turf, shore and drift line in `LabyrinthLand.hlsl` agree with their twins in C#. Every blossom that a bee or butterfly visits has an open flower with its head there and its foot in the ground, whole for as far as the insect shows. No bush grows through it. A coarser mesh of blades leaves out only what the shader has laid down by that distance. Use `--seed ID`, `--count N` and `--charts DIRECTORY` for saved charts. |
| `animals` | Small animals keep their shape, their feet and their budget. The same island gives each kind the same places, dry, clear of walls and in its own habitat. They take fright only at somebody who is there. Use `--seed ID`, `--count N`, `--minutes N` and `--charts DIRECTORY`, and `--bodies` or `--places` for one half. |
| `presentation` | Body and hand motion, sitting and tools (`day`), fitted clothing, mechanisms, contact cues, acoustics and stereo mix. `--wav FILE` writes a new WAV. |
| `ingredients ROOT SHA256` | Mounted art families, digest failures, a missing or damaged family, baked foes against freshly grown ones, cache reuse, fitted rigs, contact timbres and the weathering checks for tiles, pigment, vertices, foliage and wind |

The voyage checks use a measured test yard. The journey and bridge use
survey contacts. The room checks isolate transport with opaque payloads and
the game's command admission. The bridge exercises the actual game session.
All listeners bind to loopback. These checks cannot establish Unity Physics
behavior, hosted connectivity, device performance or audiovisual quality.

## Reproduce a walk and inspect the same island

```sh
dotnet "$checks" journey --seed 7 --ship
dotnet "$checks" journey --seed 7 --light
dotnet "$checks" journey --seed 7 --watch
dotnet "$checks" journey --seed 7 --actions --replay
dotnet "$checks" world --seed 7 --study --sight --recorded
dotnet "$checks" world --seed 7 --mount --sight
dotnet "$checks" journey --seed 7 --crew 4 --actions --replay
```

The ship walk starts in the issued berth, visits the cabin, hold and
forecastle with a second sailor still aboard, then takes the launch ashore.
It reloads inside, on the stair pitch and underway. Use `--ship` to run
only that walk. Use `--light` to land from the ship, walk in through the oil
store, reload on the spiral stair and return to the quay. Use `--watch`
to follow the road inland, walk into the stone gate watch, climb to the
landing, descend and walk back to the fork. Repeat with `ShipVisitTests`
for Unity Physics. The gate watch and lighthouse share the stair calculation.
Use `world --epochs --stone-art --seed 7 --count 1` for the changed patrol
road, both wall reveals, body and sight clearance, floor and landing,
plant cover and stone footfalls.

On a side launch, `--ship` also checks the 0.31 m rounded boot against
the moving brow box at 1 cm intervals. The cap on walking pace at the
breast hook reserves half the normal load for traction. The four-person
crossing sends a passenger between the forward pair, then checks that
the sailor pressed to 0.64 m off centre can still order the boat home.
Only a real supporting contact permits that order. The two-island
journey reverses a second sailor over the crest with the carrier aboard.
Check the actual support, velocity and clearance on the return. Portable
contacts and the engine drive use the same rounded bearing. Only Unity
Physics can confirm that the moving boards supply a positive reaction.

On the first four-person return, the old flat clearance calculation
allowed a foot 2.566 m forward at tick 922. A capsule centred at 2.430 m
already touched the fixed hook. Measure the distance from the foot to
the corner and the vertical face at every moving pitch, leaving 3 mm
normal clearance. For the loaded return, test a stationary foot 1.08 m
forward while the hull moves. The downward component along the board
used to slide it more than 12 cm. Resolve that same gravity step in
the plank tangent and normal. A resting sailor balances the tangential
component, preserving the full normal load for the solver. A deliberate
step releases the brace.

Unity Physics 6.7.0 applies gravity before integrating each substep
(`Unity.Physics/Dynamics/Simulation/Simulation.cs`, the immediate step).
For two equal intervals, the mean tangential velocity includes 3/4 of
one tick's gravity. The brace balances this displacement once per tick.
The portable fixture integrates each substep independently and reverses
the command. It cannot measure friction. In the ship visit, reverse the
launch with a stationary sailor near 1.08 m and log the signed fore and
aft drift and largest sideways movement in millimetres until the board
lies flat. Compare the same readings from `ShipVisitTests` in Unity.

`./lab check presentation day fittings` follows the watch from the
davits to the pilot's table. Leave a glass loose at the exact berth,
then secure it there. Repeat behind a sailor, with the desk occupied
and while the watch sleeps below. Measure the time of the first look
and the first impression, and the skinned fingertips over the slate
at 30, 60 and 120 Hz. Both the paper and the watch use the measured
gap between the lamp and the chart roll. The reusable working slip
draws on the [Greenwich deck slate](https://www.rmg.co.uk/collections/objects/rmgc-object-43180).

Only the hold settles a voyage. The snapshot lists earlier IDs and
separately reports a secured glass. A checkpoint already includes it
as the last ID. Check both with a zero ID, a repeated island and a full
hold. Four glasses fit the shelf and five lines fit the book. The
temporary slate mark belongs to the local watch and returns only after
a clear look and a visit to the desk, including on reconnect. The
earlier inked rows load immediately. For a Studio study use the matching
chart and set `TROPHY_HOLD` to a real checkpoint on the selected page.
Only the hold and secured glass are read from that playthrough. The
ordinary Studio watch starts its rounds at dawn.

The journey writes the eye trace and optional action CSV under
`.local/review`. Replay checks the full trace and, when requested, the sparse
actions. Add `--overnight` to cross again after dawn. The recorded sight check
requires the same chart digest, seed pair, clock and 1.60 m eye height.
Survey exports go to `.local/survey`. To inspect both islands from a saved
chart, use `world --seed ID --mount PATH --study`. Omitting the path reads
`.local/survey/ID.chart`. Each occupied export maps a recorded point to
geographic metres as `worldOriginMetres + x * worldX + z * worldZ`.
Adding `--sight` to a mount tests both saved approaches without modifying
the chart. A chart can still load even when its sight check fails. The
second approach in pair `1537956816260202373` covers a rear crest hidden
by a nearer wall. Repeat the journey and recorded sight commands with
that starting seed to compare the walking view on a new survey.

Use `world --seed ID --stage water`,
`reserve` or `coast` for the unoccupied survey, or `--count N` for consecutive
starts. Use `foundations --freeze DIR --report FILE` and then
`foundations --charts DIR --compare FILE` to compare identical chart bytes.

For player reviews, use `.local/review/journey-7-crew2-v1.csv` or
`.local/review/journey-7-crew4-v1.csv`. Both end at least six seconds after
the first bank. The four-seat recording keeps two sailors on deck watch
while the others go ashore. Its `journey-7-crew4-pair-v1.csv` also exercises
the second island and two payouts per sailor. Neither route changes the
authority or supplies inputs to ordinary play.

For longer runs, pass `--sweep` separately to `world`, `life`, `journey` and
`bridge`. World also accepts `--sight`. The life sweep changes the population
on one field layout. Use `life --survey ID --pairs N` for generated villages
or `life --index PATH [--seed ID]` for shipped pages. Append `--profile` to
measure five minutes of population updates with four observers.

To split the full journey sweep across workers, run `journey --sweep --shard 1/4`
through `journey --sweep --shard 4/4` on the same revision. Each part covers
whole pairs, including reloads at transfer. The contract test verifies that
concatenating every part covers exactly the same cases in order.

## Puzzle courts and gates

Use `./lab check puzzles --bars DIR` to check both pages of every saved
`*.chart` in a directory on first arrival and again on return. It checks
the ground under each grille, access to its controls, and whether a crew
can walk around the closed bars. Add `--log` for positions and clearances.
This check never generates a missing island.

Use `./lab check puzzles --seed 7 --count 1 --charts DIR --log` to exercise
the mechanisms, including a reload while solving them.

## Hired companions and pursuit

Run `./lab check foes --trials` for the guard and the linked pursuit.
Use `./lab check hunt --seed 8 --count 1 --crew 4 --player careful --log`
for a full party, or add `--charts DIR` to follow the same saved shore.

A companion still outside the stonework follows distance along the
surveyed road when the leader enters a bay. Crossing each long segment
4.25 m past its start must keep the next step ahead. The old nearest
corner rule could turn a follower around forever on an 18 m leg.
[Reynolds on path following and avoidance](https://www.red3d.com/cwr/steer/gdc99/)
informed the projection and choice of an open side. The measured
doorway and the existing contact probes decide which steps can fit.

The simulation saves the watched foe slot and last observed horizontal
position in the companion’s existing mind. A wind-up commits to that
opponent. The leader’s seat remains the travel goal. Issa’s height
sets her shoulder and arm reach, and her spear extends 1.45 m beyond
the grip. The authority and the drawn thrust aim at the same torso
height. Interpose a sailor, hide the target, then try the same late
arrival without the interruption. Check the newcomer stays unharmed,
the point reaches the original target and a reload one tick before
contact gives identical bytes.

A linked pair pursuing the same sailor must keep two body radii
between their centres. Stop the front one for 24 ticks, restore ten
ticks into the stop and compare the finish. Both must still be able to
strike. Separately, let the second reach a fallen partner, then deny
that rescue by bringing both down. Keep the chase, the bystander’s
decision and the actual injuries in the review, including failed runs.

## Leaving a roadside hide behind

Run `./lab check run blinds 7 8 9` or supply the three chart files.
With the hunt active, follow the ordinary road from the ship and listen
for eight seconds at the first gate. Record each pursuit from a blind,
the greatest step and how many came home. Replay the same inputs from
the first close pursuit and compare the entire end save. From that
checkpoint a second sailor who stops on the road must still come under
attack. Those are regression cases for a long pursuit. The route and
the expectation of a fight are confined to this test. On another
island the crew may never disturb a lookout, or may fall on the way in.

## Late callers at the woodland shop

Run `./lab check run hut 7` or substitute a saved chart path for the
seed. The ordinary visit follows the road from the ship, buys a bell,
reloads inside and walks back. The separate overnight fixture changes
only a quiet visitor’s call, repeats it outside the rear wall, then
rings the real counter bell and blocks the aisle during the return.
The same steps, voice sources and saved bytes must survive a reload.

The furnished room owns Sedge’s travel in its existing spot byte. Zero
still means serving at the counter. The day clock and what Sedge sees
or hears set her goal. The body and foot sounds follow the distance
she actually covers at 30 Hz. The motion check samples at 60 Hz,
measures the grip at the bowl and spoon rack, and checks the pillow
against the sleeping head. The light test traces the one lantern from
its glass to both ends of the bolster. The separation of decisions,
travel and pose follows [Reynolds on steering](https://www.red3d.com/cwr/steer/gdc99/).

## The answering gesture

Run `./lab check presentation people counter day sleep`. Follow the sleeve
past the hip through a greeting, an interruption, walking, sitting and
standing. `Dressed` takes the low fold of each shoulder loop, the loaded
case dimensions and the back of the fitted coat in metres. It turns the
load behind the belt at dressing time. The strap and the bag keep a
common attachment as the pelvis turns. The check projects the posed
sleeve and sling into that moving box. A 2 mm margin distinguishes an
attached loop from a free arm. The oar sweep, held tools and mattress
still have to clear the dressed traveller.

Follow `./lab check journey --seed 7 --ship` and repeat with `--inn`.
An occupied bed lets the wearer unshoulder the case. A bench or a fall
leaves it on. `BodyMotion.Clothing` keeps the bag off until the person
has risen. `FitBed` uses the support heights in metres from the clothes
actually worn, including armour bought since boarding. Test each berth
in all three outfits, compare with a fresh join and check the hips
against the mat. Include the shopkeeper's packed figure. A sleeping
person resting on a satchel used to pass the mattress check.

`HumanCall` supplies the mouth opening on the same breath as the vowel.
The test compares the lower lip with a silent twin at fixed expression
and head angle. It measures the final weighted skin, after several joints
have shared the motion. The scale of the movement follows [the review of
orofacial control in speech](https://journals.sagepub.com/doi/pdf/10.1177/10454411920030030401#page=6).
Opening is stylized and varies with the shape of each face.

## Calling a merchant back from the fire

Run `./lab check run carts 7 14 21` or supply chart paths. Each test
keeps the cart, terrain, stock and caller in place and varies the
remaining burn time or a single call. On 7, step aside after a blocked
return, reload mid-walk and compare the signed footfalls, the final
checkpoint and the actual speaker. A buyer facing only an empty cart
beyond talking distance cannot open trade. On the surveyed 14 also
inspect the high-water pan and handrail. On 21 one isolated trading
pitch has no safe walk to a fire.

The third edition measures a clear walk of up to 2.66 metres in the
same court as the cart. High-water supports use the highest measured
bank under each fixture, the 0.85 m surge and 0.13 m of freeboard.
During play the existing person byte records progress, a pause at the
cart or a commitment to come back. Zero means at work and the departure
bit is reserved. Hearing, sight, the cold and nearby traffic decide
whether to stay or move. Only completed travel sounds a footfall.
Body checks at 60 Hz compare the laden feet against ground heights at
the individual soles and both hands against the fixed bindings.
Previously issued plans keep their original trading positions and fires.

## A rival at the provisions table

Run `./lab check run stores 7 8 14` or pass paths to saved charts.
The first page of each pair runs from the camp, including failed
searches. Keep both the issued and current surveys. On the earlier 7
a hive held two lots of honey. The first dawn used to remove both
with the nearest player 158 m away. On a later survey the same seed
brought the traveller home empty-handed.

In edition three, `Scavenger.Fit` joins the camp and store spurs to
the actual bends of the freight road. An existing byte identifies the
next turn, so the last complete junction bounds a long search. The plan
supplies a walk, without telling its walker where food remains. The
sightline, fog, smoke, noise and the traveller’s own position determine
what is noticed. Only a clear reach at the upper shelf can transfer its
lot. The lower shelf, coins, footpath access and the Tideglass keep
their own rules. Older editions retain their original dawns. Loading
an occupied expedition never inserts another person.

The existing rival mind records the observed place, travel, load and
count. Its signed clock saves the walking cycle when positive and
blocked ticks when negative. The 30 Hz room uses measured travel, grade
and step length in metres for footing and sound. In the 60 Hz body
check, compare the soles with the terrain, the two palms with the
parcel and the dropped lot with its floor. Replay one checkpoint with
and without a call, then let the visitor get there first. Block the
return, leave, and recover a load after a blow with open and full
storage. The same parcel must change hands just once.

A runner can be heard beyond the usual 11 m of daylight sight.
The traveller on an unfinished search checks where the last sound came
from. He backs off for up to two seconds if the road leads away from
it, then listens for a second. Compare successive sounds from his
current footing so his own retreat cannot make a pursuer seem to
move away. Being seen up close, continued pursuit, a wound or a
parcel in hand gives him a reason to head home. The earlier saved
homeward decisions still turn towards camp. The temporary withdrawal
keeps the outward turn and the existing state timer.

The same traveller can see a living hound on the way to a store.
Use its real reach or lunge in metres plus the traveller’s radius.
Brake over the remaining distance using the approach speed and grade.
Allow two seconds at the edge of that space to see whether the hound
moves off. He leaves quietly if it stays. Remember the animal he saw
there and keep an unvisited store worth trying the next day.

The sight fixture compares open ground with a generated solid and a
bank at 3.8 m. It reports when a bank was unavailable. A second fixture
adds one guard on a clear leg, restores during the wait and checks
that removing only the guard lets him resume the same visit. Preserve
an empty-handed return too.

For the songbird, compare the same six seconds on a clear road with
and without using the pocket item. Keep both hounds in the world and
reload while they listen. On an edition 3 plan the same clock in
the hound’s saved mind gives the sleeper 0.3 s to rise and another
0.3 s to push off after it faces the first usable step. Its head
follows the sound while its feet wait. Stop the song or move it out
of earshot before the animal stands and check that the route is
cancelled. An animal already on its feet can move immediately.

Wind the key once on that same tick. Check for one click at the hand
and the first note 20 cm above the placed toy. Subsequent notes use
the remaining spring time, including after reload. Move a resting
hound across the horizontal 32 m hearing boundary. For a human
listener at the inner position the ordinary mix still uses the full
slant distance, sound screening and 343 m/s travel time.

Their feet and bites share the same swept body clearance as the rats. The first can stop within 1.2 m of
the sound. A second can stand one body width further back
when it can see the first up close. Check the minimum gap, the final
bearing, stillness and the saved position each heard. The fixture
reports if it could not find a clear 14 m stretch.

For the hound, `./lab check foes --bodies` measures the bottom of each
pad at 16 headings across a 42 percent grade. The four rest positions
give the fore and cross slopes and mean height under the posed body.
It stands behind its attack centre, so sampling only at that centre
could bury both hind feet. One plane approximates the patch. A stride
over a ridge can still lift or sink one toe. A deck standing two metres
clear must stay level. The fight reel and Studio pass the same surveyed
island to the feet that the trial used for the chase.

Use the two observed positions, yaw and elapsed ticks to enter a run
already in motion. Along a bend the hind feet sweep a wider arc
than the shoulders. Include that sweep and the measured climb in
each stride. Keep the last loaded sole in the new plane until it
lifts, limited by one pad length and the ordinary reach of the leg.
This approximates a rolling paw as a single point.

Keep the original arrival and attack measure in `foes --reel`.
Separately, on a straight or turning approach, count every pad that
remains down on consecutive poses. Divide its horizontal drift by
the distance the animal covered in those same intervals. Retain
both the largest slide and how often any pad touched. The trial
covers 1.1 to 5 m/s, grades to 42 percent and turns to 3.1 rad/s.
Observe at 60 Hz with one or three ticks between updates.

The [foot lift and impact analysis in Johansen’s locomotion study](https://runevision.com/thesis/rune_skovbo_johansen_thesis.pdf)
informs the hound’s landing sounds. A paw must rise by half the pad
height, then return to within 8 mm of its resting height. Its sole has
to be within a pad’s height of support. The existing footstep probe
reads the actual grass, track, water, stone or timber under that paw.
Pressure scales with stride speed, with more weight on the forefeet.
Those thresholds and weights are game choices. Only a moving hound
or a raised foot within 16 m needs posing behind the listener, where
a boot strike at that range already has about 4 percent of its close
gain. No landing changes what the animals or people know.

Compare walking and running for three seconds in `foes --bodies`.
The sampled motion can miss a very short plant at 30 Hz. Count
all four legs, compare 60 Hz, and retain the dog at rest. In
`cover --seed 7 --count 1`, compare a pad on the boards, stone
sill and soil outside a real building with a boot in the same spot.

Compare a silent passer, a call from the verge, a second call after a
reload and a call from the way back. Check whether the second signal
still carries over the ground from the new stance. The slowing step
follows [Reynolds on arrival](https://www.red3d.com/cwr/steer/gdc99/).
The eyes lead the body into the turn, following [experiments with
standing turns](https://pubmed.ncbi.nlm.nih.gov/28884336/). The
reaction times are game choices.

On the old 8 a sleeping traveller occupied an entire turn. Keep the
unrewarded visit to the guarded store and check passage past the
sleeper as separate outcomes. Approach braking and the tangent around
a resting neighbour adapt the arrival and obstacle avoidance in Craig
Reynolds’ [Steering Behaviors for Autonomous Characters](https://www.red3d.com/cwr/steer/gdc99/).
Each step still has to clear the terrain, bodies and walls.

## Shipped pages and session diagnostics

```sh
for pages in content/islands/*; do
    dotnet "$checks" foundations --index "$pages"
    dotnet "$checks" life --index "$pages" --seed 7
    dotnet "$checks" bridge --archive "$pages" --seed 7
done
out=$(mktemp -d)
dotnet "$checks" bridge --seed 7 --voyage --frames "$out/crew"
dotnet "$checks" room --codec "$out/crew-transfer.frames" 4
dotnet "$checks" room --frames "$out/crew-walk.frames" 4
```

For a directory, `bridge --archive` reads the requested ID and its unsigned
successor from `islands.index`. It verifies both pages, builds a temporary
two-page index and room envelope, then exercises both readers and the
first-install trial. A missing page fails. The file form accepts a current
room pair next to its matching two-page index and uncompressed pages.

`bridge --voyage` checks two local clients across departure and room restarts.
Use a new frame prefix for each recording. The files contain public snapshots
with little-endian 32-bit lengths. Add `--window RUN TICK` to record a matched
20-second window. `room --codec` measures encoding and decoding,
`room --frames` adds loopback transport, and `room --measure` provides a
synthetic workload.

## Baked art and audio

```sh
dotnet build tools/ingredients/Ingredients.csproj -c Release --disable-build-servers -m:1
out=$(mktemp -d)
dotnet tools/ingredients/bin/Release/net10.0/Ingredients.dll stage "$out/StreamingAssets" --cache "$out/cache" > "$out/receipt.json"
pin=$(python3 -c 'import json,sys; print(json.load(open(sys.argv[1]))["sha256"])' "$out/receipt.json")
dotnet "$checks" ingredients "$out/StreamingAssets" "$pin"
dotnet "$checks" presentation --timbres "$out/StreamingAssets" "$pin"
```

The SDK builds both executables without a package feed. The example uses
Python only to read the index digest from the workshop receipt.

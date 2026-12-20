# A day's work at the port

## Work follows a place

The [FAO landing guide, §3.7](https://www.fao.org/4/t0388e/T0388E03.htm)
separates unloading and sorting a catch, repairing gear and servicing boats.
A fisher can handle the catch while a sailor watches the approach and tends
lines at the same quay. The [IMO summary of watchkeeping, rules 5 and 6](https://www.imo.org/en/ourwork/safety/pages/preventing-collisions.aspx)
connects lookout and speed to local conditions. Here that informs a shore
watch. Keep feet on supported ground. A forecast or a glance at sea cannot
land a fish.

[Indiana DNR's scouting guide](https://www.in.gov/dnr/fish-and-wildlife/wildlife-resources/animals/white-tailed-deer/deer-scouting-basics/)
describes reading tracks along the paths between food and cover.
[OSHA's logging example](https://www.osha.gov/etools/logging/site-safety-health-plan/example)
grounds a woodlot inspection in wind, neighbouring trees and escape space.
A hunter can pause to read sign and watch the edge of a known range. A
forester inspects standing timber from the surveyed camp. A colony record
establishes habitat. It cannot tell anyone where a living animal is today.
Neither inspection kills an animal, fells a tree or pays out a second set
of seasonal goods.

## From address to action

* [Town](town.md) records the occupied bed, one-based parent workshop,
  source cell and ordered occupation trail in geographic metres.
  [Market](market-life.md) owns the job by resident ID. Keep the issued
  six-way trade, income, stores, household size and carrying ability.
  At mount, join `Market.For(island).Role(id)` to the resident's parent
  workshop and its trail with subtype `id + 1`. Check both ends in the
  island frame. Vacant ports retain a visiting supplier. Charts without
  a ledger keep their six-way work decisions.
* Life owns the 30 Hz decisions. Allow for the walk out and home, contact
  at the station, weather, effort, meals, daylight, local interruptions
  and a queue at a shared gate or landing. Use metres and seconds for
  travel, kilograms for actual goods and ticks for delay. Check the
  shoulder sweep, extra basket width, sight and reach before work.
  Only the assigned farmer cuts the crop and fills the rack. Only the
  appointed seller attends the counter. Keep the payment box available.
* The room already carries position, heading, gaze, pose, phase, foot
  velocity and load. Animate hands from the work under way at that
  address, with a return to ordinary movement when interrupted. A gesture
  cannot create a delivery. Preserve the saved path, unfinished work,
  interruptions and individual streams in the existing LIFE record.

## What a visitor can see

The workshop joins the door, final bend and resource in one coordinate
frame. Use the occupation trail on departure, rechecking support, clearance
and nearby people on each step. Leave room for the next person to work at a
shared stop. Allow for fatigue, load, the length of the way home and a
reserve before dusk. The reserve grows from 22 to 82 seconds with exposure
to predators, estimated from local safety and predator density. A short
pause between bouts leaves the last two seconds for handling the goods.

Before accepting a parcel late in the day, allow for the loaded walk,
unloading, and the walk home empty. Basket width changes the first route.
Weight adds 2.6% per kilogram to its level travel time. Use the same 28%
allowance for wet slopes, turns and traffic on both measured legs that
the initial straight-line estimate used. The carrier can still be caught
in a queue. Once loaded they finish the trip, keeping any miss or delay.

| Household role | Activity and limits |
| --- | --- |
| Miller | Sift at the mill, looking towards the wheel. The meal shelf affects handling time. |
| Innkeeper | Work at the assigned stall, then take food to the kitchen when available. |
| Fisher | Sort the catch at the landing. Water, weather, shoal yield and remaining carrying capacity limit kilograms. |
| Shopkeeper or merchant | Use the surveyed approach to the counter. Price, available stock and the customer's own choice govern the sale. The two sellers have different serving strokes and time budgets. |
| Gardener | Tend the plot, bringing water and taking ripe grain on to the mill. Soil suitability changes tending time. |
| Farmer | Walk to the holding. The assigned farmer also brings hay, feeds the flock, checks water, reaps ripe grain and carries it to the mill. Helpers inspect the rows and run errands. A green crop gets an inspection and a recorded miss. |
| Sailor | Tend lines, then walk to a lookout 90 cm in from the end of the pier if there is time for both legs. Return on foot when the watch closes. |
| Hunter | Read sign low, then scan across cover according to local game and predator pressure. Report back in town. |
| Forester | Sight along the source tree and check downwind. A cleared woodlot shortens the inspection. |

The water check uses positive depth at the fishing or approach cell, local
wind speed times exposure below 5.5 m/s and rain below 0.85. These are
tuning values for an exposed workplace. The watch and catch are separate.
Opening a sea lane creates no goods. Meal and fish can restock the public
counter only after the carrier delivers at market and the kitchen keeps a
kilogram. The ledger still owns the pack type and starting supply.

## Hands and sleeping places

`WorkObservation` reads the existing confirmed actor pose, identity,
velocity, load, attention and phase against the mounted address. A visible
unladen person tending at their own station can use the role's gesture.
The sailor can also tend lines on the pier. The hips shift as the knees
bend, and the leading hand follows the resident's preference. A change of
job releases the gesture. [Two-joint inverse kinematics](https://theorangeduck.com/page/simple-two-joint)
informs the reach and bend limits. The portable hand check measures wrist
and elbow centres during active work. It cannot certify every loose cuff
against a wall. The motions use the existing hands without adding a
separate tool mesh.

Boots meet the mat while standing in the room. The support follows the
observed position and eases over the mat edge across one boot length
(28 cm). The floor remains the authority's walking surface. Only
confirmed sleep at the resident's own bed engages the lying pose.
The [illustrated sequence for getting in and out of bed](https://dorsetpain.org.uk/SiteUploads/45/Uploads/B6.3%20Getting%20In%20%26%20Out%20of%20Bed.pdf)
informs the seated transition and bracing hand. Turn, lower the hips, extend
the heels and settle the shoulders before closing the eyes. Reverse on
waking. A cut can start directly in the observed pose. Measure the dressed
body once at fitting, then support the hands, backs of the sleeves, boots,
coat and hair while the chest breathes. `Interior` supplies the world axes
and elevations of the 2.08 × 0.94 m mat and 0.36 × 0.62 m pillow. Earlier
centred addresses retain the inward axis and the shorter 1.90 × 0.84 m
roll from `StreetFronts.Entry`. The mat rises 54 mm above the floor.
The pillow crown rises 153 mm and sits 738 mm towards the head. The
room depth can shorten the roll. Keep the pillow 212 mm from that end.
Fit the head to the old pillow's curved surface once per outfit. Use
the actual foot end to limit heel travel and let the knees bend. This
pose has no authority over a trip, sleep, stock or a save.
The [face and tailoring checks](faces.md) cover
the eyes, skin, hair and clothing that sit on the solved joints.

## What could disprove it

From an isolated export run

```sh
export DOTNET_PROCESSOR_COUNT=2
./lab check life
./lab check life --occupations
./lab check presentation
./lab check world --epochs --seed 0 --count 20 --archive --day
./lab check life --survey 20 --pairs 10
./lab check life --survey 18446744073709551615
./lab check world --epochs --seed 16 --day --market
```

* Check the door crossings, distinct address and face, plotted travel,
  contact height and sight. Require at least 30 ticks of unladen,
  stationary daytime work at each resident's own station. Check the
  attendant's walk, hay, shelter, mill and return through night into dawn.
  Track consecutive stopped ticks separately from total delays. A stop of
  45 seconds during a trip fails the watch. An earlier unlayered
  census keeps its original tending check. A deserted port must still sell.
* Fork a shift from identical bytes. Keep beds, identity, capacity, stock,
  crop, approach and wheel drive unchanged while varying a single source.
  Call from nearby and replay the interruption. Compare events and bytes
  through resumption. Close the waterway while the sailor is already out
  and check support all the way across the landing edge. Check a second
  day with a recovering crop. Advance only the clock after a real catch.
  The same kilograms must reach the market once, with a recorded miss,
  a walk home after dark and identical replay from the laden checkpoint.
* Interrupt a turn towards sleep, resume after a cut and replay a wake.
  Check registered poses against the measured surface of the outfit using
  the two-bone skinning weights, including both sleeves and heels, at
  30, 60 and 120 Hz. Replay all 18,960 warmed frames as one isolated
  allocation check, comparing each final pose. A retained array must
  fail the zero-byte limit. These checks cover portable observations.
  Review shadows, silhouettes, the live mix and frame times in the
  packaged game.

## Observations

On the 20 original public surveys from `93e75e0`, only 146 of 286 workers
ever tended within 83 cm of their own address at work. All 19 millers, 14
hunters, 16 foresters and 91 farm helpers missed the station. Mounting
those same pairs on `c6a050d` produced 286 measured visits, between 4.8
and 138.9 m from bed along the actual walk. All returned by tick 19,200.
There were 831 deliveries, 207 residents ate and ten misses remained.
The worst total delay was 645 ticks. Ten original pairs and the later
garden pair re-encoded identically, as did 81 earlier LIFE sections at
mount. Six continuations replayed through dawn.

For the new surveys at `c6a050d`, the public day watch on 0–19 and the
paired survey on 20–39 followed 596 workers on 39 inhabited islands.
The deserted island kept its supplier. All 596 reached work, walking
4.8–195.1 m before first contact, and slept by tick 19,200. Across
1,689 deliveries, 422 residents ate and the watch retained 40 misses.
The longest stop during travel lasted 241 ticks (8.03 seconds). The
largest accumulated delay was 795 ticks (26.5 seconds).

* On seed 1 the resident numbered 19 lost 13,283 ticks beside the water.
  The 35 mm cruising step passed, but the 2.61 mm first step from rest
  landed too deep. Test both before committing the edge. From the stalled
  tick 17,700 checkpoint this person walked 45.25 m home with the 599
  ticks already lost still recorded.
* On the later seed 3 the water carrier stood 77 cm from a plot, 81.3 cm
  below it. The worker missed the 80 cm contact limit. Closing the gap
  under the same traffic rules enabled the delivery. From tick 17,000
  the basket arrived, delays rose from 6,934 to 7,025 and the worker
  reached bed at tick 19,200.
* At `9d91d33` the seed 1 hunter stepped back 56 cm at a call and resumed
  after 79 ticks. Removing game sign shortened the inspection from 396
  to 276 ticks. Raising predator pressure shortened it to 366. Clearing
  the timber shortened the forester's visit from 640 to 220 ticks.
  Either an empty shoal or a dry approach reduced the fisher's load from
  4 kg to zero. The sailor turned back 5.01 m out when the watch closed
  and walked ashore in 189 ticks with one recorded miss.
* On seed 16 at `18f70d1` a farm helper took 4 kg of water for the inn
  with 124.8 seconds to dusk. After finding the detour the forecast cut
  the travel allowance to 12%. The 20.90 m loaded route and 66.68 m walk
  home cost an estimated 117.38 seconds. The actual trip took 160.3.
  Keeping the original allowance raised the estimate to 131.15 seconds.
  The helper went for a meal empty-handed. All 22 residents were in bed
  by tick 19,200. Deliveries fell from 83 to 80, the number who ate rose
  from ten to eleven and one miss remained. Restoring the old tick 16,000
  save after collection still delivered all 4 kg and brought the worker
  home at 20,265, 165 ticks into night, with all 552 delayed ticks recorded.
* Where the mill lane narrowed against the water on seed 24, a 50 cm
  search grid missed space for two lines of traffic. After half a second
  stopped, refine the next five metres to a 25 cm grid. With the same
  ground, crops, roster and shoulders, total delayed ticks dropped from
  27,085 to 3,672, misses from 126 to nine and deliveries rose from 34 to
  38. The nearest pair stayed 59 cm apart. Flooding the passing space on
  a measured test lane still blocks the loaded walk.
* On 42 at `f1c0406` a carrier with 7 kg of grain met the opposite
  stream less than six metres from the mill. Only longer routes tried
  the finer grid. Applying that search to the last few metres too
  reduced the longest stop from 1,065 ticks to 510, misses from 85 to
  25, and total delayed ticks from 22,151 to 10,275 on the same chart.
  Deliveries went from 45 to 55 and residents fed from 13 to 12. On the
  new shaft layout at `e0acf5a` the same change reduced the worst stop
  from 149 to 59 ticks and misses from one to zero. All 47 deliveries
  still arrived. The watch recorded 13 residents fed instead of ten.
* In one line of grazing animals on seed 0, two ewes bleated but chose
  retreat points inside another animal. Screening each direction against
  local bodies let them move 1.45 and 1.88 m in the next second. A separate
  bystander test replays the escape and checks the quiet control.

On the body checks at `74a34bb` the ten work strokes kept wrist and elbow
centres within 229 and 251 mm of the root on 16 builds, inside the 265 mm
shoulder radius. A separate 1,024-outfit study sampled the seated turn
and settled poses. The widest sampled half-span was 451 mm. Max absolute
gaps were 9.14 mm at the pillow, 5.14 mm at the shoulder, 9.50 mm at a
sleeve, 1.37 mm under a hand and below 0.01 mm under a heel. The deepest
overlap was 0.63 mm. These measurements sample dressed surfaces at
selected instants. They can miss contact between samples.

On the first turn from standing, shoes initially sank 69.7 mm through
the mat. At `f1c0406` a separate sweep of 36 dressed bodies measured
less than 0.01 mm of overlap over the first quarter-second. On the
286 issued sleepers and the same residents on synthetic wall-side
mats, the largest settled gaps were 9.89 mm at the pillow, 4.95 mm at
a shoulder, 8.91 mm under a sleeve, 1.36 mm under a palm and below
0.01 mm under a heel. The synthetic placements exercise both wall
orientations. They do not test travel through a newly fitted room.

Checking the older roll separately exposed a 68 mm boot overhang.
The flat pillow estimate also left up to 27.58 mm under a head on the
38 installed islands. The check now measures the older pillow's two
triangles per panel independently of the fit. Across the 444 installed
residents the maximum gap fell to 2.50 mm, with at least 21.99 mm
remaining at the ends and 22.57 mm at the sides in the settled pose.
The support is the top of the mat. The model does not deform its cover
or simulate compressible cloth.

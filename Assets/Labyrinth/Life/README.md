# Village life

Each active household has a distinct address. Residents wake in bed, walk through the measured opening and choose jobs according to work, household stock and local observations. A trading boat can still offer supplies at an abandoned port.

## Authority

Construct one `Labyrinth.Life.Village(IIsland)` per island. At 30 Hz, after admitting the crew's commands, call `Step(ulong tick, int clock, ReadOnlySpan<Sailor> crew, ReadOnlySpan<Command> intents = default)`. Both spans use seat order. Skip a paused tick. The authority owns the clock, presence, grip and rewarded state.

An `ISettlement` supplies the stable roster, individual tenancies and occupations, attendant, wheel drive, field trailhead and grazing patches. `Resident.Id` identifies the person. `Resident.Home.Plot` identifies the building. On an island with only plotted uses, the village assigns up to twelve active households, reserving specialists first and preferring nearby, accessible doors. An abandoned port keeps its buildings and loses its tenants.

On a layered port, `Resident.Role` comes from `Market.For(island).Role(id)`. The one-based parent of the town resident gives its workshop, resource cell and workplace. Mount the ordered occupation trail in the island frame. The same six-way `Resident.Occupation` still governs household goods. The read-only job and trail stay on the chart. A save contains the active destination, bends, service progress and interruptions. See [a day's work at the port](../../../docs/epochs/occupations.md).

On a working wharf the occupation trail ends at the landing. Fishers check lines there for a second, then walk to open water between piles. The village assigns clear rail bays in household order, skipping house floors and allowing basket clearance. The surveyed shoal, depth, wind and rain still limit each catch. A fisher carries the same kilograms from the rail to the splitting table and on to market. The hands keep the basket during sorting. The table changes neither weight nor ownership. Only delivery adds food to the market and can refill a matching pack. An issued pier without houses keeps its landing routine.

The same bay supports more than one way to fish. A portable lift net
needs an open drop below the rail. Check the width of its hoop and
49 cm of still water. Where a shelf gets in the way, try the shoulders
of the opening for a short weighted leader. Check a full period of high
swell and the channel current. Otherwise measure a clear handline cast
up to 18 m, including the intervening bed and pier sheds. New wharves
keep only reachable posts. The earlier charts retain the order of their
assignments. These measurements mount once per island in `LiftNet`.
The methods follow the FAO descriptions of
[portable lift nets](https://www.fao.org/fishery/geartype/isscfg/05.1/en)
and [handlines](https://www.fao.org/fishery/geartype/248/en). The game
approximates the cast with a rising arc and a straight retrieval.

`Service` supplies progress from work remaining on that shift. The right
hand braces a short staff while the left pays out and hauls. A call can
interrupt the work. The fisher keeps a wet line while stepping back.
The passing water beneath the hoop or float determines the dip and
withdrawal. Only crossings sound, through the existing splash contact.
The mesh stays shut until a confirmed pickup. A fruitless attempt uses
the same strokes. No new draw allocates catch, and no inventory changes
when a player hears a splash.

Each occupied sailor address with a freight house starts with one kilogram of imported meal at the store in place of its former kilogram of market fish. This models one opening shipment. It does not replenish at dawn. A sailor after watch or a carrier visiting the quay can check for freight. The first carrier to finish handling at the store takes what fits. Others may come away empty. The store uses the existing quay inventory. The saved destination distinguishes the bench from the market, with the approach through the aisle in the saved path. Work, footsteps, delay, collection and delivery use the same contacts and events as other errands.

At a shared board a laden carrier who sees another basket closer to the working spot makes room along the slab. The offset allows both shoulders, baskets, personal space, walking clearance and the last 12 cm of hand reach. Equally near arrivals use resident order. A worker still handling a parcel keeps the spot. At the door the waiting carrier checks both edges between the padded jambs. A stationary neighbour can close that opening, and the carrier can resume as soon as a side clears. All of this uses the last observed positions. The turn costs time and uses the ordinary walking contacts.

A catch keeps its existing handling time. The service clock divides the saved ticks remaining by the original duration, including the worker’s random draw and five ticks per kilogram. That gives a single set-down, sort and lift. The transmitted tending phase and gaze identify the job at the splitting table on either rail. Both palms close over the wicker until it bears on the planks. The body shifts over planted boots and hinges at the hips, and one hand sorts while the other steadies the rim. On interruption the arms return to the load. Clearance for the basket comes from moving the cutting board and larger fish to one end of the table.

A fisher can carry meal from the store as well. Observers see a covered basket until they witness a pickup at the fishing rail or see the fisher open it at the fish board. They remember the open catch while that same load stays in view. A late observer who missed the work sees the cloth. The small silver fish are representative of the contents. Mass, service and the eventual sale stay with the authority. Birds use the measured rim on the board and a height-based estimate between contacts. `./lab check presentation day` checks both rail sides, the adult height range, the last 12 cm of approach, palm travel and the unloaded and freight controls.

Run `./lab check life --quay 7 8 0 32 11 19 1 18446744073709551615` for one undisturbed day per survey. Compare kilograms caught, split, unloaded and received with delays and missed trips. The first catch also forks into a night delivery and replay. On 8, call once from the occupied fishing rail, restore during the retreat, and compare both lifts and the energy of the same splash nearby, at 38 m and behind masonry. On 10 and 18, include the shallows and the last loaded step away from the float. On 7 a visitor occupies the table stance, then leaves after a checkpoint. The catch stays with its carrier until market service. On 8 compare a clear table with a visitor who steps away after four or seven seconds. Restore at departure. Check each loaded pair's separation, the work positions, the mass retained and the individual contacts through the last parcel leaving the board.

Farm helpers who share a drill estimate the walk from their own door using chart metres and individual pace in m/s. When two arrivals overlap, the later walker can sleep through the overlap. The estimate allows the minimum four seconds of tending per hand and keeps daylight for travel. It ignores traffic, weather, extra tending on a mature crop and differences in time spent leaving the house. It grants no right of way. The chart and the resident's pace reproduce this estimate on reload.

On a chart with a job ledger, a hungry householder who finds no meal at the inn checks what ran out there. A carrier can bring water from the well unless their bucket belongs to the garden. With water left, they try the market for a kilogram of fish or meal. A regular kitchen carrier still brings a bulk load. The resident remembers the last water count and the time since visiting. Nobody knows the current market inventory until reaching the shelf. A recently emptied shelf discourages an immediate return for 23 seconds. Another diner can take the last portion first. The kitchen consumes one kilogram of food and one of water per meal. The expedition's packed provisions remain separate.

The attendant follows `ToCounter` from the occupied door to the seller's stance, then walks it in reverse. A saved destination identifies the next turn. A person collecting goods needs space for their shoulders and another 5 cm for a basket before anything leaves the shelf. The loaded walk uses that same clearance.

Pass a fifth argument, `new CargoObservation(position, y, grip, holder)`, for a physical item. Read `Claimant` after the step. A value of −1 means nobody proposed a claim. Resolve competing hands in the voyage authority and supply the actual grip on subsequent ticks. Omit the observation when no claim or carry is possible.

After excluding occupied hands, terminal states and obstructions in the physics scene, call `Offer(sailor)` for the counter in reach. It returns `SupplyOffer.None` outside the customer's stance, sight or facing. At the counter it returns `SoldOut`, `Packed`, `TooDear` or `Buy` in that order of priority. `CanBuy(sailor)` tests for `Buy`.

Call `TryBuy(seat, ref buyer)` once per admitted use in seat order. A successful purchase debits the buyer and one parcel from `Stock`, supplies 120 seconds of work and emits a sale. The expedition owns consumption. The box accepts payment during the attendant's meals and sleep.

In Unity, retain the disposable returned by `village.Attach(world)` on the simulation thread. This mounts `Inhabitant` plus `Villager`, `Livestock` or `Martin` per body in the authority's Entities world. The same step publishes component data without a second clock. Dispose the lease at island changes and on cancellation.

## Passing at the door

A walker leaving a fitted home checks the last leg against the people
in view. If someone occupies the single opening, look for room a metre
to either side of its centreline, at least 1.14 m inside. Walk to the
clear side and wait there until the return to the opening and the way
out both clear. Keep those bends on the existing saved footpath.
A casual greeting can wait until clear of the doorstep. Someone meeting
actual shoulder pressure on a stool can get up and seek another place.

In the narrower passage between the beds and the door, the person
already on the way out goes first. A returning householder and their
relatives share the same check within 2.2 m of the approach. On 38 the
owner used to walk in while a relative was leaving. They met at the
inside turn and a third person waited outside until morning. The tavern
day check follows these meetings through a save and measures the nearest
distance and the times each person clears the opening.

At a shop the customer still needs the turn towards the counter.
The home takes the side of that aisle from the fitted service bay.
Retreat as far as the inside turn, clear of the leaf, then prefer the
other side when there is room and the route back is clear. In
`./lab check journey --seed 9 --shops` the keeper heading for market
used to stand across the buyer's path for a minute. On 10 the keeper
was fetching water. Replay both services, including the smith's
purchase, reload and exit.

In `./lab check world --epochs --seed 7`, obstruct the first departure
for five seconds, reload during the wait and compare the two departures.
Repeat `./lab check journey --seed 5 --inn` on 0 and 13. The first two
hunts originally trapped departing family members against arriving guests.
On 13 a later arrival found somebody sitting in their way for a minute.

## Inside the common inn

The most visited kitchen in the chart supplies the outside tables,
the service shelf and, where the stair leaves room, the indoor bench.
The keeper walks round the counter from their own bed. Allow 18 seconds
plus one per household, up to 24 households, before the usual work
variation and handling time. They still need to buy supplies, eat and
return home. A hungry visitor who sees the keeper through the entrance
can go in. A porter can also take a delivery straight to the counter.
With an occupied aisle they can still use the kitchen shelf at the door.
Both transactions use the same kitchen stock.

Forecast a trip to the well or market from the actual service position.
The counter turn, aisle and threshold consume time before the street
search starts at the outside approach. The same bends go on the worker's
footpath. On 8 the former street search from behind the bar returned
infinite distance with over five minutes still available for a draw.

A family member who picks a place outside can look in from the yard.
They call at the door, look for a free place, walk around the table
and sit back onto the bench. Keep two shoulder routes open along the
same piece of furniture. A guest waiting in the yard of a fitted inn
can greet someone in sight. To drink, they first need to get inside and
settle on the bench. The kitchen reserves one litre of water per remaining
portion of meal or fish, with a minimum reserve of two litres. Another
litre supplies one jug for a guest and at most one companion. A seated
guest who arrives before the delivery waits with an empty cup.

After handling a parcel the keeper can go back to work. At the kitchen
they count the fish, meal and water and check the seated guests they
can see. A guest with no spare water to drink is a reason to visit the
well. An empty shelf is a reason to check the market. A failed trip
leaves a 23 second memory before the next check. Each porter still has
their own observations, so two people can bring the same missing item.
Allow time to walk back around the board before going home at dusk.

A keeper with free hands can notice someone putting down an empty cup.
Both people need a view across the room, within nine metres in dry air.
The guest waits a second and checks again before answering. Seeing a
visitor at the table or hearing a new call can change that decision.
The existing partner, glance and attention carry it through a save.

The counter edge, finished height and position of the bench come from
the fitted room. The keeper works from the kitchen side with one hand
on a doubled cloth. The other hand can lift to a guest while the keeper
turns. The work phase drives the stroke. The observed voice shapes the
gesture and mouth. Both people aim at the same eye levels that allowed
the exchange, once the guest finishes drinking. The cloth and the
gesture are local to the pose. They consume no stock or saved time.

The hand targets use the existing two-joint solve, informed by
[Holden’s account of two-joint IK](https://theorangeduck.com/page/simple-two-joint).
A relaxed grip placed at the board still left an air gap on 8. Fit the
open fingertips to the 19 mm fold and the supporting hand to the wood.
The tavern check samples the skinned fingers, watches the planted hand
through a turn and verifies release on taking a load. It exercises the
full stroke at 30, 60 and 120 Hz and both ends of a real exchange.

For a visiting family member the remembered amount at the inn counts
helpings received at the current place. Zero means none, one means
their own portion and two includes one for a companion. An unfinished
jug leaves with its guest. A householder still records the litres in the
kitchen. The drinking job and motion phase cover the four seconds from
reaching to putting down the empty cup. A spare already poured at an
older table can still pass to a neighbour. In an earlier checkpoint
an idle guest and one with an empty cup could look identical. Both
keep their seat and leave the cup down until a new visit, without
another charge. A pair can converse even when the kitchen is dry. They face one another and take at least a second
to listen before replying. A nearby visitor can call to the nearer guest.
The guest swallows first, then answers if the caller is still in sight and
near enough. The saved glance, partner and alarm tick carry the same
decision through a reload. Outside an operating hall, loose stools on
older charts keep their original behaviour.

A call within the single shared room
allows someone at the counter or bench to wait while a neighbour passes.
The remaining bends, job and destination on the saved footpath tell a
returning guest which way to walk. The room and the observed body
position supply the seat to the player.

Run `./lab check life --tavern 7 8 38`. Keep every planted village
running from dawn to dawn. Fork a loaded trip just inside the inn.
Occupy the receiving spot for nine seconds, reload a second before
releasing it, then compare the actual delivery, clock, wheel, separation,
events and final checkpoint. On 38 an early turn by the merchant's
counter cost a family member 27,931 ticks. Finish private bends to within
one millimetre and take the first stride along the tested segment.
In a second replay put someone in the doorway as the keeper returns
and time the walk back to the counter. A queue can also shorten if a
guest walks on. On the exchange after a drink, change only a visitor's
call. Check who answers, the cup and litres, replay and separation.

A worker crossing a threshold still yields immediately to someone
inside. For a passerby outside, wait for half a second of actual
obstruction before backing into the room. The saved footpath already
counts stalled ticks. The ordinary shoulder check still governs each
stride. On fresh 0 the fisher repeatedly backed into the inn before
reaching the obstruction. On 5, 8 and 16 the resulting traffic left
keepers waiting outside. On 8 the longest stop fell from 2,097 to
252 ticks. A door held for nine seconds still blocks the keeper.

A change of destination needs a new return estimate even when both
places do the same work. On fresh 32 a farmer went from one garden to
another, across a long river bend, and missed nightfall. On the same
chart, changing only the forecast brought the last worker home by tick
19,287 instead of 20,191. Recheck with `./lab check life --survey 0
--pairs 17` and the tavern checks above. Compare visits, stock and late
deliveries too. A different arrival order can cost a guest their drink.

## At the window after work

A returning resident who is free of cargo can stop at the workbench inside
their own door. The walk there and back has to fit in the time remaining
before dusk at the resident’s pace, allowing for fatigue and wet ground.
A packed room or a late homecoming can leave no time. The walk follows the
same clearances as the rest of the household. A visitor at the stool can
cut the visit short. The resident retraces the bends already walked and
leaves the remaining aisle open to the family.

The room supplies the bench, opening, seat and trade. The owner uses the
same safe length of handle or shaft that the workshop builds. The working
hand leaves the front rail to follow it. The other hand rests on a thigh.
A spell of work uses the resident’s ordinary pace and deliveries. Between
spells they look outside. This personal work makes no sale and consumes
no supplies. It uses the existing destination, path, phase and work count
in the checkpoint. There is no inventory of unfinished pieces.

Face a seated worker and press F to call out. Within 1.9 m, with a clear
line to the seated eyes, they pause to listen. The free hand stays on
the thigh while the working hand lifts from the tool. They reply after
a second if you are still there and facing them. Losing sight or reach
ends the exchange. Standing in the way makes them leave.
Sleep and the time needed to get to bed still take priority.

The sight test uses the stool centre and the average eye height of a seated
figure at the observed reach. The renderer solves the head and both arms
on each person’s bones. The position of the voice follows the stool. The
same saved partner and attention span serve a greeting here or outdoors.

Use `./lab check life --benches 1 5 7 8 15 16 19 22` to follow the walk,
hands and bedtime through a day and night. One trial occupies the stance.
Another compares a quiet visitor to a call from that same point. Both
reload during the resident’s response.

### Awake on a bed

A resident can get home long before it is time to sleep. Allow them to
stop and turn first. On a fitted roll, an empty-handed resident waiting
within 7 cm of their own bedding settles onto it once their rest phase
reaches 0.32. Their duty stays `Rest`. The room sample and Studio use
`Resident.Posture` to show them sitting. The player recognises the mat
by its position and floor, separate from a bench or a seat at the inn.
The same clothed body and measured support carry the heels, seat and
palms when sitting and the head on the bolster when lying down.

Someone sitting up can look towards a visible member of the household
or passing visitor in the front half of the room within 3.6 m. There is
time to stand again before another trip. Sleep still needs its original
conditions. No extra rest, stored pose or interruption of the clock is
awarded for sitting.

Run `./lab check life --benches 7 8 14 38` to follow whole households,
replay a visitor at a mat and count time seated and standing. The
presentation sleep check measures support while getting up at 30, 60
and 120 Hz. The bridge voyage checks the pose in the decoded room.

## Families

`new Village(island, families: true)` adds everybody else the chart already counts. `Residence.Residents` gives one to three mouths a house, and `Kin.cs` unrolls a mat on the bedroom floor for each further one, clear of the furniture and the way to the door. Whoever finds no room for a mat does not live there. Householders keep their identities, their work and their random streams, so the town without its families stays the control for the town with them. Kin have ids from `Homes.Count` on, no `Role`, no share in the errands of the house and at most `Census` of 64 people in all.

They choose among `Haunts`: a stool by the door, a yard to sweep, nets to mend near the landing or the water, a rock to fish from, the tavern's benches, a place to talk, and for children somewhere to run. Each is found once from doors, water, footing and clearance. What somebody picks follows from age, trade, hour, weather, distance and who has the place already. Children go in just before dusk and the rest 100 seconds after it. Nobody is spawned, moved or given an audience.

In a working port, people meet on the verges of real frontages, the
market, well and landing. `Conversation` measures those places once when
the village mounts. Keep clear of the walls, doorway approaches, freight
road, seller's walk and the chart's recorded journeys to work. The edges of
those walks each need a spare 66 cm for a standing person. Avoid the pier
and bridge. Reject a gathering if the ground rises or falls by more than
8 cm within 38 cm of either person, or 17 cm over the 1.32 m between them.
Check the walk and eye line through the middle. Prefer level, lightly worn
ground. Leave five metres between pairs. A tavern guest also needs steady
footing outside and can try the opening again after a delivery goes through.
Where neither shoulder offers footing, the inn can still host guests.
They walk directly to the entrance, continuing elsewhere if it is busy.

Only the two positions are reserved as possible destinations. Choices, travel,
visibility at the actual eyes and the moment of greeting remain live. Neither
the street's candidate list nor a listener is saved as new state. The first
harbours retain their original gathering order for old checkpoint indexes.
The eight samples around each stance approximate the space for a step.

At a pair of these places `Kin.Converse` listens for an opening. Both
people must have stopped within 12 cm of their own place, facing one
another with a clear view between their faces. A glance, a hail, a load or
a departure can cut the exchange short. The speaker's opening lasts
0.57–0.76 seconds. A listener's patience sets a 25–28 tick delay (0.83–0.93 seconds)
from that onset before a quieter answer. The intention is a short gap
between turns, informed by [Stivers et al. on conversational
timing](https://doi.org/10.1073/pnas.0903616106). The exact timings are
ours. The two people can still overlap a conversation elsewhere.

For a relative, who never pursues treasure, `LastSeen` records the tick
of the opening, `Partner` its source and `Familiar` whom they last spoke
to. Interruption clears the pending answer. A relative who knows the
speaker nods while waiting. Their stationary greeting phase runs from
zero toward one over the delay. `DayLife` blends the phase and `BodyMotion`
uses it to dip the head and free one wrist. The jaw waits for the actual
voice contact. The voice and lips both read the resident's pitch, contact
strength and phrase through `VoiceObservation`. The gait and occupied
hands keep their own contacts.

Only a voyage with a hunt invites them, through `IVoyageFamilies`. A save from before keeps the village it had. The section then has revision 3 and adds the haunt of each of the kin. Approximations: ages, partners and grandparents are drawn from the seed, a mended net is never finished, and a line in the water catches nothing for the household's stock.

## Observations and replay

Read `Residents`, `Sheep`, `Birds` and `Events` before the next step. Copy these borrowed spans before retaining a frame. Stable identities are island, species and integer id. Positions and gaze targets use metres in the island frame. Velocity is horizontal m/s, yaw radians toward +X from +Z, gait phase cycles, slope rise/run and pressure body weights. Footsteps carry the actual contact position, surface, wetness and pressure-dependent strength. Event amounts use kilograms for parcels, grams for rack, grazing and spills, single kernels for pecks and coins for sales.

`Weather` exposes normalised rain, cloud, humidity and wind, temperature in °C, `WindAt(point)` in m/s and `GustAt(point)`. Wheel phase counts a fraction of a paddle pitch. Its speed is signed radians/s.

Store the result of `Save()` with the full chart digest, tick, clock, crew and voyage state. Resume using `Village.Restore(island, bytes)` and attach to the authority's world. Saves include unfinished lifts, inventory, individual needs, path bends, alarm memories, forage and random streams. One-shot events expire on restore.

`Grazing` exposes the six forage patches in survey order. Each patch keeps its capacity and available grass in grams, plus fractional regrowth. The little-endian `LIFE` section uses an Int32 revision of 2. Immediately after the households come six records of Int32 capacity, Int32 grams and Single growth, followed by the flock. A working pasture holds 90–270 g per patch. A settlement without a farm has six empty records. The section ends with the SHA-256 of the preceding bytes.

## Day checks

The portable checks accept `life --survey SEED [--pairs COUNT]` for consecutive, sealed pairs and `life --index PATH [--seed SEED]` for a mounted collection. Supply the index or its directory. Each day runs from dawn through the following dawn. The check follows the loaded walk, the attendant, beds, feeding and shelter and restarts from the saved work in progress. It also replays the hay trip with a bystander on the route. The delay in ticks can be negative when the detour avoids a queue.

Use `./lab check life --occupations` for two measured work days, a paired kitchen shortage with reloads before and after collection, a call at camp, a closed watch, a delivery after dark and individual changes to water, fish, game, predator pressure and timber. The day check prints how many workers reached their own station, metres walked to first contact, tending ticks and the longest consecutive stop. The wait column records the largest cumulative delay of any resident.

Append `--profile` to the survey or index command to time the offscreen village update with four stationary crew members. This measures five minutes at 30 Hz after a 15-second warm-up. It excludes presentation, Unity Physics and the rest of the voyage.

`life --families SEED...` (or `PATH:SEED` for a saved chart) lives one day on both islands of a pair with and without families, side by side. It compares householders and town, the space between beds, the distance between any two people, waiting, bedtime, a reload at midday and the cost of a tick. `--moments` lists who is doing what and where 48 times a day.

The family watch measures the rise at both ends of every conversation,
adds a delivery across one pair and verifies that only that verge becomes
unavailable. It reports time when both participants actually stand at their
chosen places greeting each other. At the first exchange with room for a
witness it compares a quiet visit, a hail from that spot, departure and a
reload mid-question. It also checks the silent nod against stillness at
30, 60 and 120 Hz and reports visits that broke off before a reply.

## Methods and limits

[Weighted grid search](https://www.redblobgames.com/pathfinding/a-star/introduction.html) plans connections at half-metre spacing in narrow lanes and up to 1.5 m on longer walks. Every segment uses the same quarter-metre clearance samples. Only the abutments connect to the bridge. A porter will wait briefly for a queue to clear before trying a much longer detour.

After a failed search, remember the least excluded sum of straight-line metres to a cell and on to the destination across all attempted spacings. With the same start, goal, reach, loaded radius and bystanders, a larger walking allowance only merits another search when it can admit that cell. If every candidate was already affordable, a longer wait alone cannot help. A changed obstruction still triggers a fresh search. This bound lives only in planning scratch and costs no checkpoint bytes.

A crowd can block the only entrance to a market court. Searching the open bank outside can cost a whole authority tick.
Before a costly search through a crowd on a walk of at most 18 m, try a
[reverse search](https://networkx.org/documentation/stable/reference/algorithms/shortest_paths.html)
on the same grid. Use [multiple starting cells](https://www.redblobgames.com/pathfinding/distance-to-any/)
for every stance that can make the final step, with the same reach of up
to 1 m. Test each incoming step in the direction the walker would take it.
A person already shoulder to shoulder with a neighbour can move apart.
No cost or time limit excludes a cell from this test. Reaching the walker
or a limit of 640 cells leaves the usual weighted search in charge.
Only exhausting the approaches can rule out this grid spacing.
A finer spacing can still find a gap.

Keep a stationary obstruction with the walker who encountered it. Several
households can wait at the same counter. `ClosedCourt` in `./lab check life`
approaches from both sides of the 6 m planning threshold. It counts terrain
samples, lets the second walker try, moves the basket and checks that the
route reopens. A separate elbow requires a first step away from a bystander.
The reproduced market queue is on island 0 during
`./lab check journey --seed 0 --crew 4 --actions --room --replay --overnight`.
Check the decisions and bends along with the saved state.

An estimate for a delivery can precede departure by just one tick.
Keep up to 512 measured turns beside the 128 recent empty-street distances.
Require the same mounted ground, endpoints, reach and loaded radius.
Copy the bends into the walker's own path before any local passing
manoeuvre. A new queue still gets its own clearance test. Direct walks
and routes too long for the remaining space use the usual planner.
When the distance table fills, discard its turns with it. The elbow in
`ClosedCourt` checks the estimate, a changed first bend in a private
copy and the arrival of a bystander.

Each fixed obstacle has one immutable shape. The 8 m cells it touches
share a reference to it. Before testing a step or sight line, expand the
segment's horizontal bounds by the actual radius. Use those bounds to
find the same cells. Inside them, a [broad-phase overlap test](https://developer.nvidia.com/gpugems/gpugems3/part-v-physics-simulation/chapter-32-broad-phase-collision-detection-cuda)
can rule out round posts and axis-aligned boxes. Give this rejection an
extra centimetre for coordinate rounding. Only the detailed contact
test decides whether the walker fits. Angled fences and jointed stone
always use that test. `SweptShoulders` checks a loaded step across cells
in both directions, a high line of sight and a millimetre on either side
of the clearance. To compare work, count every candidate, run the detailed
test even on rejected candidates and check the saved village at dawn.

A fallen trunk can support the far end of a planning edge while its side still blocks a shoulder at ground level. Near the surveyed stem, test the first step from rest (2.6 mm at 30 Hz) and a 35 mm walking step even on dry ground. The longer stride used to judge shallow water cannot override a timber collision on the actual step. `life --families` checks those sweeps for workers and kin, including the extra basket clearance.

For a late shipment on a layered chart, budget a loaded route to the customer and an empty one home. Keep the same allowance for turns, wet slopes and queues when the measured route takes a detour. Once loaded, the carrier delivers even if the appointment slips into night. The missed appointment and delay survive a restart.

On a crowded street a walker first looks for a way to rejoin the route five metres ahead. After half a second stopped, a finer search at 25 cm spacing tries the same short pass or the final six metres to the shelf. Both keep the loaded clearance. Near a counter, a free stance within reach lets them work from another side. The edge of a pier is checked at the plank lip, where a step higher than 28 cm needs a different crossing.

[Local steering](https://www.red3d.com/cwr/steer/gdc99/) and [flocking](https://www.red3d.com/cwr/boids/) inform the short-range approach, separation and social response. Contact checks use analytic footprints and sampled height and water. Stem radii, cloud cover, household surplus and grass capacity are estimates from measured site facts. Without a measured drive, a twelve-paddle wheel follows the local flow. The village emits gameplay observations. Rigging, final physics arbitration, rendering and playback belong to their consumers.

# Between the quay and the first gate

These are run fixtures on an existing chart. They use the road in survey
coordinates, the finished ground, the original trunks and the occupied lots.
The authority and the viewer reconstruct the same run from its seed, visit
and edition. Neither the field of view nor a validation walk participates
in the fit. Editions one and two retain their earlier layouts.

## A home beside a path

[Country](../../Assets/Labyrinth/Contracts/Run/RunPlan.Island.cs) searches
both shoulders of the travelled road. Trees within 13 m, distance to the
road and the cost of supporting a floor compete for the address. The
[frame](../../Assets/Labyrinth/Contracts/Run/WoodlandHut.cs) needs 4.12 m
clear around its centre, a dry plate and a walkable approach to the door.
The nearest quarter turn to the road keeps walls, sash openings and
collision in one coordinate system. There is no assumption that the whole
hillside is level.

The highest sounding across the plate plus 75 mm sets the planks. The
lowest sets the buried course. The entry takes as many 165 mm risers as
the near bank needs, up to four. A buried tread rejects that site. This
samples the chart at intervals up to 600 mm. It approximates a builder's
survey and leaves the underlying watershed and soil in place. The clearing,
stone exclusions and last stretch of trail belong to the chosen footprint.
The old woven cylinder remains only in returning expeditions.

[The room](../../Assets/Labyrinth/Rendering/HuntHut.cs) takes its bent roof
supports, deep straw eaves and modest furnishing from the construction
described at [Nantwallter Cottage, Museum Wales](https://museum.wales/collections/historic-buildings/23/Nantwallter-Cottage/).
The raised floor, trading bench, paired side shutters and brass bird are
specific to Sedge. All meshes are original. The door is pinned back and
the shutters stay open. Neither has a moving latch.

At dusk the small oil lamp hangs from the shutter jamb. Its glass and
local light share the same offset from the fitted wall. That visual glow
cannot warm a party. For a lit hearth, [the run](../../Assets/Labyrinth/Contracts/Run/RunPlan.MazeAreas.cs)
checks a 3.4 m radius in three dimensions and traces from the bowl 800 mm
above its footing to the visitor's waist 1 m above their feet. Fitted
walls and the live positions of the maze works can cut the line. Recovery,
the status display and a companion's choice of resting place use the same
test. This approximates radiant heat. It ignores air circulation. The
edition-three survey across 78 pages and two visits found 312 fires and
8,294 blocked samples. Test each source independently. The other side
of a partition can have a fire of its own.

The run's building index carries the walls, window voids, threshold,
steps, bed, shelves and counter. Its ordinary contacts stop movement,
sight and reach. The floor also holds bundles and a wound clockwork bird.
Only the occupied room restores warmth. It creates no new campfire or
immunity from attacks. Confirmed footsteps distinguish dry boards from
wet stone on the way out. A speaker uses their actual address or moving
position. Their face and age set the register of a short wordless call.
The jaw follows the same confirmed onset. A menu left open makes no sound.

## The lost load

[Salvage](../../Assets/Labyrinth/Contracts/Run/RunPlan.Salvage.cs) compares
the danger of leaving a freight bend with the approach a hull could make
across a shoal. Open sea, exposure, depth, bank height and an accessible
dry search point all constrain a grounding. A broken cart needs a reachable
patch off a real freight road. If neither cause fits, packs can remain.
The trail, footing, roll, reach, lid and persistent inventory follow the
same selected load. These are historical remains, without a live wreck
or a simulated storm.

Roads and the search point stay dry. A foot trail between them may ford
up to 30 cm of water. `Pitches.Walk` uses that limit when choosing the site.
If a hull cannot be reached on the dry country map, the journey check
must reach the start of its actual trail on that map. It checks the spur
both ways with a sailor's body on a 12.5 cm grid including stems, stone,
the hull and any falls. No other route gains the crossing. If an animal
blocks a walk, a new route around it must keep those contacts and any
closed puzzle bars. The observer never changes the animal's movement.

On the archived 8104 walk a passing animal sent the original observer
into a tree 61 m short of its next turn. With the complete contacts
the crew searched the wreck and reached the road again by tick 8902.
The deepest centreline sample on the spur measured 14.3 cm. Lowering
only the submerged bed by 20 cm at that crossing **after** choosing the
site blocked all eight trials over two visits, both clearances and both
collapse states. Repeating the same change before site selection lets
the compiler choose a different approach. The static survey checks a
bare sailor on the spur. It does not prove a loaded crossing there.

## In the right hand

[WeaponFit](../../Assets/Labyrinth/Contracts/Run/Wares.cs) measures butt,
neck, tip and swept radius in metres from the hand. The blade, shaft and
guard must fit that envelope. A wall, moving gate or chest can make the
sailor bring the elbow in and raise the tool before its head touches.
Fallen tools lie on the common tangent of the actual handle and working
end. The attack still uses the room's windup, recovery and reach.

The original forms draw on the [Rijksmuseum boarding axe](https://www.rijksmuseum.nl/en/collection/object/Boarding-axe--d16a1a82ab6d727583078362a850c885)
for the pick and flared edge and the [Greenwich brass half-basket](https://www.rmg.co.uk/collections/objects/rmgc-object-79025)
for the widening knuckle bow. No museum image or model is included.
The 40 mm diameter lies at the upper end of the comfortable sizes in
[Kong and Lowe's cylinder study](https://stacks.cdc.gov/view/cdc/197408).
[Measurements of finger flexion](https://pmc.ncbi.nlm.nih.gov/articles/PMC6339738/)
informed the separate bends at the middle and end joints. The pad offsets
are fits to our four skinned hands. A bronze carrying rail and the small
lantern loop keep their own grips.

The old index tip missed the axe by 14–19 mm. The new test measures each
distal pad against the shaft, at both edges of the grip for the mesh and
at four instants per sailor for the pose. The largest absolute pad gap
was 1.8 mm. This approximates a cylinder through the binding. It does
not test soft tissue, the angle of the wrist or the entire attack arc.

## A gap in the cellar

In the Empty Houses three rats could pile up at one ankle. Each now
tests the flank in front of its next step and tries the nearer open side
when it can see a way around. The same living bodies obstruct the step,
lunge and bite. The existing senses still decide when to give chase.
The paw scrape on noticing someone and short rattle before springing
start at the animal, including behind the listener.

The step draws on [observations of touch before foot placement](https://pmc.ncbi.nlm.nih.gov/articles/PMC6015872/)
and [Reynolds's local steering behaviours](https://www.red3d.com/cwr/papers/1999/gdc99steer.html).
The [simulation](../../Assets/Labyrinth/Simulation/Run/RunFoes.cs)
uses the body radius, a short line of sight and ordinary foot clearance.
It does not model individual whiskers. Stop the leading animal for 30
ticks and load midway. All three must eventually reach a strike. Centres
that once coincided must stay at least one diameter (560 mm) apart.

## Checks

Run from the repository root with the portable suite available.

```sh
./lab check run hut 7 14 3 8
./lab check run salvage 3 7 8 14
./lab check presentation counter hands fittings
./lab check surfaces 7
./lab check presentation counter fittings
./lab check hunt --ways --seed 8
./lab check foes --trials --seed 7
./lab check presentation audio
./lab check world --seed 7679935856108734578 --sight
```

The first walk boards the tender, leaves the highway, crosses the actual
threshold, talks to Sedge, buys a bell and reloads indoors before walking
back. A second customer restored from the same conversation chooses the
bird and sets it down facing the bench. It must stay on the visitor's
side of the wood after a reload. A ray from behind the house must fail
where a ray through the open sash succeeds. Split the predicted picture
from contact by intersecting the rendered triangles at three heights.

In the salvage walk, searching before and after reloading must yield the
same contents and leave the coins paid once. Use a saved `.chart` path
in place of a seed to repeat a walk on the original road after changes
to the survey. Check the bend at the second
landfall in the final command. The current there is oblique. The mill shaft
has 1.20 m of clear run from journal to wall even though projecting the
centre of the building across that current gives only 0.29 m.

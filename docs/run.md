# A run

One run is one island, one life and one treasure. Rooms made since protocol 15
start one. Voyages saved before that keep the rules they began with.

## Where things live

| To change | Edit |
| --- | --- |
| Length, difficulty, prices of time and light | [RunRules.cs](../Assets/Labyrinth/Contracts/Run/RunRules.cs) |
| An item, a weapon, a price | a row in [Wares.cs](../Assets/Labyrinth/Contracts/Run/Wares.cs) |
| An enemy's health, reach, tell and pace | a row in [Foes.cs](../Assets/Labyrinth/Contracts/Run/Foes.cs) |
| A person, a job, a line, a clue, a curse | a page in [RunStory.cs](../Assets/Labyrinth/Contracts/Run/RunStory.cs) |
| What a season brings | [RunClimate.cs](../Assets/Labyrinth/Contracts/Run/RunClimate.cs) and [Themes.cs](../Assets/Labyrinth/Contracts/Run/Themes.cs) |
| What the island holds and where | [RunPlan.Island.cs](../Assets/Labyrinth/Contracts/Run/RunPlan.Island.cs) |
| What the maze holds, who guards it, what falls | [RunPlan.Maze.cs](../Assets/Labyrinth/Contracts/Run/RunPlan.Maze.cs) |
| An area of the maze: its name, rule and lane | a row in [MazeAreas.cs](../Assets/Labyrinth/Contracts/Run/MazeAreas.cs), its filling in [RunPlan.MazeFill.cs](../Assets/Labyrinth/Contracts/Run/RunPlan.MazeFill.cs), its look in [HuntMaze.cs](../Assets/Labyrinth/Rendering/HuntMaze.cs) |
| What hurts there, and when | [MazeHazards.cs](../Assets/Labyrinth/Contracts/Run/MazeHazards.cs), placed by [RunPlan.MazeWays.cs](../Assets/Labyrinth/Contracts/Run/RunPlan.MazeWays.cs) and [RunPlan.MazeDials.cs](../Assets/Labyrinth/Contracts/Run/RunPlan.MazeDials.cs) |
| Who lives in the maze, and what they say | [RunPlan.MazeFolk.cs](../Assets/Labyrinth/Contracts/Run/RunPlan.MazeFolk.cs), [RunStory.Maze.cs](../Assets/Labyrinth/Contracts/Run/RunStory.Maze.cs), and what comes of it in [RunMazeFolk.cs](../Assets/Labyrinth/Simulation/Run/RunMazeFolk.cs) |
| The old alleys and their upper windows | [RunPlan.Alleys.cs](../Assets/Labyrinth/Contracts/Run/RunPlan.Alleys.cs), [HuntAlleys.cs](../Assets/Labyrinth/Rendering/HuntAlleys.cs), [AlleyChecks.cs](../tools/checks/Run/AlleyChecks.cs) |
| The cistern gallery | [VaultRib.cs](../Assets/Labyrinth/Contracts/Run/VaultRib.cs) for the bearings and clearance, [HuntVaults.cs](../Assets/Labyrinth/Rendering/HuntVaults.cs) for the cut stone |
| What kind of trouble an island is in | a row in [Themes.cs](../Assets/Labyrinth/Contracts/Run/Themes.cs) |
| An errand, or a place worth a walk | a row in [Errands.cs](../Assets/Labyrinth/Contracts/Run/Errands.cs) |
| A companion, a sign of a liar, what a night does | [Mates.cs](../Assets/Labyrinth/Contracts/Run/Mates.cs) |
| The story on the old stones | [Lore.cs](../Assets/Labyrinth/Contracts/Run/Lore.cs) |
| Where an island puts all that, and what people say about it | [RunPlan.IslandGrowth.cs](../Assets/Labyrinth/Contracts/Run/RunPlan.IslandGrowth.cs), [RunPlan.IslandPages.cs](../Assets/Labyrinth/Contracts/Run/RunPlan.IslandPages.cs) |
| How any of it looks | [HuntIslandFittings.cs](../Assets/Labyrinth/Rendering/HuntIslandFittings.cs), placed by [HuntIslandPieces.cs](../Assets/Labyrinth/Rendering/HuntIslandPieces.cs) |
| The planting of the outer ring | [HuntHedges.cs](../Assets/Labyrinth/Rendering/HuntHedges.cs) |
| Which enemies lie where, and which keeper has the heart | [RunPlan.Foes.cs](../Assets/Labyrinth/Contracts/Run/RunPlan.Foes.cs) |
| Enemy behaviour | [RunFoesOrdinary.cs](../Assets/Labyrinth/Simulation/Run/RunFoesOrdinary.cs), [RunFoesHunter.cs](../Assets/Labyrinth/Simulation/Run/RunFoesHunter.cs), [RunFoesBosses.cs](../Assets/Labyrinth/Simulation/Run/RunFoesBosses.cs) |
| An enemy's body | a form in [FoesForms*.cs](../Assets/Labyrinth/Rendering/FoesForms.cs), then a new bake |
| How it moves | a pose for each state in [FoesMotion*.cs](../Assets/Labyrinth/Rendering/FoesMotion.cs) |
| What it leaves behind | [FoesPerils.cs](../Assets/Labyrinth/Rendering/FoesPerils.cs) |
| How a puzzle works | [Puzzles.cs](../Assets/Labyrinth/Contracts/Run/Puzzles.cs) |
| Which puzzles a run has, where, and what they open | [RunPlan.Puzzles.cs](../Assets/Labyrinth/Contracts/Run/RunPlan.Puzzles.cs) |
| What the slabs say | [PuzzleWords.cs](../Assets/Labyrinth/Player/PuzzleWords.cs) |
| What a puzzle looks like | [HuntPuzzles.cs](../Assets/Labyrinth/Rendering/HuntPuzzles.cs) |

## Editions

A plan is derived, never saved, and a saved run points at its spots and foes
by number. So a run keeps the edition of the plan it began with. Runs saved by
protocol 15 are the first edition and `./lab check run` pins what it makes.
The second edition keeps its original streets and pressure lock. The next
run in the same room starts on the latest edition.

The maze, the puzzles, the foes and the island each add to a run in their own
files, through the hooks in `RunPlan`, `RunState`, `Expedition` and `HuntScene`
(`GrowMaze`, `ExchangeMaze`, `StepMaze`, `BuildMaze`, `ShowMaze` and so on).
Each has its own dice, so changing one leaves the others where they were.

## Foes

Each asks for a different answer. The tell in its card is the one the player
is shown, and the bots play by the same card.

For current courts the leg probe and the wayfinding grid both clear the
same 38 cm step as the foot. The test at half-metre intervals includes the
narrow strip beside a 33 cm ledge in the alleys of island 9. An earlier
probe extended below the foot's step and refused every direction at that
ledge. `./lab check maze --seed 8 --count 1 --only foes` checks standing
room, then lets each body find its own way out.

The Long Halls leave a column's width at each end of the plinth so
somebody behind the columns can get back into the lane. When fitting
loose stone, allow 1.10 m past the scan's widest reach both at trees
and at built structures, including the travel of a moving platform.
The cover check inspects the resulting contact circles separately.
The two narrow turns on islands 12 and 15 are included in
`./lab check maze --seed 7 --count 8 --only foes`.

| Foe | What it changes |
| --- | --- |
| Briar, rat, hound | Watch for the crouch, step off the line |
| Gloam moth | It wants the lantern. Put it out or put it down |
| Sentinel | Stone while somebody looks at it |
| Acolyte | Throws from afar. Break its line, then close in |
| Rival | Fences as you do |
| Pilferer | Steals and runs. Hurt it and it drops what it took |
| Tethered | Two on a chain. Each raises the other, so fell them together |
| Listener | Blind. Walk past it, or throw something it can hear |
| Sump eel | Holds a pool. Keep to the dry side |
| Wall crawler | Drops from above. Dust falls first |
| Crier | One breath, then everybody knows. Reach it before it calls |
| Doorward | A shield in front of the only door |
| Fever sac | Bursts. Do it from afar, or beside something else |
| False coffer | Breathes |
| The Hunter | Follows sight, sound and light from its own den. Fire and wounds drive it off for a while, and it comes back stronger |

Six keepers share the heart, one to a run, and a smaller one holds a court of
the stone ring. Each has three phases and one thing it cannot bear: fire, salt
or a handbell. Somebody on the island knows which. All of them stay behind
when the crew walks away, and mend.

A foe is one skin over its joints. The body depends on the kind alone, so the
[workshop](../tools/ingredients/README.md) grows all of them once and the game
only reads those that may turn up on the island it opens. A changed form is
seen after the next bake. The eel's water follows the ground it lies in and is
still made as the island loads. The pose is a pure function of the authority's
state, so every guest sees the same wind-up. `./lab check foes --bodies` grows
every body twice, packs it and reads it back, poses it in every state, walks it
to see that no foot slides and measures each tell.
`./lab check foes --baked STREAMING_ASSETS INDEX_SHA256` holds the bodies in a
bake to what the forms describe today. The `ingredients` check does so as well.
`./lab check foes --bosses` stands somebody in front of every keeper, and
`./lab check hunt --seed 12 --count 30` plays whole runs and says what killed
whom.

## Puzzles

Sixteen kinds, on top of the pillars, bells and weight locks of the first
edition. Each stands in one court with a slab that says how it works. The clue
is what the slab, the court or the mechanism shows. Three of them (the stars,
the clock and the ear) ask for something that is written elsewhere: on a slab
on the way in, and on most islands on another beside the harbour road.

| Kind | What it asks | What a wrong try does |
| --- | --- | --- |
| Lamps | Keep all four wicks alight together. The stems with more rings hold more oil. | Refill a low bowl before its flame dies |
| Scales | Lay notched stones against a king of known weight | He throws them back |
| Basin | Fill to a mark with three wheels that move different amounts | It empties |
| Path | Watch a light cross sixteen stones, then walk the same way | The floor goes dark |
| Shadow | Turn figures and slide a lamp until the shadow lies on the painting | Nothing. Look again |
| Kings | Four kings, each dragging another round, all to face the way in | Nothing. Look again |
| Model | Walk a floor that is the maze around it, without its walls | Back to the middle |
| Drum | Stand on the shining stone at each beat | Three misses end it |
| Mirrors | Carry light to the golden eye and not to the black one | The black eye wakes |
| Channels | Turn slabs until water crosses | Nothing. Look again |
| Organ | Hear four notes, tune four pipes | It plays the wrong song |
| Stars | Light the five that made a figure | All go dark |
| Clock | Set an hour and a moon from an account of the flood | It strikes for nothing |
| Heads | Compare three claims with the number of honest speakers. Match the seal to a chain. | The chain snaps back and the strike draws attention |
| Echo | Knock or shout as often as there are names on a grave | It stays shut |
| Watchers | Reach the altar while three stone heads look elsewhere | They cry out |

A wrong try makes a noise that whatever is near can hear. It never spends the
puzzle. Four stand in the hedge ring and four in the stone ring. The first
eight kinds belong to the hedges and the others lie deeper.

One in each ring is required. Bars close every way on, and the puzzle, its
slab and its clue are always on the near side of them. The carved picture beside
the bars says which puzzle and in which direction. The others fill a coffer,
light a fire to rest by, let down a ladder between two courts, or light stones
along the way to the next lock. When the maze wakes all bars go down, so that
nobody is shut in with the treasure.

The four oil lamps share a beat every four ticks. A bowl holds up to 8.8,
6.4, 3.87 or 1.6 seconds of oil. Lighting or refilling one leaves the next
beat where it was. The oil level, floating wick, flame and prompt follow the
remaining ticks. At the last drop the wick seats with a click. Once the gate
catches the four lamps stay alight, even on return.

The counterweight shows all four bowls on one yoke. Its bands and rolled
lips match the stems and rims in the court. The length of each enamel flame
shows how long a full measure burns. The two leaves on the back leave room
for the drawlines. When the stone rises it reveals the same iron seal carried
by both faces of the open gate.

In a court of heads, the eye shutters and the metal tongue move while a
visitor listens. The chime comes from that mouth. Each seal repeats beside
the matching grip 1.06 m above the ground. A confirmed pull starts there.
A mistaken choice keeps the catch shut for three seconds. The room keeps
that timer, so joining again neither erases the wait nor replays the pull.

Puzzles choose their courts while they are bare: after the lofts, ladders and
rising walls, before the areas furnish the rest (`GrowPuzzles`, called from
`GrowMaze`). An area builds nothing in a puzzle's court and lays no hazard
there, but its walls, paving and light are the area's. The undercroft floods,
so a puzzle stands there only if a ring could not have its lock otherwise.
Solving a brazier keeps it alight. In current expeditions, lifting the
Tideglass leaves the other hearths alone too, except where the Drowning
glass can reach them. Each tick, measure from the centre of the actual
glass to the flame 80 cm above its stand. Within nine metres in three
dimensions, the same fitted walls, doors and furniture that screen heat
also screen the glass. A low bowl across a partition can stay warm while
the near one goes dark. The fire returns when the field moves away.
The hearth's saved spot byte keeps this temporary state separate from
the one-use warmth mark. The merchant, the light, the offer to warm up
and the refuge all read the same flame. Earlier voyages keep their
original timers. `./lab check run carts 7 8 9 14` holds the hour and
stock fixed, moves the field to another storey, reloads while dark and
checks a merchant's walk back after the flame returns.

`Puzzle` is the plan and is derived. `PuzzleLive` is a few bytes in the run,
checked on reading. `Puzzles.Use` and `Puzzles.Step` are the only code that
changes them. Drawing asks the same questions (`Beam`, `Flow`, `Lit`, `Gaze`)
that the authority does, so what is seen is what counts.

To add one: a value before `Count` in `PuzzleKind`, its rules in `Puzzles`, its
pieces and its question in `RunPlan.Puzzles.cs`, words, a drawing, and a way for
the bot to solve it from what it can see in
[HuntBot.Puzzles.cs](../tools/checks/Run/HuntBot.Puzzles.cs).

## Who owns what

`RunPlan.For(island, run)` is worked out from the surveyed chart by every host
that needs it. It is never sent or saved. The same chart and round always give
the same plan. `RunState` is the live run. Only the authority changes it. It
travels in every snapshot and is wrapped round the older checkpoint.

A run reads the maze's walls, gates, weights and den from the survey and never
moves them. Two walls fall when the treasure is lifted. The plan keeps a pair
only if every court still has a way out afterwards. The flooded cistern is not
counted as a way. A sailor can swim it, but nobody should have to with the
treasure, and nothing that hunts there can follow.

Each sailor wakes facing the harbor. The ground and trees can hide the
entire maze. Neither the opening gaze nor a building height depends on
what the crew has come to find.

The cistern and its supply channel locate the remains of a covered gallery.
A row of arches can survive only where two whole walls face each other.
A gap, a weak bearing, a raised floor or a ladder can leave an open bay.
The arches share the court's mesh, distance limits and shadows. They are
overhead fragments with no walkable upper floor or separate contact body.
The corresponding wall still blocks sight, reach and movement. The old
hedges are visual cover.

A sailor whose connection returns is left alone until they first move or act.
The room keeps one save, always the latest, so there is nothing to go back to.
The other island of the pair is shaped while the summary is on screen, so that
a new run starts sooner. After a restart each browser has a minute to finish it
before the room counts it as gone, the same as when it first joined.

## The island

The second edition gives each island one of eight themes. A `ThemeCard` holds
everything a theme changes: what is plentiful and what is scarce, prices, who
walks by day and after dusk, how far things see and hear, how fast lamps burn,
and one rule of its own. The rules read the card, the arrival notice and the
board quote it, and whoever draws the island reads `Rain`, `Mist`, `Snow` and
`Ash` from the same card.

On a second-edition working port with stand history, the first visit counts
four-metre survey cells and occupied houses once. Each visit splits one draw
between the original card, its chance of fitting here, and another choice
weighted by the evidence if needed. The curse, keeper, runes and chimes take
the same subsequent rolls. Older charts and first editions keep the old draw.

* A [cold spell on a brook](https://www.usgs.gov/centers/new-jersey-water-science-center/how-does-ice-rivers-and-streams-affect-usgs-streamflow-data)
  needs fresh shallows. The game allows a severe winter to take up to 15 °C
  off the island normal. The live water model still decides where ice bears a
  body. Floods draw on monthly rain in mm, surveyed moisture and inundation
  following [NWS guidance on runoff](https://www.weather.gov/media/lmk/soo/heavy_rainfall_forecasting.pdf#page=4).
* [Ash](https://volcanoes.usgs.gov/volcanic_ash/ash.html) needs a volcanic
  vent above sea level. Exposed basalt and tuff help weight that possibility.
  These are game odds. The survey cannot date the last eruption.
* Fertility, cover and roots in damaged walls favour brambles. Fractures and
  empty houses favour hauntings. Warmth, damp, crowding and past shortages
  favour plague. Cargo and an undefended port attract pirates. The feast needs
  an occupied inn. These observations describe the port at founding and
  settlement, so a delivery in play cannot redraw the expedition.

Four errands come up in a run, from the people who are there to give them. An
errand is kept only if every place it needs could be put down. Thanks are goods
the maze asks for. Two riddles can only be answered from the old stones, on
this island or an earlier one.

Three people can be hired. Their stories can disagree. On third-edition
islands a lie cannot start a fight on a timer. A warning already given in
an older save still plays out. A volunteer at the quay can recognise a crew
who helped the port. Get within six metres in sight or call within earshot.
The volunteer keeps the same place in the population when joining the crew.

The village and the sailors keep the same daylight after a lift. An older
third-edition checkpoint may have sent the village home while the sailors
still had daylight. In that case the village keeps its recorded evening
until the sun catches up. This avoids counting another dawn, changing the
saved hour on load or paying the crew twice. A second save during that
evening preserves it. Earlier editions retain their original clock.

After the island is furnished, [FitDens](../Assets/Labyrinth/Contracts/Run/RunPlan.Dens.cs)
checks ground, bodies, masonry, hazards and travel to the road. A walker
needs cover and a clear five- or eight-metre approach. Deeper cover loses
its light earlier during the thirty seconds of dusk. The walk back at
dawn uses the same saved anchor. Blinds have a gap facing the road, with
room either side for whoever fits. Pulling the brush apart makes a sound
and removes the screen. Lighting a watch fire can draw nearby hounds. An
empty watch is possible. Only side courts with one or two exits can take
additional groups. An entire nest or pair must fit.

People and animals in a roadside blind already have their own sheltered
place in the save. They investigate a sight or sound up to a clear day's
sight distance from there, plus one striking distance during a pursuit.
Fog, cover, price paid, sound and the direction they face still decide
what they know. Missing quarry leaves only the last known place. A person
who follows them back within striking distance can still come under
attack. They go home along the ground, turning and stepping round obstacles.
This rule is for the roadside hides in edition three. It does not direct
the Hunter, the folk going to work, or the animals out on a night watch.

The plan is deterministic at mount. The authority admits the occupants once,
after the original job guards and traveller, leaving room for the company.
Restoring a run never fills an empty slot with a new inhabitant. This is
local seating and a checked approach to the road. A later obstruction can
still interrupt the journey.

Whatever a run puts in the woods stands in a clearing. `RunPlan.Woods` owns the
trees of a run, with those round its places, pools, dens and trails felled, and
everything that draws the woods, shades the ground, lays stones or bumps into a
trunk asks it. Trees the survey names are part of the chart and stay. A pool is a mud bed and a sheet of water with the brook's material.
Nobody dug the survey out for a flood, so its depth is drawn, not measured.

Of the three rumours in the tavern one is about a slab that really stands in
this maze, and one is always the liar's.

What a run was like ends with it. The journal keeps words: stones read, foes
met and their tells, deaths, and curses brought home.

### The mending bench and its bank

A low clearing can support a basket maker. It cannot tell us whether a
pot will fish. In edition three the old errand still picks the clearing
and its stores. Once the other claims on the ground are known, the run
plan looks out along 96 bearings in half-metre steps to 64 m. It favours
a shorter walk, then charges 1.65 metres of walking cost per metre of line
and one per metre of bank height. The service trail starts on the
working side of the bench and can turn around either end. It has to pass
the normal shoulder and grade checks and stay out of water over 8 cm.

The whole 76 cm basket needs room across a stable bed with 30 cm of
covering water and a line no longer than 5.5 m. On a brook the stage of
the flood survey can extend over dry gravel. The live wading check and
the pot both ask the nearest running section about **its** banks.
Still pools keep their own levels. The basket uses mean sea level on
the coast. The cork and line are fixed to the surveyed stage, so wash
can briefly cover or uncover them. A failed fit leaves the finished
basket on the shelf under the bench. It adds no path to imaginary water.

The stake, line, sound of lifting gear, prompts and pocket contents use
the fitted bank. Where the existing stock is two snares, one hangs from
each hook. The normal first-lot bit still means both have gone. Only
the fishing spot uses bits 5 and 7 for individual hooks. An earlier pickup
or a theft leaves neither to collect. Other stocks keep their original
lots. This work does not grant a fish or run a new catch timer.

The tapered mouth and returned rods were informed by the
[National Museum in Szczecin's basket trap, MNS/E/1744](https://inmuseums.pl/all-objects/OEBF1RGiclyXnT5SUAsi_eel-trap-fish-trap-).
The mesh and materials are original.

Run `./lab check run fishing 7 8 14` for the beach, a brook and a dry
workbench. The visitor walks both ways, tries both pickup orders, reloads,
fails to pick up with a full pack and tries two sailors on one tick.
The checks isolate the work by quieting foes and clearing brambles.
`./lab check water brook 8` also tests running water against dry gravel,
freezing and nearby pools. The initial fit on 8 reported 39 cm of water
where the basket sat on sand outside the visible channel.

## The maze

From the second edition each ring falls into areas, picked for the run from
nine. An area has a rule, and the rule is on the threshold in words: walk over
roots, hold your breath for the bells, get off the floor when it roars. What is
built there stands on and between the surveyed walls, which never move. Every
court keeps a lane as wide as the treasure and its bearer.

Here and there the survey left a whole roof on two walls, a little over three
metres up (`Pitches.Court.Ceiling`). What stands under one ends at it: a front
runs up into it, a pillar bears it. Nothing hangs or falls from above there, and
no upper floor fits. Shut bars keep room to walk past in front of them.

A solid is a `Built` box. The same box stops a body, a thrown pot, a beast and
a line of sight, and `Fittings` draws what is in it. Boxes that come and go ask
`RunState.Stands`. On current islands the mechanics keep their own time.
Changing the period of a running pendulum at the chest used to skip
part of its swing. `RunState.LegacyAlarm` retains that behaviour only
in the first two editions. A sailor crossing another hall gets the
same shadow, warning, blow and recovery when a crewmate lifts the glass.
The library still responds to noise and the flood keeps its 58-second cycle.

Each unbraked axe moves air on the two low passes per cycle. The motion
is a cosine in metres. Its peak speed is the throw times two pi divided
by the period in seconds. Six ticks before each crossing, the authority
sends the existing mechanical click at the low point. A listener matches
the blade by its seat and height, even if the event arrived late. Faster
edges drive a louder, brighter rush centred on the pass. A wall screens
the sound. This uses one stationary source at the crossing. The speed
dependence follows [Selfridge, Moffat and Reiss on sword swings](https://napier-repository.worktribe.com/output/3010497).
The filters and envelope are original.

Upper floors stand in blind courts: a stair, something missing in the middle, a
coffer, and a ladder down that stays down. Ladders over walls let down from
their far side only. One court holds a painted door that opens to whoever goes
round the pillar the right way.

In the third edition the alley builders fit each house after the hazards,
puzzles and people have their places. They use the grade, available headroom,
nearby hearths and footways to judge what survived. Where a bench fits by the
pressure pan, a relief shows how the counterweight works. A clear view six
metres from an upper landing can leave a gap between the jambs. A view
down into the next lane lowers the sill towards the guard. The sill still
blocks a visitor. A line of sight and the sound of a pot breaking can
pass through the gap.

A pot belongs to the shutter over its landing place. The pivot, height and
run clock set its fall. The clay lip, the contact shade close to the ground
and the crash on the paving give a visitor warning and a chance to learn
the interval. `CheckAlleys` tests the view and the solid frame, the load
on the stair and the link from the shutter to the impact.

From the third edition the pressure lock and its shortcut both keep a
passage to the exit after the Tideglass wakes the maze. The builders set
aside the same wall foundations before fitting the working shutters. Each
fall and rising wall must leave a way through the pressure lock alone and
save at least eight court crossings through the shortcut against the
unobstructed long way. An older district with less room keeps its original
saving. These are distances on the court plan. The journey checks compare
the actual walks in metres in both directions, blocking the other lock each
time. A fight can cost extra time.

A court on a gate tests the grade before and after furnishing. The shoulder
of a steep bank may leave only one walk to the opening, even with the
centre empty. The furnishing grid compares the rise over 0.4 m with the
same 0.61 slope used in the journey walk. This leaves a small allowance
for the 0.65 limit of a step inside one grid cell. The survey keeps its
heights. If a fitting would seal that shoulder it gives way.

The Empty Houses have lower floors too, over a room with a doorway of its own.
A board shows what it is worth. A sound one is whole and bowed. A rotten one
has gaps and sheds dust. Both creak under the first foot. The rotten one gives
way after `RunState.BoardGives`, whoever stands there. The sound one bears one
person with nothing heavy, and breaks under two, under mail and under the
treasure. Whoever goes through lands in the room, a little hurt at most, and
leaves by the door.

Some tombs of the Crypt can be opened. The sign on the lid tells how likely its
owner is to get up (`Grave.Odds`). One pair of hands needs five seconds, two
need half of that, and more hands are heard from further off, by the Hunter as
well. Work that is done stays done, so a lid that starts to stir can be left.
What lies inside helps on the way out or is a weight to carry. It is never
coins.

A quiet patrol picks reachable junctions using the local climb, distance
and places it remembers. Moving a hidden sailor between courts cannot
redirect it. A shout or the singing Tideglass can still reach it around a
corner. In the maze, when sight is blocked, the Hunter measures the way
through open courts and loses a metre of hearing range at each opening.
Within one court a screen reduces that range to 45 percent. Firelight still
protects sleepers until the maze wakes. Once the last sight or sound fades
the Hunter heads for the last place it knew, even on the way home.

Try `./lab check foes --seed 0 --hunter` and repeat with seed 7. The trial
moves only the hidden sailor, then compares silence with a runner calling
round an open corner. It also throws real firepots up or down a measured
lane and checks that the Hunter remembers a lost quarry.

On third-edition islands the same acoustic route carries a call to the
ordinary hunters. A click, bell or cry draws them to its source. They
can hear a footstep between glances. The singing glass gives its carrier
a 26 m voice, subject to the same walls. Hearing can renew a search,
but the creature needs a view to aim a fresh blow. After contact ends,
`Mind.Aim` keeps the last known position across a save. The sound model
estimates loss from the path through opening centres. It does not model
reflections. The creature trials compare a single call with silence,
move the hidden caller, restore the search and repeat the call closer
on the far side of solid stone.

On third-edition islands a beast that loses the crew walks home. The
46 m limit on looking for sailors saves sensory work. It does not end a
fall, finish a rescue or put the animal back at its den. A barred passage
still stops it. Crawlers climb only at their own ledges. A pilferer drops
what it took at its real position, even if nobody sees it arrive.
The route, anchor, pace and saved state are the same facts used on a hunt.
The course between courts follows open links, with local steps around
obstacles. This does not guarantee a way home through a blocked court.

`./lab check foes --trials` leaves a Briar and a crawler across a closed
grille, reloads, opens the way and compares the two journeys. It also
follows a pair helping one another and a stolen bandage outside view.

What stops a person stops a beast as well. When the books rise or the water
comes, whatever hunts there stands as still as the crew has to. Without that
the two would ask for opposite things and there would be no right answer. Foes
and the Hunter ask `Expedition.Lead` for the way round what stands in a court,
so that none of them hangs behind a crate.

The people belong to kinds of places, so the areas of a run decide who is
there. One of two sisters lies about everything, starting with where she is
sitting. Dask fights where he was speaking. Ansel can turn his own sling
on a sailor. For both, the anchor identifies the original speaker for the
figure and voice as they move. A toll or red thread protects the crew
until a particular guard sees the glass carried or comes under attack.
The witness remembers what happened across a save.

Lifting the treasure opens the way home. Two walls fall and up to four
rise, leaving a way from every court. The older mechanisms can change
their beat. The Hunter keeps its health and pursuit. There are no waves
of new arrivals on current islands. A walk still passes through roots,
while a rush or a roll catches. The test in
[WatchChecks](../tools/checks/Run/WatchChecks.cs) lifts the glass, passes
the old wave time and repeats the sighting around a stone corner with
empty hands. It also checks a night watch and its return after reloading.

### Carrying the Tideglass

On third-edition expeditions the sailor carries the 16 kg vessel near the
waist. The [handling reference](https://www.hse.gov.uk/msd/manual-handling/good-handling-technique.htm)
informed the stance. The dimensions are our own. The bottom settles 575 mm
above the soles. The two palms meet the same circular rail 330 mm higher.
`Harbor.CarryAt` puts the axis 740 mm ahead and 150 mm to the right. The
target travels with the carrier. On a quick turn the proposed step clears
the sailor's body within the existing speed limit. The load still has to
pass the actual walls, stairs and gunwale. In animation a low pickup can
fold the shoulder toward the rail without lengthening either arm.

The protected dial takes its six long points from the six stays and the
cradle aboard ship. The [hourglass](https://www.rmg.co.uk/collections/objects/rmgc-object-10242)
and [tidal calculator](https://www.rmg.co.uk/collections/objects/rmgc-object-10556)
at Royal Museums Greenwich informed the turned supports and rings.
On a ship with davits the starboard hand begins by the cathead. Every
starting station leaves the full stowing reach plus room for two bodies.
Restoring a crew keeps the sailors at their recorded positions.

The fittings and hands checks cover the contact envelope, raised rim,
low reaches and rail. The departure trial walks the pier and repeats a
loaded turn from a checkpoint. The ship visit checks all four stations.

Whoever sits still by a burning fire in the maze gets their breath back, slowly
and not all of it. It costs daylight, which is the price of everything else as
well. Coins buy a meal from the gardener, binding from the librarian, and from
the clockmender the end of every blade and hand, on the way out too. The stall
in the stone ring keeps a shelf for the way out: a coat, mending, and a charm
against the one blow that would have ended it.

The flood roars for five seconds before it comes and only hurts whoever is
still standing in it after `RunRules.SurgeBreath`. That is time enough to climb
a bank or to leave the court.

## Checks

```sh
./lab check run                                  # story, journal, plans, blows, endings, restart
./lab check run themes                           # all eight cards, survey weights and independent rolls
./lab check water ice                            # same brook before and after warming, then a walk onto the ice
./lab check puzzles --seed 0 --count 12          # every puzzle solved from its clue, wrong tries, reloads, damaged saves
./lab check hunt --seed 7 --log                  # four players of different skill, move by move
./lab check hunt --seed 12 --count 30            # a sweep, with health lost and runs ended by stage
./lab check hunt --seed 12 --count 12 --crew 2   # the same with company
./lab check hunt --seed 0 --count 60 --ways      # only that every court and every find can be walked to
./lab check maze --seed 0 --count 8              # every loft, ladder, person, deal and clock hand is tried
./lab check maze --seed 7 --only hunter          # hunter, foes, stairs, tombs, floors, deeds, loads, stakes or herds alone
./lab check maze --seed 0 --count 36 --ways      # reach alone, much faster than hunt --ways
./lab check maze --seed 0 --count 12 --pace      # an estimate of a person's time, apart from any bot
./lab check maze --seed 7 --at 33.5,-81.5        # everything near a point that could stop somebody
./lab check island --seed 0 --count 50          # what fifty islands offer, every page's height, every sign
./lab check island --seed 0 --count 6 --play     # somebody goes on every errand there is
./lab check hunt --seed 7 --keep DIRECTORY       # leaves a checkpoint of every new moment
./lab check hunt --seed 12 --count 6 --room      # a room plays along, and every frame has to open in a browser
```

The players use legal input and see what a screen would show, except that they
know the walls. Their times are a lower bound. A run that cannot be finished
fails the check. A lost run does not. Before anybody plays, both islands are
searched on foot from the landing, at a sailor's width and at the treasure's,
before and after the walls fall. Every court and every find has to be reached.

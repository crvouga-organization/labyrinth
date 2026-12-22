# A run

One run is one island, one life and one treasure. Rooms made since protocol 15
start one. Voyages saved before that keep the rules they began with.

## Where things live

| To change | Edit |
| --- | --- |
| Length, difficulty, prices of time and light | [RunRules.cs](../Assets/Labyrinth/Contracts/Run/RunRules.cs) |
| An item, a weapon, a price | a row in [Wares.cs](../Assets/Labyrinth/Contracts/Run/Wares.cs) |
| An enemy's health, reach, tell and pace | a row in [Foes.cs](../Assets/Labyrinth/Contracts/Run/Foes.cs) |
| A person, a job, a line, a clue, a theme, a curse | a page in [RunStory.cs](../Assets/Labyrinth/Contracts/Run/RunStory.cs) |
| What the island holds and where | [RunPlan.Island.cs](../Assets/Labyrinth/Contracts/Run/RunPlan.Island.cs) |
| What the maze holds, who guards it, what falls | [RunPlan.Maze.cs](../Assets/Labyrinth/Contracts/Run/RunPlan.Maze.cs) |
| The tower over the heart | [Spire.cs](../Assets/Labyrinth/Contracts/Run/Spire.cs) for its height, [HuntSpire.cs](../Assets/Labyrinth/Rendering/HuntSpire.cs) for its look |
| The planting of the outer ring | [HuntHedges.cs](../Assets/Labyrinth/Rendering/HuntHedges.cs) |
| Enemy behaviour, the Hunter and the Warden | [Simulation/Run](../Assets/Labyrinth/Simulation/Run) |
| How a puzzle works | [Puzzles.cs](../Assets/Labyrinth/Contracts/Run/Puzzles.cs) |
| Which puzzles a run has, where, and what they open | [RunPlan.Puzzles.cs](../Assets/Labyrinth/Contracts/Run/RunPlan.Puzzles.cs) |
| What the slabs say | [PuzzleWords.cs](../Assets/Labyrinth/Player/PuzzleWords.cs) |
| What a puzzle looks like | [HuntPuzzles.cs](../Assets/Labyrinth/Rendering/HuntPuzzles.cs) |

## Editions

A plan is derived, never saved, and a saved run points at its spots and foes
by number. So a run keeps the edition of the plan it began with. Runs saved by
protocol 15 are the first edition and `./lab check run` pins what it makes.
Everything new goes behind `Edition >= 2`. The next run in the same room starts
on the latest edition.

The maze, the puzzles, the foes and the island each add to a run in their own
files, through the hooks in `RunPlan`, `RunState`, `Expedition` and `HuntScene`
(`GrowMaze`, `ExchangeMaze`, `StepMaze`, `BuildMaze`, `ShowMaze` and so on).
Each has its own dice, so changing one leaves the others where they were.

## Puzzles

Sixteen kinds, on top of the pillars, bells and weight locks of the first
edition. Each stands in one court with a slab that says how it works. The clue
is what the slab, the court or the mechanism shows. Three of them (the stars,
the clock and the ear) ask for something that is written elsewhere: on a slab
on the way in, and on most islands on another beside the harbour road.

| Kind | What it asks | What a wrong try does |
| --- | --- | --- |
| Lamps | Light four bowls so that all burn together. Each holds less oil than the last. | They go out |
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
| Heads | Three heads, some of them liars, and one right chain | They laugh |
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

The tower and the hedges are only looked at. The tower stands on joints of the
surveyed walls and is as tall as it needs to be to show over the hills and
woods from the anchorage. Contacts, sight lines and routes ignore both.

A sailor whose connection returns is left alone until they first move or act.
The room keeps one save, always the latest, so there is nothing to go back to.
The other island of the pair is shaped while the summary is on screen, so that
a new run starts sooner. After a restart each browser has a minute to finish it
before the room counts it as gone, the same as when it first joined.

## Checks

```sh
./lab check run                                  # story, journal, plans, blows, endings, restart
./lab check puzzles --seed 0 --count 12          # every puzzle solved from its clue, wrong tries, reloads, damaged saves
./lab check hunt --seed 7 --log                  # four players of different skill, move by move
./lab check hunt --seed 12 --count 30            # a sweep, with health lost and runs ended by stage
./lab check hunt --seed 12 --count 12 --crew 2   # the same with company
./lab check hunt --seed 0 --count 60 --ways      # only that every court and every find can be walked to
./lab check hunt --seed 7 --keep DIRECTORY       # leaves a checkpoint of every new moment
./lab check hunt --seed 12 --count 6 --room      # a room plays along, and every frame has to open in a browser
```

The players use legal input and see what a screen would show, except that they
know the walls. Their times are a lower bound. A run that cannot be finished
fails the check. A lost run does not. Before anybody plays, both islands are
searched on foot from the landing, at a sailor's width and at the treasure's,
before and after the walls fall. Every court and every find has to be reached.

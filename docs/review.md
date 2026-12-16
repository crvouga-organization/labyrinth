# Review a voyage

Start with the part of an ordinary walk that most breaks immersion. Record
what the player saw, heard and tried. Choose one cause to change. Preserve
the original save and replay the same inputs on both sides of the change.
Include an unaffected observation, a failure and the worst ordinary result.

## Repeat a walk without a player

From the project root, use Python 3 and the .NET 10 SDK.

```sh
./lab verify --contracts
./lab check journey --seed 7 --actions --replay
./lab world --seed 7 --study --sight --recorded
```

The [journey](../tools/checks/Journey/JourneyChecks.cs) drives two sailors
through two generated islands with legal inputs and portable survey contacts.
It writes `.local/review/journey-7-v1.json` and a matching `.csv`.
Copy both to the private review folder before another run with that seed.
The separate `journey-7-crew2-v1.csv` ends on the home ship after the first
bank. Use that file for a single-island player review. The full pair includes
a second departure and is for testing transfer and awards.
The recorded sight check binds the completed trace to the exact chart,
generator, tick rate, pair and 1.60 m eye. Compare the walk with the
[bare and occupied surveys](content.md).

The [approach check](../tools/checks/World/Approach.cs) looks for three
separate masonry courses along at least five rays, three adjacent. It uses
a simplified horizon and vegetation. Keep misses. Check the same bearing
in motion with the actual foliage, light and haze. The [terrain horizon
method of Wang, Robinson and White](https://www.asprs.org/wp-content/uploads/pers/1996journal/oct/1996_oct_1157-1164.pdf#page=1)
is a useful reference for line-of-sight analysis.

Run `./lab verify --portable` for the offline suite. Keep
`./lab verify --portable --sweep` separate from routine checks. Use
`./lab verify` on the authorized dedicated Headless Editor runner for the
additional Edit Mode and Play Mode suites. The [engine journey](../Assets/Labyrinth/Tests/Journey/JourneyTests.cs)
uses Unity Physics. It still leaves native input, rendering and sound to the
packaged player.

## Check a packaged validation build

Use the [desktop review runner](../tools/player/README.md) with a matching
verified package, receipt and graphics device. On the M5 Air keep tests
offscreen and silent until the user schedules onscreen review.

```sh
./lab play --seed 7 --offscreen --silent
./lab review --seed 7 --crew 1 --offscreen --silent --clip 0:20
```

Play closes after the first seated render. The clip is a fresh twenty-second
excerpt. For a two-seat input trial use the matching recording from above.

```sh
./lab review --seed 7 --crew 2 --offscreen --silent --actions .local/review/journey-7-crew2-v1.csv
./lab check journey --seed 7 --crew 4 --actions --replay
./lab review --seed 7 --crew 4 --offscreen --silent --actions .local/review/journey-7-crew4-v1.csv
```

Keep the recording's seed and seat count. The launcher starts a private
authority for multiple seats. Contacts and network timing can change the
outcome. A missing event or failed session is evidence. Inspect the submitted
commands and confirmed contacts before attributing a difference to rendering.
Video encoding needs local FFmpeg with libx264 and ffprobe.

## Judge the complete trip

- Compare identical views, preset, light, weather, resolution and route.
  Include two unfamiliar seeds and free play. Follow a resident for five
  uninterrupted minutes, then repeat with one perceptible obstruction or call.
- Cover deck, landing, mill, last garden, rise, lock, shortcut, chest and
  return. Capture the approach, contact and consequence in one continuous
  15–30 second segment. Show the full voyage separately, including at least
  six seconds after securing the Tideglass. Check the display after departure.
- On the scheduled sound pass capture the live stereo mix. Name the listening
  device and check foot contacts, the wheel, the latch, voices and musical
  transitions. For a synthetic study use
  `./lab check presentation --wav "$(mktemp -d)/study.wav"`. Silent clips
  cannot establish mix quality.
- Archive the revision, dirty state, content digest, seed, checkpoint, input
  source, run mode and [frame measurements](performance.md). Validation runs
  write under `.local/player/review/`. Use `report.json` only after successful
  exit. Retain raw failures. Keep profiles, tickets, recordings and evidence
  private and outside Git.

Have an independent reviewer identify the most distracting defect. Share only
a material change with the shortest useful comparison. Label offline studies,
in-game captures, cuts and unverified claims. The user decides artistic
acceptance against the [creative standard](art.md).

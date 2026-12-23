# Who owns each decision

The repository root is the Unity project. [ProjectVersion.txt](../ProjectSettings/ProjectVersion.txt)
pins the Editor and [packages-lock.json](../Packages/packages-lock.json) pins
package resolution.

Start at the fact that changed and find the system that decides it. For example, a mill turns at the surveyed drive rate.
The scene and the paddle sounds both need its phase. Neither owns a second clock.

## Game assemblies

Paths below are relative to [Assets/Labyrinth](../Assets/Labyrinth/). Each
directory has an assembly definition. Keep engine bindings in the owning
assembly and the room authority independent of presentation.

| Path | Responsibility | First check from the project root |
|---|---|---|
| [Contracts](../Assets/Labyrinth/Contracts/) | Units, seed identity, chart queries, commands, presentation observations and shared dimensions | `./lab verify --contracts` |
| [World](../Assets/Labyrinth/World/) | Unoccupied survey, reservation, coast, settlement, travel, district fit and sealed chart pair | `./lab check world` |
| [Persistence](../Assets/Labyrinth/Persistence/) and [catalogue](../tools/catalogue/) | Bounded page and index readers, settlement records and packaged island identity | `dotnet run --project tools/catalogue -c Release -- test` |
| [Life](../Assets/Labyrinth/Life/README.md) | Household and animal decisions, sensed events, routes, stock, weather and their checkpoint | `./lab check life` |
| [Simulation](../Assets/Labyrinth/Simulation/) | Crew, equipment, supported movement, mechanisms, rescue, banking and expedition checkpoints | `./lab check voyage` |
| [Contracts/Run](../Assets/Labyrinth/Contracts/Run/) and [Simulation/Run](../Assets/Labyrinth/Simulation/Run/) | [One permadeath run](run.md): plan, items, enemies, people, rules and live state | `./lab check run` |
| [Session](../Assets/Labyrinth/Session/) | Admission, chart exchange, ordered commands, room storage and transport | `./lab check room` |
| [Session/Bridge](../Assets/Labyrinth/Session/Bridge/) | Solo profiles and shared authority, crew accounts, guest views and reconnection | `./lab check bridge` |
| [Art](../Assets/Labyrinth/Art/) and [workshop](../tools/ingredients/README.md) | Reusable models, material and sound sources, fitted district geometry | `./lab ingredients test` |
| [Motion](../Assets/Labyrinth/Motion/), [Rendering](../Assets/Labyrinth/Rendering/) and [Audio](../Assets/Labyrinth/Audio/) | Pose and tailored shapes, light and materials, contact voices and stereo mix | `./lab check presentation` |
| [Player](../Assets/Labyrinth/Player/README.md) | Keyboard and mouse controls, panel, camera, prompts, photographs and capture | `./lab check controls` |
| [Editor](../Assets/Labyrinth/Editor/) and [headless runner](../tools/headless/README.md) | Scene and build settings, package identity, dedicated Headless Editor builds and test execution | `./lab doctor --policy` |
| [Tests](../Assets/Labyrinth/Tests/), [PlayTests](../Assets/Labyrinth/PlayTests/) and [portable checks](../tools/checks/README.md) | Legal input driver, recorded observations and independent assertions | `./lab check journey` |

## What the land looks like, and who decides it

A run plans its woods, waters and stones once from the chart. The server bumps
people into the same trunks and pushes them with the same waves that the player
sees. Nothing below keeps a second copy of those facts.

| Fact | Decided in | Drawn by |
|---|---|---|
| Where each tree stands, how tall it is and what grows under it | [Contracts/Woods](../Assets/Labyrinth/Contracts/Woods/) | `LabyrinthTree`, `LabyrinthFarTree`, `LabyrinthCover` and `LabyrinthPlant`, fed from [Rendering/Nature](../Assets/Labyrinth/Rendering/Nature/) |
| Sea level, waves, current and depth at any place and tick | [Contracts/Sea](../Assets/Labyrinth/Contracts/Sea/) | `LabyrinthSea`, `LabyrinthStream` and `LabyrinthSpray` |
| Loose rocks and boulders | [Contracts/Stones](../Assets/Labyrinth/Contracts/Stones/) | `LabyrinthRock` |
| An island's fate, its weather, and what lies on the ground | [Themes](../Assets/Labyrinth/Contracts/Run/Themes.cs) | [LabyrinthFrame](../Assets/Labyrinth/Rendering/Resources/LabyrinthFrame.hlsl) and `LabyrinthFall` |
| The front passing over an island, and where its clouds stand | [Fronts](../Assets/Labyrinth/Contracts/Fronts.cs) and [CloudDrift](../Assets/Labyrinth/Rendering/Daylight.cs), from the seed and the tick alone, so a whole crew sees one sky | `LabyrinthDome`. The village takes its rain and wind from the same front. `FrameFacts.Pass` lets snow and ash come and go with it (`Spells`), and `FrameFacts.Cover` the clouds (`Fair`). The rules never read what falls. `./lab check weather` counts what hangs over twenty islands |
| Sun, sky, haze, exposure and tone | [Atmosphere](../Assets/Labyrinth/Rendering/Atmosphere.cs) | Every shader, through `LabyrinthFrame.hlsl`. No shader lights itself |
| Which material something is made of | [Finishes](../Assets/Labyrinth/Rendering/Finishes.cs) | [LabyrinthBuilt](../Assets/Labyrinth/Rendering/Resources/LabyrinthBuilt.hlsl) for what people built, `LabyrinthGround` for land |
| Where the village's sheep and martins are and what they do | [Life](../Assets/Labyrinth/Life/README.md) | [AnimalsHerd](../Assets/Labyrinth/Rendering/AnimalsHerd.cs) |
| Every other small animal: gulls, crows, hens, the dog, crabs, fish, moths | Nobody. [AnimalsPlaces](../Assets/Labyrinth/Rendering/AnimalsPlaces.cs) finds their places in the chart, the clock moves them, and they mind what [AnimalsNews](../Assets/Labyrinth/Rendering/AnimalsNews.cs) reads from the state every client has | [AnimalsField](../Assets/Labyrinth/Rendering/AnimalsField.cs) and `LabyrinthAnimal` |
| How detailed something is drawn at a distance | [SceneQuality](../Assets/Labyrinth/Rendering/SceneQuality.cs) and the levels made while loading | The views in [Rendering/Engine](../Assets/Labyrinth/Rendering/Engine/) |

Scanned models and materials come from [tools/scans](../tools/scans/README.md)
and [tools/ingredients](../tools/ingredients/README.md), and bodies from
[tools/people](../tools/people/README.md). Each keeps the source, licence and
hash of what it downloads. The game only receives what they bake.

[The studio](../tools/studio/README.md) draws the game's own meshes and shaders
in a browser without Unity. Label its pictures as offline renders.

[Unity contacts](../Assets/Labyrinth/Simulation/Engine/UnityContacts.cs) resolve
physical support. The portable journey uses a survey approximation. On the
authorized runner use `./lab test edit` for the two-landfall physics test and
`./lab test play` for the seated trial and boarding checks. Recheck the
integrated result in the [packaged player](review.md).

## Shared changes

`./lab scope PATH...` looks up the rows above, the assemblies that use a path,
any shared surface below and the branches and worktrees of this repository that
changed the same files. Without a path it takes what this checkout changed. It
is advice as of the last `git fetch`. It reserves nothing and always lets you go on.
Run it before editing and again before opening a pull request. When another
branch has a version, compare it and build on that work or choose another file.

- Name the starting commit, owned files, source facts and units, compiled
  products, live state owner and consumers. Give each contributor the same
  reproduction command, expected effect and one fact that must stay fixed.
- Coordinate changes to public types, saves, protocol, tick order, package
  locks, build identity and workflows before changing either end. Keep each
  Unity asset with its `.meta` when moving it. Preserve the GUID.
- Run `python3 -B tools/project.py` to check GUIDs, direct assembly references
  and package locks. The [assembly compiler](../tools/assemblies/README.md)
  checks the standalone API surface. Use the .NET 10 SDK and Python 3 for
  `./lab verify --portable`, the broader offline suite. Neither replaces an engine import.
- The [lobby](../platform/lobby/) and [room service](../platform/cloudflare/README.md)
  own invitations, hosted storage and the public service boundary. Keep
  publication outside development checks.

Bring the ordinary case, worst failure and changed-cause replay to an independent
reviewer. The user is creative director. Follow the [art direction](art.md)
and [performance requirements](performance.md) before asking for acceptance.

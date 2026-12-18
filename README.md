# Labyrinth

Sail out with a crew of one to four. Find a working port or a trading boat,
follow the land to the ancient waterworks and bring the Tideglass home.
Only securing it in the ship’s cradle pays the crew. The trophy stays
aboard when you sail again.

## Play in a worktree

### Browser

On an approved Linux x64 host, [build the Web player and server together](tools/headless/README.md#private-server-and-web-validation).
In the returned `source` directory, use Node 26 to start a
[private lobby](platform/cloudflare/README.md#private-browser-session).

```sh
npm --prefix platform/cloudflare ci --ignore-scripts --no-audit --no-fund
node platform/cloudflare/web-local.mjs --session harbor
```

Open [the local game](http://127.0.0.1:8787/). The page enters the Unity
menu, where you create a room, join one, or open a saved room. The
invitation is that page's address. Click the game to look around. Walk
with WASD and use **E** to interact. A second browser profile can open
the same address. To return, use the same build, session name, address
and browser profile. This session is private to the host.

### Native validation player (developers only)

Labyrinth ships only in the browser. For local Play Mode checks and
reviews, use a private Linux [validation player](tools/player/README.md)
built for the selected commit. It is never published. Invitations and
rooms are managed in the Unity menu.

Unpack the private validation artifact into a separate directory. Use both
SHA-256 values printed by the trusted build job for this commit.

```sh
./lab import-build "$ARTIFACT" --archive-sha256 "$ARCHIVE_SHA" --receipt-sha256 "$RECEIPT_SHA"
./lab play --seed 7
./lab play --seed 7 --watch
```

The **Play Labyrinth** action watches for compatible builds. Reusing a seed
continues that worktree’s expedition. Choose any unsigned 64-bit decimal seed
for another world. Keep worktree saves, logs and tickets in `.local/`.

Look with the mouse and walk with WASD. Use **E** to interact and **Q**
to cancel a reach or put something down. **F1** opens the
[controls and settings](Assets/Labyrinth/Player/README.md).

## Run the checks

Start at the repository root with Python 3.11+, Git and the .NET 10 SDK.
Use Node 26 for the room service. The following commands run without an
Editor or a license.

```sh
./lab verify --contracts
./lab verify --portable
./lab world --seed 7 --study --sight
./lab check journey --seed 7 --actions --replay --overnight
./lab world --seed 7 --sight --recorded
npm --prefix platform/cloudflare run test:offline
```

The portable voyage uses survey contacts. It checks two landfalls,
loaded travel, checkpoint recovery and awards. The separate
`./lab verify --portable --sweep` covers more seas, settlements and crews.
See [reproduction commands](tools/checks/README.md) and
[how to review a trip](docs/review.md).

## Build

The root is the Unity project. [Assets/Labyrinth](Assets/Labyrinth/)
contains the C# assemblies, shaders, UI and tests. [Packages](Packages/)
and [ProjectSettings](ProjectSettings/) pin the project inputs.
The [workshop](tools/ingredients/README.md) and
[island catalogue](tools/catalogue/README.md) feed both player and server.
Use a fresh destination for each independent bake.

```sh
./lab content "$PWD/.local/content-study" --rebuild
./lab doctor --policy
./lab build server --plan
```

Use the [dedicated Headless Editor](tools/headless/README.md) on an authorized
Linux runner for `./lab verify`, `./lab build server`, `./lab build web` and
`./lab build linux`. The [private validation workflow](.github/validation/README.md)
checks an exact reviewed revision. Player startup, Unity Physics, hardware
frame timing and live audio require a native run.

**Release status** — Labyrinth is a browser game. [Browser delivery](docs/deployment.md)
publishes the Web player and its room authority. There is no desktop download.

## Working on the game

- [Owners](docs/owners.md) and [worktree isolation](docs/isolation.md)
- [World and content rules](docs/content.md) and [shared causes](docs/systemic-audit.md)
- [Art direction](docs/art.md), [play studies](docs/tasks.md) and [frame budget](docs/performance.md)
- [Room service](platform/cloudflare/README.md) and [browser delivery](docs/deployment.md)

# Worktrees and player data

Use the selected commit in a dedicated worktree. Run commands from its
root. A developer should be able to stop the game, remove their build
and start a second worktree without changing another expedition.

| Owner | Local paths | Lifetime |
|---|---|---|
| Unity | `Library/`, `Temp/`, `Logs/`, `UserSettings/` | Per checkout |
| [Build runner](../tools/headless/README.md) | `.local/headless/`, `Builds/` | Native products and evidence. [A bounded number of copies](../tools/headless/README.md#what-stays-on-disk) |
| [Workshop](../tools/ingredients/README.md) | `.local/ingredients/` | Immutable entries by recipe and platform |
| [Player](../tools/player/README.md) | `.local/player/` | One active session, private history and clean recovery copies |
| [Checks](../tools/checks/README.md) | `.local/review/`, `.local/survey/` | Recordings, measurements and charts |

The only state worktrees share is the [list of expensive jobs](../tools/headless/README.md#share-the-computer)
in `~/.local/share/labyrinth/turns/`. It holds no source, product or evidence.

The build runner copies the committed project into private staging. The
Editor generates the scene, pipeline, material templates and identity
there. Verify the project version and package lock before import and keep
source bytes unchanged afterwards. It removes its old copies by itself and
stops the Unity processes it started. Never clone the repository to build it.
[Build in your worktree or in one reused builder](../tools/headless/README.md#build-without-another-clone).
Never share a writable Unity Library,
a profile folder or a review stop file between worktrees.

The player verifies the commit, build report, archive contents, modes and
content before launch. `./lab play --seed 7 --watch` keeps watching for a
matching verified package. Save and reopen the expedition before judging
a change. A failed candidate must leave the previous clean state usable.
Do not copy credentials into command arguments, a trace, a screenshot,
a test or a CI artifact.

Use loopback with an allocated port and a fresh private data root for
multiplayer tests. Stop only processes created by the test. Keep private
join tickets and room caches separate from local solo progress.
Never touch real saves, publish or provision
services from a worktree review.

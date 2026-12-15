# Labyrinth · The Saffron Mill

**Sail to the island. Find the Tideglass. Bring it home.**

One to four treasure hunters arrive in a fishing village beneath ancient
walls. Take a look at the empty cradle on deck before you head ashore.
The road leads uphill past the mill and through a gate that closes at night.
The villagers have their own business. Listen for the bell and look for
the lighthouse to find your way back.

The desktop game uses Bevy and a shared 30 Hz Rapier authority. This
checkout is a development study of the first district. The public build
follows `main` and may be different. Browser gameplay is paused.

The [hosted lobby](https://labyrinth.chrisvouga.dev/) manages saved
rooms and invitations. Use the standalone launcher to play. Each room
autosaves and seats up to four. Keep your invitation private and use the
same browser for room management. Clearing cookies removes management
access. See [online play](net/README.md) and [desktop delivery](docs/deployment.md)
for the installed channel and compatibility checks. Local play from a
checkout needs no account or installed game.

## Play the selected checkout

Click **Play Labyrinth** in the T3 project scripts, or run `python3 tools/play.py`.
The first build compiles Bevy. Run from a graphical session. Linux uses X11
or XWayland. On a headless MS-A2, connect to GNOME Remote Desktop first and
keep the session open. The launcher checks the user session for an active
monitor before compiling. It never searches for another user's display.
On Debian derivatives it unpacks missing ALSA and XKB development libraries
under .local without installing packages system-wide. Other Linux distributions
need the ALSA development package, pkg-config, and XKB X11 runtime.

| Control | Use |
|---|---|
| Mouse, WASD | Look and walk |
| E | Pick up, grip, work the latch, rescue, pass or stow the Tideglass |
| 1 to 4, Q | Choose a slot or set down what you carry |
| F | Call out within earshot of workers or animals |
| R | Recover a lost barrel near its original spot |
| Z | Sleep at the last cottage |
| N | Begin another expedition after a win or wipe |
| F12, Escape | Save a first-person screenshot, leave |

The first district holds one physical Tideglass beyond the sluice.
Lifting it takes both hands. Look at a nearby friend to pass it, or put
it down to free your hands. A dropped treasure stays in the world and
someone nearby may take an interest. Hold the way open or work the latch
from beyond the gate. Secure the treasure in the cradle aboard your boat
to finish. Everyone who took part earns the trophy, including fallen crew.

### Iterating

- `python3 tools/play.py 42` uses a different save and layout. The OS picks
  the port. A lease prevents two hosts writing the same checkout's save.
- The launcher keeps the last working client while rebuilding Rust. A successful
  build restarts the room and reuses the return ticket. Compatible saves restore
  position and look direction. Never discard an incompatible save to make a
  test pass.
- Lighting, haze and roughness in client/look.json and the world shader in
  client/assets reload in the running client. Existing gameplay packs can
  retune scent, movement and gate damping at a tick boundary in development.
  Changes to mass, collision bounds or layout require a fresh seed. Adding
  or deleting a pack rebuilds the generated index. Imported models and
  art made in Rust rebuild and restart. Re-bake changed artwork first.

Protocol 9 carries twelve residents independently of the four player
seats. Earlier saves retain the party, trophies and standing grain.
Past seal wins remain history and cannot produce a second delivery.
Keep the original save when testing an upgrade. Record new input traces
after an authority or content change.

- `cargo xtask play 7` runs once without the development watcher.
  `cargo xtask four 7` launches four independent windows sharing that room.
  Loopback play needs no account. For the [hosted room](net/README.md), run
  `python3 tools/play.py online` with a private invitation. Remote play uses
  WSS. It joins the deployed server and leaves local saves alone.
- `cargo xtask preview 7` takes an entry shot. `cargo xtask capture 7 walk-fruit-friend`
  runs a networked input walk with a companion and saves stills under .local/photos.
  Add `-dusk` or `-night` to the last argument for a time-of-day fixture.
  The ordinary day lasts 16 minutes.

## Verify

`python3 tools/verify.py` exercises the headless path. Add `--sweep` for all
layouts. For native review on Linux, use `python3 tools/studio.py market 7`,
`python3 tools/studio.py film 7 day` and `python3 tools/studio.py sheet`.
For a two-client trip via the oak with a night return run
`python3 tools/studio.py film 7 home`. Use `watch` and `interrupt` in place
of `home` to stand by the market or call once. These walks send synthetic
controls. There are no tour events in the simulation. For identical poses run
`python3 tools/studio.py quiet 7` and repeat with `call`. Evidence stays under
`.local/review` or `.local/photos`.

Run `cargo run --locked -p houses` for an [offline set of fitted house
fronts](client/generators/houses/README.md). No Bevy or Blender required.
See [the next three worktree briefs](docs/tasks.md).

Run `python3 tools/content.py check` to verify [compiled releases](docs/content.md).
The [catchment generator](wire/generators/basin/README.md) makes shared
terrain and soil data for all 32 compiled layouts. Walk toward the oak in the
low part of the crossing and listen as footfalls change with the ground.
Run `cargo test --locked --workspace --exclude client --exclude houses` without a display,
sound device or render packages. Use `cargo test --locked -p domain goat`
for one pack, `cargo xtask packs` for all definitions, and
`python3 tools/boundaries.py` for dependency checks.

`cargo xtask sim 7 fruit` records ordered inputs and full checkpoint digests
under .local/7.json. `cargo xtask replay 7` replays them through a mid-walk
restore and stops at the first mismatch. Omit fruit for the solo barrel route.
Run `cargo test --locked --release -p sim --test voyage -- --ignored --nocapture`
to carry the treasure through every compiled layout and back aboard.
Run `cargo test --locked --release -p domain settlement_sweep -- --ignored --nocapture`
to watch the residents through five minutes per page. Run
`cargo test --locked -p sim layout_sweep -- --ignored --nocapture`
to certify one case from each of the 144 puzzle layout classes. To drive a real server with
four synthetic socket clients, run `cargo build --locked -p server` then
`cargo run --locked -p server --example probe`.

See [ownership](docs/owners.md), [art direction](docs/art.md), and
[review practice](docs/review.md) before adding content.

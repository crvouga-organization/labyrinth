# Labyrinth · The Saffron Mill

A small first-person expedition for one to four players. The native Bevy client
joins a headless 30 Hz Rapier authority. Artwork and sound are made from source.
No editor, external assets or hosted account are required.

Open [Labyrinth](https://labyrinth.chrisvouga.dev/) in a desktop browser with
WebGPU. Choose **Create room** or open a friend's private invitation and
select **Join room**. Click to play. Press Escape for **Copy invite** and
**Save & leave**. Each room autosaves and seats up to four. Play, invite or
delete from **Saved rooms** in the same browser. Clearing the site's cookies
removes your management access. For local play use the native launcher below.
Feature branches merge into `main`, which [deploys the game](docs/deployment.md).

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
| E | Pick up, grip, release, rescue, secure a latch or take a prize |
| 1 to 4, Q | Choose a slot and set down its contents |
| F | Call out within earshot of workers or animals |
| R | Recover a lost barrel near its original spot |
| Z | Sleep at the last cottage |
| N | Begin another expedition after a win or wipe |
| F12, Escape | Save a first-person screenshot, leave |

From the high doorstep, walk downhill past the market and covered well.
Cross the brook beside the working wheel. Follow the ruts over the meadow
to the great wall or leave the track to explore the groves, eastern oak and
outer wall. The threshold lies 365 m north of the doorstep. Once inside climb the two bends into the abandoned waterworks.
The barrel follows your grip while you move. Leave it inside the brass ring.
Cross and work the latch on the right. Take the small brass sun beyond
the gate. Back in the village, look for it on the plinth above the bridge.

For a different outcome, take the red apple just inside the yard, stand a
pace short of the plate and face its centre. Set the apple down with Q and
step clear. Watch the rope while the animal investigates. Have someone call
out before securing the gate. Try the same thing after latching it.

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
  Version 5 reads versions 1 through 4. Moving to the distant village
  rebuilds static collision and resets resident routines and velocity. Earlier
  v4 saves acquire missing flock and work state. Inventory, animal
  deaths, progress and return tickets persist. For the new doorstep use a
  fresh seed. Old traces must be regenerated.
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
terrain and soil data for seeds 7, 118 and 241. Walk toward the oak in the
low part of the crossing and listen as footfalls change with the ground.
Run `cargo test --locked --workspace --exclude client --exclude houses` without a display,
sound device or render packages. Use `cargo test --locked -p domain goat`
for one pack, `cargo xtask packs` for all definitions, and
`python3 tools/boundaries.py` for dependency checks.

`cargo xtask sim 7 fruit` records ordered inputs and full checkpoint digests
under .local/7.json. `cargo xtask replay 7` replays them through a mid-walk
restore and stops at the first mismatch. Omit fruit for the solo barrel route.
Run `cargo test --locked -p sim layout_sweep -- --ignored --nocapture`
to certify one case from each of the 144 puzzle layout classes. To drive a real server with
four synthetic socket clients, run `cargo build --locked -p server` then
`cargo run --locked -p server --example probe`.

See [ownership](docs/owners.md), [art direction](docs/art.md), and
[review practice](docs/review.md) before adding content.

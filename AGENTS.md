# Labyrinth

**Player immersion is the highest priority.**
Use The Legend of Zelda: Twilight Princess as the sole minimum for graphics,
animation, sound design, music and overall fidelity. Keep all work original.
Visuals and animation, sound and
music, and the quality of inhabitants matter equally. Fix the most obvious break
on a normal walk before widening scope. Preserve player control. The user is
creative director and approves references. Every current capture is a study.

**Derive as much as possible.** Start with a cause shared by independent
systems. Let terrain determine drainage, drainage influence growth, and
past use leave wear. Share actual conditions and resolved contact across
movement, sound and appearance. Give every new fact an owner, units and a
repeatable test that changes one cause. Choose the simplest convincing model.
Stylize for beauty and clarity. Discard variation that weakens the experience.

**Generate the world offline. Bring it to life at runtime.** Bake persistent
facts, histories, art and expensive analyses into validated release data.
Use [the compiler](docs/content.md) explicitly. Ordinary builds and PRs read
precompiled data. Never add generation to startup, a Cargo build script or a
routine check. Reserve runtime work for interactions, dynamic decisions,
physical motion, weather and consequences. Report outstanding migration work.

**Let local conditions decide outcomes.** Start with the
weakest moment in the existing district. Keep an unprompted five-minute
market watch interesting. Author land, needs, perception and affordances.
Players can walk off trail, interrupt, arrive late or do nothing. Camera,
route progress and capture mode may never tell the world what happens.
Prefer contact, constraints and load paths for mechanisms. Movement must
show intent, anticipation, balance, planted feet and recovery.

Research established methods and cite what informed the work. Select a
compatible compiled world at creation. Give each generator its own fixture, budget, batch comparison and
reproduction command. Reject broken output mechanically. The creative director
chooses what is beautiful. Read [the production rules](docs/art.md) first.

Make the downhill market, working mill, open country and forbidden wall
distinct at walking speed. Keep village routines outside. Prefer a small
change in one owner’s directory. Gameplay meets through sensed stimuli, contact
and resolved facts. Keep the authority usable without graphics or a network account.

Read [owners](docs/owners.md) and [art guide v5](docs/art.md) before changing
contracts or presentation. Start each task from the named green commit in a
separate T3 worktree. Leave Cargo.lock, workspace policy, protocol, saves,
schedule, CI and global style to their owners. No generated source in Git.

- Run `cargo test --locked -p domain <pack_name>` for content.
- Run `cargo test --locked -p sim` for the production physics route.
- Run `cargo xtask sim 7` and `cargo xtask replay 7` to compare full state.
- Run `python3 tools/boundaries.py` for dependency checks.
- Run `python3 tools/content.py check` to verify precompiled content.
- Run `python3 tools/verify.py` for the headless suite, replay and four clients.
- Run `cargo xtask play 7` or `cargo xtask capture 7` for native review.

For presentation start with [the working example](client/AGENTS.md).
Use `python3 tools/studio.py market 7` on Linux for matched daylight and lantern
frames. Pause to watch village life, improvise a physical interaction, then
return through the same place. Review in motion with the live mix.

Report exact checks and owned paths. Follow [review practice](docs/review.md).
Show early in-game views in chat so the user can steer. Preserve matched
before/after evidence, short motion clips with sound and frame measurements
when applicable. Keep evidence local unless publication is requested.
Use local git. Never provision hosted services as part of a content change.

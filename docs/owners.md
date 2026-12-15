# Write boundaries

| Path | Owner and public contract |
|---|---|
| wire | integrator, versioned value types and stable coordinates |
| cartography, wire/src/chart.rs | creation owner, isolated survey workers, bounded plans and immutable versioned charts |
| net/src/survey.rs, platform/cloudflare/chart.ts | room owner, pre-seat chart agreement, transfer and private persistence |
| wire/generators/worlds, wire/src/worlds | release integrator, exact ordered world identities and admission |
| wire/generators/inlet, wire/src/inlet | geology owner, prehuman relief, flow, soil and full-coast site search |
| wire/generators/tracks, wire/src/tracks | travel owner, freight clearance, light paths and wear |
| wire/generators/millrace, wire/src/port/current.rs | contact owner, wheel fit and paddle entries shared by sound and movement |
| domain/packs/<namespace>/<name> | content author, pack.json and local fixture.rs |
| domain/src | rules owner, typed definitions, layout, sensory choices and mechanical response |
| physics | contact owner, Rapier insertion, mobility, supported mass and constrained gate |
| wire/src/country.rs and region.rs | world owner, metre grid, ground interpolation and trunk survey |
| wire/generators/basin, wire/src/basin.rs | watershed owner, precompiled heights, soil moisture and catchment area |
| wire/generators/haven, wire/src/haven.rs | ecology owner, land-use scores, waterline and bank displacement in metres |
| wire/generators/grove, wire/src/grove.rs | vegetation owner, millimetre trunk inventory consumed by collision and art |
| wire/generators/reserve | geography owner, connected bay graph, five-ring capacity and loaded access before construction |
| wire/generators/valley, wire/src/valley.rs | world owner, compiled passages and perimeter coordinates in metres |
| wire/generators/town, wire/src/terrain | land planner, half-metre port grid, house plots, approach points and historical wear |
| wire/src/port.rs, wire/generators/lanes, wire/src/lanes.rs | navigation owner, footprints and compiled pedestrian fields based on that survey |
| domain/src/village | life owner, observation, needs, memory, local inventories, errands and resolved deliveries |
| client/generators/people, client/src/locals | character owner, fitted skins, contacts, load and gaze from live residents |
| client/generators/pigments, client/assets/pigments.wgsl | material owner, baked surface families and filtered sampling |
| physics/src/perimeter.rs, client/src/rampart.rs, client/src/sound/doors.rs | contact, presentation and mix owners each consume the same threshold and measured lift |
| client/generators/bower, skerries and regrowth | ecology and rock owners, licensed shape bounds and compiled placements shared with contact |
| client/generators/cropland, meadow and estuary | landscape owner, grounded vegetation, water stage, flow and bank geometry |
| client/generators/ashlar, bedding, climbers and winch | works owner, paired masonry, vault bearings, plant growth and mechanisms driven by live loads |
| client/generators/houses | architecture author, fitted bay grammar and offline elevation studies |
| tools/content.py, content/current | compiler owner for formats and validation, domain owners for their named pack and receipt |
| domain/src/flock.rs, domain/src/flock | wildlife owner, saved motives, finite grain, local steering and bird observations |
| sim | integrator, fixed schedule and checkpoint. Interactions and inhabitants submit commands here |
| scenario | test owner, reads replicated views and emits only legal inputs |
| net | network owner, binary codec and client transport |
| server | session owner, membership, fixed deadline and durable storage |
| client | presentation owner, Bevy schedules, lighting, generated art and mix |
| desktop, tools/desktop*.py | delivery owner, native build identity, signed channels, installation, safe activation and rollback |
| tools | verification owner, replay runner and dependency enforcement |

Cargo metadata enforces the direct edges in tools/boundaries.py. A negative
control is available with `python3 tools/boundaries.py --forbidden`. Rust packages
build into each checkout's target directory. The OS assigns a port. Save,
trace and ticket files are under .local in the checkout.

## Copy for one task

Name the source facts, shared primitives, offline outputs, live state and tests.
The moment to protect is a crew securing one physical Tideglass in its
boat. Merely lifting it earns nothing. Give a neutral observer and a crew
one changed condition. Record the perception or contact, resulting decision
and consequences. Explain how this can arise in an unseen world. Include
the ordinary and the worst result and repair the generator or simulation.
No individually approved layouts, seed exclusions or scripted encounters.
Keep live state in the owning system. Compile static facts independently.
Preserve 60 FPS sustained on the M5 MacBook Air. Report p50, p95, p99,
missed frames, warm windows, display mode, quality and hardware for the
native voyage and four players. Label proxy data. Include the short
verification command and put the full sweep outside the delivery path.
Use The Legend of Zelda: Twilight Princess as the sole minimum for graphics,
animation, sound design, music and overall fidelity. Keep all work original.
Name the biggest break in immersion and keep the user’s approval pending.
Start from COMMIT in a separate T3 worktree. Write only PATH. Use CONTRACT
with INPUT to produce OUTPUT. Copy FIXTURE without dependencies on peer tasks.
Derive as much as possible. Name the shared fact, its units, owner and consumers.
Bake reusable work offline. Fit the chosen island at creation. Keep live interactions in the room. Cite TECHNIQUE.
Demonstrate how one changed CAUSE changes the result. Do not change NON_GOALS.
Run CHECK. Commit only these paths when CRITERIA pass.
Report the commit, checks, integration order and any limitations.

## Creative ownership

Immersion decides priority across disciplines. The presentation owner maintains
shared camera, light, shader families, scale, master mix and technical budgets.
The user decides artistic acceptance. Each brief names just one owned path and
one moment the player should notice. Present competing treatments in isolated
worktrees with matched inputs. Integrate only after checking in game.

| Discipline | Working boundary |
|---|---|
| Art direction | docs/art.md and approved reference decisions separate from studies |
| Technical art | client/src/light.rs, sky.rs, exhibit.rs and shared shaders |
| Environment | One local pack in client/assets/packs or one landmark module |
| Character | One model family in client/src/locals or client/src/figures |
| Animation | Pose and gait in that family's motion module, consuming replicated state |
| NPC behavior | domain/src/village.rs or one pack fixture, independent of appearance |
| Composition | client/src/sound/music, including players and parts |
| Sound design | client/src/sound/synth.rs and individual cue layers within agreed levels |
| Independent review | A fresh reviewer uses local evidence and owns no production files |
| Hosting | platform/cloudflare, coupled only to public network and persistence formats |

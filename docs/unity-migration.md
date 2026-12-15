# Labyrinth · Complete Unity migration

**Decision — rebuild the entire game in Unity 6 LTS and C#.** Use one Unity project for the desktop player, local play, dedicated server, procedural generators and executable tests. Unity owns the simulation, physics, rendering, animation, audio, UI and networking. The migration ends when the game builds, updates, hosts rooms and preserves existing progress without the old toolchain. This is the implementation plan. It does not authorize a production switch.

**Simulation first. Graphics second. Generate from causes throughout.** A player can stand still for five minutes and enjoy watching the world live. A rainstorm changes the ground, the way a loaded resident walks, the sound of each footfall and what a nearby animal hears. Each of those systems reads the same conditions. Changing one cause should produce a chain of observable effects.

**Player promise.** Install Labyrinth once on an Apple Silicon Mac. Enter any seed offline or create a room for up to four. Leave the home ship by boat, visit a working port, cross country, explore the ancient works, recover the Tideglass and secure it aboard. Sail again. An automatic update between sessions preserves the island, crew, history and trophies.

**Production promise.** AI agents write the implementation, generate reusable ingredients and author the rules. A clean checkout and authorized GitHub Actions runners produce the game without anyone opening the editor, placing objects, wiring graphs, configuring an inspector or publishing a build by hand. The creative director decides what is beautiful. Players never need the Unity Editor, a model service or development tools.

## 1. Start from the merged game

Finish the current release first. Pin its green `main` commit, public delivery state and content digests. Work on feature branches in isolated worktrees. Keep the last released game available during migration. Direct new game development into Unity. Use the old code to capture behavior, read formats and diagnose differences. Never ship it behind a native plug-in, launch it as the new game's server or maintain two implementations of a rule.

Capture a reference voyage with legal inputs, an undisturbed day and night, one interrupted errand, sanitized saves at difficult moments, room exchanges, update fixtures and matched camera and audio samples. Include unsupported and failing cases. Distinguish features in the merged baseline from future design goals. Capture a real installed version wherever one exists.

Generate a coverage inventory from `git ls-files` at the pinned commit. Each path maps to one owner, a Unity destination or retained platform responsibility, a test and an explicit retirement condition. Use directory rules plus exceptions. Include unlisted work that lands before the freeze. CI rejects unmapped files, overlaps and claims of completion without evidence.

| Source responsibility | Destination and required behavior |
|---|---|
| `wire/src`, IDs, formats, headers and snapshots | `Labyrinth.Contracts` and `Labyrinth.Persistence`. Preserve units, canonical ordering, room identity, chart transfers, version negotiation and readable saves. |
| `cartography`, `wire/generators`, chart banks and `content` | `Labyrinth.World`. Move the complete seed compiler, validation, caching and publication into runtime C#. Separate reusable ingredients from seed-specific facts. |
| `domain/src`, `domain/packs` | `Labyrinth.Life`. Port definitions, senses, motivation, memory, agriculture, goods, commerce, social behavior, weather and wildlife. Keep isolated rule fixtures. |
| `physics`, `sim`, interactions, voyage, cargo and migrations | `Labyrinth.Simulation` using Unity Physics. Reproduce physical behavior, tick ordering, survival, two voyages, saves, shortcuts and exactly-once rewards. |
| `net`, `server`, storage callbacks and probes | `Labyrinth.Session`. One C# authority, binary transport, admission, seat recovery, checkpoints, claims and headless Linux hosting. |
| `client/geometry`, `client/generators`, art packs and shaders | `Labyrinth.Art` and `Labyrinth.Rendering`. Rebuild recipes, importer, meshes, materials, vegetation, structures, sky and water for URP. Preserve provenance and shared geometry. |
| `client/src`, controls, camera, characters, sound and captures | `Labyrinth.Player`, `Motion` and `Audio`. Port interaction feedback, movement, attention, music, environmental sound, performance instrumentation and native capture. |
| `desktop`, registration, launcher and `tools/desktop*` | Unity title and settings UI, C# updater, signed packaging and minimal OS integration. Verify first install, transition, invitations, local play, profile recovery and rollback. |
| `client/web`, `platform/cloudflare`, infrastructure and workflows | Keep the website, Worker, SQL and infrastructure as code in the languages their platforms require. Replace the server image and desktop payloads. No simulation or world generator lives in the hosting layer. |
| `scenario`, `tools`, fixtures, CI, scripts, dependency policies and guidance | Unity tests and C# tools reproduce simulation, replay, sweeps, migration, art review, one-click play and deployment. Retire Cargo commands and stale instructions when their replacements pass. |

## 2. One project, one authoritative simulation

Create `Unity/` with `Assets/`, `Packages/` and `ProjectSettings/`. Pin an exact supported [Unity 6 LTS](https://unity.com/releases/unity-6/support) patch, package manifest and lockfile. Commit stable source asset IDs and their `.meta` files. Keep build products, local profiles, caches and the Unity `Library` private to each checkout. Rebuild generated assets from recipes with stable identities.

Use [assembly definitions](https://docs.unity3d.com/6000.0/Documentation/Manual/assembly-definitions-intro.html) to enforce boundaries. Set explicit references in each `.asmdef` and check the resolved dependency graph in CI. Start with the responsibilities above and split an assembly only when it buys independent builds, test isolation or a meaningful dependency boundary.

- **Contracts** hold stable IDs, coordinates, time, units, inputs, events and records. Never persist an ECS entity handle, object reference or scene index. Use metres and seconds. Test handedness, forward axes, angles, winding, scale and bone transforms at the import boundary.
- **World and life** depend on contracts. Use [Entities](https://docs.unity3d.com/Packages/com.unity.entities@1.3/manual/index.html) for populations and shared queries. Run independent numerical work with [Jobs](https://docs.unity3d.com/6000.0/Documentation/Manual/job-system-overview.html) and [Burst](https://docs.unity3d.com/6000.0/Documentation/Manual/script-compilation-burst.html). Keep UI, I/O and infrequent orchestration in straightforward C#. Own every native allocation and test disposal on cancellation and world change.
- **Simulation** owns the authoritative ECS World and fixed 30 Hz clock. Pin system groups and order. Admit sequenced inputs, evaluate perception and intent from a stable observation, resolve actions, step physics, commit contact consequences, then publish a snapshot. Apply contested actions in stable order. Record tick and causal IDs. Leave the server headless.
- **Session** runs that same authority in a local World for solo play and in the Linux Dedicated Server for hosted play. Keep local and remote input, save and reward rules identical. Pause or advance an empty world according to the baseline's documented policy. A spectator looking away cannot pause a resident.
- **Presentation** interpolates snapshots at display rate and sends input. Use Unity's Input System and [UI Toolkit](https://docs.unity3d.com/6000.0/Documentation/Manual/UIElements.html). Preserve keyboard, mouse, look, pickup, slots, drop, call, rescue, sleep, restart, screenshot and exit behavior. Only confirmed contacts can move cargo or award progress.
- **Tools and tests** use the production generator and simulation. Keep `UnityEditor` in editor-only assemblies. No simulation dependency on URP, camera, sound, test routes, review cameras or network credentials. CI checks assembly edges, server build contents and intentional negative examples.

Give each agent a feature directory, source facts, output contract, changed-cause test and evidence requirement. The integrator owns shared formats, package locks, assembly edges and scheduling. Prefer local recipes discovered by stable ID over edits to shared registries. Never ask agents to merge a populated scene.

## 3. Create the world in the installed game

`Create World` accepts a decimal unsigned 64-bit seed or shows a randomly drawn one. Keep the exact digits across browser and JSON boundaries. A room ID owns a history. Two rooms using the same seed and generator revision begin with the same facts and can diverge immediately.

| Stage | Generate or resolve |
|---|---|
| Development and CI | Reusable species, branching rules, architectural parts, material families, erosion kernels, rig proportions, movement samples, instrument timbres and source conversions. No production seed catalogue. |
| World creation | On the solo or hosted authority, compute the island-wide survey, ecology, settlement history, routes, inhabited buildings, maze topology, physical mechanisms and initial state. |
| Exploration | Stream terrain, collision, navigation, props and foliage from the shared record. Resolve neighborhood detail with stable identities. Avoid recomputing the entire island when a player moves. |
| Live play | People, wildlife, weather, trade, resource depletion, joint forces, motion, sound and lasting player consequences respond to local conditions. |

### Generation order

1. Begin with geology, uplift, rock resistance, erosion, drowned coastlines, seabed, rainfall, drainage, ponds, soil, wind and exposure. Preserve the bare survey. Derive plains, wetlands, woodland interiors, jungle, pasture and crops from the same conditions. Compare north-up coastlines at matching scale before adding a town.
2. Reserve connected navigable land for five irregular rings, mechanisms, branching passages and a loaded return. Measure narrow joins, elevations and crossing distances. Preserve the distinction between reserved land and playable rings. Complete the existing district before expanding.
3. Search the navigable coast for shelter, water, fisheries, mill power and access. Simulate settlement growth, resource shortages, trade, abandonment, repairs and travel. Derive addresses, working farms, yards, bridge traffic, lighthouse sightlines, interiors and worn paths. Provide supplies through a shop, traveling merchant or trading boat even when a port is deserted.
4. Generate obstacles, clues, mechanisms, substantial new spaces and faster return passages together. Verify reach, sight, load paths, physical clearances and shortcut use in both directions. Keep solution traces in tests. Never plant a solution, mark a destination, reserve a favorite seed or replace a failed seed with another.
5. Publish a single immutable chart after validation. Key it by seed, schema, generator revision and rules digest. Use separate random streams per domain, stable entity IDs, canonical serialization and explicit quantization where ordering or floats affect topology. Verify across worker counts, chunk orders, Mac and Linux. Clients must use the confirmed chart when reproduction differs.

Expose phase progress and cancellation. Bound generation and memory, preserve the previous profile on failure, and publish atomically. Reopen compatible charts rather than generating new geography after an update. Solo creation must work offline with a seed chosen after packaging. No external build job or downloadable world is required.

Build shared chunk borders from identical world samples. Keep collision ahead of travel, including the fastest boat and four separated players. Use spatial indexing, pooled meshes, instancing, simulation levels of detail and cache eviction. Persist meaningful state before unloading. A distant actor still advances through plausible journeys and can miss a delivery. Test loaded and unloaded districts against the same observed facts. Rendering distance cannot change a puzzle, erase a tree collider or summon a merchant.

## 4. Make the simulation visible and audible

**First acceptance scene.** Stand in a farmer's path on a sloping lane. Let their own errand bring them there. Watch where they look, how they slow down, how they shift a full pail, and whether they find a passing place. Replay from the same checkpoint with less weight. Keep the destination and terrain unchanged. Check posture, foot pressure, water movement, sound and arrival time. The test controls the obstruction and load. The world chooses the response.

### People, wildlife and movement

Give inhabitants distinct bodies, ages, faces, homes, relationships, livelihoods, needs, skills and memories. Derive supplies, clothing, instruments and architecture from the port's history. Keep appearance independent of economic decisions. Walk residents through real doors to a bed, field, mill, boat or buyer. Track food, water, time, inventory and failed deliveries. Let animals respond to accessible food, cover, social signals, disturbance and fatigue.

| Cause | Unity implementation | Review |
|---|---|---|
| Intention and perception | The authority chooses a reachable goal from senses and memory. Plan acceleration, turning radius, avoidance, stopping distance and anticipation. | Block a route, change audibility and arrive late. Distinguish seeing, hearing and guessing. |
| Body, load and terrain | Generate strides and transitions from proportions, velocity, balance, slope, grip and fatigue. Choose the next support before transferring weight. | Compare an empty and full vessel uphill, downhill, on steps and in a sudden turn. |
| Surface contacts | Use Playables and animation jobs with [Animation Rigging](https://docs.unity3d.com/Packages/com.unity.animation.rigging@1.3/manual/index.html) for pelvis, spine, feet, hands and gaze. Plant relative to a moving deck. Limit reach, solve joint constraints and release on toe-off. | Measure foot drift, penetration, grip error, landing timing and handoff to a moving partner. |
| Attention and effort | Let eyes lead the head, then torso. Blend expression, gesture, blinking, breath, startle, hesitation and interrupted work from the individual's state. | Watch for frozen faces, identical timing, snapping and improbable awareness. |
| Species and group | Generate species-specific support patterns, steering, grazing, flock separation, takeoff and recovery. | A startled bird can alert its neighbors. Sheep must travel to shelter. Check the route when obstructed. |
| Wind, motion and water | Sample shared gusts and currents for leaves, grain, hair, fabric, sails, rigging, boat roll, ripples, contact sounds and suspended loads. | Follow a gust across the mill and quay. Match the paddle entering water to resistance, splash and sound. |

Generate rig-compatible movement examples and contact annotations from code. At runtime blend the intended movement, solve against the actual surface, then apply secondary motion. Introduce motion matching only if a measured pose library improves transitions. Ensure any reference motion is licensed and reproducible. Do not require hand-keyed clips, hand-built Animator graphs or one-off timelines.

Replicate intent, resolved motion, support, grips and significant events. Keep fine bones cosmetic. Never apply a client IK correction as a new authoritative force. Reduce distant pose frequency while retaining phase. Test the same movement at different render rates and on two clients.

### Art, light and sound

Use [URP](https://docs.unity3d.com/Packages/com.unity.render-pipelines.universal@17.0/manual/index.html) on Metal with an original visual language. Build reusable meshes and procedural variants in code. Generate terrain via [writable mesh data](https://docs.unity3d.com/6000.0/Documentation/ScriptReference/Mesh.AllocateWritableMeshData.html), use instancing for repeated elements and reserve unique geometry for forms such as stream banks and intersecting paths. Share exact surface samples with gameplay. Reject floating roots, collision gaps, repeating façades and distant scenery a player cannot reach.

Use code-generated materials, ShaderLab/HLSL, weathering masks, scalable shadows, atmospheric depth, reflection and ambient lighting suitable for arbitrary seeds. Avoid a dependency on per-island editor lightmaps or hand-baked navigation. Test rain, dawn, late sun and lantern light on newly generated geometry. Review market faces, forest interiors, wet stone and the home ship from player height.

Build a Unity Audio Mixer, spatial sources and sample or synthesis layers from reproducible recipes. Derive footsteps from contact and surface, resonance from the mechanism, wildlife sound from actual calls and occlusion from the shared geometry. Schedule music and cues against the [DSP clock](https://docs.unity3d.com/6000.0/Documentation/ScriptReference/AudioSettings-dspTime.html). Preserve an original port theme, an uneasy approach, a changed return and distinct lift, discovery and reward cues. Capture the live stereo mix. Verify synchronization, missing sources, clipping and audible transitions on real playback.

AI agents generate the recipes, code, art variations, rigs and score. Keep source URLs, tool or model versions, permissions, hashes and repeatable imports with each family. Retain permitted original source outputs by digest when generation is nondeterministic. Rebuilding a release must never depend on a fresh model response. Use automated checks for scale, pivots, normals, textures, skeleton bindings, joint limits, collision fit and asset budgets. Fix a bad generator at its source.

## 5. Preserve the expedition and the room

**Physical truth.** Use the Entities [Unity Physics](https://docs.unity3d.com/Packages/com.unity.physics@1.3/manual/index.html) package for authoritative contacts, bodies, joints and queries. Keep one collision world per authority. Avoid a parallel GameObject physics simulation for the same objects. Recreate supported mass, travel limits, counterweights, damping, leverage, obstruction and mechanical latching. Measure actual displacement for visual and audio feedback. A timer cannot stand in for a gate's movement.

Demonstrate different loads, two individually insufficient loads combined, partial travel, withdrawal of force, a physical obstruction and checkpoint restoration. Preserve dawn and dusk responses, warnings, sleep, survival, rescue and real party wipe. Nobody dies or relocates simply because the gate closes. Test two independent solutions, including ordinary animal behavior, and verify the unsolved mechanism cannot be bypassed.

**One physical treasure.** Start on the ship, board the landing boat, go ashore and find an unmarked route beyond the last gardens. Solve a lock, discover the shortcut and return loaded through it after a save. Verify the chest, two-handed carry, drop, theft, handoff, loss, disconnect, rescue and lowering into the cradle. Only securing the Tideglass aboard pays each participant once, including absent and fallen crew. Depart again. Preserve both trophies through a second island and service restart.

**One service.** Build the [Linux x64 Dedicated Server](https://docs.unity3d.com/6000.0/Documentation/Manual/dedicated-server-build.html) from the same project with the server subtarget. Preserve the single `labyrinth` Worker, `labyrinth.chrisvouga.dev`, existing room namespace, pinned Container application `labyrinth-rooms-room`, D1, room management, owner cookies and private storage callbacks. Keep the lobby for downloads and room management. Retire spare game runtimes. No additional matchmaking or relay service.

Implement the C# session protocol over the existing binary WebSocket route. Keep one replication path. Verify the transport in a stripped Mac build and a real Linux container. Do not assume a default UDP transport traverses the Worker. Preserve handshake, bounds, tick sequencing, acknowledgement, snapshot recovery, duplicate and late input rejection, idle shutdown and reconnect. Honor the existing voice-level signal. Do not claim voice media support from that signal.

Open two rooms using the same seed. Invite four players, reject a fifth, reconnect after eviction and verify separate histories. Only the owner can delete a room. A late save cannot resurrect it. Preserve cross-room trophies. Test interrupted claims, checkpoint conflicts, simultaneous upgrades and a room whose original seed was unspecified.

### Data migration is part of gameplay

- Freeze sanitized examples from every supported account, checkpoint, old pack, seeded chart, ticket and save schema. Include interrupted creation and a passenger disconnected mid-crossing. Check the final versions in `wire/src/chart.rs`, `sim/src/migration.rs`, `server/src/store.rs`, `platform/cloudflare/chart.ts` and `worker.ts`.
- Write bounded C# readers for existing binary records, integer encodings, chart banks, signatures and digests. Map to stable logical records. Preserve original geography, inventories, household state, cargo, claims, velocities and constraints. Reconstruct physics bodies from logical state. Validate rest, supported load, clearance and ownership before advancing time. Retain the reader for dormant saves after retiring the old toolchain.
- Preserve immutable chart data separately from mutable checkpoints. At drafting, the chart ceiling is 64 MiB with 512 KiB storage parts, checkpoints are capped at 1 MiB and client messages at 256 bytes. Recheck at the freeze. Exercise boundary sizes, truncation, retries, eviction and deletion. Avoid treating storage part size as a network packet size. Never rely on Container-local storage for durable progress.
- Convert a copy, keep the original untouched, validate, then publish atomically under a single fenced writer. Make every step safe to retry. Test crashes before and after publication. A newer generator must never silently change an old chart. If compatibility requires a service schema change, ship the backwards-readable storage change before enabling new writes.
- Require deterministic generation, stable game rules and reproducible input traces. Compare exact discrete events, identities, decisions, payouts and chart hashes. Predeclare tolerances for contact timing and body pose when replacing the solver. Investigate every divergent outcome. Verify on Mac and Linux without assuming bit-identical floating-point physics. The authoritative state resolves differences.

## 6. Run production from code and GitHub Actions

**No manual editor steps.** Agents own C# source, tests, source ingredients and recipes. GitHub Actions may run the Unity Editor unattended. Use [batch builds](https://docs.unity3d.com/6000.0/Documentation/Manual/build-command-line.html), editor-only C# importers and the [Unity Test Framework](https://docs.unity3d.com/Packages/com.unity.test-framework@1.3/manual/reference-command-line.html). Produce an empty bootstrap scene and any required prefabs, rigs, audio mixers, materials, render pipeline configuration and build lists by script. Fail on a missing reference, prompt, compile error, failed build report or absent test result.

1. Prove authorized [license activation](https://docs.unity3d.com/6000.0/Documentation/Manual/ManagingYourUnityLicense.html) on the intended runner first. Unity's documented command-line activation procedure excludes Personal. Verify the actual entitlement, seat availability and cleanup on runner loss. Record missing access early. Never assume a public GitHub repository supplies a Unity license or Apple signing identity. No purchases or new account commitments.
2. Install the pinned Editor and target modules from code. Log the actual toolchain. Generate and validate dependencies in batch mode. Use `-nographics` only for jobs that need no graphics device. Keep the signing machine isolated from untrusted PR code. Never place privileged material in shared caches.
3. Provide a static build entry point invoked with `-batchmode -quit -projectPath ... -executeMethod ... -logFile -`. Call `BuildPipeline.BuildPlayer` and check its result. Build a release [Apple Silicon macOS player](https://docs.unity3d.com/6000.0/Documentation/Manual/macos-building.html) with IL2CPP and Metal, plus the Linux x64 server with `StandaloneBuildSubtarget.Server`. Test code stripping, serialization, networking and plug-in loading in those exact binaries.
4. Keep immutable ingredient caches keyed by source bytes, recipe, dependencies, platform, settings and tool versions. Verify hits. Each generator accepts a seed, parameter overrides, batch inputs and a bounded output. Emit receipts, budgets, a gallery and a reproduction command. Rebuilding a movement system must leave tree assets alone. Changing a mesh should invalidate dependent collision and art together.
5. Keep the quick PR path to targeted tests, contract checks, cached imports and smoke builds. Run large seed sweeps, day-long simulation, broad galleries and sustained hardware profiles independently. Track clean and incremental times, cache hit rate, peak memory and disk. Use [GitHub runners](https://docs.github.com/en/actions/reference/runners/github-hosted-runners) where the job fits. Keep larger jobs in Actions on appropriately sized authorized runners. Rehearse cold builds on independent machines.

Use a single command surface. **These are deliverables for the port. They are not available yet.**

| Command to implement | Acceptance |
|---|---|
| `./lab doctor` | Verify pinned editor, modules, license readiness, package locks, target availability and resource limits without printing secrets. |
| `./lab play --seed 7` | One-click **Play Labyrinth** launches the selected worktree with isolated authority, ports, saves and logs. Detect missing displays early. Reload supported assets, rebuild code and restore compatible position safely. Never update an installed game from a worktree. |
| `./lab world --seed 7 --stage water` | Use the same generator as the shipped game. Work without a renderer. Inspect intermediate data, vary one cause and compare cached outputs. |
| `./lab verify` and `./lab verify --sweep` | Check assembly boundaries, domain fixtures, Edit Mode and Play Mode, headless simulation, saves, replays and clients. Keep the long survey explicit. |
| `./lab build mac` and `./lab build server` | Produce the two release artifacts from one commit and content identity. Never require clicks or a preconfigured editor project. |
| `./lab review --seed 7 --crew 4` | Reproduce the native voyage, matched frames, movie, live stereo mix and timing trace. |
| `./lab ota-test` | Exercise a signed install, failed update, recovery, restored local game and hosted rejoin in an isolated environment. |

## 7. Install once on Mac and update automatically

Keep `Labyrinth.app`, bundle identifier `dev.chrisvouga.labyrinth`, `labyrinth://join/<id>`, private `.labyrinth` imports and the existing custom hostname. A player downloads the Apple Silicon archive, places the app in Applications and launches normally. Later solo sessions must work offline. Provide play, continue, seed entry, room management, join, retry and previous-build recovery. Keep an invitation separate from the private return ticket and owner cookie.

**One update path.** Unity owns all game UI and update status. A small self-contained C# bootstrap handles installing and recovering a closed player. Use platform glue only where required for process launch, file replacement, signing and OS registration. Keep it free of game logic. Stage whole signed versions side by side on the same volume. Keep profiles, saves, credentials and caches outside signed bundles. Never patch files inside the running app.

### Transition and trust

- Test the oldest supported installed starter. The verifier in `desktop/src/package.rs` currently expects specific binaries and a WGSL file. A Unity app cannot simply replace that archive. Where installations exist, deliver a final compatible bridge through the old trusted format. Prove handoff to the new verifier even if intermediate builds were skipped. Keep old compatible metadata discoverable for dormant installations. Remove the old runtime from the new distribution.
- Keep the existing `.github/workflows/deploy.yml` protected `main` workflow identity, GitHub OIDC signing, Sigstore identity and transparency verification. Bind platform, minimum OS, monotonic build ID, revision, protocol, content, generator, save schema, sizes and complete file digests. Use maintained verification libraries. Test wrong issuer, forged data, missing files, path escapes, stale releases and corrupted chunks.
- Sign frameworks, native plug-ins, helpers and the final app inside out with Developer ID Application and hardened runtime. [Notarize and staple](https://developer.apple.com/documentation/security/customizing-the-notarization-workflow) the distributed product. Verify [signing](https://developer.apple.com/forums/thread/701514) and Gatekeeper on a clean quarantined install and again after updating. Public delivery fails without valid Apple credentials. Use the established Vault-to-GitHub environment automation. Keep secrets out of arguments, source, artifacts and logs.
- Publish immutable chunks through the existing desktop channel. Reuse unchanged bytes, resume partial transfers and reconstruct the exact verified bundle. Respect [release asset limits](https://docs.github.com/en/repositories/releasing-projects-on-github/about-releases). Retain all chunks referenced by active, bridge and rollback manifests. Keep content independently versioned with explicit compatibility. Never load remote code as an asset update.
- Stage the new server and desktop builds. Check chart, save, protocol and room joins before advancing `/desktop/current.json`. Preserve one Worker and one delivery channel. Prevent delayed CI jobs from promoting older builds. Test previous and current clients through the transition. Keep active expeditions on compatible software until a safe checkpoint.

### Activation and recovery

Check at launch, periodically in the background and before an online join. Download while playing. Switch between sessions. Prevent incompatible joins. If offline, allow verified local play. Test the candidate against a copy of the profile, require a rendered frame, a valid authority exchange and readable progress, then commit. Restore the previous verified app and its compatible profile on failure. Block repeated crashes, offer a retry and allow local recovery. Never rewind a shared room to repair one desktop.

Rehearse A to B with a clean M5 Air, two clients, a previously unseen island, an interrupted crossing and one banked trophy. Also update from a starter older than A. Interrupt download and activation separately. Try a bad signature, low disk, unavailable network, failed conversion, failed launch and interrupted bootstrap replacement. Verify seat, room, cargo, position, original chart and trophy count. Report actual bytes transferred, reused bytes, time to play and recovery result.

## 8. Migration sequence and completion

Proceed with the Unity port. These milestones decide what can ship. They do not reopen the engine decision.

| Order | Work and exit evidence |
|---|---|
| 1. Freeze and bootstrap | Capture the merged baseline. Build and test from a clean checkout. Produce a signed Mac player and Linux server plus a second automated build that updates the first. |
| 2. Generate and inhabit | Choose two unseen seeds after packaging. Prove offline creation, cancellation, progress, repeat hashes, persistence, a working port and the loaded resident test. Observe five uninterrupted minutes. |
| 3. Restore the adventure | Run two complete voyages with ordinary input, two physical solutions, live sound, overnight change, a shortcut, a disconnected passenger and a moving-gate reload. Match the saved trophy display. |
| 4. Host and migrate | Convert legacy data, connect four players to a real isolated hosted room, reject a fifth, restart the authority, reconnect, test deletion and prove rollback. Complete the installed starter bridge. |
| 5. Deliver | Pass the Mac performance and artistic review, full platform inventory and OTA rehearsal. On release authorization, promote through protected main automation. Verify live install, join, save, restart and return. |
| 6. Retire | Resolve every inventory entry. Remove superseded game sources, manifests, dependencies, binaries, build jobs, editor instructions and duplicate fixtures. Keep format readers, licensed source records, regression evidence and the required recovery artifacts. Build, ship and play from a fresh checkout without Cargo, Rust, Bevy or Rapier. |

**First parallel assignments.** Assign separate owners for project and delivery, seeded world and persistence, life and physics, presentation and motion, and session compatibility. Agree on the chart schema, units, clock, contact record, save identity and input trace first. Integrate daily into the same playable Unity build. Give a fresh agent one movement change and one material change to reproduce with only repository instructions.

### Release evidence

- **World.** Cover all legacy installed layouts, 0 and 32, 1 and 33, adjacent values, maximum unsigned 64-bit and unseen seeds chosen after the build. Check generation time, memory, accessibility, chart bounds, variety and worst failure. Halve rainfall and trace changes through runoff, crop output and livelihoods. Verify unrelated geology stays fixed.
- **Life.** Compare a full undisturbed day with a blocked route from the same save. Report who arrived, adapted, missed work, ate, sheltered and slept. Include ordinary failures. Compare actual movement and sound in the full game.
- **Performance.** Sustain **60 FPS on the player's M5 MacBook Air** in a release Metal build with live audio and four players on the full voyage. Record hardware, physical and internal resolution, preset, warm-up, p50/p95/p99, missed 16.67 ms frames, worst five seconds, CPU/GPU spans, allocations, memory, GC pauses, world creation and streaming stalls. Repeat after thermal warm-up. Keep server tick p99 under 33.33 ms at 30 Hz. Report startup, resident memory and per-player bandwidth. Label offscreen results and never use them alone for acceptance.
- **Immersion.** Compare matched seed, time, viewpoint, route and revision at walking height. Include a quiet watch, an unscripted interaction and a return to a familiar place. Capture motion and the actual stereo mix. Preserve original designs, music and voices. Use Twilight Princess as the minimum audiovisual reference. Independent review distinguishes what was seen, heard, measured and unverified. Keep studies local until authorized and reserve artistic approval for the creative director.
- **Operations.** Prove reproducible builds, signed updates, service recovery, secret-free logs and an independently working one-click developer launch. Account for every supported desktop target. Preserve Mac arm64 and Linux x64 release readiness. Test Intel Mac, Windows x64 and Linux arm64 compatibility explicitly. Escalate unsupported targets before cutover instead of silently dropping them.

**Done means a player can install Unity-built Labyrinth once, generate a world no developer has seen, play with friends, update automatically and return to the same living world.**

# Overhaul field notes

## Scope and decisions

- Integration starts at main `42246e2d18c3064c63b745f8efe9b2e49c00806f`. The received brief ends after “Before Phase 2, you define”. [PLAN.md](PLAN.md) records the inferred phases and ownership. Steering belongs on the draft. No merge, live deployment, service provisioning or change of platform is implied.
- Keep one real district. The launch, country, loaded passages and home cradle stay playable. Returning to the island means buying supplies on shore and spending earnings at a subsequent landfall. Only the cradle pays the expedition. A local errand can earn a separate fee. Keep trophies on display.
- A new expedition should offer physical choices with the existing watchful animal, millworks and traders. Keep puzzle bypasses, map markers, forced combat and time jumps out. Use each island's existing supply site even when the stall is unattended.
- Verification host is Linux x86-64 with six available CPUs and an 8 GiB memory limit. The protected runner preflight lacks capacity and CI credentials. Private validation has its own signed-in dedicated Headless Editor path. Use only local validation packages. Chromium software rendering is an offscreen proxy. GPU timing, sustained M5 performance, player audio and creative acceptance remain independent reviews.

## Architecture at the base

The checkout is a Unity 6000.7 project. A repository-wide inventory covered 795 tracked paths, including package and project pins, 14 assembly definitions, test fixtures, 38 archive pages, artwork recipes, service code, developer tools and workflows. Detailed reading focused on the following runtime boundaries.

1. **Launch and isolation.** The Worker in `platform/cloudflare` serves the lobby and `/play/` from `platform/lobby`. Unity's BrowserRooms menu uses the same site for room creation, invitation and resume. IDs travel in the fragment. The Worker owns the room directory, routes WebSockets and fences the active server's chart and checkpoint writes. Miniflare, a private store and a disposable Linux server exercise it locally. The validation player and launch tools are internal.
2. **Creation.** Contracts supplies decimal unsigned seeds, metres, Y up, radians, 30 Hz, four seats and command limits. World compiles terrain, catchments, reservation, coast, village history, paths, vegetation, fitted waterworks and a validated chart pair. Persistence reads versioned survey and settlement records. The pinned catalogue and offline ingredients feed the staged build. Session's RoomCharts retains the authority's bytes. Guests mount them. Run parity picks from the same two landfalls. A new run does not generate a deeper ring.
3. **Room and durable state.** Session owns admission, build identity, command windows, deltas, ticks, guest recovery and the room envelope. VoyageGame bridges Expedition to VillageLife and ordered contacts. Room saves include a chart binding and account claims. An expedition checkpoint stores physical bodies, puzzle stops, pending reach, seats, hold, clock and village state. A disconnected account retains its seat. Forget retires it. Only settled cargo at the cradle changes the hold and pays all participants once.
4. **Simulation.** Crew admits ordered input. Expedition samples animal intentions and offers, rechecks contested actions, moves the boat and clock, solves contact, survival, cargo, reach and village activity. Unity Physics supplies actual supports, obstruction and impact. Offline walks approximate them. Life owns households, trade stock, walking, grazing, birds, weather, perception and observations. Existing offers use one counter price and provisions. Apples occupy a separate four-slot bit mask. The night hunter sees through a tested line of sight and can down a sailor on contact.
5. **Observation and controls.** SnapshotCodec sends a bounded public view with per-seat offers, actor samples and contact history. Player reads input, camera and UI Toolkit state. The guest renders confirmed prompts without inferring authority from an interpolated actor. Art fits meshes from survey and recipes, Rendering handles tiles, daylight and shaders, Motion fits bodies and hands, Audio plays spatial contact and ambient layers including Web audio. Engine bindings stay outside standalone libraries.
6. **Build and proof.** Editor generates the scene, materials and build identity in staging. The lab driver coordinates project rules, independent libraries, catalogue, ingredients, portable tests and dedicated builds. Tests/Journey/Shared supplies the legal-input driver to both portable checks and Unity tests. PlayTests covers packaged behavior. Browser rehearsals use independent Chromium processes and decode only public room frames. Release automation separately verifies matching packages, content and rollback before promotion.

## Before changes

The existing private pair is `51c03d614a085d90e742ef1c4087fd363fd61b2c`, content `c554697c5e6e1c6315cfcd65c2736896bcd71d261c97b9bb9fe5757575cd734f`. A local diff against the integration base is empty for Assets, Packages, ProjectSettings, content and platform. The five changed paths are release tooling, documentation and the browser driver. Reuse the verified game in a private copy with the current driver. Never mix player and server revisions.

- `./lab verify --contracts` passed. `./lab check journey --seed 7 --actions --replay --overnight` passed with portable survey contacts. Two crew walked 1,332.3 m and 1,508.6 m. Loaded shortcuts saved 75.80 s and 72.60 s with 16 and 13 reloads. Both crossed after dawn.
- Method references in this checkout include the [systemic audit](docs/systemic-audit.md), [performance protocol](docs/performance.md), [Playwright rehearsal](tools/browser/README.md) and [walking review](docs/review.md). Keep raw timings and failures in private review storage.

### Baseline crossing on seed 7

One seat in Chromium 160.0.8195.19 on Linux 7.0.0-48, Ryzen 9 9955HX, SwiftShader 800 × 500 with recording. After 6.97 s warm-up, 90 measured intervals over 42.62 s gave 2.11 FPS, 473.52 ms mean, 472.65 / 894.60 / 1371.61 ms p50/p95/p99, 82 over 16.67 ms, 80 at least 50 ms and seven frames in the slowest five seconds. Median/p95 WebGL draw calls were 131/170. Load took 31.55 s excluding typing, including 2.96 s to menu. JS heap at seat/end was 10.22/9.91 MB and backing storage 12.55/20.27 MB. These are partial memory counters. No GPU spans. The silent video omits warm-up and its encoded duration differs from the timed span. The deck, launch prompt and pier rendered. Ashore the distant land reads as bare slopes and repeated thin trees. The first interactions give little indication of what preparation can do.

## Phase 1 interfaces

The authority owns every change below. The guest can only submit existing bounded commands and display confirmed results. The public view moves from LVW8 to LVW9. Build admission remains mandatory, and incompatible public bytes fail closed. The outer protocol, chart, save envelope, generator, default bindings and packaged worlds keep their existing pins. Old VYP1 and VYP2 expedition records remain readable. VYP3 carries non-default progress.

| Source | Owner and live rule | Consumer and falsification |
|---|---|---|
| A sailor's selected slot and Use edge | One rechecked Expedition.Hint and action. Existing rescue, cargo, crossing and reach take priority. Slot numbers on screen are 1 through 4. | SnapshotOffers and Player show the same choice. Turning away or losing a race must prevent the action. A stale input must do nothing. |
| Local provision price, purse and gear credit | 1 keeps food and stock. 2 hires a spear and 3 hires foot wraps. Outfitter.Price uses the port's price. Each sailor hires each item at most once per landfall. Spend credit before coins. A hire does not consume a meal. | Gear, credit and purse replicate and reload. Apple bits are independent. An unavailable seller must not grant a purchase. |
| A reachable resident or the supplier's box, slot 4 | Talk takes the local commission. A permanent catch on the weight lock permits a report back in port. Report once for two gear credits. No need to bring the treasure or kill anything. | Commission is None, Accepted or Reported. The counter works on a deserted island. Remove the catch or block sight and check that no fee is paid. |
| A sighted hunter, gear, movement and contact | Two health points. A spear strike has a 30 tick recovery and a surviving hit stuns for 36 ticks at 30 Hz. Foot wraps quiet movement. Solid cover still breaks sight. | The hunter, stun, gear and recovery must agree after reload. A wall, a miss or a repeated use during recovery must not count as damage. |
| Cargo settled in the ship's cradle | All participants earn three credits at the existing payout edge. Cap at nine. Gear and jobs reset per run. Balance follows the account, including offline crew, and is cleared on retirement. | An unseated load, repeated Use or a late entrant earns nothing. A subsequent port can spend the reward without removing a trophy. |

The existing [local steering model](https://www.red3d.com/cwr/steer/gdc99/) informs pursuit and obstacle checks. Keep decision, steering and physical contact distinct. The observed position controls reach even when a guest is drawing between samples. No third-party assets are added.

## Play decisions and changes after integration

- Preparation uses the existing number keys and E. A speaker must be within reach, awake, available and visible. The visitor faces the speaker. The resident turns, remembers and answers. At the supply counter the job box also works without a speaker or food stock. A sailor already carrying the glass can hand it off or set it down to talk. The merchant lends equipment for one attempt. Prices are three coins for the spear and one for wraps, plus half the local food price rounded down. Only buying provisions lowers food stock.
- The first commission needs a permanently caught weight lock. With a previous trophy, the commission also requires setting the far lever inside the sluice. It is optional on both islands. Only an unfinished job can be accepted. The crew can spend earnings at the next landfall without cashing in the displayed glass. This gives a returning crew a reason to investigate deeper in the existing ruin. Generating additional rings remains gated on the district review.
- The spear reaches 1.45 m beyond the grip. The contact test starts at the shoulder, with visibility and a separate shaft clearance check. The 35 degree aim cone assists close play. A thrust is admitted on contact and starts a one-second recovery. The first hit interrupts a bite for 1.2 seconds. The second removes the hunter for the expedition. There is no combat payout. Foot wraps halve the hearing distance for moving footsteps and attenuate the matching sound while leaving speed and sight intact.
- Integration uncovered a missing cue. The apple could be picked up and a real grazer could follow it, but a guest received no prop. The LVWA public view adds 13 bytes after the crew for its ground position and visibility, with an exclusive ownership check across slots and floor. The same extension admits a distinct thrust contact. Earlier LVW9 development builds fail closed. The ground uses the authority's pickup surface plus the 12 mm pan or plate lip. The apple follows the preexisting placement rule. It has no independent rolling physics.
- The market capture derives a walking route in the test process from the published chart. It checks the guest's offers, job, gear and purse after real keyboard and pointer inputs. This route never enters simulation, art, placement or generation.

## Presentation, daily life and independent review

The first fully integrated district is `f8b6ad6`. The later deck-test change `5a5d2c8` corrects an existing four-argument reflection call to pass each chunk's fifth shadow flag, as the player already did. The first offscreen Play Mode run had 3 passes and a parameter-count exception here. The integration absorbed main `eeef949` for CI and deployment documentation only. No changes to installed worlds, geology, seed selection, production workflows or package pins are part of this diff.

| Cause | Resolution and observable check |
|---|---|
| The two locks take different loads | A double mark and a single drop distinguish the matching surfaces and gate leaves in silhouette. The ballast path bounds the polished runner. Weathering changes hanging growth at the ruin and leaves the mill wheel unchanged. The return lever turns over 4 ticks and recovers over 9. The guest retains the last pump time between packets, including packets with no new contacts. |
| The selected spear and a confirmed contact | LVWB adds the barrel holder byte to LVWA, a total of 32 new fixed bytes from LVW8. Busy hands hide the 536-triangle shaft. Shoulder, elbow, palm and tip use the crew measurements and the same 1.45 m reach as the hit. The rig retains the impact after the animal disappears. The portable fixture measured at most 0.031 mm tip error. The new spatial strike sound uses the timber and lift samples. Removing contact removes the cue. A clean bake caught a dependency from the hand fixture to a runtime-only observation. Motion now takes the resolved drive and point as inputs. |
| A dropped apple | The guest draws one 238-triangle fruit from the authoritative position. Returning it to a pocket hides it. Placing it aboard the launch and moving the boat carries it with the deck. A fruit away from the boat stays fixed. |
| A long walk home | On 28 the old estimate admitted 3 late trips. One loaded leg was 31 m direct and 131 m on foot. For new errands near the deadline, check the walk out and back before committing. Keep an inexpensive estimate when time exceeds four times the direct round trip plus 52 s, a heuristic that can still miss unusual detours. Last arrival moved from tick 21,875 to 19,363, before 20,100. Deliveries fell from 42 to 40, with zero missed commitments. The 29 summary stayed fixed. Replay starts at midday. |
| Time spent on routing | The offscreen Life-only profile on 28, 450 warm ticks and 9,000 measured, had p99 0.373 ms before, 8.483 ms pricing every new trip and 0.416 ms with the slack check. The last run had p50/95 0.095/0.230 ms, max 81.797 ms, 46 ticks over 16.67 ms, zero managed allocations. This still has outliers. It excludes rendering and networking. |

## Voyage and survey evidence

- The portable seed 7 and 8 overnight voyages took 25,397 steps with 30 reloads. A ballast and grazer solved the first. Crew and barrel solved the second. Loaded shortcuts shortened 416.4 m to 122.1 m and 441.4 m to 159.6 m. Savings were 75.8 s and 72.6 s. Both shortcuts also worked in reverse. Four seats replayed 101,588 commands and each displayed two trophies. The largest client transfer in a thirty-tick window was 13,729 bytes before WebSocket framing. A first manual four-seat invocation omitted the required action and replay flags. The corrected command is `./lab check journey --seed 7 --actions --replay --crew 4 --room`.
- The longer world survey found 56 distinct layouts. Closest outlines 4 and 27 overlapped 68.84%. Worst search rejected 113 on 18189983618122797856. Longest road was 882.6 m. On 7 and 8 the recorded approach and fixed stations passed. Keep two **failed** approaches in review. On 17 and 1537956816260202373, first coarse glimpses were 28.6 m and 64.3 m from the aperture. The corresponding recorded walks saw only three qualifying ticks each. Neither has a confirmed fixed station. The same two failures reproduce on `42246e2`. Independent denser ray checks found shared corners or courses under 4 m apart. Trees also interrupt adjacency on 17. This is a walking-height geometric proxy. Leave the gate intact and the shipped charts pinned.
- Reproduce with `./lab verify --portable --sweep`. After the world failure, run the separate `journey`, `bridge` and `life` checks with `--sweep`. Run `./lab check life --survey 0 --pairs 17` for consecutive generated days. Run `./lab check journey --seed N` before `./lab check world --seed N --sight --recorded` for the recorded approaches.

## Review corrections

- Gameplay last changed at `931f50d`. The paired build uses `766b8af`, with further changes to the test driver only. Credit quotes at acceptance and hand-in include the nine-credit cap. An observed report displays the actual increase (zero, one or two) briefly. A restored balance alone cannot identify the previous amount. Slot 4 coexists with an apple or cargo prompt. Set down the glass clear of the counter, or pass it to another sailor, to report before banking. Pressing a number and E in one frame at the counter changes the selection only. Wait for the new quote and press E again. This guard preserves a simultaneous rescue.
- Headless Editor `6000.7.0f1` on the corrected projection fixture passed the four Play Mode checks and all three Edit Mode checks, including both landfalls through Unity Physics, command freshness and market footing. The subsequent gameplay edits are player controls, receipt and reminder text. I stopped superseded local pair builds when these fixes landed. Server and Web are built from the same clean gameplay checkout.
- The `ruins` capture extends the real `market` walk to the ballast. The observer uses chart points for the street, road, entrance and court. It can miss a corner by up to 0.58 m and fails on a blockage. The independent `watch` scenario stops for five minutes at the supplier. The script stops recording before resizing the HUD. A decoded nonsilent mix and the precise hire charge are checked for the relevant scenarios.
- The offline route study initially failed at three trading boats on the original shipped charts, 8, 15 and 18. The test walker treated the water underneath the pier as its surface. The walking fixture now samples the planks at Harbor.Deck with clearance on both sides. All 38 course plans passed `./lab check browser-frames --index "content/islands/$(cat tools/catalogue/islands.sha256)/islands.index"`. This exercises the planner only. No chart, gameplay navigation or pier geometry changed.

## Capture method

The driver uses [Playwright Screencast](https://playwright.dev/docs/api/class-screencast) on the game page after seating. Separate [animation callbacks](https://developer.mozilla.org/en-US/docs/Web/API/Window/requestAnimationFrame) group WebGL submissions between repaints. They cannot measure the time at which the panel actually displayed a frame. The audio route follows the [Web Audio recording example](https://developer.mozilla.org/en-US/docs/Web/API/AudioContext/createMediaStreamDestination) with a second destination on the final gain node. The recorder checks decoded peak and RMS. This establishes a signal and leaves quality, mixing and physical device playback for listening review.

## Physical return and capture checks

- `766b8af` takes a separate branch of the journey from the second loaded return. The sailor walks onto the pier, sets down the glass, walks back to the counter, reports, reloads, resends the same command and makes a fresh attempt. Only that sailor earns the job fee once. The prior trophy, partner balance, purse and unbanked glass survive. The normal recording continues with the loaded return. Seed 7's overnight JSON and CSV remained byte-identical. All 37 journeys passed this branch on returning to 29 shops, seven merchants and a trading boat. The unseen pair starting at 18429876009814571203 replayed 27,084 steps.
- The private Unity Edit Mode run on this change passed all three cases, including physical contact and the loaded passages. Four Play Mode and three Edit Mode cases also passed on `9314292`. The longer `./lab verify --portable --sweep` stopped on the same two visibility misses. Separate journey, bridge and Life sweeps passed, including the unsigned seed wrap. The installed village and foundations checks, 34 fresh village days and the 78 offline JS tests passed.
- A first server build stopped with signal 15 while compiling C++. No compiler diagnostic identified a source problem. I restarted in two stages with `python3 -IB tools/headless/native.py --server-only` and `--finish-web SOURCE`. A baseline calibration walked from deck to court with no job or gear. The next trial pushed the weight successfully but timed out checking a pan depression field which is always zero. The final test checks the stone centre against the pan margin and waits for both shutters to clear 3.995 m. This passed on a fresh baseline walk, with the ordinary keyboard and mouse path and the live Web Audio mix. No standing surface or puzzle state was overridden.

## Paired browser results

The private Linux server and WebGL player passed identity verification at `766b8af74b529f70f4ffcbb171bc3020c6d38266`, content `51cb1d034220066360ee94b8026d1d9a4b569bbd260e75762363fc4b3dd43142`, generator 2, protocol 14. Subsequent changes are checks, capture and review material. Before and after, the seed 7 room published the same chart, `6af6b3023f0e6d38730eaacdce899ca9f9e29c8f46cb8ccbebe6a0be0abe5ac3`.

The matched crossing used the same Linux host, Chromium, single seat, SwiftShader, game defaults, 800 × 500 viewport, daylight crossing and screencast. Load excludes typing. The counters cover JS and backing storage only. Intervals count submissions between repaint callbacks. They miss actual display time and GPU costs.

| Measure | Base | Overhaul |
|---|---:|---:|
| Startup including menu (s) | 31.55 | 29.24 |
| Warm-up (s) | 6.97 | 7.06 |
| Timed seconds and intervals | 42.62 / 90 | 42.82 / 92 |
| FPS and mean interval (ms) | 2.11 / 473.52 | 2.15 / 465.49 |
| p50 / p95 / p99 (ms) | 472.65 / 894.60 / 1371.61 | 474.86 / 888.02 / 1026.97 |
| Over 16.67 ms / at least 50 ms | 82 / 80 | 85 / 85 |
| Fewest frames in five seconds | 7 | 7 |
| WebGL draws p50 / p95 | 131 / 170 | 133 / 173 |
| JS heap at seat / end (MB) | 10.22 / 9.91 | 10.27 / 10.17 |
| Backing storage at seat / end (MB) | 12.55 / 20.27 | 12.59 / 20.82 |

One run each gives no evidence of a performance improvement. At this sample size each p99 is the slowest interval. The recorded crossing video lasts 37.12 s. Use frame logs for elapsed time. The Apple M5 Air, four-player sustained Metal performance, native memory, separate CPU and GPU times and physical listening review remain unmeasured.

The independent `ruins` walk used menu, mouse and keyboard inputs. Slot 4 took the job, slot 2 hired the spear and the purse fell from five to two. The marked stone was off the pan and both openings were checked after the push. The guest observed full lift at the lock and shortcut by tick 11,424. This browser walk ends at the first court. The two-island return evidence is from portable and Unity Physics journeys. A separate fresh room entered `18429876009814571203` through the Web menu and reached its pier with chart `8aa93ca476829d796600c140f1b86366db6d2ea8e74a8111995d6be751076f02`.

The first ruins recording passed a signal check but failed continuity. The page recorded 374.99 s, the screencast encoded 369.28 s and the Opus packets contained 220.92 s of samples. There were timestamp gaps of up to 1.04 s and an Opus parser warning. The two review clips retain the game signal with silence at missing blocks. Synchronization is approximate. The capture driver now compares decoded duration against the page clock and flags a difference over 250 ms. This threshold allows for recorder start, end and packet boundaries. Matching durations alone cannot establish continuity.

The private browser rehearsal passed all four tests. Two independent Chromium profiles at 480 × 300 joined through the Worker. The captain's four deck turns measured 17%, 31%, 24% and 36% edge detail. Both profiles saw the same departure, crossing and arrival. Only one snapshot tick overlapped and its public hash agreed. The guest watched the captain rejoin. With both at the pier, the test stopped the server and evicted the room. The guest came back first. Both recovered their seats, progress and positions from periodic tick 3,300. Run the [loopback rehearsal](tools/browser/README.md) from the verified pair source. This used CPUs 4–9 and a temporary home with no external network.

An independent portable build of the unseen seed produced a 4,217,847-byte chart with the same SHA-256 digest as the private WebGL room. The guest replay across the two landfalls checked 27,083 frames, 16 and 14 reloads, three server restarts, four passenger returns, three purchases and two cradle contacts. The largest thirty-tick transfer was 15,367 bytes per client before WebSocket framing.

### Watching the counter

The first stationary study ran with CPU affinity restricted to six cores. It stopped on signal 15 after eight minutes including setup and the approach. Three samples survived, including two people passing the counter. The second run used the original crossing settings on the same chart. It reached the supplier and ran without input for 336.7 s, from tick 3,352 to 13,442. Capturing each picture added about seven seconds to the one-minute waits. All five samples showed a one-coin price, 26 provisions and five coins in hand. The first three were quiet except for birds. A resident stood beside the counter in the last two. A bird crossed very close to the eye, partly obscuring the scene. Review that clearance on a normal walk. At 480 × 300 the prompt and all four choices remained readable.

The new duration check flagged 226.68 s of audio in the 440.74 s recording including the trip to the counter. The 214.06 s shortfall rules out judging timing from this recording. These measurements alone cannot distinguish a recording problem from a game playback stall. Retain both attempts in the local gallery.

## Reproduction and ownership

At `a44e2ee` the following local checks passed. The first shell stopped with signal 15 after compiling the overnight check. Repeating the command separately passed. No assertion was relaxed.

```sh
./lab verify --contracts
python3 -B tools/assemblies/check.py
./lab ingredients test
node --test tools/browser/metrics.test.mjs
./lab verify --portable
./lab check journey --seed 7 --actions --replay --overnight
./lab check journey --seed 7 --actions --replay --crew 4 --room
./lab check bridge --seed 18429876009814571203 --voyage
./lab check browser-frames --index "content/islands/$(cat tools/catalogue/islands.sha256)/islands.index"
```

| Change | Owned paths under `Assets/Labyrinth` | Offline evidence |
|---|---|---|
| Shared measures, progress, contacts, public bytes and saves | `Contracts`, `Simulation`, `Session/Bridge` | `tools/checks/Bridge`, `tools/checks/Voyage` |
| Resident conversations, errands and detours | `Life`, `Session/Bridge` | `tools/checks/Life` |
| Fittings, visible equipment, body poses, audio and interaction text | `Art`, `Rendering`, `Player`, `Motion`, `Audio` | `tools/checks/District`, `tools/checks/Presentation`, `tools/checks/Controls` |
| Test actions and projection | `Tests/Journey/Shared`, `PlayTests` | `tools/browser`, `tools/checks/Bridge/BrowserChecks.cs`, `tools/checks/Program.cs` |

## Restoring the view from the road

The two roads that failed at `40ab782` each had only three qualifying journey ticks. The nearer stone hid the upper works. I kept the original chart, walk, trees and tests. The height change is a construction rule applied once on mount. It has no seed, sightline, camera or route input.

[Stonework](Assets/Labyrinth/Contracts/Stonework.cs) fits a parapet only on a full 12 m bay with at least two transverse returns. The highest ground at the centre and ends sets the bearing. Above three half-bay lifts of exposed wall each whole wall thickness permits one course of 1.3 m, capped at four. This is a stylized support rule. A horizontal joint is a proxy for bracing. The original bank and openings stay in the chart. The new top is shared by the stone mesh, weathering, ground fitting, Unity and portable contacts, perception, acoustics and view tests. The old chart bytes stay the identity for returning crews.

| Seed | Confirmed stations, old → new | Recorded ticks, old → new | Longest continuous ticks, old → new | Best new station, range to aperture |
|---|---:|---:|---:|---:|
| 17 | 0 → 4 | 3 → 110 | 3 → 79 | 117.2 m |
| 1537956816260202373 | 0 → 6 | 3 → 183 | 2 → 104 | 64.3 m |

The [observer](tools/checks/World/Approach.cs) samples every 4 m at an eye height of 1.6 m. Five rays must see three distinct layers of stone with at least three adjacent rays. The second pass samples terrain at 0.5 m, accounts for tree silhouettes and separates layers by 4 m. At the same locations and headings the earlier masonry failed the first screen on 17 and gave 2 rays, 2 adjacent on the other island. The new walls gave 8/7 and 11/7. An independent check with narrower mesh coping still passed both. These measurements approximate visibility. The pictures are for judging the composition.

All 56 distinct layouts passed, with 1,475 confirmed stations across all roads, up from 1,351. Of these roads 34 gained stations, 19 retained their count and three lost one each (11818475212806224830, 6182856564822687580 and 7679935856108734579). The weakest, 18446744073709551615, has one. Seed 7 still has 43, though its longest uninterrupted recorded view fell from 1,058 to 776 ticks at 30 Hz. The district mesh on 7 grew from 801,509 to 809,979 triangles. The yard stayed at 352,246. All 45 paired chart hashes matched, all 38 installed pages re-encoded identically, and both complete two-island journey input traces matched the prior revision byte for byte.

For each seed run `./lab check journey --seed SEED` then `./lab check world --seed SEED --sight --recorded`. The [browser observer](tools/checks/Bridge/BrowserChecks.cs) measures the actual received pose after walking the same road. Only the offline driver knows a station. In the first reference walk a second batch of commands took the sailor past a turn on 17. The driver now releases W earlier and uses brief taps for the last step. It still rejects a stop more than 0.58 m off the waypoint. The `sight-plan` reference captures on `766b8af` stopped 9 cm and 10 cm from the intended stations respectively.

## Stereo during slow frames

The old player queued at most about 240 ms of sound. The renderer sometimes took longer to send the next block. On the old deck recording the longest run of all-zero stereo and the longest interval with no scheduled source both measured 610.11 ms. The audio clock also lost 6.02 s against the page over 32.09 s under SwiftShader. An independent Mesa llvmpipe run on that player matched the page to within 1 ms yet still had a 149.43 ms gap. A recorder change alone could not repair this.

- [BrowserMix](Assets/Labyrinth/Audio/BrowserMix.cs) measures demand on the Web Audio clock. Ordinary frames keep the short lead. Frames over 50 ms grow a reserve to cover the observed interval and two missed displays, capped at two seconds. The reserve decays when rendering recovers. It is cleared on suspension. A longer stall can still exhaust it.
- [SoundMix](Assets/Labyrinth/Audio/SoundMix.cs) adds new direct contacts to retained, unplayed stereo after 60–80 ms plus travel time when the reserve is long. Music and already rendered environmental sound keep their original samples. Acoustic scene changes can lag by the length of the reserve. The 32 active voice slots constrain a mixing pass. Already mixed tails can overlap subsequent passes.
- [SoundWeb](Assets/Labyrinth/Audio/Engine/SoundWeb.jslib) cuts superseded nodes at the new source's start time, following [Web Audio buffer scheduling](https://developer.mozilla.org/en-US/docs/Web/API/AudioBufferSourceNode/start). A review probe stalled 250 ms after the scene update. This erased the thrust on the first version. Sampling remaining audio again before rendering preserved all 6,719 changed thrust frames. Buffered calls and latches no longer lower the music a second later. A stall during the final mix or copy can still skip the start of a contact. The game counts skipped onsets.
- The [capture driver](tools/browser/record.mjs) takes a silent parallel tap on the game's final gain. It follows the [render quantum](https://developer.mozilla.org/en-US/docs/Web/API/AudioWorkletProcessor/process) and [sample clock](https://developer.mozilla.org/en-US/docs/Web/API/AudioWorkletGlobalScope/currentFrame). It checks packet order, stereo silence, source coverage, individual clock jumps, cumulative drift and duration against the page. The first two versions mistook a 128-frame clock correction for a repeated packet. Packet sequence and clock movement now have independent checks. The worklet observes the browser mix. It cannot prove speaker output or identify every contact.

I stopped a partial server build at `6f6dbc2` after the late-contact finding. The new paired build uses `3444eed`. For synchronized studies use the [capture instructions](tools/browser/README.md) with `LABYRINTH_CAPTURE_RENDERER=llvmpipe`. This leaves processor time for audio on the capped Linux runner. Keep these studies separate from earlier SwiftShader performance results.

### Checks on the repaired district

The standard and extended portable suites passed on the repaired game. The full `./lab verify --portable --sweep` run now completes. It covered all 56 layouts, 37 two-island journeys, 38 installed village days and 34 survey days. There were no failed island days. Seed 7 and 8 stayed outside until dawn, then crossed the shortcut both ways with the treasure. Four-person play admitted 101,588 commands in 25,397 steps. The original unseen seed and successor completed another 27,083-frame bridge voyage with 30 reloads. An earlier combined command exited with signal 15 in the bridge check. Repeating the bridge and the sweep separately passed.

Also passed `./lab verify --contracts`, `python3 -B tools/assemblies/check.py`, `./lab ingredients test`, `./lab content .local/repaired-collection --rebuild`, the 38-page browser route index and the 16 Node tests in `tools/browser/{metrics,record}.test.mjs` and `tools/checks/Presentation/audio-web.test.mjs`. The second cold bake reproduced the pinned collection.

For the paired watch I selected the original seed 7 and kept the counter interaction idle. Each run includes the walk from the deck. The minute samples use the arrival clock so taking a screenshot does not push all subsequent observations back. The old player produced ten all-zero intervals of at least 50 ms on the new recorder. Several followed frame stalls during a screenshot. Its 339.52 s control recording failed the continuity check as intended.

### Paired WebGL playback

The local pair verified the same content hash `0fed0f0c8dadea732211e2eb58872e73e6bea4c5805e26de3a4724d07d8da8ca` as the cold rebuild. All three Edit Mode and four Play Mode tests passed in the dedicated Unity 6000.7.0f1 Headless Editor. They include the physical two-island return. Run `python3 -IB tools/headless/native.py --test edit` and `--test play` on the authorized runner. The browser pair used the same command with `--server-only` then `--finish-web SOURCE`.

**In-game studies.** Each control and updated watch used one real player in the local Worker, 800 × 500, headless Chromium and ANGLE Mesa llvmpipe (LLVM 22.1.2, four threads). Same chart, seed 7, lossless PNG requests at the same observations. Time includes walking from the deck. Each spent over 300 s watching the seller without input.

| Watch | Prior player | Repaired player |
|---|---:|---:|
| Browser clock during stereo tap | 339.52 s | 338.86 s |
| Audio shortfall against page | 67.26 ms | −4.21 ms |
| Time with no source scheduled | 2,078.23 ms | 22.27 ms |
| Longest run of all-zero stereo | 322.40 ms | 11.02 ms |
| Runs of at least 50 ms | 10 | 0 |
| Startup | 13.54 s | 13.13 s |
| Mean frames per second | 7.36 | 7.73 |
| Frame times p50 / p95 / p99 | 130 / 182 / 205 ms | 126 / 166 / 180 ms |
| Longest frame | 515 ms | 480 ms |
| Intervals over 16.67 ms | 2,489 / 2,500 | 2,605 / 2,620 |
| Draw calls p50 / p95 | 68 / 137 | 67 / 138 |

The full browser study finished and wrote its report. I edited the shell wrapper during that run and Bash reported an unmatched quote at exit. The earlier and later file versions parse individually. That error is why I repeated the full watch from a stable wrapper. These samples use offscreen software rendering and include screenshot overhead. They cannot establish a hardware speedup. The Apple M5 Air target, physical output and separate CPU/GPU timing remain unverified.

The confirmed on-foot poses were 10.11 and 32.10 m above the height datum. The observer measured 8 rays with 7 adjacent on 17 and 12 with 7 adjacent on 1537956816260202373. The camera stops on each chart differed from the old walk by 10.8 cm and 0.5 cm respectively. Both chart hashes matched their reference browser and portable builds. The extra skylines are subtle, particularly behind the trees on 17.

The first walk had no unscheduled stereo. On the other walk the rise screenshot coincided with a 318 ms display interval and a 20.95 ms gap. The three shorter gaps in the updated watch followed the minute 2, 4 and 5 PNG requests. The `--stream-stills` option takes the first subsequent screencast image, avoiding the extra readback. This is a separate recording mode. Neither the game nor the continuity criteria change. The mux now ends on the sampled duration so a final held picture does not run past the audio.

**Repeat using the stream frames.** Seed 1537956816260202373 still passed with 12 rays, 7 adjacent. Its longest frame fell from 600 to 240 ms. The repeat market run lasted 338.08 s, including 300.47 s at the counter from tick 1,360 to 10,373. Neither repeat had any unscheduled audio. The longest silence was one sample at 44.1 kHz on each. Audio duration differed from the page by 7 ms or less. The full 300 s market excerpt has 300 s on each track. No replacement sound or speed change. The matching PNG comparisons above use the original recording mode on both versions.

The final recorder checks include a seventeenth test that rejects repeated and missing image timestamps. Run `node --test tools/browser/{metrics,record}.test.mjs tools/checks/Presentation/audio-web.test.mjs`. Reproduce the market recording with `LABYRINTH_CAPTURE_RENDERER=llvmpipe tools/browser/capture.sh "$PAIR_SOURCE" 7 watch NEW_DIRECTORY --stream-stills`. Keep a fresh directory for each run.

The WebGL court run bought a spear for three coins after taking a job. Walking into the ballast moved it onto the pan. The browser observed both passages open by tick 6,570. It recorded 210.80 s of stereo with zero unscheduled time. Exports have H.264 video and the original stereo mix encoded as AAC. The longest difference in video and audio duration is under 40 ms. See the [footage on the draft](https://github.com/crvouga-organization/labyrinth/pull/29) and [raw measurements for all nine runs](https://github.com/crvouga-organization/labyrinth/blob/ea751d8c60abe9c294d962c814935ea0ba3a5fb8/playback-measurements.json). These files live on the evidence branch only.

## M5 Air and realism pass

The starting commit is `416f2a2`. The last paired build is `3444eed`. The intervening changes are to review tools and notes. Keep both chart and seed fixed for all comparisons. The requested visual direction is realistic people, geology, vegetation, light and materials. Keep the existing world, controls, browser-only delivery and the trip to the first court as a reproducible segment of the longer voyage.

The reachable MacBook Air is an Apple M5 with 24 GB, on AC power at first inspection. I chose the project's 1280 × 720 rehearsal resolution and an offscreen Chrome browser with a disposable profile. Mute output while leaving game audio processing active. Keep readbacks and video encoding separate from timing. Use the verified Linux server and its matching Web player through the private test Worker. Check the actual graphics device, buffer dimensions, frame distribution, warm-up and slowest sustained window. A silent offscreen trace alone cannot confirm display cadence or listening quality.

### First comparison

The reference player/server pair identifies itself as `3444eed`. The later review changes through `416f2a2` affected checks and capture, so I retained those exact game bytes. The Mac is Mac17,3, 10 CPU and 10 GPU cores, macOS 27.3, Chrome 159.0.8154.113 using ANGLE Metal. The 5K display at the time of testing motivated a second 2560 × 1440 CSS viewport at device scale 2. The driver converts the chart bearing into CSS mouse movement using the measured canvas ratio. There is no camera or command injection in production. In the course of checking the Mac's toolchain, its existing mise setup provisioned the pinned .NET SDK 10.0.403. The browser runs from an ephemeral profile. No game installation was used or modified.

I split large terrain, sea and masonry batches by triangle centroid once during scene preparation. Whole faces retain normals, colour, material, wind and shadow ownership. Mobile objects, glass lights and cutouts are kept together. The seeded district check compares oriented face sets and constrains the number of additional batches. No active Web shader reads camera depth, so the browser uses depth testing without explicitly requesting a camera depth texture. Yield at complete mesh boundaries after 5 ms of preparation instead of waiting a browser frame for every batch. The later upload is separate.

Separate callback and GPU spans use [WebGL timer queries](https://registry.khronos.org/webgl/extensions/EXT_disjoint_timer_query_webgl2/) when supported, discard disjoint samples and keep all of this instrumentation out of the product. Queries measure an interval on the rendering path. Driver concurrency, tiling and queueing make this an imperfect proxy for device utilization. The control's median timer on deck was 9.10 ms at 720p and 18.74 ms at 5K despite 60.00 submitted frames per second in both cases. Retain both measures, all over-budget intervals and the refresh slots missing from the browser's animation timestamps. Do not add overlapping CPU and GPU intervals.

### Return under the control build

I extended the observer through the cask, latch, chest and cradle using
the same chest approach and loaded clearance checks as the portable voyage.
The first solo browser run observed the lever contact but then waited for
an offer that a fully raised, caught sluice never makes. Require the new
contact, a raised gate and retirement of the latch offer. No game rule
changed. The second run completed. Four independently admitted browsers
then did the same. Three guests walked to the rails and remained aboard.
At tick 14,637 the crew had no trophy or credit. At tick 14,651 all four
had one trophy and three credits. Six seconds later that result held.

At 1280 × 720 the control's 29,790 solo intervals averaged 60.003 FPS
with CPU and GPU probes. The 28,631 four-seat intervals averaged 60.002
in timing mode. Callback p50/p95/p99 were 16.310/21.580/22.805 ms and
16.310/21.585/22.795 ms respectively. Both had zero missed animation
slots, zero 50 ms stalls and 299 intervals in their slowest five seconds.
There were 12,329 and 11,847 callback arrivals over 16.67 ms. The four-seat
load to captain was 11.24 s followed by 15.48 s of admission and warm-up.
The control's first 5K solo walk through the lock lost 25 refreshes in
that court, reaching 276 frames in five seconds. Report that view separately.
The first 42.9 s market capture on the Air collected 1,247 screencast frames
and 2,059,008 stereo samples at 48 kHz. Its maximum clock drift was 2.67 ms
with no detected scheduling gap. Keep the same turns for timing and allow
the player to turn and read offers more slowly for the motion study.

### Standing on the deck

[Britannia Sailing Trust's account of timber fitting](https://britanniasailingtrust.org/nibs-and-joggles-laying-a-deck-the-good-old-fashioned-way/)
informed the long boards, shaped ends and margin. Both decks use the
existing hull sections and support height. Row ends use the available
half-beam, capped by a blunt cut. The shipwright staggers butt joints
across eight joists, covers gaps with a continuous backing 4 mm below
the walking surface and sweeps the same rounded rail through every joint.
The centre wear is an estimate from the usable boarding lane. The rope
uses five turns and a 29 cm strand pitch. The bell has a hollow lip and
a clapper. Their models are offline, and existing contacts and bell audio
retain their own timing. The ingredient inspection decodes both hulls,
checks the ends, confirms three continuous walking lines and guards
16-bit indices. The ship had 54,444 vertices at `a5530ff`. The separate
rain and vacancy controls passed on the same district. An offline Mesa
view showed that square plank ends left visible steps along the narrowing
bow. The shaped ends and continuous rail corrected the fit.

The wildlife renderer keeps coat coordinates in the bind pose and updates
one 24-byte pose stream. Its 16-byte colour and UV stream stays static.
A warmed .NET 10 CPU comparison over 500 samples after 1,000 warm-ups
measured median skinning times falling from 39.9 to 20.7 µs for the sheep,
25.4 to 11.2 µs for the bird and 55.9 to 22.7 µs for the hunter. That
probe excludes Unity upload, rendering and display. No sensing, pursuit,
collision, reward or world updates depend on camera or budget.

### First web images and full-density failure

The control voyage with four seats at 5120 × 2880 recorded 31,020 intervals
in 517.82 s. The mean was 59.906 FPS. Median, p95, p99 and worst intervals
were 16.365, 21.90, 23.18 and 40.125 ms. There were 14,342 intervals
above 16.67 ms and 50 missing 60 Hz refreshes, 49 of them among the
ruins. The slowest five seconds had 278 frames. A second instrumented
pass gave main-thread median/p95/p99 of 4.59/5.96/6.65 ms and overlapping
GPU timer intervals of 21.61/31.71/35.65 ms.

The first new pair was `5a1f10a` with shared content
`9beb14f4fb16a5479e1132916e5f061a46a214ac0e424198bd29aebaf1544096`.
The [matched in-game pictures](https://github.com/crvouga-organization/labyrinth/tree/d41a4e72904f16c833d689225b193f775f637278)
cover launch through the first gate. At 1280 × 720 this stills run averaged
60.003 FPS with median/p95/p99 of 16.36/21.78/23.18 ms. Both native 5K
four-seat attempts failed. At 6–15 FPS the first driver missed a short
lever event and the second failed to walk into position at the cask.
The driver now checks the lever's tick in the received history and still
requires the raised gate and a retired latch offer. Keep the recent public
offers on disk on failure. The player and authority have no driver logic.

Use separate, temporary shader experiments on the same player to identify
expensive work. Removing all material relief samples barely affected
deck speed. Removing the additional light loop raised 7.7 to 20 FPS.
Flat colour reached 60. Never count a diagnostic build towards the target.
In parallel, bound the number of pixels in the Web 3D view on very dense
canvases, keep interface text at full resolution and record both sizes.
The 5.76 million pixel limit at `4664203` is provisional.

The portable sweep at `487802f` covered 56 distinct islands, the 38
bundled daily histories and 34 further day/night checks. The bundled
chart digest remained `0e718465d4706fe63a151ae0ffd7630f656a9bea9acb0c56cef2435bc2e37e3e`.
All three Edit Mode and four Play Mode checks passed at `4999b7a`.
The separate 101–110 art survey found a pre-existing rejection on 104.
The old player source also exhausted the dry-site shortlist. Trying all
eligible origins after the final shortlist failed produced a voyage on
the same island in a private test, with 16 and 14 reloads. On its unchanged
successor 105 the aggregate rolling peak was 16,558 B, 174 B over the
16 KiB bridge budget. Every snapshot in that window was 3,390 B before
differencing. Keep this result visible and retain the budget.

### One expensive surface lookup

The WebGL compiler turned the dynamic index into a dot product with a row
of a temporary identity matrix. Replacing just that expression with direct
selection of the same three channels in a private test took the M5 deck
from 7.69 to 60.03 FPS. Then I reversed the order. Fixed, original, fixed
gave 60.02, 7.74, 60.00, with 0, 385 and 0 missed refreshes. Median timer
intervals were 24.50, 254.16 and 26.34 ms. Each had the same 178 median
draws and 1,470,400 median triangles, native 5120 × 2880, one captain, seed 7,
2.7 s settling time then 7.3 s measured on the same Air. These are short
shader diagnostics on `5a1f10a`, separate from packaged player scores.
They isolate the lookup on this browser and GPU combination. They do not
identify the particular compiler or driver stage responsible.

Use the equivalent source expression for stone, wood and cloth. Keep
the measured roughness, lighting and three-channel layout. Preserve the
0.82 exceptions for bark and terrain. The offline HLSL to GLES 3 check
compiled every pass and confirmed direct component reads. I set aside
the larger experimental shader split and its material clones since the
single expression explained the deck collapse. Recheck the packaged
voyage before deciding on any further pixel budget.

The same diagnostic on the complete four-seat route secured the Tideglass at
tick 14,867. It averaged 56.556 FPS with median, p95 and p99 of 17.52, 22.95 and
26.63 ms across 27,367 intervals. There were 1,667 missed browser refreshes,
zero 50 ms stalls and 199 frames in the slowest five seconds. Full-density
5K still fell short in sustained play. Retain the provisional area limit for
the 3D scene until the packaged player has been measured on both displays.

### Following the rejected island

The 101–110 walk failed on 104 in the previous generator. At each scale the
survey tried up to twenty widely separated centres with enough clearance
for the inner court. All failed to reach the required crossings. The
separation shortcut had also excluded adjacent sites with different
access. In `9cc357e` only a failure on the **last** scale releases those
remaining candidates. They follow the same score, bed height and index
order. The earlier scales, the first twenty, the acceptance rules and the
chart format are unchanged. Scratch storage is reused across rejected sites.

On seed 104 this preserved the same rock and drainage history. The
successful survey at 1.2 scale contains 1,256 eligible bays, a 38.4 m
narrowest join and 496 m of depth. The actual ring uses 417 m on the way
in and 127 m on the short passage. Twenty-eight stations confirmed the
ruins on approach, first at 125.5 m. Running
`./lab check world --seed 101 --count 10 --sight` checked those ten and
an independent seed. Eleven layouts, zero missed views, 57 rejected
offers on 108 at worst, longest road 793.8 m. The extended sample had
58 different layouts and zero missed views, 113 rejections on
18189983618122797856 and an 882.6 m longest road. All 38 bundled charts
reproduced twice at digest
`0e718465d4706fe63a151ae0ffd7630f656a9bea9acb0c56cef2435bc2e37e3e`.

The new walk exposed a second failure at tick 1,845 on the next island.
A 30-tick guest window took 16,558 B before framing, 174 B over budget.
Small changes in residents’ vertical speed churned their whole float.
In `55d5fd5` nearby residents publish that one rate in increments of
1/4096 m/s, with at most 0.123 mm/s error. Their full positions, intent,
gait, surface contacts, saves and the authority’s velocity stay intact.
The full snapshot still uses the existing field. No new network format.

| Portable bridge voyage | Frames | Peak B over 30 ticks | Mean B/s | Reloads |
| --- | ---: | ---: | ---: | ---: |
| 104 → 105 | 27,220 | 16,271 | 8,442.80 | 16 + 14 |
| 18429876009814571203 → 18429876009814571204 | 27,083 | 15,285 | 8,555.05 | 16 + 14 |

Reproduce with `./lab check bridge --seed 104 --voyage` and substitute
the larger first seed. Both island pairs credited the participants once
per landfall. The extended journey checks completed 37 two-island runs.

### A close look at the cargo

The two straight cones read as a solid yellow lamp. I kept the six-sided
maker’s frame, hand poses, iron cups and amber sand. The paired vessels
have a turned neck, a supported shoulder and a smooth silhouette. This
is an original fantasy object. A [ship’s glass at Greenwich](https://www.rmg.co.uk/collections/objects/rmgc-object-10241)
informed the colour of the glass, the yellow fill and bound joint.
The shell follows [the reflection and transmission model in PBRT](https://www.pbr-book.org/4ed/Reflection_Models/Specular_Reflection_and_Transmission)
with a chosen refractive index of 1.5 and an approximate grazing response.

Use the upright cargo frame, the 238 mm rib pins and the actual grip rail
dimensions for both the mesh and the picture seen through it. A ray
projected against the six supports and the sky gives the impression of
a curved reservoir without capturing the scene again. The settled bed
uses a small, mipmapped portion of the soil tile. This is an opaque
approximation. Objects behind the glass are not traced, the grains do
not flow, and the fitting adds no lamp or marker. Making the vessel
appear to count down would suggest a deadline that does not exist.

`./lab check presentation` verifies the normals, throat, shoulders,
hand radius and lid sweep. The measured glass and frame are 0.660 m
high and 0.2982 m in radius, inside the same contact bounds as before.
The lid clears the relic by at least 45 mm at the nearest tested vertex.
It opens to the same retrieval tick. The first pass kept the rigid
default shader in a foliage variant, which failed offline compilation
on its absent object coordinates. Restrict the optical work to rigid
meshes. All 16 translated GLES checks then compiled in the offline study.

### Fittings, faces and land

The art moves toward materials and people that hold up at arm’s length.
The first M5 market study still shows the seller’s white eye edge, tight
sleeve, rope-like braid and ground clumps. Compare the same walk from
`3444eed` to `c6e0973` in [the draft](https://github.com/crvouga-organization/labyrinth/pull/29).
I kept the two uninterrupted walks, including the different time taken by
the server to answer. The 49.44 and 52.12 second movies contain the live
stereo mix at 48 kHz. The transfer encodes preserved the original AAC
packets. The largest clock offset was 2.67 ms. Browser recording cost time
on the second walk, which averaged only 44.39 FPS during capture. A separate
stills run to the first lock averaged 57.39, missing 575 refreshes.
Those are evidence of a problem. Score the independent timing runs with
capture off.

Three changes address what happens within a metre of the camera.

* `525a48d`, `52c03a3` and `02d7da7` fit shoulders to the skeleton, lay
  individual locks against the head, use fibre direction for highlights and
  fit the eyelids to the turning eye. The offline portrait checks measured
  8.5 mm of lip travel and found no invalid normals in 1,280 people across six
  trades. A controlled call during a walking study produced a startle, glance
  and reply. The quiet control kept walking. Actual light, poses and
  conversation at the counter need checking in the combined Web player.
* `17cd610` fits crowns to shelter and older masonry. Reversing the wind
  moves exposed foliage by 2.29 m without moving sheltered growth.
  `c1cf5ff` fits sills and posts to graded banks and keeps the shutters on
  their own hinges. Rebuild the joinery and its two new shutter pieces
  together. Do not mix the old archive with the new meshes.
* `c7051fa` uses the same 380 mm radius and 1,020 mm height for the sluice
  cask, its rigid cylinder and the walking check. The staves reach the
  outer envelope at the belly. The head and the water inlay sit below the
  ends, so moving the hoops no longer produces loose bands. The
  [Queen Anne’s Revenge cask hoops](https://www.qaronline.org/blog/2017-06-01/artifact-month-cask-hoops)
  and [notes on the cooper’s trade](https://journals.lib.unb.ca/MCR/en/article/download/16964/18235?inline=1)
  informed the stave and hoop construction. The height and width are
  gameplay dimensions. The engraved seal belongs to this puzzle.

While reviewing the gate, I found that every leaf had the nominal 380 mm
depth of an inner gate. The outer guide actually bears a 1,600 mm stone
shutter. In `d1f5705` the guide, model, slot and walker share the existing
dimensions. The [portcullis reference](https://medievalbritain.com/type/medieval-life/architecture/parts-of-a-medieval-castle-the-portcullis/)
informed the iron shoes on the timber and metal grille. The lower edge is
worn flat at zero. The physics still uses a continuous blocker up to the
same measured lift. Check both faces and ends of every grille, its mark
against both weights and pans, and the whole coffer sweep in
`./lab check presentation`. All fittings together measured 20,286 triangles
against a 25,000 triangle budget.

At `ee83bb2` the full contract and assembly checks, ingredients, 38 browser
walks in both directions, two cold bakes, presentation checks, seed 7
overnight, room replay and `./lab verify --portable` passed. A new rehearsal
includes the revised shutters, joinery and expression work.

### M5 built-in resolution control

The [Mac17,3 model](https://support.apple.com/en-ie/102869) has a
[2560 × 1664 panel](https://support.apple.com/en-us/126320). The attached
5K display was active. Use the same M5 in headless Chrome at 1280 × 832 CSS
pixels and DPR 2 to match the built-in pixel count. This measures browser
frames on the Metal GPU offscreen. There is no physical display, speaker,
power-on-battery or scanout measurement in these results.

With four seats, the original `3444eed` build completed seed 7 with 29,303
measured intervals in 488.38 s. Its 60.003 FPS average included zero missed
browser timestamps, zero stalls and at least 299 frames in any five-second
window. Arrival p50/p95/p99/max were 16.650/19.330/20.045/28.325 ms, with
13,532 intervals above 16.67 ms. Startup took 11.814 s and warm-up 15.571 s.
Draw count p50/p95 was 65/147. Treat callback arrival jitter separately from
lost browser refreshes. This test did not instrument GPU commands.

The separate detailed run measured 30,484 intervals over 508.06 s,
60.002 FPS, 299 frames in the slowest five seconds, no missed refreshes
and no stalls. Callback arrival p50/p95/p99/max measured
16.645/19.290/20.010/22.015 ms. Of those intervals 14,095 exceeded
16.67 ms. Of 30,485 submissions the main-thread span measured
4.275/5.775/6.405 ms, with WebGL timer spans of 16.305/22.739/25.696 ms.
These spans can overlap. They do not add up to a frame time. The player
issued 65/161 p50/p95 draws and 1,298,532/1,938,252 p50/p95 triangles,
including shadow views. Startup took 12.953 s, warm-up 15.776 s. Both
four-player runs used live audio muted at the host, the same three
small guest windows and a separate Linux authority.

At `0d55e37` the town can be culled by whole addresses. Keep a window’s
corners, lamp cage and light in one group. The seed 7 offline yaw study
estimated 188,415 to 86,913 village triangles on average from the counter,
including all of the village when visible. The pier still sees every
address and costs seven draws in that view. All 23 seed 7 lamps keep
their positions, ranges and intensities. Measure actual submissions on
the Air before deciding whether to retain the tradeoff.

## Six epochs

The original creation worker made two independent bare surveys, reserved dry ground, found municipal lots, then fed the town exit to the supposedly ancient works. Its forest compared a per-node random draw with cover. These are direct forward-dependency and placement problems. The replacement starts from the actual watershed and exposes the pre-settlement record independently of what a player can walk on today. The ancient entrance is initially evaluated against natural shore access. Refine that bearing from the ancient catchment before settlement scoring. Keep physical site failures visible, including seed 8 with 99 attempts rejected in the contract test. A seed is never substituted.

The survey has 353 by 353 nodes and 352 intervals in each direction. Sixteen intervals make one 64 m detail chunk. An object belongs to the geographic square under its root and may read neighbouring nodes. Preserve the original coordinate frame through the port rotation. Compile the coupled pair once on the authority. No generation on join or on resuming a chart. Existing banks keep their own recipe. Staged development uses the workshop entry point until the new maps have bounded chart readers, actual rules and evidence. A successful placeholder run checks ordering and coordinates only.

A release browser test of the shader fix on 525a48d held 60.004 FPS over 1,803 deck intervals at 5120×2880 offscreen with 3200×1800 scene rendering on the M5. Median, p95 and p99 intervals were 16.665, 19.095 and 19.925 ms. No missed browser refreshes or stalls. The five-second low was 299 frames. This is a separate deck sample before the new world rules.

### Physical bearings and historical layers

A coast can offer several landings that face the same direction. The earliest builders choose their access by shelter, power and travel over the unoccupied relief, allowing for canopy and animal tracks. Their stone, local water levels and aged banks stay fixed while later arrivals compare landings on that bearing. Every attempt gets a private terrain delta and wall list. Rejected households cannot leave a wheel, clearing or road in a later attempt. A fitted scale or direction can still fail to support a loaded route. The first wide runs exposed 17, 43, 52, 67, 89, 104 and 4294967296 at different intermediate revisions. Preserve these counterexamples when comparing fit rules.

Archive the dated survey alongside the occupied surface. Keep the original chart reader and the old collection. A first run of the six stage workshop with the new damage pass, on d9d7581, rebuilt and remounted both banks for seeds 0 through 19. The fauna and settlement passes were incomplete in that run. The completed ecology still needs to pass the same checks. Attribution to a land site is one-based. Extracted stone keeps a record in the later bank and its undisturbed ancestor in the first map. The two walkable surfaces of a cavern require altitude as well as the horizontal coordinate. The least significant geographic bit matters near an owner boundary. Floor before the integer translation into the 22 by 22 chunk array. At the tide line, preserve the geological bank that allowed the root to establish.

### M5 before enabling the new surveys

On the M5 Air, Apple GPU through ANGLE Metal in Chrome 159, AC, the optimized release pair at 525a48d ran a full four-player out-and-back route at 2560 by 1664 offscreen. The 29,012 render intervals took 483.53 seconds, 60.002 FPS. Median, p95 and p99 were 16.645, 19.26 and 20.025 ms. 13,444 arrivals were over 16.67 ms, zero missed refreshes or stalls, and the lowest five seconds contained 299 frames. Load took 11.207 seconds and warm-up took 15.902 seconds. Median and peak draw submissions were 104 and 194. A separate 5120 by 2880 viewport kept full-resolution UI and rendered the 3D scene at 3200 by 1800, with 60.002 FPS across 29,833 intervals. Panel timing and display scan-out were not measured. The run taking stills includes capture stalls and is kept separate. Repeat after enabling all layers.

Unity 6000.7.0f1 offscreen at 9223015 passed three Edit Mode and four Play Mode tests. The separate generated workshop path was still opt-in.

### New rooms and returning crews

At `93e75e0`, creating a pair through Surveyor uses the same chronology as the workshop. The existing creation worker reports each phase. Joining a room or loading a checkpoint reads the room's bytes. The original packaged collection and old chart readers remain. Keep the two islands together through wraparound. The map inspector can only display evidence that a chart actually contains.

The builders share a natural slope and drainage survey. A single candidate bearing can face several different potential landings. Ancient builders rank the effort of crossing it before any town is scored. The later occupation starts with a copy of the successful construction and its damage. Distribute up to 96 trials among the distinct bearings at one scale. Exhaust the smaller surveys first. Seed 82 exposed four possible banks across the first three surveys and no dry mill foundation. A fourth allowed survey widens those same faults to 1.3 times the initial scale. No different seed enters this search. Seed 89 needed a short bench through a dry saddle. The bank and the log it supports must still be usable after settlement earthworks.

The climatic control on 0 holds the alignment, farms and original tree anchoring inputs fixed. Lowering monthly rain from 275.4 to 137.7 mm reduced wheel power from 24.47 to 17.13 kW and the grain crop from 109 to 101 sacks. The settlement absorbed that season with 79 occupied house-seasons in each run. Rebuilding the entire history under lower rain yielded a deserted harbour supplied from a trading boat. In the first version surviving stems changed their positions because moisture determined the anchor. The revised anchor uses soil, rock resistance, wind and slope. Moisture can change which species wins.

The public cutover passed contracts, separate assemblies, two bakes of the packaged collection, the outbound and return frame catalogues, presentation, both portable journeys, four loopback seats and restart. The four-person replay admitted 131,996 commands over 32,999 steps. Each sailor had two trophies. An independent cold Editor rehearsal with the new creation path passed the three existing physics tests and the four packaged Play Mode tests. A first Play Mode launch stopped before the licence check. A clean launch completed all four. Repeat on the actual integrated player. The former browser numbers above apply to the earlier chart recipe.

For the first 50 starting seeds at `93e75e0`, pair creation on shared Linux took 2.226 s median, 4.758 s p95 and 6.715 s worst. The largest chart had 19,676,137 bytes. The sweep observed 51 island approaches including the final partner. It **failed** on 45, which had no confirmed three-course view. Seeds 12, 16 and 19 regained their views with structural ties. On 7 and 8 the first confirmed stations stood 212.3 and 442.7 m from the opening. Further observations include a worker unable to leave a wet edge on 1, merchant stand obstructions in the test walk on 2 and 3, submerged planks on 56, and a stair next to the pressure bed on the maximum seed. Keep the failing examples in the review set.

```sh
./lab check world --epochs --seed 0 --count 20 --archive --coast --stone-art
./lab check world --epochs --seed 0 --count 20 --day --guardians --market
./lab check world --seed 0 --count 50 --sight --sweep
./lab check world --maps .local/plates --seed 0 --count 5
./lab check journey --seed 7 --crew 4 --actions --replay --room
./lab verify --portable --sweep
```

The visual review uses one substantially playable ring and the inner waterworks. The independent upland reservation measures room for expansion. It does not count as four more playable levels. Inspect with Shift + I, change view with 1 through 8 and use Inspect scene for a measured cause. Keep protected information hidden from a hosted crew until they bank the treasure. Current stills, routes and measurements are studies.

### Field returns

Use the original numbered cases even when the bank search moves the landing. The field auditor follows actual submitted mesh triangles, actor slots and clock ticks. The Mesa studies use proxy lighting. They can show geometry failures. The browser and live audio review is still required. Keep draft PR 29 as the single review channel and post each chapter after its visual decision, in order.

- Streams, wildlife and piers. The field audit found a skink hanging over open air on 1, a submerged hare on 12, fish out of water on 15 and dry breaks on 3. Fitting the visible bed to its source reduced the largest wildlife support discrepancy to 34.87 mm in 6,180,678 probes. The worst of 245,930 wet probes was 39.59 mm. A repeat of the dry reach on 3 gave water in all 401 samples, at least 249 mm deep. This costs triangles. Median ground and water over six matched cases rose from 398,655 to 456,735. A second defect left right angles in the opposite reach. Reconstruct the short channel across adjacent wet edges, while preserving every original elevation and receiver. Also check water over the *whole* pier, including the outside barrel on 45. Early layered charts retain their original surface and bridge validation. Eleven such pairs mounted and re-encoded unchanged in the new reader trial.
- Plant and animal work. Keep root heights, visible flow and the physical bank on the same survey triangle. The first attempt left a tree off its measured surface on 1, cell 53560. Bird and bat posing at 80bfec3 kept all visitors over 75,872 probes, with three detail transitions changing. Median busy-view CPU rose from 0.1415 to 0.1462 ms on the Linux comparison. GPU and actual frame costs require separate measurements.
- Ancient and ruined works. The distributed haul rule and ties restored all 58 public approaches. The first continuous recorded interval on 45 now lasts 72 ticks. Some openings are fleeting, including 19 consecutive ticks on 50 and four on 8071652 at 30 Hz. Leave natural cover in place. The interior tide chamber, exterior refuge and the two optional exchanges passed 40 visits. Keeping Vey's provisions saved 93 to 180 loaded ticks in paired runs. Voice overlap is now capped at one phrase per mouth with a short release. Four additional wall toes cut into existing outcrops on 67. The masonry sweep at c4ee61d covered 11,403 wall and rubble solids, 1,633 roofs and 97 crossings on 60 islands. Renew those measurements after earthworks change. At a3405c2 seed 13 has a triangle centre 182 mm above ground with either river treatment. The revised bank trial also exposed a 65 mm gap on 32.
- Livelihoods. The settlement checks at 48ef8ef observed 274 residents at work and back in bed, 787 deliveries and eight missed errands over 20 days. Keep the actual delayed departures. The first movement on the bank at 1 is only 2.61 mm. On 3 a carrier who was near the garden in plan still had 813 mm to climb. Market proofs at e90f873 covered 34 final-pack sales and reports, 21 shops, 11 merchants and two supply boats. On 32 a preserved timber stand reduced the actual spear price from three coins to two with 23 occupied addresses unchanged.
- Civil engineering. Water on 56 required a longer span, and seed 10 needed protection from market grading. The 39-chart sample after 48ef8ef measured at least 33.7 mm between turf and planks, 183.8 mm above water, and a 174.3 mm worst approach step. The same deck on 12100869479222285392 went from 5.9052 square metres buried to zero. Further live issues include missing well and mill drive contact, window cuts at the drive, a visually empty supply point on 19, shelter posts with no art and repeated centred beds. Check each with physical sweeps, day and night replay and views from the street.
- Cost. Raising the layered writer's initial spare capacity to 16 MiB removed 22,655,184 allocated bytes per pair on 11 identical comparisons. In isolation the new road search agreed on 138,998,156 cells, 19,028 paths and all 32 chart streams. The ordinary 54-pair builds at 8f2f676 ran in 2.88 s median, 6.46 s p95 and 7.79 s maximum. Keep the extra boundary case 2147483648. Earlier runs exceeded 25 s and even after queue packing one instrumented run took 20.26 s. All timings here are Linux trials on a shared machine. Compare against the public creation worker and the same M5 route before claiming the target.

### Walking the revised coast

- On the 48c598b retake, all 701 cuts across the original dry reach of stream 3 held water. The eight regular elbows visible from the quay became a continuous bend. The 17 m middle reach looks too straight and the narrowest observed mouth was 1.26 m wide with 6.6 cm maximum depth. Keep both in the visual review. On 45 the new inlet check chose a different pier with dry boards. The separate walking view on 71 still missed the three-course test.
- Archive and ground checks found additional problems beyond the usual 58 approaches. On 85 a projecting rock now has a dated extraction at the bridge. Cistern gaps on 13 and 32 closed when the footing followed the bank. Two more steps at the fork on 93 and the gate on 110 came from measuring only between road centres. The grade correction at c09be66 passed the existing walking checks on 0–119 in the c6a050d trial. One of the 120 approaches, 71, had no confirmed walking station. Photographs show some visible masonry. The short looks on 50 and 8071652 are still under review.
- The people on 16 include a farmer who accepted a final delivery to the inn without enough time to walk home. The estimate now includes the detour and traffic allowance. A checkpoint with the load already collected still delivers and gets home late. At c6a050d all 596 residents on 0–39 worked and reached bed. Forty missed appointments remain in that series. Two frightened ewes on 0 used to call and then choose overlapping refuges. They now move 1.45 m and 1.88 m away. Observe calls and actual displacement separately.
- Two guardian voices could play from the same mouth. Each speaker now completes its phrase unless a trade takes priority, with a 10 ms release. The hand and face approaches now avoid competing brush, while 1,602 existing flower contacts survived. The affected ingredient fingerprint changed even though the cold-baked PCM matched. Keep the player and authority on the same complete bake.
- The portable replay on 02a3c93 passed both voyages and the four-seat room, 135,240 admitted commands. The indexed outward and return checks passed on the 38 original islands. The route comparison matched 220,387,400 search cells. On 48c598b the 72 standard paired timings included 18.37 seconds for 2147483648. The extra cold start at 20 took 24.23 seconds under contention and 17.51 seconds separately with the same bytes. The 20-second target remains open.
- During the private ec4a492 validation build I prepared browser dependencies in the source copy too early. The server compiled, then the clean-source check correctly refused the ignored output. I moved those folders aside and repeated the runner's clean-source, packaged data and receipt checks before resuming Web compilation. Future pairs should finish both builds before browser preparation.

### The first flights above the occupied coast

- I kept the matching server and player from ec4a492 as a control for the flights over 7. This predates the last river, pillar, farm and outcrop work. Capturing with the M5's offscreen audio device gave a nominal running context but almost no movement on its clock. For recorded runs only, 0402568 asks Chrome for a real-time silent output and records the game's stereo bus before that output. No replacement track, added silence or change to game scheduling. The first 1280 × 720 pass averaged 59.998 FPS, with p50, p95 and p99 of 16.515, 21.025 and 22.795 ms. The recording contains 1,619,968 stereo samples at 48 kHz. No missed refresh detected. The slower tail and costs with a full crew still matter.
- Changing to the sixth protected map caused a 119 ms frame. The recorder caught a 59 ms break in scheduled audio. Keep that take as a failure. We need a cheaper map change, repeat measurements and a detailed view after real stow. The foliage flight also exposed bright edge-on boughs and similar crowns. Rock, undergrowth, water and light need separate comparisons in the same conditions.
- The 98f31fe integration passed contracts, eleven independent runtime assemblies, ingredient tests, a cold content comparison, portable verification and a four-seat replay on 7 and 8 with 135,240 inputs. The outgoing and return indexes each passed all 38 bundled islands. The isolated harvest case holds the charter's original flood and soil facts constant. Wheel power on 0 fell from 24.53 to 17.36 kW while labour still limited the booked harvest to 64 sacks. The separate full resurvey went from seven homes to none.
- On the integrated exchange, all 275 residents on the first twenty mounted towns reached work, with 759 deliveries, 13 misses and 138 market reloads. On the matched farm study, adding real geometry to 27 working holdings cost 2.005% more district triangles on average. The new barrier changed four daily records. No day lost its return home.
- At tick 4160 of an old save on 24, a sailor started 0.512 m from the centre of a newly solid barrel and failed to leave by dawn. At d5c0227 only an existing overlap can move out, and every part of that step must lead away. On the same checkpoint the sailor covered 282.01 m on foot and reached bed at tick 19200. One missed appointment remains. Seven saved times on that chart retained their bytes and each replayed through dawn. The pier lamp posts need the same consideration. Do not skip obstructions to make a validation walk pass.
- The later approach survey found another failure on 141. A 15 degree turn gives eleven adjacent rays at one road station, but the forward view still fails. On 71 only a single station qualified even with a turn. There is a good view from a neighbouring rise. Keep both failures visible while investigating why those landforms, roads and stands occur together.

### Through the port and home

The first [full voyage and map sequence](https://github.com/crvouga-organization/labyrinth/pull/29) uses the actual seed 7 Web player and dedicated room at `ec4a492`. [Seven adjacent chapters start here](https://github.com/crvouga-organization/labyrinth/blob/45c629164059e3fa8e64d86d1d4ea6b9a2498ef4/voyage7-trade.mp4?raw=true). The matching [clock and reward ledger](https://github.com/crvouga-organization/labyrinth/blob/45c629164059e3fa8e64d86d1d4ea6b9a2498ef4/voyage7-times.csv) shows the Tideglass taken at 445.643 seconds. Even alongside the ship the carrier still owns a physical object. At 841.140 seconds the cradle holds it and the player has three credits and a trophy. The game continues as the inspector steps from bare land to the port. This sequence shows the recorded history after stow. No new generation runs on the player.

- [Measurements on the M5 Air](https://github.com/crvouga-organization/labyrinth/blob/45c629164059e3fa8e64d86d1d4ea6b9a2498ef4/voyage7-frames.csv) use separate movie, timing and instrumented runs. The one-seat movie recorded 867.26 seconds of stereo with no audible scheduling break. At 1280 by 720 the median frame was 16.29 ms, p95 21.19 ms and p99 22.88 ms with one missed refresh. The 25 fps files preserve wall time. The recorder sampled 23,689 images. This take does not clear the earlier protected regrowth-page audio gap.
- At 2560 by 1664 four seats averaged 59.959 fps. The 497.695 ms stall cost 29 refreshes. With diagnostics the peak was 64.11 ms, two refreshes lost. Both hitches occurred at the change of light near tick 19630. In the diagnostic run the 512 square shadow map disappeared. Main-target geometry stayed at 392,269 triangles. The interval to the first draw rose from 3.65 to 51.87 ms. The earlier four-seat player on the same Air missed none. The current result fails the 60 fps requirement.
- A zero light can drop a shadow pass. See the [URP shadow pass](https://github.com/Unity-Technologies/Graphics/blob/master/Packages/com.unity.render-pipelines.universal/Runtime/Passes/MainLightShadowCasterPass.cs) and [Unity shader loading](https://docs.unity3d.com/6000.0/Documentation/Manual/shader-loading.html). Test keeping the light active at a floor of 1/64 and attenuating its contribution, including cloud and shadow terms, through the horizon. In a matched offline reversal at tick 19650, 1,620,307 dry and 1,250,171 water samples changed on `c614f97`. On `1fa9051` zero changed out of 3,096,056, with identical depth. The browser driver now records the first draw and program counts in the detailed pass. Repeat on the Air.
- The Web shader folded the water tag into a subnormal float, which can be lost on the trip back to an integer. [GLSL ES 3.00, section 4.1.4](https://registry.khronos.org/OpenGL/specs/es/3.0/GLSL_ES_Specification_3.00.pdf#page=34) permits flushing. In an offline replay the failed water control differed from the actual deck by 1.15 levels out of 255. The intended water differed by 52.62. Changes `349c044` and `cd6bd0c` keep material tags out of that operation. Check generated Web shaders as well as the rendered water, hair and clothes.
- The eight-page map used to repeat the regional palette search for every pixel. Reusing the sheet and resolving a region once kept 23 exports identical. Regrowth went from 511,189 to 12,056 allocated bytes and from 8.27 to 1.93 ms in the portable study. The recorded Web font also loses comparison signs, arrows and en dashes. Use short words or supported keys so a missing mark cannot reverse a reading.

### Return paths and new evidence

- In `48aa3b9` both physical lamp timbers and their pile rows use the measured pier. In 20 independent walks at a 14 cm offset the sailor stops on tick 23. On 3 the count of dressed vertices inside the spar went from 276 to zero. In 20 restored overlaps the new contact re-engaged on tick 9 and blocked every attempt to go back in. All centre lanes passed. At `bb2ebf1` the same clearance reaches reduced walking segments. With the well integrated, 1,210 work walks on 83 charts pass. The bank changed on 5 and 35. The separate grade correction `1a9e902` clears 222 and changes the accepted bid on 34.
- A planted tree at (216, -664) on 10000000000000016 projected across the stern line but ended over six metres below it. In `919b173` four inclined lines through the full moving crowns decide the cut. On 0 through 19 the revised check removed one extra tree on each of 2, 6, 16 and 17. The reported seed and all twenty ordinary surveys passed. In a private export of `eefd985` with these same changes, contracts, independent runtime assemblies, ingredients, portable tests, occupations and a four-seat overnight room replay passed. There were 135,260 accepted commands, eight distinct awards and no repeat payments. A separate listener shutdown race now passes 800 interrupted accepts at `185b57e`.
- Fitted beds added 70 mm to the old floor height. The dressed observer at `1f276f3` recognises that support. On the restored checks all 170 fitted and 78 earlier sleepers reclined, plus 33 after their day. The original occupied mill on archive 10 retains an earlier grade intrusion. Keep that chart. Current grade clears the boards.
- The well at `dd5886c` removes the 238 observed incursions. Every one of the 670 collected loads on 0 through 39 arrived. In matched earlier villages, queues cut deliveries from 496 to 443 and meals from 509 to 498. Misses rose from 15 to 66. Keep the delay in the record. Over twenty days each on three villages all 1,506 draws arrived, 860 resident nights reached bed and 233 visits were missed. Test the actual hand contact on the next player.
- Field review still finds open ground above and below boots. It also caught a dropped apple inside the puzzle cask on 0 and the returning Tideglass crossing the bridge end post on 4. Check both on the original chart and a fresh one. Keep the first walking review and all six layer decisions open.

### Picking land, life and an actual surface

The [M5 inspector film with live stereo](https://github.com/crvouga-organization/labyrinth/blob/aa5fb61b52df6e91c78fb05976b45c837c781312/survey.mp4?raw=true) and [click coordinates](https://raw.githubusercontent.com/crvouga-organization/labyrinth/aa5fb61b52df6e91c78fb05976b45c837c781312/clicks.json) show the paired Web player and server at `e49b3ee`, island 7. On the home deck, Shift+I followed by a click on each of the eight pages gives local readings with protected regions aggregated. After stowing, the same sequence exposes the individual sites. Follow cell 61951 to 62304, then compare [gallery masonry](https://raw.githubusercontent.com/crvouga-organization/labyrinth/aa5fb61b52df6e91c78fb05976b45c837c781312/gallery.jpg), [failure](https://raw.githubusercontent.com/crvouga-organization/labyrinth/aa5fb61b52df6e91c78fb05976b45c837c781312/fracture.jpg) and [the working ship](https://raw.githubusercontent.com/crvouga-organization/labyrinth/aa5fb61b52df6e91c78fb05976b45c837c781312/home.jpg). The observer in `bfb0787` takes real clicks from the legend and records the panel response. The human review must still check the meaning. Reading the next film image asynchronously avoids a second synchronous browser capture and avoids the 341 × 192 crops seen in the first trial.

On AC power, MacBook Air M5, 24 GB, macOS 27.3, headless Chrome 159 WebGL via ANGLE Metal, same quality as the earlier trip. Frame times are draw-bearing browser intervals. The heap column gives JavaScript heap only. The developer tools GPU intervals overlap. They cannot be added to the main thread or treated as isolated draws.

| Study | Load / warm-up in seconds | FPS across measured intervals | Median / p95 / p99 / peak in ms | Intervals over 16.67 ms / missed refreshes / worst five seconds | Median / p95 draws | Heap MB |
|---|---|---|---|---|---|---|
| Inspector, one seat, 1280 × 720, recorded | 14.69 / 7.00 | 60.002 across 3,683 | 16.52 / 21.95 / 23.44 / 24.86 | 1,704 / 0 / 299 frames | 262 / 272 | 11.0 to 13.4 |
| Through stow and inspection, one seat, 1280 × 720, earlier recorder | 13.92 / 6.40 | 59.983 across 78,935 | 16.29 / 21.41 / 23.05 / 407.17 | 34,851 / 26 / 276 frames | 162 / 266 | 10.8 to 52.2 |
| Full voyage, four seats, 2560 × 1664, detailed counters | 17.87 / 36.78 | 59.999 across 40,882 | 16.03 / 21.36 / 23.02 / 60.18 | 17,966 / 2 / 297 frames | 162 / 261 | 12.2 to 25.2 |

The short recording has 2,947,712 stereo pairs at 48 kHz with no gaps. In the longer recording, 360 ms of missing sound overlap the 407 ms interval near dusk. The four-seat run stowed at tick 21433. Median / p95 / p99 main-thread time was 4.38 / 5.67 / 6.17 ms, with GPU intervals of 19.27 / 24.75 / 26.53 ms. This pair predates the horizon and water fixes. Repeat both before deciding the effect of the changes. The separate two-browser checks passed publication, shared travel, a returning captain and both clients recovering after a server loss. Startup acknowledgements under contention took as long as 26.88 seconds.

### What supports the load

- A dropped apple cannot occupy the puzzle weight or the swept stone of an unsecured shutter. Resetting the weight checks the fruit too. Securing the shutter restores the usable floor. In five paired trials the unsecured sweep refused a drop 11.5 mm inside, accepted one 10.4 mm clear and allowed both centre approaches once latched.
- At the old cave on 32 the returning glass reached 5.224 m below the uncut bank, 701 mm above the dry passage. The solver accepted it and the recovery rule sent it back 169 m. In `e3109fa` recovery measures against the cut supporting bed. Trials at 1.49 m and 1.51 m below that bed distinguish a supported return from loss. The two interrupted journeys on 5 and 32 both exited and paid once. Grip and release use the pre-motion body elevation at `84cf90c`. The 48 kHz direct mixer on 32 moved the cask onset from sample 626 to 284 and the glass onset from 618 to 258. Eighteen step tapes matched.
- Keep the apple's support when a roof or lodged stem gives two answers at the same horizontal position. In `0d37dcf` only those ambiguous placements need the new VYP4 record. Earlier layouts remain readable. Replaying 5 and 32 preserves upper and lower drops without reaching through stone. The first fitted mill control on 11 still shows a 96.75 mm height discrepancy over the planks. It stays in the next review.
- The marked difference on 85 during handoff was a moving carrier advancing one float step on the observed tick. Compare the handoff against an independent continuation from the previous pose with the same carrier. Keep exact equality. Both runs of the 28,601 steps matched after `aed13f2`.
- When armed, a helper aiming at the pouncing hunter can defend a fallen sailor before helping. Resolve aid against actual contact after movement. An interruption keeps the original countdown. With `de20a8b` the old island 0 replay stunned the hunter at 20518, revived the captain at 20522 and allowed a 2.667 m escape. All 15 paired contact logs matched. Check the prompt at stun expiry as well.
- The older refuge on 5 overlapped the centre of the freight road. Preserve that chart and fit the visitor stance away from traffic. On the corrected return the nearest of 137 tested poses left 46.91 mm between Orro and the glass. New roads reserve space for the earlier inhabitants.
- In the lodged timber comparison, all 119 measured falls kept their parents, 121 previously dry channel occurrences kept their natural depth and flow, and 36 pages without a fall stayed byte-identical. The route on 11 leaves the log off the main road. A 34,718-step journey covered the log both ways with the glass and a midspan reload. Include the standalone budget compiler whenever changing these shared contracts.

### The trip across shallow water

**Browser evidence on the M5 Air.** Zeta used player and authority `955b107`, before the new water optics, ground subdivision and wildlife timing. The Mac17,3 had 24 GB, AC power, macOS 27.3 and Chrome 159.0.8154.113 with Metal. The launcher's first island was 7. Both trips reached the ship. The review camera ran in the actual Web player. The [draft review](https://github.com/crvouga-organization/labyrinth/pull/29) has the deck comparison and a forest flight with sound.

| Browser run | Four seats, 2560 × 1664 | Solo recording, 1280 × 720 |
| --- | ---: | ---: |
| Warm-up / load in seconds | 32.932 / 16.691 | 6.533 / 19.610 |
| Generate / publish in seconds | 4.557 / 0.211 | 7.262 / 0.205 |
| Sample in seconds | 674.538 | 973.38 |
| Intervals / mean FPS | 40,474 / 60.003 | 58,405 / 60.002 |
| Median / p95 / p99 in ms | 15.975 / 21.375 / 22.925 | 16.25 / 21.22 / 22.92 |
| Maximum in ms | 24.885 | 25.01 |
| Intervals over 16.67 ms | 17,801 | 25,984 |
| Missed refreshes / stalls | 0 / 0 | 0 / 0 |
| Fewest frames over five seconds | 299 | 299 |
| JS heap start / finish in MB | 12.16 / 22.00 | 10.79 / 19.21 |

All four received their reward at tick 21,133. Four-seat CPU work took 4.365 / 5.655 / 6.175 ms and overlapping GPU readings 19.145 / 24.689 / 26.315 ms at the same percentiles. Do not add the two. The largest frame submitted 1,822,240 triangles. The solo film runs 973.45 s at 25 encoded frames per second. It includes the game mixer at 48 kHz stereo, with no unscheduled gaps. The test silenced the device output while recording. Check the player's ear and the changes after this cut again. Epsilon's earlier four-seat trip still counts as a missed target with one 60.18 ms stall and two missed refreshes.

The old Web player could flush the water family tag to zero in a float branch. In all four Zeta district variants, the generated shader keeps the tag as an integer. Over the same 6,536 deck pixels the observed mean absolute RGB error against the intended offline shader was 8.05 levels out of 255. Forcing the lost tag gave 52.97. The separate [tidal light study](docs/epochs/tidal-light.md) at `4494e3c` preserves the geometry. Measure its actual precision and cost in the next player.

**Choose support before testing reach.** The apple can sit on the surface walked by the crew, or beneath it when there is space. The saved level distinguishes overlapping layers. An eye ray aimed at an adult's chest passed over low decking on 3, 6 and 9. Aim at the fruit. Allow a low reaching hand within the original set-down distance plus the fruit radius when that route is clear. On 3, 1.3096 m succeeded and 1.3104 m failed. On the older 11, 360 of 704 fruit vertices were below the mill boards. After `58a3599` and `0d63c61`, none were below the boards or mat. All 26 first-room trials and 15 centre approaches across 14 old spans permitted placement and pickup. The 28 earlier cave tapes on 5 and 32 replayed unchanged.

- Eight measured walks from the old roads drove the [terrain change](docs/epochs/land.md) in `bc8f419`. On 8 the largest gap at one ridge fell from 1.067 m to 36 mm. Across 32 fresh cases, 3,131,976 dry probes showed a maximum rise of 97 mm and drop of 134 mm. The largest drop was under a timber seat. On 14 the fitted bed grew from 438,269 to 574,145 triangles. At tick 12,600 the minnow's skin broke the offline water by 1.65 mm at eight vertices. Earlier it broke by up to 68.65 mm at 246. Check the cost of both surfaces and keep the smaller error visible.
- The [bridge rails](docs/epochs/bridge-rails.md) cost ten altered freight roads in the 31-island comparison. On 34 an earlier landing added 2,638 ticks to the round trip. All 75 paired voyages and 2,223 reloads completed in the portable solver. All five trapped loads on the old 4 withdrew and banked. A separate full-height well check cleared the eaves on 8 and 93. On 34 a neighbouring tree still obstructed the turn on a fallen trunk. Keep the bearing on the log, then turn where the bank allows it. In `7217d81` 20 of 24 approaches succeeded. The other four goats were too wide for the occupied toe. All 24 passed with the blocking tree removed, none with the trunk removed.
- Compare the same willing worker's journey with an empty hand and 16 kg. The old test repeatedly moved a lure during the day. With new traffic an inn customer quite properly took it first. `7200e02` forks from the undisturbed village at an actual homeward opportunity. This is a change to the test. The observed laden speed fell from 1.25 to 0.88 m/s and the first measured step lengthened from 26 to 37 ticks.
- In the 29 paired rescue and defence runs on 0, including reversed seats, the next offered use agreed with the action at the stun boundary. Repeated aid during an active strike yielded neither a false rescue nor a fresh countdown. Separately the ancient inspector now labels its three-metre elevation bands, and selecting an animal follows the installed trails. Band 9 on 7 had been displayed as 3.5%. A band alone establishes no second walkable floor.
- On the shared disk the Worker reset, relay and returning-guest cases exceeded their test limits during the `7200e02` run. With a private temporary directory in memory, both `7200e02` and `7217d81` passed 18/18 in 7.52 and 7.58 s with unchanged timeouts. Keep the original failures. This setup measures functionality under reduced disk contention.

The independent review still finds two failed approaches on 71 and 141. The late turn on 2 and 8, the repeated treasure court, the spear passing through the coffer and the gate leaf above its guides need a fresh walk. On the old 11 test the fallen trunk shoulder still swallowed a released load. The next field check must include a withdrawal from below and a restart mid-lift. No layer has received final visual approval.

### From the last bend to open water

I kept the first playable district and continued the reviews in layer order. Maps, fixtures and a successful voyage are separate from a visual sign-off. The new builds change fresh islands. An issued room still uses its saved bytes.

- At `6a09274` the runoff at the last wet node controls how far the bed cuts through the tidal bar. In a paired survey of 37 starts, 149 of 403 flowing outlets formerly had a flat or rising bed across the last step, and 243 had less than 5 cm of depth. Both counts reached zero. The change lowered 388 seabed samples and wetted six more. At identical geographic viewing rays on 2, 9, 12 and 18, rendered depths rose from 16, 26, 13 and 37 mm to 416, 483, 385 and 375 mm. Holding geometry fixed and changing only the water material left depths unchanged.
- The price is a different downstream history. Scale stayed fixed in all 37 pairs. Landings moved on 4, 17, 20 and 34. On 20 a formerly rejected earlier site met the road test, moving the landing about 491 m. The road also changed on 33. Total rejections stayed at 850, with 12 logs changed. Plot counts went from 580 to 579, standing trees from 54,464 to 54,518, animal homes from 18,311 to 18,297. On 17 a 1.53 m swim became a 0.82 m wade. The 24 archived room checks now include four dry rooms, eleven wades and nine swims.
- `28bb239` isolates the normal on a narrow return at a bank edge. At the flight 1 witness on 7, the alignment with the broad face improved from 0.693 to 0.99948. Across 27 islands the ordered geometry, material and waterline checks matched. The colour check also matched when rock darkening was isolated. Active darkening follows the new normals. Rebuilding the local estuary and shading measurements from their reproduction scripts matched the stored results. See [matched views](https://github.com/crvouga-organization/labyrinth/tree/63aa35b4009eddfb1f16311006eb4e6d9e66e467) for the offline comparisons.
- The earlier terrain refinement grew the full district by 9.45% in a separate fixed-camera experiment. Of 34,117 fitted fish poses, partial skin exposure fell from 84 to 59. One new 0.75 mm crossing on 17 was invisible from three tested eyes. An opaque water surface still limits the view under water. Hold the graphics decision for the new Web run.

### What can occupy the same space

- On 23 preserved flora charts, `e2423ba` kept all 590,795 previously observed ground groups, added 1,181 and removed 13,053 measured crossings of bark longer than 3 mm. A separate 24-chart comparison found 895 of 895 reached blossoms, with median district triangles up 12.3% and median plant bytes up from 41,978,297 to 50,155,477. These costs and the terrain comparison use different baselines. The late check at 17/49640 had confused one former flower with a permanent site. On that issued chart the visitor still feeds there. Fresh 17 has moss there and an actual routed flower at 61603. `ce399fb` checks every routed flower beside paving.
- I kept the failed maximum unsigned seed in the checks. A flowering herb leaned back across the end board of span 228. `d08dd86` fits both parts of the stem and records the dressed tops of aprons and linings. The integrated maximum seed and 17 passed the archive, coast, masonry, meadow and guardian checks. Signs of occupation such as nest cups still need their own bearing on those stones.
- `306580a` uses the full load footprint at the shoulder of a fallen tree. On 11 the five repeated attempts that used to lift and immediately drop the glass now give one stable grip. On the far approach, one step forward restores the offer. The tapered barrel can still look 51–66 mm clear when its flat portable collider bears at the extreme edge. Compare the bevel in Unity. At `2935423` the guardian encounters cleared 4,409 crew and 2,213 glass poses and all 42 tested saved withdrawals. Earlier inputs for 5 diverge after both visits, at a bridge on the revised route.
- The independent walk found live bodies passing through one another. On 16 a goat crossed a stationary sailor's axis after a call. A fisher on 15587664135290971499 stopped to greet the sailor and filled the eye. A second working fisher on 11172679425889040982 crossed the carried load. Keep the waiting and sidestep controls as well as the collisions. Animal route clearance and household access alone missed these cases.
- I kept a shallow screen in the private water court trial. A 140 mm throat still blocks passage. On 7 the first version showed the lip without water. A graded approach for drawing water at the rear put 1,455 water pixels in the same 960 × 600 near view. The player can still reach through the gap to take an apple placed from inside. Require clearance for the fruit on return and retain a clear pickup from the same distance. This trial stays separate until the actual walk and lift checks pass.

### Cumulative checks and holds

- `./lab verify --portable --sweep` passed at `6a09274`, including 38 pinned and 34 fresh village days and the two-island voyages. The 58 standard approaches pass. The additional views on 71 and 141 still fail. Keep the late turns on 2 and 8, weak shortcut saving on 93 and identical dry treasure courts in the next walk.
- On `28bb239` two cold bakes matched across 38 islands, 178,622,080 expanded bytes and 29,765,827 compressed bytes. Receipt `0e718465d4706fe63a151ae0ffd7630f656a9bea9acb0c56cef2435bc2e37e3e`. The first portable run was terminated with exit 143. The retry passed, along with four clients, the room replay, the 85 handoff and the overnight 11 voyage. On `ce399fb` contracts, independent libraries, ingredients, 0–19 meadows, portable and the two- and four-seat overnight runs on 7 passed. Both runs replayed 34,466 steps.
- Pricing a level door site before taking costly samples at `cb370f0` preserved 715,032,568 bytes and 3,512 ordered rejections on the earlier comparison geography. Over 82 Release observations wall time fell from 249.056 to 233.340 s, but p95 rose from 6.855 to 7.284 s and cold 20 took 8.919 s. Worst candidate 9.797 s. A separate ten-way diagnostic took 21.398 s. Repeat the 20 s budget on the final terrain and the real authority.
- The next browser pair after Zeta failed in Web startup after the server build. Keep the failure and rebuild both sides. Zeta’s seven M5 reports agree on the chart digest. A portable regeneration of 955b107 has the same length and a different digest. Keep poses from these two sources labelled separately until the discrepancy is understood. Browser performance of the accumulated changes remains open.
- Temporary survey files under the ignored local work folders have been compressed for space. The local chart manifest records the original checksums. Use `.local/reopen-archived-charts` with the relative chart path to restore a study. The installed catalogue, room saves and issued charts are untouched.

### What gives the court away

The first glimpse should make a person curious enough to move. Keep it attached to a real place that the player can visit. At the lock the near screen is only 320 mm thick, the aperture 140 mm wide. The shoulder opens to the side, letting the player lean without fitting through. Fruit is 180 mm across. The authority now checks its return path as well as its placement. The portable contact provider follows the same round cross-section as the engine. In the 702-position check the latter restored 35 legal reaches. The low plank, near-edge refusal, both sides of the slit and the open doorway are separate controls.

- The new water court at `7be56a1d` fits a collector, channel, cistern and roofed store to the earlier bank. The entrance, pawl and coffer remain physical. The pressure plate can use a 44 kg grazer or 58 kg barrel. Both worked on 7 and 8 after a reload. Walking across a pan yourself can also open the gate briefly. Wait for it to settle before recording a closed view. The paired study retains the surprise opening.
- In 24 portable legs with 360 restores the ordinary approach, wades, closed coffer detour and return to the latch worked. On 9 the earlier turn climbed 261.56 mm in one stride. Revisiting that exact position after reload, it now rises 54.90 mm. The higher bank beside the rim needs a second check all the way to the outer walls. In the wider set the second landfall on 68 → 69 failed the route survey with a possible bypass. Only 226 mm of a long run stood above the new fill near (17, 3), under the survey's 310 mm body radius. The wall had been built tall. Weathering then wore it to a bearing course set by the ground under its own centreline, so the court's 4.7 m of fill against one face never counted. The bearing course now also clears made ground within reach of a run, but only inside the court's graded footprint. On the 28 charts compared, 19 of 7,095 runs changed. 68 → 69 passes, with the wall on 69 now 2.93 m higher. Chart 7 is byte-identical and its 7 → 8 recording matches. On 8 → 9 the action and eye traces match, and only the chart and last checkpoint digests differ because one wall on 9 is 1.84 m higher.
- On 7 the fitted screen and top stones restored an 18 cm sidestep view which the original long returns blocked. The three recorded 960 × 600 eyes show 220, 1,241 and 824 water pixels. On 0, 10, 12 and 14, water is invisible from three metres and from straight on at 1.12 m. Moving 18 cm towards the pier exposes 1,055, 211, 790 and 906 pixels. On 3 a step the other way helps. Retain these weak opportunities. On all 20, the basin is visible somewhere in the first 2.5 m inside. The lip is too bright in the sun and the shallow channel sometimes narrows to a thread.
- A head-on wall test can miss the source of a glint. A sloping, 25 mm paving edge on 6 rose 464 mm along its length. The old material selector mistook it for a window. Measuring both uprights fixed that class of mistake. Stone on the 20 new islands peaked at 201,340 fixed triangles and 20,674,960 packed bytes on 10 before fitting the new hoist. The two sockets now carry an actual paired transfer on layered islands. Issued deep arches leave no room there. They keep their existing catches and sound. Recheck both with the gate and mix at `9cb213f3`.
- Do not force the port or use the camera to pick an entrance. Two private freight trials charged more for unbuilt ground than for surviving old roads. Both restored the two missing views on 153 starts, but moved 14 and 16 landings, added about two kilometres of travel summed over the sample and sometimes left a single useful station. On 20 a different accepted scale added more than 340 m. Measure the starting shore, the worn stone actually reused, grades, late turns and unseen cases before choosing a rule.

### Feet on soil, hands on timber

- Meadow and wildlife used the same fitted stones to support regrowth, nest cups and their visitors. The fixed 23-chart study recovered all 251,445 upper faces. No tested meadow or wildlife triangle intersected them with the final grove and den fixes. On 14 the wood across the causeway was a waterbird nest. On 5 and 8 two herbs now occupy measured low seams with soil beneath. Requiring less than 1 mm of contact fill moves both to open soil, preserving the flower groups.
- The resting deer on 8 was turning on a planted foot. Maximum movement of that foot fell from 640.4 to 1.8 mm. All 1,676 drinking jaw observations matched while the feet followed the bank. Three of 1,635 standing animals still miss by more than 50 mm. Nearby animals retain their eyes and moving ankles through a turn. On the matched road pass the revised distant rigs reduced 50.17 million submitted vertices to 36.40 million. The measurements are offline. They do not establish frame cost in the browser.
- Fitting shop openings and joinery cleared 635 of the 1,035 affected resident passes in a five-minute watch across 30 charts. No new pass hit a rigid fitting. Some individual ticks worsened and leaves brushed 56 additional passes. On 17 the forester was 67 mm through the wall already. Keep the whole turn and the gaze control. A moving herd, a working resident, a drawn spear and a loose load still require separate contact checks.
- On 10676857522069750732 and three other starts a loose Tideglass stayed at the old berth while the portable launch moved. The same save then stopped on the returning bow with a 1.025 m unsupported step. On deck, apply the smaller friction coefficient of the deck and cargo to the normal impulse each step. A drop at speed can slip. A stationary load can share the crossing. This change is confined to the two portable solvers. Test the actual engine separately. The old code failed on the first tick of the new loose-load check. Both crossings now retain the load, including mid-crossing reloads, without granting a trophy or credit. The player must still carry it into the cradle.
- Keep the already floating save. The sailor can swim after a loose load, lift it in the water and return on either side of the pier. Stopping the approaching launch in a private trial allowed those recoveries. The old bow overlap can still fail on the first loaded step or when turning away after a lift. Do not turn that water into a deck or silently move the load to shore.

### Checking the issued chart

At `955b107` the browser's authority and the portable program returned 18,988,957 bytes each for 7 but different hashes. Replaying the exact authority survey isolated one rejection address and its checksums. A coordinate at −594.5849609375 printed as −594.59 on one runtime and −594.58 on the other. Round signed coordinates to hundredths in double precision before formatting, including the negative-zero case. The portable comparison preserved 579,840,691 bytes across 30 pairs. The real browser capture now keeps the authority's survey privately alongside the timing report, after the measured run. Compare the next pair on the Air. A player never regenerates the owner's survey on join.

On a clean `7be56a1d` archive with the portable friction change, contracts, the separate Crew build, C# 9 assemblies, ingredients, voyage, portable, four-seat 7, solo 7 and solo 11 passed. The 7 → 8 room replay matched 138,420 admitted commands and the solo replay matched 34,605 steps. The 11 → 12 replay matched 32,638 steps. The matched browser build and a fresh pair of content bakes are separate checks. All six visual decisions remain open.

### Provider handoff

On 2026-12-20 the child agents' provider ran out of quota mid-run. I chose to resume the seven workstreams with unlanded work and not the two that had already landed or were diagnostic only. Heavy checks run serially because memory and disk were tight (about 38 GB RAM and 100 GB disk free with 66 GB under the labyrinth review folder). Each landed patch will cite its receipt here.

### Open decision: hunter reach against the drawn body

The authority holds the hunter as a 0.38 m disc beside a 0.31 m sailor, so contact begins 0.69 m between centres. The drawn muzzle reaches 1.019 m ahead of its position, so it is already 0.33 m past the sailor's centre at contact. In the 28 recorded bouts at `de20a8b` the hunter mesh sits inside the wearer's chest, pelvis or head in 352 of 5,456 frames within 3.5 m. The spear guard (`docs/epochs/spear-guard.md`) cut palm and gear crossings from 296 and 592 frames to 213 and 234. Two oriented-solid variants made the recording worse and were rejected. Removing the rest means choosing the hunter's reach, pounce range (`WithinPounce` below 1.05 m in `Survival.cs`) and collider together in both engines. That moves every night encounter and needs a Unity Physics run, so it waits for one.

### Open: herds jam when a sailor stands in the lane for a day

After the right-of-way change in `WildTraffic.cs` and `WildResponse.cs` a 3,500-tick stand recovers with 0 overlaps and 0 goats left delayed. A 34,100-tick stand, with the sailor stationary for a whole day, still ends with six goats stopped at the beds and never recovering. Two follow-up rules (a follower chain-back and a self-sustaining retreat ring) were tried and reverted. The herd checks live in a private harness, not in the repo. `DenDepth` is not in HEAD, so the snake head delta limits stay unmeasured. Authority creation now pays about 140 ms and 4.2 MB once for the route fit.

### Terrain fold slivers

`GroundFit.cs` now records each face's accepted edges and refuses a corner that sits close to one when the surface drifts from its chord by more than four times the run. Island 7 drops from 87 folded slivers to 1 and its triangles fall by 1,024. Across seeds 0–19 slivers fall from 1,400 to 26 and cracks from 6,881 to 1,532. Chart bytes and the pinned catalogue are unchanged. Kept failures: about 25 residual slivers come from `BankSites.Split` and landing cuts, seed 45 max height error rose from 126.3 to 175.8 mm, seed 0 has more probes over 92 mm near a needle ramp, and the 4:1 limit comes from a sweep, not a derivation. `./lab content NEW_DIRECTORY --rebuild` was not run.

### Court bypass on 69 and the water clue that stays weak

Weathering in `RuinMasonry.cs` now clears the bearing course above made ground within the sailor's 0.31 m body reach, inside the court's graded footprint only. Island 69's wall at (18, 0) rises 2.93 m, the 68→69 journey passes and chart 7 stays byte-identical. Across 28 charts 19 of 7,095 runs changed. The 8→9 JSON differs only in chart digests because one wall on 9 rose 1.84 m. I did not bump the chart recipe, so charts of newly created seeds differ on 14 of 28 compared while pinned bundled charts are unchanged. Whoever owns saves should decide on a bump.

Still open: on islands 0, 10, 12 and 14 water is invisible straight on at 1.12 m and 3 m and appears only after leaning 18 cm toward the pier. A sight term in the tank-candidate cost did not match the real probe and was reverted. Wetted channel width is 0.84 to 1.60 m and tracks film depth (2 to 6 cm). The lip brightness factor 1.13 in `AncientFloors.cs` is unchanged. Fails identically on HEAD: `world --epochs` seed 52 (no round trip at stem -279.63,-23.73) and `journey --seed 44` (island 45 no approach near (0.00, -4.60)). Island 16 fails the new fill check on HEAD and is fixed by this patch.

## The rehearsal that lost its captain

The publish run failed at a quarter turn. The room closed the socket. The
Web player had sent no command for longer than the server's 12 s, and on
a slower run it spent most of the 60 s first-command allowance assembling
the island at 5 ms of each frame. Assembly now takes half of each frame
and both ends wait 20 s.

Offscreen on Linux with eight threads of a Ryzen 9 9955HX and SwiftShader,
the build before the overhaul (`eeef949`) seated in 13 to 27 s and passed
with its longest silence at 11.0 s. `cdb24ea` took 30 s to assemble and
fell silent for 12.1 s. On four threads it never reached its first command.

On the M5 Air (Chrome 159, ANGLE Metal, seed 7, one captain, deck and
crossing) both builds held 60 FPS. At 2560 × 1440 the median GPU timer rose
from 17.7 to 20.5 ms and draw calls from 162 to 268. Creation to seat rose
from 8.5 to 10.9 s (assembly fix included). At 1280 × 720 the worst load
stall rose from 148 ms to 2.4 s on `cdb24ea`. The frame and load costs
remain. Four players, the ruins and the full voyage were not measured.

### Survey failures after the overhaul

Run 50695474844 at `d8060933` failed voyages 2, 3, 13, 23 and 31, the room voyage on 17895034512780741868 and the well on 16662648413935325156.

- Voyages 2 and 3 stopped at island 3's counter. A bristle boar is bedded 1.04 m from `Port.Counter`. Voyage 23 stopped among hares and a goat on island 24. The overhaul made wild walkers solid and the portable sailor did not look for them. The sailor now plans a fresh walk round an animal close ahead. A blocked walk with no animal by it still fails. World, wildlife and authority rules are unchanged.
- Voyage 13 lost its load on island 14. Turning while walking swung the coffer into the cask at (−359.47, −136.08) and the arm stretched to 2.1 m. A loaded sailor now turns on the spot before setting off behind.
- Voyage 31 and the room voyage stopped on the same loaded walk back along the pier at the port, on islands 32 and 17895034512780741868. Both pass with the turn.
- The well on the installed 16662648413935325156 saw no wait because the one carrier near it stopped to greet a neighbour past the three seconds the visitor stood there. The visitor now stays until a carrier has waited, at most ten seconds, under the same assertions.

Open: wild beds are fitted without reserving the ground people trade on, so the boar still sleeps beside island 3's counter. Reserving it changes where animals live on every island and belongs to whoever owns wildlife.

The runner's Ubuntu 24.04 and a newer host differ: voyage 31 fails on one and passes on the other. Reproduce a survey failure in `mcr.microsoft.com/dotnet/runtime:10.0-noble` before calling it fixed.

### Nightly failures from 27 to 30 December

Expedition failed every night after PRs 57 and 58 merged, always in the same three jobs (last run 52777795986 at `70d096cb`). All three reproduce in `mcr.microsoft.com/dotnet/runtime:10.0-noble`. The first two pass on the newer development host.

- **Well on island 1.** A real standoff. From T7434 two people leaving the inn and a miller with a bucket stood shoulder to shoulder until dawn, and carriers queued behind them. The way out lay between two of the eight headings the street search tries. After four seconds of contact with every one of those closed, `PedestrianSearch.StepBetween` takes the roomiest finer heading and plans again.
- **Voyage 0 on island 1.** Validation walk only. The loaded sailor settled on road point (109.00, −549.95) just inside the 1.30 m rail margin, so a detour had no legal start. The first leg now uses the rails' existing `leaving` rule.
- **Chest seam on 6745047826038638357.** Probe only. A 5.29 grade rises 2.58 mm across the 0.49 mm the probe straddled. It now extrapolates to zero width, which cancels slope and keeps a real break.

### Browser voyage budget

Run 50801694896 passed every step through the captain's rejoin and hit the 390 s total during the server restart. Hosted software rendering seats a player in 36 to 45 s, against 8 to 17 s before the overhaul. The total is now 600 s. Island loading cost is still open.

### Follow-up handoff after the provider limit (2026-12-26)

The old Codex threads resumed after their limit reset. The user asked for a wrap-up, so each thread handed over what it had verified. Only the cave recovery check landed (`d1da708e`, test-only: it reads the decoded fruit-bed flag, not the outer snapshot byte).

Open, with evidence under `~/.local/share/labyrinth/review/overhaul/`:

- **Day-long herd jam.** On `8e4db2d0` a sailor standing a day in a goat lane still leaves six goats stopped at the beds. Candidate m03 cleared the two named stands, kept main's `cb51c315…` checkpoint and allocated 0 B over 33,980 steps, but six of ten other departures jammed. Candidate m05 regressed the short stand. Receipt `wild-encounters/zero-delta.md`. The main recover hash is `cb51c315…`, not `75377d8b…`: the traces diverge at T6941 because main carries the version 2 push record.
- **Street chord patch, held.** `street-passage/continuation/street-passage.patch` restores about 610 mm at T14083 and T14114 on chart 11172679425889040981, but contracts, assemblies, ingredients, portable, the seed 7 overnight run, save-byte comparison and the 17 and 18 traffic controls were not run on the final candidate. Main already improved the closest approach from 190.64 to 306.89 mm and the 17→18 waits from 775 and 1,192 to 69 and 228 ticks. Waits rose on 7→8 first leg (37 to 131) and 18→19 first leg (18 to 134).
- **Boar on the validation walk.** On island 3 Port at T1787 a resting boar alone clips the sailor's velocity in `WildEncounters.SlidePast` at the 85 mm pad. Twelve rightward ticks from a reload clear it and both voyages bank. Its Rest action cannot yield and it contributes 0 pixels in the stuck gaze. The driver fix (side-step like a player, test driver only) was dropped at wrap-up.
- **Spear guard on wildlife.** Landed guard `11355446` leaves 293 gear or skin crossings in 5,204 dry-footing stances on the M5 7/8 chart. The hunter's 0.38 m authority disc against a muzzle 1.019 m ahead is unchanged and still needs a Unity Physics run and a balance decision.
- **Meadow check on main.** Island 3 pocket 50992 fails at `tools/checks/World/Meadow.cs:473` on `8e4db2d0`: the current survey puts a Hart fern with zero nectar there while the archived chart still has wood sorrel. The ground-fold fix `dc486f05` did not cause it (four earlier controls match). The introducing commit between `41e6e632` and `8e4db2d0` is unresolved. See `meadow/reproduction/lineage-8e4db2d0/README.md`.
- **Independent retake on `41e6e632` (islands 0–19).** The paired wheel is in frame at 8 m on 20 of 20 but only 9 at 4 m and none at 2 m. The unaided 72 kg walk on 7 still loses the iron two ticks in. Stored water is visible on 20 of 20 inside the door and 0 of 20 at 6 m or at the lid. Island 16 T6405 hides its remote wheel.
- **Unseen start 17006615830714479641.** A grip loss at T14356 on the old export did not reproduce on `8e4db2d0`: 35,240 replay steps matched and both bankings passed at ticks 17218 and 17657.
- **Not run at any point in this handoff:** Unity Edit/Play Mode, `./lab verify --portable --sweep`, `./lab content --rebuild`, and M5 frame times.

### Spear guard against wildlife, candidate B (not landed)

The spear thread stopped with a zero-delta receipt (`spear-guard/wild/main/ZERO-DELTA.md`). On the exact M5 chart at `8e4db2d0` a private candidate B cut indexed gear and hand crossings in dry, separated stances from 191 to 0 of 4,708, from 1,356 to 0 of 76,680 at wider distance, and from 4,341 to 0 of 213,536 at wide angle (moving animals: 2,149 to 0 of 149,844). These are sampled instants, not a continuous approach. B kept 164 crossings among 3,568 forced body overlaps and 29 off-dry wide-angle cases. A delayed-deer check passed with zero bytes over 256 warmed queries. The required main suites and continuous approaches did not finish, so nothing landed. Goats are excluded at `SceneAssets.cs:89`. Their owner needs a camera-independent contact query through `AnimalField` using `AnimalsWild.cs:66–95` after passage, supports, See and Settle, with `AnimalMotion.Pose/Four` plus Stand and the world transform from `AnimalsSheet.cs:114–115`, before any view-budget selection.

### Correction on the court bearing fix

An independent isolation of `569d0c8b` on its parent shows exactly one wall changed on 68→69: wall 104 at (18, 0), from 29.90 to 32.83 m against a highest half-metre fill sample of 29.674 m at (17, 3). The old top left −84.03 mm after the 0.31 m proof allowance and the new top leaves +2.846 m. The old chart still fails `Passages.Survey` while `World.Proof.Verify` passes both, so this is a confirmed proof miss and not a demonstrated player bypass. Pair 7 is unchanged. Island 9 has three top changes, not one: run 85 +1.84 m, run 106 +0.06 m and run 107 +0.04 m. Evidence: `critic-works/retake-41e6e632/formal/`.

### Resting animals block the validation waypoint (second case)

On the fresh 44→45 voyage (chart SHA `4b4a11e18eb4b6663a7a216de423d93df46a1e6472acdf0ee36d5b0e612142e7`) a sale succeeds at T911. At T1239 the waypoint (371, −253) sits 88.9 and 157.0 mm inside two Rest hare bodies (range 191, slots 10 and 12). `WildEncounters.SlidePast` clips (1.259, 3.797) m/s to (−0.00043, 0.00023). No wait or sidestep reaches that point in 26 forks. Retargeting the next ordinary waypoint (373, −251) works in 48 ticks, and 22 of 37 legal detours work. The shortest detour reaches the same checkpoint in 41 ticks and 44 banks at T16469 with both seats paid. Island 45 then reproduces the partner stop at T2206, still under review. The island 3 boar is clearly visible at 6.85 m (T1440) and fills 39,121 pixels by 1.85 m (T1500), so this is a contact-response problem at the sailor's feet, not an unseen approach. Islands 71 and 141 still have zero confirmed approach views on 161 and 116 stations. Evidence: `critic-works/retake-41e6e632/{unaltered/44,current/44/stops/44/1239,byway/44/alternatives/44/1239}`. Both stops are recoverable by a player who walks around the animal. The open question is whether resting wildlife should yield or a waypoint should be rejected inside a body at compile time.

### Waterworks verification at `7060874f`

The mechanisms thread checked the branch head: contracts, assemblies, ingredients, presentation, voyage and the 39,426-step overnight replay passed. Offline captures with the game mix show visible plate-iron movement with both the grazer and the cask. A passing foot gives only one frame of detectable iron movement. The distant shortcut's local bearing knocks stay audible. Occasional audio allocations remain unexplained. The newer wheel and lever artwork, Unity physics, browser playback and M5 performance were not visually reverified. Receipt and clips: `gate-motion/review21/` (`movies/original.mp4`, `fitted.mp4`, `crossing.mp4`).

### Correction: the resting-animal walk stops are already handled on current main

The independent review mounted the exact `41e6e632` pairs on an untouched archive of `abd34dad` (`Assets/Labyrinth` identical to `8e4db2d0`). Stock now banks both 44 and 45 (ticks 16725 and 15592) with no animal detour reported, and 2 and 3 (19139 and 15282) with one animal detour on 3. Issued 0→1, which stalled on 1 on the old build, banks both. Freshly surveyed 2 and 44 pairs bank too. `Walking.cs` at this head already has `AnimalAhead` and `Passages.Detour`, so the island 3 boar and 44→45 findings above describe the old validation walk and are not current blockers. On old 45 at T2206 a resting hare deflects seat 1 but neither of its next waypoints lies inside a hare.

Current approach views on fresh `abd34dad`: island 71 has 6 of 152 confirmed stations and 141 has 4 of 87. The new miss is fresh 68→69 with 0 of 95 on 69, though both voyages bank and both topology proofs pass. Keep the old 71 and 141 controls separate. Receipts: `critic-works/retake-41e6e632/head/{mounted/{2,44},issued/0,fresh/{2,44,68,70,140}}/stock.log`.

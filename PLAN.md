# Labyrinth overhaul

Branch `overhaul` targets `main`. [Notes and base](NOTES.md) explain decisions and limits. The supplied phase list cuts off before Phase 2. The lead owns the following breakdown. Use the same seed, verified pair and [capture driver](tools/browser/README.md) for comparisons.

| Phase | Work and exit check | Owner | Status |
|---|---|---|---|
| 0 | Inventory, map the browser and server, run base contracts and overnight voyage | Lead | Done |
| 0 | Record deck and crossing from a private WebGL room, preserve performance data, publish draft evidence and plan | Lead | Done |
| 1 | Specify equipment, work, spending and encounter state, preserve existing controls and ownership | Lead | Done |
| 1 | Round-trip the new state and prior saves, reject malformed checkpoints, preserve the chart | saves | Done |
| 1 | Carry confirmed state and offers to guests, check bounds, admission and deltas | session | Done |
| Gate | Integrate Phase 1 and check contracts, independent assemblies, voyage and guest recovery. Freeze interfaces before splitting gameplay. | Lead | Done |
| 2 | Talk within reach, take a waterworks job, report back, buy equipment and spend banked earnings | harbor (saves) | Done |
| 2 | Offer a choice of concealment and close combat with the hunter. Check sight, motion, obstruction, recovery and defeat. | encounter (session) | Done |
| 2 | Show offers, equipment, local dialogue, puzzle cues and confirmed consequences in the browser | player | Done |
| 2 | Integrate authority actions, durable reward and next-landfall rules. Check duplicate inputs and absent crew. | Lead | Done |
| 3 | Pair weight fittings and the mechanisms through material and wear in the ruin | harbor (saves) | Done |
| 3 | Animate the held spear using the confirmed arm, grip and recovery | player | Done |
| 3 | Show the apple and play the contact sound of a confirmed thrust | encounter (session) | Done |
| 3 | Deliver a single visible apple or one occupied slot on every guest. Carry distinct thrust contacts. | Lead | Done |
| 3 | Correct river detour estimates, replay missed walks and profile the cost | harbor (saves) | Done |
| 3 | Check short approach glimpses on the same base charts | player and Lead | Done, 2 misses retained |
| 3 | Exercise the Unity physics and projection tests | Lead | Done |
| 3 | Check the job credit cap, carrying reminders, slot changes and confirmed counter price | session and Lead | Done |
| 3 | Survey capture paths to the first court including trading boats | Lead | Done on 38 installed charts |
| 3 | Bake a verified, matching Web player and server | Lead | Done at 766b8af |
| 3 | Replay two islands, multiplayer, save and alternate choices, compare matched browser evidence including an unseen seed | Lead and independent review | Done |
| 3 | Rejoin both seats after server loss in the private Worker | Lead | Done at tick 3,300 |
| 3 | Observe the supplier undisturbed for five minutes and check recording gaps | Lead | 337 s observed, audio incomplete |
| 3 | Record failures and unmeasured targets, update PR and leave draft for review | Lead | Done |
| 4 | Restore views on both missed approaches using the same chart and fixed criteria | player | Done, 56/56 surveys and fitted mesh checks passed |
| 4 | Verify approach poses from the road, with earlier and updated players | saves and Lead | Done in both builds, 8/7 and 12/7 rays on the new walks |
| 4 | Keep stereo playing on slow frames and admit new contacts promptly | session | Done, timing tests and live mix checks passed |
| 4 | Check the final Web Audio bus and synchronize footage to the browser clock | Lead | Done, full five-minute watch and both approaches passed |
| 4 | Validate the new pair, repeat the wider checks and share gameplay footage in the draft | Lead | Done, five stereo clips, matched stills and timing data posted |
| 5 | Profile the existing WebGL game on the M5 Air at 1280 × 720 with the live mix muted at output | Lead | Solo and four-seat returns complete, 60.00 FPS and zero missed refreshes in both. Four-seat native 5K averaged 59.91, with 50 missed refreshes |
| 5 | Replace the rigid faces, clothes, hair and hands, check expressive motion and body budgets | people | Measured faces, shoulders, fitted hair, lids and lip travel through 02d7da7. Testing cloth, hats and first-person grips |
| 5 | Fit animal coats, contacts and pose upload to movement | people | 6d3706a passed layout, gait and CPU checks. Browser review pending |
| 5 | Rework forest silhouettes, roadside cover, geology and habitat detail against the surveyed land | landscape | Crown shelter and wind through 17cd610. Testing trail edges and grass against 22 seeds |
| 5 | Fit physical surface textures, atmospheric light, skin and sea to the same weather and exposure | light | Homes and working shutters through c1cf5ff. 0d55e37 groups whole addresses. Reviewing the sky, tide and waterline |
| 5 | Reduce the cost of the busiest renders and movement, verify the 16.67 ms target on the Air | Lead | Isolated variable vector indexing at 7.7 FPS in 5a1f10a. Direct selection repeated at 60 on deck in diagnostics. Full native 5K diagnostic averaged 56.56. Rebuilding for the 2560 × 1664 and 5K tests. 2560 × 1664 control with four seats gave 60.003 FPS, zero missed browser timestamps |
| 5 | Check matching server and Web builds, crew speech, sea foam, timber, and terrain fidelity after the first study | Lead, people, light and landscape | Matched Web images and live stereo clips through c6e0973 on draft. Portable sweep at 55d5fd5 and seven Unity checks at 4999b7a passed. Building 525a48d |
| 5 | Fit the ship and market at eye level using existing surveyed sites | Lead | Trays, pennants, ship timbers, Tideglass, cask and gates through d1f5705. Testing real contact under moving weights, feet and rigging |
| 5 | Investigate consecutive survey rejection on 104 and the bridge budget on 105 | Lead | 9cc357e and 55d5fd5 recovered the same site, with 0/58 missed views and 30 reloads on each of two island pairs |
| 5 | Rehearse the combined voyage, match motion and stills, report missed frames and share evidence | Lead and independent review | 38 portable walks each way and two cold bakes passed at ee83bb2. Both 2560 × 1664 controls had zero missed browser timestamps. Live stereo M5 recording verified |

A phase is done only when its checks are recorded. Follow [owner boundaries](docs/owners.md). Each contribution identifies its causal input, owner, consumer, changed outcome and an unchanged fact. All media other than requested PR evidence stays local. No production promotion.

## Foundation checkpoint

The [interfaces](NOTES.md#phase-1-interfaces) are frozen. Contracts, independent libraries, voyage, room, bridge on seed 7 and the overnight replay passed. The extended guest voyage covered 25,390 frames and 29 reloads. The 19-byte VYP3 extension rejected 18 malformed cases. LVW9 adds 18 fixed bytes per frame. New offers have wire examples only at this checkpoint. Phase 2 must drive them through gameplay.

## Gameplay checkpoint

Seed 7 and its successor passed portable overnight replay, sale, story, sight, combat, control and bridge checks. The 25,397 input steps included 30 reloads, two cradle payouts and a second-landfall purchase with credit. The LVWA guest replay saw 25,396 frames, 3 purchases, 3 room restarts and 4 passenger returns. The highest thirty-tick transfer was 13,593 bytes per client before WebSocket framing. Attack denial with a wall, a competing strike, a loaded sailor, silent travel, a resident reply and a sold-out job box have focused tests. Unity Physics, the Web player and performance still need the combined candidate.

## Presentation checkpoint

At `f8b6ad6`, contracts, assembly isolation, workshop, portable and village checks passed. LVWB confirms whether the spear hand is occupied. The handheld motion, apple, sound and mechanism checks and the late village returns are described in [the evidence log](NOTES.md#presentation-daily-life-and-independent-review). One deck projection fixture needed the existing mesh shadow argument. After correction all four offscreen Play Mode tests passed. All three Edit Mode tests passed, including the Unity Physics round trip. The long survey remains red for two approach views also missed on main. No release or creative acceptance is implied.

## Return and browser rehearsal

The new optional report walk passed on all 37 portable voyages and through Unity Physics. Seed 7's recorded main route is unchanged. Market and court routes are separate from the matched crossing benchmark. The baseline game reached the first court by sending actual browser inputs, pushed the weight and raised both gates. The first version of that gate check waited for a fixed bearing to move. [Notes](NOTES.md#physical-return-and-capture-checks) preserve the failure and the two-stage build recovery.

On the paired build the same browser route accepted a job, paid for a spear and opened both passages. Two separate browser profiles recovered at the pier after server loss. See [the paired results](NOTES.md#paired-browser-results) and [the draft with clips](https://github.com/crvouga-organization/labyrinth/pull/29). The longer world survey, physical sound review and sustained performance on the target machine remain release blockers.

## Sightline and audio follow-up

Both missed approaches now pass the original survey and the actual first-person browser check. The private test pair was built from `3444eed`. Later changes are limited to recording, tests and review notes. The [watch comparison](NOTES.md#paired-webgl-playback) includes the failed reference, a matched PNG run and the stream-based recording. All five [clips on the draft](https://github.com/crvouga-organization/labyrinth/pull/29) use the browser mix. Target hardware performance and physical listening review remain open.

## Causal world rebuild

See [shared contracts, ownership and review procedure](docs/epochs.md). This work supersedes the previous generation plan. Earlier performance and presentation work remains in scope.

| Order | Work | Owner | Status |
|---|---|---|---|
| 0 | Define map units, causes, geographic chunks and six runnable stages | Lead | Landed. New room creation switched to the layered builder at `93e75e0` |
| 1 | Rock, relief, drainage, soil, cliff and river detail | Land, coast, rockwork, water, lead | Terrain critic asked for revision. Seed 85 clear. Six more walks expose terrain above or below feet. Separate work on fitted edges, connected rock beds, river mouths and water shading |
| 2 | Species, competition, renewal and fine plant detail | Plants, species, canopy, meadow | 74 guide entries observed. New crowns, branches, vine contact and filtered grass masks under review. Fit flowers, shrubs, reeds and runners around surviving paving while preserving nectar |
| 3 | Carrying capacity, homes, trails and movement | Animals, species, wildlife | 44 species observed. Retested the nest witnesses. Investigate the heron and deer passing through trunk flares on 45. Keep paired wet-bank observations |
| 4 | Walking views, puzzles, refuges, outworks and different elevations | Ancients, guardian gameplay, sculpture and audio | 58 standard approaches passed. 93, 110 and 222 pass their step checks. Sight still misses 71 and 141. Both spirits visited on 20 seeds. Guard against the apple entering the closed cask |
| 5 | Failure, flood, traversal, renewal and proof | Ruins, logs, ecology, masonry, lead | Cistern gaps closed on 13 and 32. Timber trial separates natural channels and supported crossings on 46 pairs. Check real slips, carried returns, renewed growth and damp masonry |
| 6 | Town, services, homes and occupations | Town, market, interiors, duties, exchange, farm, well, faces, rails | Fitted shops, homes, mills, farms, boats, wells and new faces integrated. 577 of 577 residents reached work and slept on 40 successive islands. Prove the loaded bridge turn and recheck queues |
| All | Map exports, click inspection, worker budget and chunks | Maps, flight, budget, routes, lead | First five sets of plates and eight views. Protected map redraw and missing text under repair. Check the 20 s creation limit again on 20 and 2147483648 after the wildlife and farming work |
| All | Issued charts, guests, transfers and Unity | Lead, integration | Four seats replayed 135,260 inputs across 7 and 8 in the lighthouse study. Test the next private Unity pair. Rebuild ingredients for the new faces, flora and voices on both sides |
| Review | Field reports and six ordered visual decisions | Independent auditor, critics, lead | [First normal-speed voyage and time sequence](NOTES.md#through-the-port-and-home) posted. Both four-seat Air runs stalled near dusk. Retest shadow continuity, audio and water. No visual sign-offs |

For the next handoff, use the command list in [the cutover notes](NOTES.md#new-rooms-and-returning-crews).
Prove upstream chapters in order. Each sign-off needs a visual critic, the consecutive seed checks, five map plates, a recorded inspector explanation, player frames, a flythrough, creation measurements and frame intervals. Follow those with the chronological view and an uninterrupted voyage from the town to the Tideglass.

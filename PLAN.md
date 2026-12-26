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
| 1 | Rock, relief, drainage, soil, cliff and river detail | Land, coast, rockwork, water, lead | Rock, coast and flow retakes on 37 starts clear all 403 final outlet steps. Matched steep-bank shading on 27. Review the new player, fish exposure, angular banks and material cost |
| 2 | Species, competition, renewal and fine plant detail | Plants, species, canopy, meadow | 74 guide entries. The 23 archived surveys retain all measured cohorts and 795 visits. New fitted paving clears both bridge ends and the cistern. Check grass silhouettes, wind and cost on the Air |
| 3 | Carrying capacity, homes, trails and movement | Animals, species, wildlife | 44 species. Nests, drinking posture, hoof turns and near detail landed. Investigate den exits and strangers blocking a path. Replay the goat, wolves and carried glass with real actors |
| 4 | Walking views, puzzles, refuges, outworks and different elevations | Ancients, guardian gameplay, sculpture and audio | 58 standard approaches passed. Keep 71 and 141, late 2 and 8 and weak 93. [The local court](NOTES.md#what-gives-the-court-away) passed 24 voyages. Resolve the 69 bypass check before publishing it. Review the hoist, pressure feedback, wet sightlines and spear |
| 5 | Failure, flood, traversal, renewal and proof | Ruins, logs, ecology, masonry, lead | All five failed lifts on 11 give one stable grip. The apple stays on the correct side of a narrow slit or a low span. Compare the barrel bevel in Unity and check the surviving wall above the raised bank |
| 6 | Town, services, homes and occupations | Town, market, interiors, duties, exchange, farm, well, faces, rails | 577 residents reached work and slept on 40 islands. All 75 bridge voyages passed. The narrower joinery cleared 635 affected passes. Resolve residual wall and crew contact, interruptions and street trade |
| All | Map exports, click inspection, worker budget and chunks | Maps, flight, budget, routes, lead | Click and flight runs captured. A faster holding search and door bids preserved earlier chart bytes. Repeat the cold limit and all map plates on the final ground |
| All | Issued charts, guests, transfers and Unity | Lead, integration | The earlier Zeta build sustained 60 FPS for four. Matched the authority chart and isolated a rounded address. Rebuild the paired browser, retime, run Unity recovery and protect loose loads and swimmers at the bow |
| Review | Field reports and six ordered visual decisions | Independent auditor, critics, lead | [M5 voyage, inspection and checks](NOTES.md#the-trip-across-shallow-water) posted. No layer has independent visual sign-off. Keep the new open-country and visitor reports with their reproductions |

For the next handoff, use the command list in [the cutover notes](NOTES.md#new-rooms-and-returning-crews).
Prove upstream chapters in order. Each sign-off needs a visual critic, the consecutive seed checks, five map plates, a recorded inspector explanation, player frames, a flythrough, creation measurements and frame intervals. Follow those with the chronological view and an uninterrupted voyage from the town to the Tideglass.

## Provider handoff (2026-12-20)

The Codex account driving the child agents hit its usage limit and eleven child threads failed. `overhaul` was pushed at `60c9c31f`; nothing tracked was lost. Seven workstreams were relaunched on Claude Sonnet 5.5, each recovering state from its predecessor thread and delivering a patch against `60c9c31f` that the lead lands with `git commit --only`.

| Workstream | Predecessor | Status |
|---|---|---|
| Wild animals: herd queue, den depth, close-range responses | f94e1504 | Landed 5cc926c3. Day-long stand still leaves six goats jammed |
| Creation under 20 s: Founding search, preflight timings | 824bbd1f | Done. The change was already landed in cb370f07. Saves about 3.4% of elapsed time, p95 flat when pooled, zero budget misses in 327 runs. Evidence in fit-time/ |
| Court A7: island 69 bypass, water-clue sightlines | c1ef805a | Bypass fixed in 569d0c8b. Water clue and lip stay open |
| Mechanisms: sluice plate feedback | 48ff05be | Landed 1e6a0d31 |
| Working streets: contact observation, paid reports | 5c0363cb | Landed cf8d69cc. Worst street wait 40 s on 18. Unity test unrun |
| Spear reach: pounce overlap | 370be9b2 | Guard landed 11355446. Hunter reach needs a simulation decision |
| Terrain seam slivers (87 of 486,832 triangles on 7) | d20146e8 | Landed dc486f05. Island 7 down to 1 |
| Village at street level: gaze diagnostic | b1d48b64 | Not relaunched. 12 paths landed in 71921cb7, the diagnostic stays private |
| Independent labyrinth review (04) | 6a477884 | Not relaunched. Rerun after the patches above land |

Integrated check at 3ea3cd0e: contracts, assemblies, ingredients, portable and the seed 7 overnight replay passed locally and the five PR checks succeeded. Unity Edit/Play Mode, `--sweep`, `./lab content --rebuild` and M5 frame times were not run in this handoff. Next: rerun the independent labyrinth review against this head.

## Follow-up handoff (2026-12-26)

The provider-limit resume is settled. Landed on `overhaul-followups`: the cave recovery check reads the decoded fruit-bed flag. Held or open, with evidence paths in NOTES.md: the day-long herd jam, the street chord patch, the wildlife spear guard candidate, the hunter reach decision, the island 3 meadow pocket on main, weak approach views on 71, 141 and 69, and the water clue. Unity Edit/Play Mode, `--sweep`, `./lab content --rebuild` and M5 frame times were not run in this handoff.

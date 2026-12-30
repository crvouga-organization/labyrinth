# Browser player

The generated Startup scene is empty. `DesktopPlayer` builds its camera, panel and controls when that scene loads. The [versioned panel callback](https://docs.unity.com/en-us/engine/6000.7/script-reference/unityengine/uielements/panelrenderer/registeruireloadcallback) mounts a C# visual tree. The [runtime theme](https://docs.unity.com/en-us/engine/6000.7/manual/uitoolkits/uielements/uie-uss/uie-tss) supplies text editing, keyboard focus and default control styles. The harbor print is original vector artwork in a 1280 × 720 design space. It supplies no chart or gameplay information.

| Input | Effect |
| --- | --- |
| Mouse, WASD | Look immediately and walk relative to the new heading |
| Shift | Run while it is held. A carried load shortens the pace |
| E, Q | Use the offered action or set down the selected load |
| 1, 2, 3 | Select food, spear or foot wraps at the counter |
| 4 | Face a resident or the counter’s job box to ask about work or report back |
| F | Call out |
| R, Z, N | Recover the barrel, sleep, start the next voyage or retry |
| F1 | Read controls, change settings or leave for the title screen. The session continues with neutral input. |
| Escape | Release the mouse in the browser |

The highlighted number follows your keypress. A sale or strike appears only after the room confirms that slot. Press E to accept the displayed terms. Food costs coins and speeds up two minutes of walking with the Tideglass. A delivery from the quay or the mill can refill a shelf. At an empty port, look for the trading boat. Equipment and the job box remain available even when the last pack sells.

Gear lasts one expedition and draws on credit before coins. A local supply of shafts or hides can lower the price. Keep 2 selected and face the cat at close range to thrust. Foot wraps soften steps in any slot, but the cat can still see you. Apples keep their own place under the same numbers.

Work is optional. Select 4 to ask about the local request or read it again. Follow the road to the works and catch the weight lock. A gardener may want to see the apple near the pen. Salvagers need the barrel left on the plate with the sluice fully raised. A threatened port may ask you to stop the hunting cat. For any of these requests you can instead leave a permanent passage by setting the return lever with the sluice fully raised. An older chart keeps its original terms, which require the lock on the first trip and the lever as well on later voyages.

Report in port before securing the Tideglass aboard. Pass it to a crewmate or set it aside with Q. If E still offers to lift it, step away and face a resident or the job box. Select 4 and press E when offered a report. An apple can stay in its slot. A report earns up to 2 port credit, with a limit of 9. Only securing the Tideglass aboard banks the voyage.

Walk into the sledge to push it along its rails. At the waterworks, use E to
grip the barrel or let it go. Near the barrel’s starting bed, R brings back a
loose barrel if the bed is clear.

## Native review harness

The following launch options apply to the development harness. F12 saves a PNG during native review. Escape exits play or backs out of a menu.

## Opening a voyage

The default data root is Unity’s persistent data path. `--data-root <absolute-folder>` isolates profiles, photos and settings. The session receives its `profiles` subfolder. Choose one launch action or use the title screen.

- `--seed 18446744073709551615` creates a new history. The seed stays in canonical unsigned decimal form. The authority owns the successor, survey, cancellation and atomic publication.
- `--profile <id>` resumes an entry from the session’s profile list. Identical seeds can have different IDs.
- `--join <room-or-invitation>` accepts a room name, `labyrinth://join/<id>` or the official HTTPS invitation. [Unity deep links](https://docs.unity.com/en-us/engine/6000.7/manual/platform-specific/cross-platform-features/deep-linking) use the same parser at startup and while running. The room management button opens the existing lobby.
- An explicit local `.labyrinth` document imports a private return seat. Development launches also accept `--ticket-file <absolute-file>` or a positional filename. The installed launcher sends the document through a private stream. Ticket contents stay out of URLs, arguments, settings, logs and receipts.

`--offscreen` directs the camera and panel to separate render textures. The launch process supplies `-batchmode` to suppress the native window. Keep the graphics device enabled. `--silent` omits the sound bus and mutes the listener. The launcher can additionally supply `-noaudio`.

## Installed sessions

The player consumes and clears `LABYRINTH_BOOTSTRAP_IN`, `LABYRINTH_BOOTSTRAP_OUT` and `LABYRINTH_BOOTSTRAP_OPEN` at startup. Installed play needs both inherited bootstrap pipes and an independent packaged identity at `Resources/Labyrinth/Build.json`. Development, validation and editor builds, Git checkouts, offscreen review, review output and custom data roots skip this path.

The player holds the supplied lease before reading progress. An existing local trial opens exactly the bound GUID. A first installation requires a `fresh` file containing only that GUID in lowercase D format, with no other entries in the slot and no other voyage slots. Session opens the bundled collection in memory. A missing save never selects a seed. The player checks the observed authority, renders the seated camera and fingerprints the quiescent data tree. Only a matching commit reply lets the main thread enter play. Local trials close at the title screen. A hosted launch stays with its admitted crew.

An installed session keeps room tickets in `private/rooms` and downloaded charts in `private/charts` next to the installation's player lease. Returning to an earlier solo save leaves the latest room reservation intact.

With `LABYRINTH_BOOTSTRAP_OPEN=1`, a separate worker reads standard input in frames of 1–8192 strict UTF-8 bytes with a four-byte little-endian length. A frame contains `labyrinth://join/<id>` or an absolute local `.labyrinth` filename. The worker checks each path, rejects links and decodes the 1–256 byte ticket once. Four opens can wait for the main thread. It passes one at a time to `OpenDocument` from the title or invitation pages. A bad frame or EOF ends only that stream. Earlier valid opens survive.

The title screen shows launcher status and offers retry and previous-build recovery. One request can be outstanding. Status checks are at least two seconds apart. After activation, every room request, including a retry or a document, needs a fresh positive join reply and a matching authority. A published solo voyage supplies its GUID to the launcher, which owns the binding. Only approval while the session is closed permits a clean exit for recovery. Timeouts are 45 seconds for activation, 30 seconds for join and recovery, and five seconds for status, retry and profile selection. A broken reply channel disables online admission and recovery until restart. Local play remains available.

## From measurements to display

| Source | Live owner and consumers | Changed-cause check |
| --- | --- | --- |
| [Input System](https://docs.unity3d.com/Packages/com.unity.inputsystem@6.7/manual/index.html) pixels, held keys, press edges | Controls uses 0.0024 radians per pixel at 100%, a ±1.48 radian pitch limit and the shared world-walk transform. Voyage submits one sequenced command at 30 Hz. | Vary display rate from 15 to 240 Hz. Keep the command count, final look and one-shot actions fixed. Lose focus and verify neutral input. |
| Confirmed room ticks | Voyage keeps the current observation and up to one browser poll of earlier observations. It selects the adjacent pair at display time. The camera, motion, sound and district share world metres, boat drift, wind in m/s and rain fraction. Eye height is 1.60 m standing and 0.56 m down. | Move the boat under a passenger. Relative velocity stays zero. Change the carrier and the cargo takes the new confirmed pose without interpolating through another grip. |
| Resting on a seat or fitted bed | People solves the crew once before the lens, listener, hands and district are drawn. BodyMotion eases the standing view to the midpoint of the dressed eye joints by halfway through settling. The same solved head already follows the boat or pillow. Looking around retains the player's yaw, pitch and horizon. | `./lab check presentation sleep day` compares the lens to both skinned eye joints. Change a passenger to a returning carrier, wake in each tier, and reload asleep. Check breast hook, overhead clearance, standing recovery and a fall separately. |
| Crew travel relative to the deck or ground | The authority computes a step length in metres from height, resolved speed, load, rain and grade. Each half-cycle emits one foot contact. The public sample uses 127 subdivisions per foot, with zero reserved for no walking phase. The body transfers weight on the same crossing. The grade under the hips shapes the stride. On surveyed ground the knees and pelvis share the height measured under each chosen foot. Built surfaces supply their own planes. Residents supply their own travel phase. | Walk the same distance on dry and wet decks at 30, 60 and 120 Hz. Rain shortens steps. Go both ways over a rise with and without the Tideglass. Check sole positions at every strike and repeat a late sample during each swing. |
| Offers, seat condition and ordered contacts | The session supplies admitted choices and status. The HUD formats these, including price, stock, passing and rescue. Crew and resident footfalls and birdsong come from confirmed contacts. The district wheel supplies the same angle and entry used by the sound observer. | Withhold an offer or repeat a packet. No replacement prompt or duplicate sound appears. Grip alone never reports banking. |
| Occupation, prior trophies, local credit and strike recovery in ticks | The room identifies the speaker and publishes the offer and balances. The mounted workshop names the occupation. Road safety, garden cover and access determine the job. Earlier charts use prior voyages. Only a local recovering strike displays the hunter’s reaction. | In the seed 7 controls fixture change the trade and keep the job fixed. In the market walk remove a resource, replay the order and rejoin after a report. Vary credit without changing the price. Remove local recovery and keep a remote stun. |
| Spear length, crew reach, hand pose and thrust contact | Motion uses the right shoulder and arm reach supplied by the same crew proportions as the authority. The confirmed contact supplies the impact point in metres. The guard, thrust and recovery move one mesh on the same hand for both first person and other crew. | Run `./lab check presentation` for all four rigs on the seed 7 landing fixture. Change the selected slot and keep the planted foot fixed. Confirm a hit and remove the hunter. Measure the tip at maximum reach, then check recovery and occupied hands. |
| [End-of-frame capture](https://docs.unity.com/en-us/engine/6000.7/script-reference/unityengine/screencapture/capturescreenshotintorendertexture) | The player owns up to two outstanding captures. GPU readback precedes [thread-safe PNG encoding](https://docs.unity.com/en-us/engine/6000.7/script-reference/unityengine/imageconversion/encodearraytopng), flushing and rename. Unsupported devices read pixels synchronously. | Hold the writer open, then fail a second read. Exit still waits for the first file. |

The browser may get two replies together and none on the next frame.
Following [snapshot interpolation](https://gafferongames.com/post/snapshot_interpolation/),
`Voyage` advances the display at room speed while it has confirmed travel
left. Regular delivery allows two ticks (67 ms in addition to network delay).
While standing or holding the same course on foot, a burst can leave up
to a full poll of eight confirmed ticks (267 ms) to show. The first
confirmed step skips a queued pause at the same position. After a release
or turn, old steps play at up to double speed. See the
[recovery check](../../../docs/performance.md#check-motion-between-room-updates).

A stationary passenger on a moving launch can keep up to six ticks (200 ms)
of a late batch. There is no wait to fill this window. It shrinks on
approach to the berth or when the passenger walks. The launch can travel
over a metre between replies. For a batch, compare feet and cargo in the
moving deck's coordinates before testing for a discontinuity. Both samples
must be on the launch. On silence the view comes to rest at the last
confirmed position. A change of crew seat, island or
run clears the history. Gaps over eight ticks cut to the new pose. Mouse
look stays local. Controls, offers, contacts and journal updates use the
latest accepted sample independently of the displayed interval. The
`controls` check pairs deliveries at 60, 120 and 144 Hz, then changes
direction, credit, grip, life, timing and island. It also withholds five
updates at a time during both crossings and starts a walk during a batch.
These checks do not measure the scheduling of a live browser.

In Web settings, Auto uses High's assets and follows the
[scene pixel budget](../../../docs/performance.md#check-the-scene-resolution).
A fresh profile and the original v1 line use Auto. An explicit grade
including fixed High writes the existing v2 line, so earlier players
can still read the file. Room, chart and save bytes do not depend on
picture quality.

Deck balance is a camera-only approximation based on hull footprint, resolved foot height and wind. It never changes aim sent to the room. Ground gradients approximate underfoot slope where there is no raised support. Roof cover and surface sound use the occupied chart. Fine bone poses have no authority over contact.

The spear uses the existing grip radius and district wood and metal finishes. A short butt limits overlap with the sleeve during extension. In a close strike the shaft can pass through the recorded contact. After a restore with no surviving impact record, motion uses the stunned hunter’s shoulder if present and the sailor’s facing otherwise. The room checks wall clearance for a strike.

For the resting hold, `SceneAssets` indexes fixed work on the island load thread.
`SpearSpace` adds the displayed gates, lid, loads and nearby bodies immediately before each armed sailor’s pose.
`BodyMotion` borrows that query for one step, folding the arm and raising the rigid shaft into clear space.
The right palm still owns the grip in both views. A confirmed thrust takes precedence.
When the authority offers conversation, the sailor eases the tool to their side.
The merchant at the fire and the keeper at home follow their interpolated feet,
with a shorter clearance while kneeling and a low box on the occupied quilt.
These are posture estimates. Only a present person occupies that spot.
The `presentation counter` check changes the offer, the weapon and the
keeper's location independently, including an attack and a conversation.
The guard has no authority over movement, offers or impact. See [Room for the spear](../../../docs/epochs/spear-guard.md)
for approximations and controls.

## Review

`--review-output <absolute-folder>` publishes `player-ready.json` after a seated camera renders. This contains seed digits, an opaque solo profile key or empty hosted key, seat, run, tick, frame, dimensions and mode flags. It contains no room or credential. The optional `DesktopPlayer.BeforeAdvance` callback receives the current snapshot and command. A replacement must preserve sequence and pass command validation. `RenderedSeat` delivers the borrowed frame, ordered contacts and camera until the next advance. In validation builds only, an isolated review can use `--join ws://127.0.0.1:<port>/room` with both explicit roots. The validation authority uses `--serve` and skips player startup.

Run `./lab check controls` for recorded views, file lifecycle, deferred documents and synthetic launcher exchanges. Append `--print <output.svg>` for an offline study of the illustration. Unity import, native input, the live mix, actual GPU readback, desktop file registration and performance require packaged review.

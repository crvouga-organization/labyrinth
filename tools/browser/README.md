# Two browsers, one harbor

[The browser rehearsal](../../.github/workflows/deploy.yml) runs two independent
Chromium processes against the built WebGL game and its matching Linux server.
The production Worker handles the lobby, invitation, WebSockets and private
storage in Miniflare. A disposable local launcher takes the place of the
Cloudflare container scheduler. Chromium maps only the game host to a
loopback HTTPS listener with a temporary certificate pinned for this test.
The network namespace has no other interfaces. No public DNS, invitations,
persistent profiles or production credentials are needed.

For camera capture on the Linux headless shell, send a
[mouse tap](https://chromedevtools.github.io/devtools-protocol/tot/Input/#method-synthesizeTapGesture)
through [Chromium's Aura window](https://raw.githubusercontent.com/chromium/chromium/159.0.8154.112/content/browser/renderer_host/input/synthetic_gesture_target_aura.cc).
[Pointer lock](https://raw.githubusercontent.com/chromium/chromium/159.0.8154.112/content/browser/renderer_host/render_widget_host_view_event_handler.cc)
uses the last unlocked cursor location to decide when to recenter.
A click that reaches the renderer alone can leave that location at the
edge. In shell 159 on the Apple M2 Max with Linux, a stationary locked WebGL canvas with
only a clear per frame used 71–83% of one core on the compositor thread.
With a window tap, the same two captures used about 2%. Count trusted
[coalesced samples](https://developer.mozilla.org/en-US/docs/Web/API/PointerEvent/getCoalescedEvents)
after the last deck turn. A single delivered event can hide thousands.
This is a rehearsal check. Repeat both builds with the same driver.
Measure macOS separately with the ordinary browser click.

Use an unprivileged Linux x64 account with Node 26, the .NET 10 SDK, Python 3,
OpenSSL, Mesa llvmpipe and the approved namespace runner. On Ubuntu install
`libegl1`, `libegl-mesa0` and `libgl1-mesa-dri` before entering the isolated
network namespace. Start in a clean project with a
[verified local build pair](../headless/README.md) in this checkout. For a
release candidate the protected job must first restore and verify both
artifacts and stage the public site. It rejects local validation packages.

```sh
npm --prefix platform/cloudflare ci --ignore-scripts --no-audit --no-fund
npm --prefix tools/browser ci --ignore-scripts --no-audit --no-fund
PLAYWRIGHT_BROWSERS_PATH=0 tools/browser/node_modules/.bin/playwright-core install --only-shell --no-remove chromium
python3 -IB tools/lobby.py
DOTNET_PROCESSOR_COUNT=2 dotnet build tools/checks -c Release --disable-build-servers -m:1
RUNNER_TEMP="$(mktemp -d)" ./lab turn browser -- bash .github/validation/loopback.sh --browser
```

The isolated job needs the actual Node and dotnet binaries on PATH. If a
launcher needs files under your home, put the installed tool directories
first. When a shared host advertises many CPUs under a small quota, use
`taskset` to give the job the CPUs it can use. Each rehearsal browser uses
Mesa with four worker threads. On four CPUs, SwiftShader sometimes stalled
for over five seconds of the nine-second crossing. The test logs the largest
gap between observations in ticks (30 per second) for each seat. Frame rates
here describe software rendering only.

The release run sets `LABYRINTH_GPU=1` on the Unity runner, so both browsers
draw on its GPU. On GitHub's hosted runners software rendering timed out.

The two-browser run exposed a stall when consecutive frames took about
700 ms. Test it with `dotnet run --project tools/checks -c Release -- room --browser`.
After a gap longer than the 16-command window the client sends one current
command. If the same walk continues over successive slow frames under two
seconds each, it can use eight commands per frame, matching the reply budget.
Action presses still fire once. Loss of focus or credit, changing direction
and longer suspensions all break that continuity.

The captain creates a seeded room in the Unity menu. The invitation is the
page address, and the guest opens that address in another browser. A real canvas click
captures the mouse. Four relative mouse events turn the captain on the spot.
After each confirmed quarter turn, the test checks the actual browser picture.
In a 160 × 100 image it compares adjacent pixels in a 144 × 28 strip below the
horizon and above the controls. More than 3% must differ by 15 or more in
at least one color channel. The original missing scenery left less than 1%
in six views. Fixed deck views exceeded 10%. This catches empty views and
does not grade the art or prove that each individual object rendered.

The captain then turns toward the launch, walks with W until the launch
offers passage and presses E. Both players must see the same departure
tick, stay connected, observe all three thirds of the crossing and
agree on the position after 27 metres of travel. The guest watches the
captain disconnect and return through the saved room list.

With both players still connected at the pier, the host waits for the
next periodic checkpoint and kills the server process. It then evicts
the room object in Miniflare. The visitor opens the invitation first,
followed by the captain through the room list. A fresh server in an empty
working directory must read the exact chart and committed checkpoint.
The checkpoint must advance to a newer generation with both original
accounts still connected. The visitor's first restored tick must fall on
the authority's periodic save interval. Both players must recover their
original seats, voyage and command progress, each within 5 cm of their
last observed position at the pier. Actions after the last periodic save
can be lost when a process dies.

[The observer](observe.mjs) removes the private envelope before sending
public data to [the game's decoder](../checks/Bridge/BrowserChecks.cs).
It compares the SHA-256 digest of every overlapping public snapshot. The
server replies to commands, so slow displays can observe different subsets
of ticks. Checks of the launch phase, distance and start tick apply to both
timelines independently. With both browsers connected, the host reads
the chart and checkpoint through the Worker. After the last browser
closes and the server exits, it checks the final published bytes in the
room's SQLite storage. This also works if the room object unloads and
the test loses its in-memory connection to the server. A release also
needs a separate capacity test at the intended room size and verification
on the public service.

[Playwright Core 1.66.0](https://github.com/microsoft/playwright/tree/v1.66.0)
is an Apache-2.0 test dependency. Its npm integrity pin is in
[package-lock.json](package-lock.json). Its headless Chromium build and
browser tools stay on the test host.

## Capture one private browser

From the project root, install the browser dependencies and headless shell
as above. After both builds have finished, build the checks decoder and
install the locked Cloudflare dependencies in the verified pair's Source
directory. Captures read the chart with that version of the game. After
the measured interval both capture tools save the exact authority bytes
as `survey.chart` beside the local report. Compare its SHA-256 with the
report's `chart` before mounting it for a retake. Keep the survey private.
It lets a later check compare the same island even if a fresh survey differs.
The observer admits one chart up to the room limit, then enforces an 8 MiB
backlog for the welcome and subsequent frames. Use a trusted local
validation pair only. Put real Node, Python and dotnet binary directories
on PATH. The runner uses the same Linux network namespace as the rehearsal
and needs the same noninteractive sudo access for unshare.

```sh
./lab verify --contracts
(cd "$PAIR_SOURCE" && ./lab verify --contracts)
npm --prefix "$PAIR_SOURCE/platform/cloudflare" ci --ignore-scripts --no-audit --no-fund
node --test tools/browser/{metrics,observe,record}.test.mjs tools/checks/Presentation/audio-web.test.mjs
./lab check browser-frames --index "content/islands/$(cat tools/catalogue/islands.sha256)/islands.index"
tools/browser/capture.sh "$PAIR_SOURCE" 7 crossing "$HOME/.local/share/labyrinth/review/harbor-7"
```

The capture and the linked Mac profiler [wait for a turn](../headless/README.md#share-the-computer),
so two recordings never slow each other down.
Use a fresh output directory with an existing parent. Choose `deck` for
a stationary look, `crossing` for walking, boarding and arriving, or
`market` to continue on foot to the supplier, accept work and hire a spear.
`watch` stops at the counter for five minutes without a purchase or a job.
`ruins` extends the market scenario with a walk through open country,
across the entrance and into the first court. Push the ballast by walking
into it. The observer checks that the weight rests over the pan and both
the lock and shortcut reach full lift. It plans against the public chart. An obstructed walk fails without changing the island.
The index check plans the paths on disk and exercises the pier approach
to trading boats. A planned route can still fail when walked.
Keep the guest decoder compatible with the recorded pair. The player and
authority must have matching build identities and content.
Seeds are unsigned decimal strings. The scenarios submit ordinary menu
and player inputs. Only a successful room shutdown and storage check
publish report.json. Retain failed captures separately.

During a movie, a failed route drains the live mix and retains the last
named shots and audio measurements in `failure-capture.json`. A null mix
means the recorder could recover no usable timing for audio. In that case
use only the stills and their positions in `pictures.json`. For a complete
mix, check the continuity figures before encoding the failed take in a
working copy. Keep the original frames and PCM. Report where the route
stopped and leave the failure in the results.

Use `listen` for a short deck recording with sound. For the approach study,
run `./lab check browser-frames --sight 17` to inspect the waypoints. Use
`sight-plan` on the old pair to walk them without grading new geometry.
Use `sight` on the updated pair. The observer requires the three courses
to be visible from the player's received eye on the road. The guide is
test-only. A missed waypoint or a failed view still fails the run.

The default renderer is SwiftShader. Where Mesa is installed, a four-thread
software renderer can leave more CPU time for the browser audio clock.
Append `--stream-stills` after the destination for a scenario with sound
to keep the first JPEG from the screencast at or after each observation.
The report includes both the requested time and `imageMs`. This avoids
stalling the page for a second readback. Omit the flag for separate PNG
screenshots, including when reproducing the original stall measurements.

```sh
LABYRINTH_CAPTURE_RENDERER=llvmpipe tools/browser/capture.sh "$PAIR_SOURCE" 17 sight "$HOME/.local/share/labyrinth/review/approach-17"
```

Seating, look activation and warm-up precede recording. The `deck`,
`crossing` and `sight-plan` scenarios save silent `game.webm`. The others
require FFmpeg with libx264 and AAC. They record the final game gain through
a silent parallel AudioWorklet connection. The raw file `mix.s16le` contains
interleaved signed 16-bit stereo at the rate in `mix.json`. No microphone or
desktop audio enters it. Screenshots come from the browser. The small market
PNG checks the HUD at 480 × 300 after measurement.

After browser shutdown the recorder holds each screencast image until its
successor's page timestamp and encodes `game.mp4` at 25 Hz with that stereo
track. It neither accelerates the walk nor pads missing sound. The recorder
rejects a skipped or repeated packet, a silent track, a duration discrepancy
over 250 ms or a 50 ms gap in scheduled sources or audible samples. It also
checks both individual and accumulated worklet clock jumps against 50 ms.
Compare `contextMs` (the audio clock) with `elapsedMs` (the page clock)
and `decodedMs` (sample count). If `contextShortfallMs` accounts for
the missing duration, check output throttling separately from gaps in
the game's scheduled buffers. Both still count in review. Keep the raw
evidence and `measurement.json` for a failed continuity check. Passing does
not prove that every cue or a physical speaker played correctly.

PNGs are browser screenshots. frames.json includes startup. The measured span
uses intervals between animation callbacks that observed WebGL draws.
Counts cover core WebGL draw calls including instancing, excluding extension
multi-draw calls. Recording, readback, instrumentation and SwiftShader
all affect timings. These are submission proxies, without GPU or display
timing. Memory samples are Chromium DevTools JS heap and backing storage,
excluding native and GPU totals. Load sums navigation to usable menu and
room submission to advancing seat plus two animation callbacks. Typing time
is excluded. Use the same route, resolution, software renderer and recording
mode on both sides. Keep raw evidence private.

## Profile the Web player on a linked M5 Air

Use a private [matching pair](../headless/README.md#private-server-and-web-validation)
and the Linux test setup above. This test expects an already configured,
host-key-verified SSH alias for an authorized Mac with Google Chrome and an
Apple M5. Chrome is headless, offscreen and muted at output. Movie mode uses
[Chrome's silent output device](https://developer.chrome.com/blog/audiocontext-setsinkid)
so the real-time audio graph advances even if the Mac stops pulling speaker
buffers. The recorder still samples the final game gain in stereo and reports
`silentOutput` in the mix measurements. This tests the mix up to the output
bus. It cannot measure the speaker path. Timing and detail runs keep the
normal output selection. The runner creates a disposable profile and pins the local
test certificate. The tunnel forwards only the loopback test origin. Chrome
control runs over a separate pipe. No existing profile, service login,
microphone or desktop capture is needed. Keep timing runs exclusive on the
Mac and keep the validation site off the public network.

```sh
./lab verify --contracts
./lab check browser-frames --return-index "content/islands/$(cat tools/catalogue/islands.sha256)/islands.index"
(cd "$PAIR_SOURCE" && ./lab verify --contracts)
node --test tools/browser/{flight,metrics,observe,probe,record}.test.mjs tools/checks/Presentation/audio-web.test.mjs
gallery="$HOME/.local/share/labyrinth/review"
mkdir -p "$gallery"
python3 -B tools/browser/air.py macbook-air "$PAIR_SOURCE" 7 voyage "$gallery/control-crew" --crew 4
python3 -B tools/browser/air.py macbook-air "$PAIR_SOURCE" 7 voyage "$gallery/control-5k" --crew 4 --width 2560 --height 1440 --dpr 2
python3 -B tools/browser/air.py macbook-air "$PAIR_SOURCE" 7 ruins "$gallery/control-detail" --mode detail
python3 -B tools/browser/air.py macbook-air "$PAIR_SOURCE" 7 market "$gallery/control-movie" --mode movie
```

Specify CSS dimensions. The driver verifies the renderer and actual drawing
buffer. A different scene resolution is visible in the per-viewport triangle
counts in `detail`. A new run needs a fresh directory. The Python wrapper
expects noninteractive sudo for the private Linux namespace and already
installed, real binaries on PATH. The paired source provides the isolated
Worker, Linux build and Web runtime. Use the current compatible checks
decoder on the controller.

Keep the console log with the measurements. The Air runner records the
power source, power mode, load averages, swap use and thermal warnings
before and after Chrome runs. Check both ends when repeating a result,
particularly across a long market watch.

The private validation player also reports mean and peak elapsed
microseconds per stage in windows of 300 camera frames. The first span
starts at the voyage update and includes positioning the crew and eye.
District includes the sea, sky, forest, light selection and mechanisms.
People includes listening. Contacts includes the crowd upload, cover
and wakes. Camera runs from the end of panel updates to the end of camera
rendering. These wall times include any driver waits, exclude work outside
the marked interval, and must not be added to GPU timer results. The
release build omits the sampling calls.

The private build also compares consecutive player updates spanning a
[managed collection](https://docs.unity3d.com/6000.0/Documentation/Manual/webgl-memory.html)
with the remaining updates. In the Web intervals line, each pair gives
the result with a collection first, then without one. Stalls exceed
50 ms, maxima are in microseconds and managed KiB is a single sample of
occupied heap space. These intervals include browser scheduling and GPU
waits. A long interval with a collection cannot tell us how long the
collector itself took.

- `berth` records a full minute at the starting view with the mouse captured
  and no turn or walk. Add `--minutes 12` to keep that same view through
  dusk without forcing garbage collection or turning the camera.
  `deck` records 30 seconds facing the launch after
  warm-up. `crossing`, `market`, `watch`,
  `sight` and `ruins` use the same stops as the local review.
- On a fresh layered chart, `flight01` through `flight06` each follow a
  32-second path in the private validation player. `timeline` opens the
  eight survey pages on deck. `voyage-timeline` opens them after banking.
  Run `fieldbook` on deck or `voyage-fieldbook` after stowing for a second
  pass with the mouse. At 1280 × 720 and DPR 1, this reads each displayed
  legend, clicks a matching patch in the visible map, checks the detail
  panel changed, then uses Inspect scene to select the deck. Check the
  `why-*.jpg` or `why-*.png` pictures for the cause and follow the clicked
  positions in `inspector.json`. A changed panel alone cannot judge the
  explanation. Movie runs read the screencast directly, so the Web player
  never needs to resize for a cropped capture. These routes need FFmpeg.
  See the [flight guide](../../docs/epochs/flight.md) for marks and checks.
- On a classic chart, `voyage` continues through the second mechanism,
  chest, loaded shortcut, home crossing and physical stow. Each player
  must remain connected. On a Hunt, the current smith visit and the
  classic route diverge. Check the actual last stage before comparing
  timings. A purchase alone cannot prove the new puzzles or the return.
  The final two observations compare every crew member's trophies and
  credit to their balance immediately before stow. Each gets one trophy.
  Hunt leaves outfitter credit unchanged. An outfitter voyage also pays
  bank credit. Checks include a six-second quiet tail. Chart planning
  never moves the player.
- `--crew 4` starts three independent browser guests on the Linux controller.
  During a voyage, guests in the way step aside until the return from the
  launch to the cradle has space for the load and their own radius. A
  guest already beside the anchor can stay there. The captain's browser
  alone renders on the Air.
- When a voyage stops, keep `failure-stages.json`, `failure-actions.json`
  and `failure-frames.json` together in the private gallery. The first
  records completed marks, the second retains up to 900 public observations
  including positions, health and a fall's cause where available, and the
  last holds the frame intervals including startup. With `--patch`, also
  keep `failure-shaders.json` to identify programs first used on the walk.
  A partial walk can
  identify an expensive view but cannot establish sustained round-trip
  performance.
- The default `timing` mode records draw-bearing callbacks with no readback.
  `detail` wraps WebGL calls and collects separate CPU callback spans,
  available non-disjoint GPU query results and triangle counts. The spans
  can overlap. `stills` adds named screenshots. `movie` records the live
  stereo mix with every second screencast frame, eases large mouse turns
  and pauses at offers. Time the unrecorded runs separately.
- Keep `frames.json` and `report.json`. The latter includes build and chart
  identities, device, admission, markers, counters and whole-trip results.
  `through` groups intervals by the next observed action. A gap crossing
  several markers belongs to the first segment containing its ending frame.
  Misses are 60 Hz slots inferred from animation timestamps. Preserve raw
  callback arrivals and their over-budget count separately. Neither proves
  scanout. Use the [performance guide](../../docs/performance.md) for review.

A detailed run records milliseconds from callback entry to the first
draw in `beforeDraw` and records any shader compilation, linking and
status calls made by the game in that callback as `programCalls` on
the corresponding row. `lengths` gives a shader's source length, or the
lengths of the shaders attached to a program, in JavaScript string units.
Match these to the captured sources from a separate patch run. A length
alone need not be unique. The `programs` summary is per call. These are
wall times on the issuing thread. A slow status read may include driver
work issued earlier. The probe makes no extra status requests. Inspect
the adjacent viewport triangle counts for a render pass appearing or
disappearing, and repeat in timing mode before drawing conclusions
about ordinary play.

Each detailed frame also splits draw counts by viewport and colour mask.
`maskedDraws` counts draws with all four channels off, such as solid
depth. `colourDraws` counts draws with any channel enabled. Check the
viewport too, since a depth-only target can leave colour writes enabled.
These counts include instanced draws once, while `viewports` counts
triangles across all instances.

Use `rgbaUpdates` to check the rectangles uploaded by animation, contacts
and ground cover. Keys give width, height and bytes per texel. Values
count calls. `rgbaBytes` sums those payloads per frame, including zero on
frames without an update. This covers typed array `texSubImage2D` calls
to 2D RGBA textures with byte, half or float channels. It excludes initial
allocations, buffer offsets without a typed array and driver overhead.

In a detailed trace, `eye` gives the first world camera position in metres
used by a drawn program in that frame. The probe keeps three uniform
values per program until a new upload or link. A held camera can be
drawn without a new upload. There is no GPU readback. The `travel` figures for
each leg measure horizontal metres between consecutive samples, the number
of exact repeats and their longest run in frames. They exclude gaps. Check
the uninterrupted part of a crossing for repeated positions with steady
callbacks. Standing still at the start and end of a leg is expected.
For a launch lowered on davits the first few seconds are vertical.
`through.pier.underway` starts one horizontal metre from the launch
position and ends one metre from arrival. Divide its `repeats` by
`perFrame.n` for the fraction of steps with no horizontal travel.
Compare `sameEye`, which also requires an unchanged height. On a davit
launch the sideways push ends nine ticks before `Tender.UnderWay`, and
forward travel starts seven ticks before it. The swell can still lift
the passenger during those two ticks. Keep both measures alongside
callback times and the untrimmed travel for the whole leg. Even a fixed
eye can turn, so check the view matrix separately for a look test.

## Find what a frame spends its time on

A capped run reports the refresh rate once a scene fits its budget. Add
`--uncapped` to submit the next frame as soon as the last one finishes.
Add `--omit shadows`, `foliage`, `opaque`, `pixels` or `scene` to leave one
kind of GPU work out of the same unmodified build. `pixels` keeps every
vertex and shrinks the scene viewport. The difference from an ordinary
uncapped run estimates that cost. Savings overlap and must not be added.
The picture is wrong on purpose. Repeat the control at the end to see drift.

```sh
python3 -B tools/browser/air.py macbook-air "$PAIR_SOURCE" 7 deck "$gallery/no-shadow" --width 1280 --height 832 --dpr 2 --uncapped --omit shadows
```

Try shading changes before spending a build on them. `--patch` takes a JSON
object of named versions, each an array of `[from, to]` pairs of exact text in
the translated shaders. One run links every version and switches between them
every 48 frames in a shuffled order. Savings are averaged within each cycle
of the list and carry a standard error, because a warm fanless Mac slows
between runs. Include a version that changes nothing to see the noise.
A version can instead leave draws out, such as `{"pass": "sun", "min": 90000}`
for the largest shadow casters. Use `{"pass":"eye","depth":false,"shader":"_LabRipple"}`
to leave out colour draws whose vertex or fragment source contains that exact
text. Check the matched sources as more than one material can share a sampler.
The options are listed in `isolate.mjs`.
The run fails if a pair matches nothing. `shaders.json` holds the original
text. Use `--uncapped`. The run's overall frame times mix every version and
never count as the game's performance.

For a check of the compiled district vertices, capture the deck with a
patch file containing only `{"same":[]}`. Use the shaders from that run
with the browser installed by the checks above.

```sh
./lab turn browser -- env PLAYWRIGHT_BROWSERS_PATH=0 node tools/browser/paving.mjs "$OUTPUT/shaders.json"
```

The test reads clip positions with WebGL 2
[transform feedback](https://developer.mozilla.org/en-US/docs/Web/API/WebGL2RenderingContext/transformFeedbackVaryings).
With identity matrices, the old path must sink 22 cm under a hall, 16 cm
under the flooded court and zero in the open. The same corner a little higher on a
wall must stay put. Keep the wind on for leaves, flags and cords. Check the
colour, depth and shadow programs together. The check uses SwiftShader
and does no timing.

Check the same deck capture for continuity between the sky and its
reflections. The test checks that the broad cloud samples on the view
and light rays request magnification after translation. Check the
[cloud lighting in motion](../../docs/performance.md#from-triangles-to-shaded-pixels)
on hardware too. The test intercepts the dome coordinates just before the
sky texture read with no cloud displacement. It compares 65,536 rays
with the angles of the original quadratic rows, including both poles
and rays on either side of the horizon. The helper uses
[Chebyshev interpolation](https://www.chebfun.org/docs/guide/guide04.html)
to approximate the final coordinates. The test file gives the functions
and nodes used to reproduce both polynomials.

```sh
./lab turn browser -- env PLAYWRIGHT_BROWSERS_PATH=0 node tools/browser/sky.mjs "$OUTPUT/shaders.json"
```

For the final scene copy use the same patch file on Auto with
`--mode detail` and a non-square window. Keep the loading frames.
The probe marks the translated shader with `sceneCopy` from its source.
Check its link against the first shadow atlas, including on a device
where Auto holds full resolution throughout the run.

```sh
./lab turn browser -- env PLAYWRIGHT_BROWSERS_PATH=0 node tools/browser/resolve.mjs "$OUTPUT/shaders.json" "$OUTPUT/frames.json"
```

This compares a moving pattern at each sixteenth from 87.5% down to
37.5% with the native pattern in linear light. It also checks an
edge, a flat colour and opacity. Inspect a real Auto run at or below
87.5% scale. Expect one copy from the small
scene to the canvas before the overlay. Check the scene orientation and
the native resolution of the interface after resizing.

Add `--crowd` for the stress scene: ten times the plants, small buildings,
lamps, residents and animals, repeated around the originals. Ground, sea and
large streets stay single. Only a private validation build contains it.
`flight01` to `flight06` follow a fixed 32 second camera path over the seed,
so the same flight with and without `--crowd` makes a repeatable pair.
In any build F3 opens a frame meter.

Use `--quality high` on both players for a fixed-resolution comparison.
Other choices are `low`, `medium`, `auto` and `ultra`. The driver uses the
Settings slider and saves its image. Without the flag it leaves the
player at its own default, High on older builds and Auto on current ones.
Check `trianglesByViewport` on a separate detailed run. A full-resolution
canvas alone cannot confirm which pixels the camera shaded.

For a reload test, change Auto to High, choose Done, reload the same
address and check the slider again. The launcher enables
[Unity's persistent data synchronization](https://docs.unity.com/en-us/engine/6000.5/manual/platform-specific/webgl/building-distribution/templates/web-templates-build-configuration)
for local preferences. Check the actual scene size on both sides of a
reconnection. The room keeps the chart and expedition separately.

Add `--minutes 10` to the `deck` route to walk about for ten minutes and note
the game, script and buffer memory once a minute, after a collection.
Ahead of a flight the walk is not timed. A game day lasts 16 minutes, so
`flight06 --minutes 12` flies at night with the lamps lit.

Count the meshes, triangles and lamps mounted for a seed without a build.

```sh
./lab check scene --assets "$STREAMING_ASSETS" "$INGREDIENT_INDEX_SHA256" --seed 7
```

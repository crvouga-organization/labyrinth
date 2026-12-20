# Two browsers, one harbor

[The browser rehearsal](../../.github/workflows/deploy.yml) runs two independent
Chromium processes against the built WebGL game and its matching Linux server.
The production Worker handles the lobby, invitation, WebSockets and private
storage in Miniflare. A disposable local launcher takes the place of the
Cloudflare container scheduler. Chromium maps only the game host to a
loopback HTTPS listener with a temporary certificate pinned for this test.
The network namespace has no other interfaces. No public DNS, invitations,
persistent profiles or production credentials are needed.

Use an unprivileged Linux x64 account with Node 26, the .NET 10 SDK, Python 3,
OpenSSL and the approved namespace runner. Start in a clean project with a
[verified local build pair](../headless/README.md) in this checkout. For a
release candidate the protected job must first restore and verify both
artifacts and stage the public site. It rejects local validation packages.

```sh
npm --prefix platform/cloudflare ci --ignore-scripts --no-audit --no-fund
npm --prefix tools/browser ci --ignore-scripts --no-audit --no-fund
PLAYWRIGHT_BROWSERS_PATH=0 tools/browser/node_modules/.bin/playwright-core install --only-shell --no-remove chromium
python3 -IB tools/lobby.py
DOTNET_PROCESSOR_COUNT=2 dotnet build tools/checks -c Release --disable-build-servers -m:1
RUNNER_TEMP="$(mktemp -d)" bash .github/validation/loopback.sh --browser
```

The isolated job needs the actual Node and dotnet binaries on PATH. If a
launcher needs files under your home, put the installed tool directories
first. When a shared host advertises many CPUs under a small quota, use
`taskset` to give the job the CPUs it can use. SwiftShader otherwise creates
workers for every visible CPU and can stall a second browser. Frame rates
here describe software rendering only.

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
as above, then build the checks decoder. Install the locked Cloudflare
dependencies in the verified pair's Source directory. Use a trusted local
validation pair only. Put real Node, Python and dotnet binary directories
on PATH. The runner uses the same Linux network namespace as the rehearsal
and needs the same noninteractive sudo access for unshare.

```sh
./lab verify --contracts
npm --prefix "$PAIR_SOURCE/platform/cloudflare" ci --ignore-scripts --no-audit --no-fund
node --test tools/browser/{metrics,record}.test.mjs tools/checks/Presentation/audio-web.test.mjs
./lab check browser-frames --index "content/islands/$(cat tools/catalogue/islands.sha256)/islands.index"
tools/browser/capture.sh "$PAIR_SOURCE" 7 crossing "$HOME/.local/share/labyrinth/review/harbor-7"
```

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
The context and page clocks can disagree under CPU throttling. Keep the raw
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

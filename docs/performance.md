# Frame time on the M5 MacBook Air

The release requirement is **60 FPS sustained**, a **16.67 ms** frame budget,
on the player's Apple M5 MacBook Air. Measure optimized Metal gameplay at
the reviewed resolution and quality with the live mix. Cover four connected
players and a complete trip out and back. Keep the busiest harbor view,
the first turn into the works, a loaded shortcut and the homecoming in the
measurement. A good average can hide an unplayable street.

## Measure the browser game

Keep the Air offscreen with speaker output muted until the player schedules
a display test. Use the [WebGL rehearsal](../tools/browser/README.md#profile-the-web-player-on-a-linked-m5-air)
with a matching private player and authority. Time the complete trip with
the captain on the M5 and three guests on the controller. Verify Chrome's
actual WebGL renderer, drawing buffer, CSS viewport, device pixel ratio,
seat count, chart digest, admission, stow and six-second tail. Repeat the
same seed, route and guests on both revisions. Include a separate detailed
pass for CPU, GPU and geometry, then record pictures and the live mix.

Group arrival intervals by action as well as across the whole trip. Count
missed 60 Hz slots by rounding each difference of successive draw-bearing
animation timestamps to the nearest number of refreshes and subtracting
one, bounded below by zero. A callback can arrive late and still submit
before the next refresh. Keep the raw late arrivals and the animation
timestamps. An exact five-second window can contain 299 intervals after
boundary jitter. Report its count and crossing time alongside the missed
slots. Offscreen tests cannot verify display scanout or input-to-photon time.

The browser's CPU span covers the animation callback that submitted draws.
The GPU span begins at the first draw and ends when that callback finishes
submitting work. Reject disjoint or pending results. Keep their actual
sample counts. Triangle totals include shadow and screen passes. Inspect
the viewport sizes carrying geometry to distinguish internal 3D resolution
from UI and canvas dimensions. Chrome heap figures exclude GPU memory and
do not describe the entire WebAssembly process.

### Check the scene resolution

The Web player sets the [Universal Render Pipeline render scale](https://docs.unity.com/en-us/engine/6000.0/manual/render-pipelines/universal-render-pipeline/urp-reference/universalrp-asset)
when the camera dimensions change. Through 5.76 million pixels, the scene
uses the whole window. Above that budget it multiplies both dimensions by
the square root of budget divided by area, up to 0.95. The pinned renderer
discards smaller departures from full size. A 5120 × 2880 canvas should
have a 3200 × 1800 scene, the ordinary shadow passes and full-size UI.
Check the actual geometry viewports on a detailed run. Do not infer them
from the canvas dimensions. Report the 5K control separately from
equal-resolution comparisons. The rule never reads the route, FPS, device
model, benchmark or UA. Leaving the district restores the prior scale.

## Rehearse a private player package

Keep M5 Air tests offscreen and silent until the user schedules onscreen
testing. With a verified [validation package](../tools/player/README.md)
for this commit, use a fresh session to check the measurement path.

```sh
./lab review --seed 7 --crew 4 --offscreen --silent --clip 0:30 --warmup 5 --timings-only
```

This runs a short stationary sample. It starts a loopback authority and
four independent player processes on one machine. Each renders offscreen.
The runner requests 1280 × 720. Report the dimensions actually observed.
For an input trial, supply `--actions` with a recording made for the chosen
seed and four seats. Remove the clip limit for a full trial. The portable
journey's two-seat recording cannot drive four players.

`--timings-only` omits picture and stereo capture. Repeat the same inputs
separately with capture enabled to see the cost of readback, encoding and
recording. Exclude unrelated GPU work, compiles and other captures. Keep
the ARM64 Linux Studio, portable CPU studies, offscreen runs and validation
packages in separate result sets. None establishes release performance.

## Read the trace

[The evidence collector](../tools/player/evidence.py) uses monotonic
timestamps between seated render callbacks. These intervals can reveal a
stall. They cannot prove when a frame reached the display.

- Startup runs from process launch to detection of the readiness file,
  polled every 50 ms. Record creation, loading and reconnect delays separately.
- Default warm-up is five seconds for a voyage and zero for a clip. Record
  the chosen exclusion and the complete measured duration. Preserve the
  startup trace even when excluded from steady play.
- Report the frame count, nearest-rank p50, p95, p99 and maximum interval
  in milliseconds, intervals over 16.67 ms, stalls of at least 50 ms and
  the slowest complete five-second window. Keep its start time and frame
  count. Mark a missing full window or unavailable counter as unmeasured.
- Retain CPU and GPU spans separately with their timestamps. They can
  overlap and arrive late. Correlate a hitch with the view, contacts,
  allocation or collection work and authority tick. Check the 30 Hz
  simulation against its own 33.33 ms budget.

## Compare before and after

Record the exact revision, build and content identity, hardware, OS, power
and thermal conditions, display mode, refresh rate, physical pixel dimensions,
render scale, quality, Metal device and audio mode. Match the route, light,
weather, inputs, player count and distribution of clients and server.
Change one cause and repeat. Show differences and worst windows for both
runs, including failures and spikes.

For the scheduled release review use the actual optimized build, verify the
four seats, camera movement, physical return and at least six seconds after
banking. Check input response and presentation on the display. Report the
measurement method and any missing evidence alongside the numbers. Reducing
quality or shortening the route changes the comparison.

Consult Unity's [FrameTiming fields](https://docs.unity.com/en-us/engine/6000.7/script-reference/unityengine/frametiming)
and [profiler counters](https://docs.unity.com/en-us/engine/6000.7/manual/analysis/profiler/counters-reference)
when interpreting support, and Apple's [Metal guidance for Apple silicon](https://developer.apple.com/videos/play/wwdc2020/10632/?time=1187)
when investigating rendering cost.

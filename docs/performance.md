# Native frame budget

The release floor is **60 FPS sustained on the M5 MacBook Air** in the actual
game. Preserve visual quality and the shared rules. Run a full four-player
round trip, including the busy waterfront, the interior and the return.
Inspect the worst five seconds, isolated hitches and input response. A fast
average can hide a slow market or an expensive first turn.

## Reproduce

Use the same checkout and content as the player build. An installed version
can be tested with `--game /path/to/installed/version`. Run one GPU trial
at a time. Exclude capture, compiles and unrelated GPU jobs.

```sh
cargo build --release --locked -p client -p server --features client/remote
python3 tools/desktop.py benchmark --seconds 60
python3 tools/desktop.py benchmark --seconds 306 --require-60
python3 tools/desktop.py benchmark --seconds 306 --retina --require-60
python3 tools/desktop_bench.py path/to/before.json path/to/after.json
```

The quick check covers the approach and village. The long commands use the
same seed 7 four-player walk. One real renderer drives the foreground player.
Three independent connections join the same private authority. Use `--solo`
to isolate the cost of the other players. The authority and save are local
and temporary. Check the log for the final tick, `won=true`, the four
connections and shader or adapter errors before calling a trip successful.

The default renders at 1280 × 720 physical pixels. `--retina` renders at
2560 × 1440. Both use a GPU texture, the gameplay camera, lighting, shadows,
anti-aliasing and tonemapping. No game window or sound device opens. The
simulation and audio mixer continue to run. Offscreen results omit window
presentation and compositor pacing. The offscreen renderer waits for the
previous frame's GPU submission after submitting the current one. This
keeps work in flight bounded without a swapchain and allows one frame of
overlap. Discard older unbounded timing runs when comparing throughput.

The comparison reads the measured camera settings, adapter and route from
both reports. Use matching instrumented builds on the same physical machine.
Check the reported shadow resolution, distance, cascade count, antialiasing,
HDR, depth prepass and tonemapping before comparing the worst intervals.
Changes to rendering settings such as enabling a depth prepass are separate
experiments. Record the changed setting and compare those logs directly.

Use the following command in a dedicated interactive desktop session to
measure actual presentation. It opens a game window and plays sound.
Keep it focused and record the physical viewport reported by the client.
Compare like sizes, since macOS may scale a window in logical points.

```sh
python3 tools/desktop.py benchmark --seconds 306 --onscreen --require-60
```

Treat other machines and CI as regression checks. Keep each rendering
mode separate. A Studio or Linux result cannot qualify an Air release.
Apple GPUs can perform hidden-surface removal within a tile. Keep opaque
materials free of alpha discard. Test any added depth pass on the actual
Air before accepting it, even when a desktop Radeon benefits. See Apple's
[Metal guidance for Apple silicon](https://developer.apple.com/videos/play/wwdc2020/10632/?time=1187).

## Read the evidence

Keep the matching `.local/review/harbor-*.json` and `.log` together. Include
revision and local changes, asset hashes, hardware, OS, adapter, power mode,
resolution, player count and route in comparisons. Repeat warm trials to
expose sustained thermal slowdowns. Review the same views at walking speed
with the live mix in a separate run.

* `room_ready_ms` measures loopback room startup. `client_ready_ms`
  measures process launch through 20 frames with an acknowledged room.
  `first_render_after_join_ms` starts after joining and ends at the first
  renderer diagnostics. Both markers can precede complete asset loading.
  Check actual visibility and responsiveness on the desktop. Linux and
  macOS report the client's peak resident memory
  in bytes when it exceeded all previously completed helper processes.
  The authority is still running at measurement time. Missing values mean
  this run could not isolate a peak. GPU allocations are not measured
  separately.
* `LAB_FRAME_COST=1` records the Bevy real-time frame interval after two
  seconds of warmup. `lab_frame` lines are consecutive five-second windows
  and a final remainder. `lab_frame_total` includes the whole warmed run.
  Times are milliseconds except for fields ending in `_s`.
* FPS is the count divided by elapsed time. Compare p50, p95, p99 and max.
  `missed`, `over33` and `over50` count intervals strictly over 1/60, 1/30
  and 1/20 second. `rolling_fps` is the worst five seconds ending on any
  warmed frame boundary. `rolling_start_s` locates its start relative to
  warmup. Check the whole interval and the rolling result so a dip cannot
  hide across two windows. Report every missed budget even on a passing run.
* `players` is the lowest connected count. `resized=1` invalidates the run.
  Each window ends at the reported tick, world `x`, `z` in metres and
  `yaw` in radians. Compare the first turn and return through the same
  area. Inspect individual `slow` lines for frames over 50 ms.
  `worst_hitch` retains the longest such interval with its tick and position.
  When available, `crossings` gives terrain residency by tick and tile
  centre. Match repeated centres to inspect first-visit upload cost, peak
  bytes per frame, time until ready and cumulative cache hits.
* `cpu_p*` measures Bevy's main schedule from First to Last. `camera_gpu_p*`
  spans the camera graph on the GPU, including shadows, scene drawing and
  post-processing. It excludes presentation. `gpu_p*` narrows that view to
  the opaque and masked draw pass. Draw-pass timestamps are used where
  supported, with command boundaries on stage-only GPUs. Inspect
  `camera_gpu_n`, `gpu_n` and the diagnostic paths in the log. Zero samples
  means unavailable. GPU results can arrive a few frames late. Compare
  distributions, check that the camera interval covers its constituent
  draw pass and never add overlapping times.
* `queue_wait_p*` measures how long the offscreen render thread waited for
  the preceding submission to complete. A low value can mean the GPU was
  already finished. A high one warrants investigation of the render queue
  and scheduling. This CPU wait overlaps other work. Keep it separate from
  GPU execution even when Metal reports zero usable timestamp samples.
  `queue_wait_n` counts fresh observations. Onscreen runs omit this wait.

The [Bevy headless example](https://github.com/bevyengine/bevy/blob/v0.17.3/examples/app/headless_renderer.rs)
informs the windowless path. The terrain cache borrows incremental updates
from [geometry clipmaps](https://developer.nvidia.com/gpugems/gpugems2/part-i-geometric-complexity/chapter-2-terrain-rendering-using-gpu-based-geometry).
The water separates geometric swell from finer moving detail following
[Mark Finch's water rendering approach](https://developer.nvidia.com/gpugems/gpugems/part-i-natural-effects/chapter-1-effective-water-simulation-physical-models).

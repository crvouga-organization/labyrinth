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
python3 tools/desktop.py benchmark --seconds 15 --mix
python3 tools/desktop.py benchmark --full
python3 tools/desktop.py benchmark --full --mix --require-60
python3 tools/desktop.py benchmark --full --require-60
python3 tools/desktop.py benchmark --full --retina --require-60
python3 tools/desktop_bench.py path/to/before.json path/to/after.json
```

Use `--full` for a 510-second trial on seed 7 of the 38-world pack.
The two-second warmup leaves about 508 seconds of measured frames. The
clock keeps running after a win. Compare `first_carry_tick`, `first_win_tick`
and `last_tick` at 30 ticks per second to see how much time was spent on
the return and how much followed the win. The first two ticks come from
the walk log, sampled about once a second. A win on the final frame may
precede the next sample.

The full check requires four connected players, movement in the rendered
view, a carry before victory, the secured Tideglass and the local player
aboard at the end. The comparison rechecks that the frame windows cover
the warmed interval and account for every frame and missed budget. Keep
the same mode on both sides. Historical timed reports retain their original
win check. A short sample can diagnose frame time without proving the trip.

The quick check samples the opening minute of the same four-player walk.
One real renderer drives the foreground player.
Three independent connections join the same private authority. Use `--solo`
to isolate the cost of the other players. The authority and save are local
and temporary. Check the log for the final tick, `won=true`, the four
connections and shader or adapter errors before calling a trip successful.

The default renders at 1280 × 720 physical pixels. `--retina` renders at
2560 × 1440. Both use a GPU texture, the gameplay camera, lighting, shadows,
anti-aliasing and tonemapping. No game window or sound device opens. The
simulation runs in both modes. By default, offscreen runs skip audio
synthesis. Add `--mix` to run the listener and 48 kHz stereo game mix
silently. The benchmark writes the PCM blocks to the platform null sink
and requires a successful first block with no subsequent capture errors.
It excludes the playback device, output callback and compositor clock.
Compare the same `audio_mode` on each side. Older reports without this
field can still be compared with each other.

Offscreen results omit window presentation and compositor pacing.
The offscreen renderer waits for the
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
python3 tools/desktop.py benchmark --full --onscreen --require-60
```

Treat other machines and CI as regression checks. Keep each rendering
mode separate. A Studio or Linux result cannot qualify an Air release.
Apple GPUs can perform hidden-surface removal within a tile. Keep opaque
materials free of alpha discard. Test any added depth pass on the actual
Air before accepting it, even when a desktop Radeon benefits. See Apple's
[Metal guidance for Apple silicon](https://developer.apple.com/videos/play/wwdc2020/10632/?time=1187).

## Depth and foliage trials

The optimized client selects the depth prepass and occlusion culling on
RADV. Other drivers retain the original path. Isolate each stage using
`--depth off`, `--depth prepass` and `--depth cull` on the same executable.
Omit the option for the shipping driver policy. The corresponding
`LAB_DEPTH` values for development captures are 0, 1 and 2.

Both foliage passes use the same displaced vertex position, leaf mask,
mip level and eye vector. The first writes surviving depth. The second
shades the frontmost surviving fragments with an exact depth comparison.
Mark both position outputs [invariant](https://www.w3.org/TR/WGSL/#invariant-attr)
so the vertex programs agree. Keep the ordinary fragment discard on the
single-pass path. Compare thin branches, off-road cover and high-contrast
openings at player height in daylight and at night.

Activate GPU occlusion only when both mesh preprocessing pipelines are ready
and indirect drawing is supported. An incomplete cold start falls back to
the depth prepass. Check the measured `occlusion_n` against each window's
frame count. The benchmark rejects runs that change mode after warm-up.

## M5 MacBook Air offscreen study · 15 December 2026

The local `air24/harbor-1797369420513442000` report covers four players
on ID 7, Apple M5 Metal, Mac17,3, macOS 27.2.1, 1280 × 720, High/High
FXAA, TonyMcMapface, two 1024 px cascades to 36 m, HDR, depth prepass
and occlusion off. The optimized client and server SHA-256 prefixes are
`fc843105b332` and `d4ace848f4e3`. This earlier offscreen harness did
not request a mix. It has no per-stage stall trace or usable GPU timings.

After two seconds of warm-up the 508.223 s sample averaged 355.749 FPS.
The lowest rolling five seconds were 257.362 FPS starting at 85.259 s.
Of 180,800 frames, 48 exceeded 16.67 ms, 18 exceeded 33.33 ms and eight
exceeded 50 ms. Frame p50/p95/p99 were 2.827/4.355/5.475 ms. The
corresponding main CPU values were 1.286/2.118/2.438 ms and CPU queue
waits were 0.001/1.384/2.606 ms. The first logged carry was at tick 7,743
and the first logged win at 13,623. The treasure was secured aboard at
15,301. The mean includes about 56 seconds after victory.

The first renderer diagnostic arrived 2,456 ms after joining. The first
terrain set took 3,179 ms to become resident, with 5.84 MB uploaded.
Frames at ticks 74, 105 and 108 took 676, 1,035 and 65 ms. A later
8.21 MB crossing took 17 ms. Upload volume alone cannot explain the
startup pause. There were also three frames above 50 ms near ticks
6,128–6,174 outbound and two near 12,411–12,412 on the loaded return.
The original trace cannot isolate pipeline compilation, scheduling or
GPU work. Presentation, controls and real device audio remain unverified.

## Radeon offscreen study · 15 December 2026

The two local reports `harbor-1797367127388781567` (off) and
`harbor-1797366522115999453` (cull) have identical executable and asset
digests. The client starts with SHA-256 `9aa1ae848e58`, the server with
`6057543dd78c`. These measurements precede the subsequent river, gate
joint and invariant-position changes. They isolate the depth modes.

Run `python3 tools/desktop.py benchmark --full --depth cull` followed by
the same command with `--depth off`. Both voyages used the Ryzen 9 9955HX
integrated GPU, Linux x86-64 RADV Vulkan, four players, 1280 × 720,
High/High FXAA, TonyMcMapface, HDR off and two 1024 px cascades out to
36 m. Each measured 508 s after a two-second warm-up. Both secured the
Tideglass and stayed aboard. The mean includes about 56 s after victory.

| Warm measurement | Off | Depth and occlusion |
|---|---:|---:|
| Frame p50 / p95 / p99 (ms) | 10.707 / 16.665 / 19.192 | 7.074 / 10.239 / 11.976 |
| Main CPU p95 (ms) | 3.463 | 3.345 |
| Camera GPU p95 (ms) | 16.599 | 9.218 |
| Opaque GPU p95 (ms) | 13.202 | 4.065 |
| Queue wait p95 (ms) | 13.433 | 6.689 |
| Over 16.67 ms | 2,455 of 49,175 | 24 of 71,250 |
| Longest frame (ms) | 29.334 | 30.292 |
| Mean FPS | 96.799 | 140.252 |
| Lowest rolling five seconds (FPS) | 53.978 at 359.4 s | 97.792 at 84.4 s |

The biggest change was in GPU work. The remaining cluster of misses
was on the outbound woodland road. Occlusion ran on all 71,250 warmed
frames. The client became ready after 401 and 553 ms respectively, with
peak RSS of 606 and 620 MiB. Only one pair was measured. Driver caches,
startup variance and sustained performance on the Air need separate trials.

## Studio offscreen study · 15 December 2026

`python3 tools/desktop.py benchmark --full --require-60` repeats the seed 7
four-player workload. This run predates the brass and bedding changes. The
local `island/island-rivers/motion/harbor-1797346815693341568` JSON and log
identify the untracked build by client and server SHA-256 prefixes
`b4e00071a759` and `3930e6f4f343`. The earlier bridge stall rules out a
before/after comparison. M5 Air gameplay on Metal remains unverified.

The M2 Max Studio ran Linux ARM64, Honeykrisp Vulkan (Mesa 26.2.4), 1280 × 720
offscreen, one sample, High/High FXAA, TonyMcMapface, HDR and depth prepass
off, two 1024 px shadow cascades out to 36 m. Room startup took 78.883 ms.
First render diagnostics arrived 574.638 ms after join. Client readiness
was unavailable.

| Warm measurement | Samples | p50 ms | p95 ms | p99 ms |
| --- | ---: | ---: | ---: | ---: |
| Frame interval | 69,171 | 6.997 | 11.702 | 13.949 |
| Main CPU | 69,171 | 1.541 | 1.986 | 2.249 |
| Camera GPU | 69,170 | 6.870 | 10.938 | 12.700 |
| CPU queue wait | 69,165 | 3.868 | 7.831 | 9.418 |

After 2 s warmup, 508.010 s averaged 136.161 FPS. All four stayed connected.
The log first showed carrying at tick 7,743 and victory at 13,623. Cargo was
secured aboard at 15,301. The mean includes about 56 s after victory. The
90 complete windows before the winning window averaged 129.089 FPS.

The worst rolling five seconds began at 83.719 s and averaged 74.978 FPS.
The longest frame took 25.280 ms. Of 20 frames over budget, 16 fell between
65.075 and 90.100 s outbound (z −320 to −226 m). Those five windows recorded
12.958–13.491 ms camera GPU p95 and 2.019–2.241 ms main CPU p95. The last
window had four misses with no terrain crossing. Opaque GPU timing had zero
usable samples, so the responsible draw pass remains unknown.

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
* `lab_miss` records every interval over 1/60 second, including startup.
  The `measured` flag preserves the same two-second cutoff used for the
  totals. In the JSON, `stalls.misses` pairs each clock endpoint with
  the `lab_render` graph and submission timestamps enclosing it. Simulation
  ticks can repeat or advance during a stall. An unmatched sample keeps
  its original tick, position, clock and duration.
* In a matched render, `gap_ms` runs from the previous submission to the
  asset stage. It includes the previous marker, poll and log costs.
  `assets_ms`, `prepare_ms`, `pipeline_window_ms` and `graph_ms` follow
  in order. These are CPU wall-clock intervals. Main schedule time can
  overlap them. The pipeline window includes graph setup. Inspect the
  `lab_pipeline` variants becoming ready in the same frame before
  attributing a delay to compilation. The current marker and poll affect
  the next interval.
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

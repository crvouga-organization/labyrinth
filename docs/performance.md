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
presentation and compositor pacing.

Use the following command in a dedicated interactive desktop session to
measure actual presentation. It opens a game window and plays sound.
Keep it focused and record the physical viewport reported by the client.
Compare like sizes, since macOS may scale a window in logical points.

```sh
python3 tools/desktop.py benchmark --seconds 306 --onscreen --require-60
```

Treat other machines and CI as regression checks. Keep each rendering
mode separate. A Studio or Linux result cannot qualify an Air release.

## Read the evidence

Keep the matching `.local/review/harbor-*.json` and `.log` together. Include
revision and local changes, asset hashes, hardware, OS, adapter, power mode,
resolution, player count and route in comparisons. Repeat warm trials to
expose sustained thermal slowdowns. Review the same views at walking speed
with the live mix in a separate run.

* `LAB_FRAME_COST=1` records the Bevy real-time frame interval after two
  seconds of warmup. `lab_frame` lines are consecutive five-second windows
  and a final remainder. `lab_frame_total` includes the whole warmed run.
  Times are milliseconds except for fields ending in `_s`.
* FPS is the count divided by elapsed time. Compare p50, p95, p99 and max.
  `missed`, `over33` and `over50` count intervals strictly over 1/60, 1/30
  and 1/20 second. `--require-60` checks the whole interval and each complete
  five-second window. Report every missed budget even when that check passes.
* `players` is the lowest connected count. `resized=1` invalidates the run.
  Use tick and position logs to revisit the slowest section and inspect
  individual `slow` lines for frames over 50 ms.
* CPU percentiles measure Bevy's main schedule from First to Last. GPU
  percentiles measure the main opaque pass, including its masked foliage.
  The profiler uses draw-pass timestamps where supported and attempts a
  command-boundary interval on stage-only GPUs. Inspect `gpu_n` and the
  diagnostic path in the log. Zero samples means unavailable. Neither span
  represents the complete frame, and overlapping spans must never be added.

The [Bevy headless example](https://github.com/bevyengine/bevy/blob/v0.17.3/examples/app/headless_renderer.rs)
informs the windowless path. The terrain cache borrows incremental updates
from [geometry clipmaps](https://developer.nvidia.com/gpugems/gpugems2/part-i-geometric-complexity/chapter-2-terrain-rendering-using-gpu-based-geometry).
The water separates geometric swell from finer moving detail following
[Mark Finch's water rendering approach](https://developer.nvidia.com/gpugems/gpugems/part-i-natural-effects/chapter-1-effective-water-simulation-physical-models).

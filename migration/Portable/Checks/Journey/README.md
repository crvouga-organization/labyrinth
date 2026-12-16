# Expedition checks

Run these from the repository root with a Release build of the portable checks.

```sh
dotnet run --project migration/Portable -c Release -- journey --seed 7 --actions --replay
dotnet run --project migration/Portable -c Release -- journey --sweep
```

The first command surveys the requested unsigned seed and its successor, then
has two players travel out and back twice. The sweep runs pairs starting at
0 through 33, the unsigned wrap and two additional large seeds. Route failures
include the island, stage and tick. The sweep collects failures without
overwriting a single-pair recording.

The shared driver accepts a chart, a contact factory and an optional observer.
It feeds ordinary commands to Expedition and observes each primary timeline
operation after it completes. Comparisons branch from checkpoint bytes with a
fresh VillageLife and contacts. They never contribute commands to the recording.

Add `--overnight` to a single-pair run to keep a separate carrier awake
outside each entrance. The check waits for the entrance to close, reloads
during the night and again at dawn, then carries the load through the
shortcut both ways. The clock advances by ordinary fixed steps throughout.

## Recordings

Single-pair runs write version 1 JSON to `.local/review/journey-<seed>-v1.json`.
The header records chart identity, contact implementation, tick rate and eye
height. The frames include joins, leaves, reloads and accepted fixed steps.
Use the continuous step count when lining up input with island-local ticks.
An incomplete run retains its frames and reports `complete=false`.
Completed recordings can include a `legs` array with floor, travel, banking
and checkpoint measurements. Route comparisons contribute measurements
only. A zero `nextDayTicks` indicates that the optional night was skipped.

The eye is the first sailor's foot position plus 1.6 m and the sailor's
input angles, before any camera effects. The cargo position uses the centre of
the base in metres. Its yaw is the upright body's yaw in radians. Cargo has no
pitch, so the shared view field is always zero there. For presentation,
`PlaySnapshot.Cargo` provides the pose and visibility. `ViewFrame` interpolates
visible poses between steps unless grip or holder changes. The eye and cargo
belong to the chart and authority revision that produced the recording.

`--actions` also writes ordered CSV for a launcher with two seated players.
Tick and seat start at zero. An omitted row means no movement or action, with
the last gaze and selected slot. The CSV omits lifecycle operations. The last
row preserves the quiet tail after the second payout. `--replay` reads the
JSON back from disk, verifies eye and cargo poses and ownership on the way to an
identical final checkpoint, and separately checks the optional CSV with both
players continuously present.

## Independent checks

The bypass search floods quarter-metre squares with diagonal connections.
It omits slope, water, trees and masonry too low to trust along the approach.
It checks the shutter sills across the width and depth of each opening.
The second search counts one-square-metre samples with a 0.31 m body margin,
at least 0.5 m above sea level and four-way steps of at most 0.61 m per metre.
A sample counts only if reached through the main opening alone and inside the
sealed upper court. The threshold is 4,096 m². The area is a plan estimate.

From the same checkpoint after lifting the load, the driver times the walk
through the main lock and the shortcut to the same spot outside the entrance.
It restores again and carries the load back through the shortcut. It checks
lateral and overhead clearance for both bodies as each crosses a threshold.

## Scope

The portable contact fixture bounds travel against the surveyed terrain,
structures, gates and supports. It approximates contact response and has no
rigid-body solver. Run the Journey Edit Mode test with Unity Physics to verify
the physical walk. Neither the portable trace nor a successful command replay
establishes frame time, rendering quality or audio quality.

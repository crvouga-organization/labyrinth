# Measure a packaged room on Linux

Use an existing verified x86-64 Linux validation server, its private
`build.json` and `identity.json`, and an independently checked package digest.
Run on a local machine with .NET 10, cgroup v2 and a systemd user manager
that supports transient services with delegated CPU and memory controllers.
Use an empty output path outside the package and report directories.

```sh
python3 -IB tools/benchmark/room.py \
  --server "$VERIFIED_SERVER" --package-sha256 "$VERIFIED_PACKAGE_SHA256" \
  --identity "$VALIDATION_IDENTITY" --report "$VALIDATION_BUILD_REPORT" \
  --seed 16387963718682120241 --seconds 30 --output "$NEW_PRIVATE_OUTPUT"
```

Without an island option the driver draws a fresh unsigned 64-bit ID.
Generated runs reject bundled IDs. Every compared tier gets the same
requested seed and fresh room and client roots.

Use `--bundled` in place of `--seed ID` to exercise the lobby's blank seed.
The server picks from its shipped collection. Each run can draw a different
island. All four guests verify the packaged index, mount both pages and
agree on the selected seed, byte count and digest. Each tier records the
actual draw.

Use `--restore-bundled 4` for a repeatable cold restore. Choose any ID in
the verified package. Before timing, the matching Crew tool opens a new
bundled room with the portable survey contacts and reopens its tick-zero
save. Each tier gets a private copy with no guests, tickets or claims.
All four guests must agree with the prepared ID, chart digest and size.
The `restored` entry in `run.json` records both landfalls, the index,
chart and simulation digests, and the save digest. A new invocation draws
a fresh room history, so compare the chart and payload digests across runs.
This measures restoration, excluding preparation. Use `--bundled` to time
a fresh draw or `--seed ID` to include a new survey.

Use `--first basic --last basic` to isolate a tier. The default sequence stops
at the first functional pass. The driver never opens a hosted room or calls
a provider API. It makes no changes to the supplied product.

For a scheduling comparison, repeat with `--control`, the same explicit seed,
duration and build, and a new output path. This run pins just the server to
two allowed logical CPUs, reads back its affinity, and sets no CPU bandwidth
quota. It uses 4 GiB of memory and the 8 GB disk budget.

For a matched test under the original tier limits use `--processors 1` or
`--processors 2` in place of `--control`. This restricts only the server
child before launch, taking IDs from the allowed Linux CPU mask. The observer
checks the child's actual mask and records it in `serverLogicalCPUs`. To test
Unity job scheduling independently, add `--job-workers 1` or `--job-workers 2`.
Without these flags, a capped tier uses the normal process placement and
Unity defaults. Keep the same package, seed and measurement duration for
each comparison. The local CPU mask does not establish scheduler behavior
inside the hosted container.

| Tier | CPU per 100 ms | Memory | Disk budget |
| --- | ---: | ---: | ---: |
| lite | 6.25 ms | 256 MiB | 2 GB |
| basic | 25 ms | 1 GiB | 4 GB |
| standard-1 | 50 ms | 4 GiB | 8 GB |
| standard-2 | 100 ms | 6 GiB | 12 GB |

## Isolation and measurements

The driver verifies the package tree, build identity, content inputs, assembly
set, charts and assets. It compiles the matching production client sources
from that exact Git revision with no package feeds. A temporary user service
creates a child cgroup exclusively for the packaged server. It reads back
`cpu.max`, `memory.max` and `memory.swap.max` at both ends of the run and
checks placement. It requires no administrative privileges. The observer
and four independent client processes stay outside those limits.

The server runs through the developer launch arguments with `--serve`,
`127.0.0.1:0`, private roots, no display and no audio. Startup measures process
launch through the atomic ready file, after world creation and checkpoint
publication. The startup targets remain 120 seconds for a generated room
and 12 seconds for a bundled island. The Worker keeps a bundled connection
open for up to 30 seconds so crews can still reach a slow room. The local
observer keeps waiting up to 120 seconds in either case so a slow bundled
start still yields a gameplay measurement. A late startup fails the
screen even if every later interaction succeeds. Package verification warms
the host's filesystem cache. No prior generated room or guest cache is reused.
Disk is a comparison of allocated package blocks and sampled room usage to
the tier budget. The benchmark does not impose a filesystem quota.

Each guest negotiates its own socket, validates the chart and decodes the real
snapshots. After the three-second warm-up, all four pace on deck and call
at staggered intervals. Each sender matches the call to the acknowledged tick,
position, height and level. Every other guest must see its contact sequence.

The next four seconds are a separate queue probe. Seat zero withholds new
commands for 15 intervals while continuing to receive replies. The other
clients keep sending at 30 Hz. Each connection compares its last 60 measured
acknowledgements with 60 for inputs sent at least 500 ms after its last
measured input. `pauseTargetMs` gives the requested pause. `sendGapMs` is
the actual spacing between the last measured and first subsequent sends,
including the ordinary frame interval. `laterInputs` counts additional commands
issued before an acknowledgement arrives. It does not locate the queued
commands in a particular component.

Seat three then disconnects. After the other three see the departure, the
same client rejoins from a verified chart cache with its in-memory ticket.
It must recover the same seat and acknowledgement and advance again on
every peer. Temporary packages, rooms, charts and guest traces are removed.

`run.json` binds the source files, product, revision and settings. Each
attempt has a separate JSON result. The functional screen requires startup,
four independent seats and complete delivery, simultaneous movement on at
least 90% of samples, shared calls, observed rejoin, clean shutdown, no
out-of-memory kill, disk within budget and both tick and acknowledgement
rates within 1% of 30 Hz on the low side. A failing attempt is retained.

## Limits

RTT runs from handing a command to the production sender through decoding
its acknowledgement. It includes queuing and tick scheduling. The interval
distributions and wall-clock tick deficit are client observations. A tick
missing from every reply may still have executed. Neither observation can
establish native simulation CPU time per tick. Cgroup peak memory and CPU
include the server's children. Counts of throttled periods indicate quota
pressure. The observer samples the server main thread's Linux scheduler
counters and the cgroup about every 4 ms. `worstIntervals` correlates gaps
between decoded replies with CPU use, runnable wait and quota throttling
using the first counter sample at or after each endpoint. Those intervals
can include more than one tick. For the local file store, compare these
intervals and their tick numbers to `checkpointChanges`, in milliseconds
from the start of warm-up. This samples the first visible temporary file
and replacement of the checkpoint. Brief writes can fall between samples.
It cannot time an individual flush or account for Worker, Durable Object
and external network latency. A functional pass cannot demonstrate hosted
responsiveness, production readiness or browser frame rate.

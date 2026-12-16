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

Omit `--seed` to draw a fresh unsigned 64-bit ID. The driver rejects bundled
IDs. Every compared tier gets the same seed and empty room and client roots.
Use `--first basic --last basic` to isolate a tier. The default sequence stops
at the first functional pass. The driver never opens a hosted room or calls
a provider API. It makes no changes to the supplied product.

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
publication. The seeded deadline is 120 seconds. Package verification warms
the host's filesystem cache. No prior generated room or guest cache is reused.
Disk is a comparison of allocated package blocks and sampled room usage to
the tier budget. The benchmark does not impose a filesystem quota.

Each guest negotiates its own socket, validates the chart and decodes the real
snapshots. After the three-second warm-up, all four pace on deck and call
at staggered intervals. Each sender matches the call to the acknowledged tick,
position, height and level. Every other guest must see its contact sequence.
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
pressure. The local file store excludes Worker, Durable Object and external
network latency. A functional pass cannot demonstrate hosted responsiveness,
production readiness or desktop frame rate.

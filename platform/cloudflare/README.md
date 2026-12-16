# Labyrinth rooms

One [Worker](wrangler.example.json) named `labyrinth` serves
`labyrinth.chrisvouga.dev`. Keep the `ROOMS` namespace, SQLite `Room`
class, pinned Container application `labyrinth-rooms-room` and D1
`TROPHIES` binding to `labyrinth-trophies` together. Moving any of these
can separate a returning crew from its progress.

Keep published changes in the [protected delivery workflow](../../docs/deployment.md).
The [configuration step](configure.mjs) compares the database identity,
tables and owner index with a fresh SQLite instance before touching the
[custom domain](domain.mjs). Its [D1 query](https://developers.cloudflare.com/api/d1/methods/query/)
reads only schema definitions. Missing or changed definitions stop delivery.
The three ordered [SQL files](schema/) also initialize private test databases.
Manage any production schema change separately with an authorized backup
and recovery procedure. Keep room names, owner cookies and return tickets
out of configuration files and logs.

## Lobby and invitations

Serve the [desktop lobby](../lobby/index.html) from the Worker's
[static assets](https://developers.cloudflare.com/workers/static-assets/).
The public files are `index.html`, `lobby.js`, `invites.js`, `style.css`,
`village.webp` and `_headers`. Delivery adds `/desktop/current.json`
after its own verification. Opening the site reserves no seat. The page
links to five standalone downloads. A missing asset falls through to
the Worker and returns 404.

`GET /api/rooms` establishes the host-only, HttpOnly owner cookie.
`POST /api/rooms` takes a name and an optional canonical decimal string
from `"0"` to `"18446744073709551615"`. D1 stores the exact text, the
owner hash, creation time and a random invitation ID. The creation
[rate limiter](https://developers.cloudflare.com/workers/runtime-apis/bindings/rate-limit/)
allows bursts of 20 per minute per connecting IP at an edge location.
It places no limit on saved rooms. Each active Container can incur charges.

Share only `https://labyrinth.chrisvouga.dev/#<id>`. The desktop deep link
is `labyrinth://join/<id>`. A private `.labyrinth` export carries the room
and the full decimal return ticket as two strings. Keep it off shared links,
logs and build inputs. Only the owner can call `DELETE /api/rooms/<id>`.
The room tombstones its writer, clears its chart and checkpoint, releases
connections and stops the Container before the directory entry is removed.
Earned cross-room trophies survive.

## One authority per active room

`GET /rooms/<id>/join` accepts a binary WebSocket upgrade for the configured
named expedition or an existing directory entry. Only the directory can
select the seed. Four reservations include pending upgrades. Concurrent
visitors share one startup. The Worker relays to `/room` on port 8080,
waiting up to 120 seconds for a seeded room and 12 otherwise. The
[Container timeout](https://developers.cloudflare.com/containers/api/durable-object-container/)
and an independent alarm stop an empty room after 60 seconds.
The authority owns the actual ticket, admission, game state and 30 Hz clock.

An [outbound intercept](https://developers.cloudflare.com/containers/configuration/outbound-traffic/)
sets up `LABYRINTH_STORE=http://store.internal` for exactly one room and
writer epoch. Public egress stays disabled. Supply `LABYRINTH_SEED` only
for an explicitly seeded room. A room without a chosen seed restores the
installed collection using the page ID and digest in its checkpoint.

| Private request | Contract |
| --- | --- |
| `GET /chart` | Full chart with length or 204 before publication. |
| `PUT /chart` | A seeded room publishes 1 byte through 64 MiB with an explicit length before saving. Identical retries return 204. A changed chart or unseeded upload returns 409. |
| `GET /checkpoint` | Return the exact bytes with length, or 204 for generation zero with no save. A missing or inconsistent committed generation fails closed. |
| `PUT /checkpoint` | At most 1 MiB. The leading little-endian u64 generation increases through 2^53 − 1. Only byte-identical retries can reuse a generation. |
| `POST /claim/<run>` | Decimal u32 voyage and a nonzero 16-byte ticket. D1 deduplicates the room, voyage and SHA-256 of the original ticket. |

The Worker streams charts as 512 KiB SQLite parts. One final length write
publishes them. An interrupted upload cannot expose a partial chart.
The authority saves pending recipients before claiming. After an ambiguous
response it can resend the same bytes, including after a restart. A 409
fences a stale writer or conflicting save.

The [room contract](room-contract.json) binds protocol 14, generator 2 and
schema 1. A cold guest checks the offered history, build and SHA-256 of the
entire chart. Raw DEFLATE packets carry up to 32 KiB and an eight-byte
length. Acknowledge every 32 packets. A cache hit still requires agreement
on the digest before the seat proposal and confirmation. The inbound
player limit is 256 bytes.

## Check the Worker offline

From the repository root with Node 26 and Python 3, run

```sh
npm --prefix platform/cloudflare run test:offline
```

These checks use built-in modules, in-memory SQLite, a loopback HTTP
callback and disposable fixtures under `platform/cloudflare/target`.
They exercise the Worker, owner cookie, D1 tables, four pending
reservations, chart publication, writer replacement, claims and deletion.
The [diagnostic guest](room-probe.mjs) accepts an already-open socket.
Fixed transcripts check v14 framing, cache agreement, seat confirmation
and snapshot repair with opaque chart and frame bytes. This suite does
not launch the game or Miniflare.

Pull requests also run the [Worker integration suite](worker.integration.test.mjs)
on Linux with the locked Node dependencies. It uses local Miniflare, D1,
Durable Objects and WebSockets to exercise room ownership, invitations,
storage, revocation and recovery after eviction. It needs no service account
or native game. Run from the repository root with Node 26.

```sh
python3 -IB tools/lobby.py
npm --prefix platform/cloudflare ci --ignore-scripts --no-audit --no-fund
npm --prefix platform/cloudflare run check
npm --prefix platform/cloudflare run test:worker
```

## Stage a dedicated server

Use the complete Unity Linux x64 Dedicated Server from the exact checkout
revision, with its matching `.local/headless/server.json` receipt. For a
private validation handoff, keep the [verified archive and receipt](../../.github/validation/README.md)
together. Verify the archive digest against both the builder's independent
output and the receipt before extraction on the isolated test runner.
The archive has a top-level `Server/` directory. Preserve executable bits
and internal links when extracting it under a clean `Builds/`. Keep the
verified Burst library inventory in the receipt.

```sh
npm --prefix platform/cloudflare run stage
```

The [stager](server_image.py) checks the Git revision and input trees,
editor, package lock, build identity, server subtarget, executable, runtime,
assemblies, island catalogue, ingredients and [complete package digest](../../tools/player/package.py).
It verifies the exact [Dockerfile](Dockerfile) and [allowlist](.dockerignore)
before publishing a private `platform/cloudflare/target/server-<digest>`
context containing those two files and `Server/`. A prior staged copy
cannot substitute for a missing or changed source. The [configuration step](configure.mjs)
selects that context's Dockerfile for the existing Room image. It keeps
the service bindings and the checked-in template intact. A validation
build cannot be published.

## Exercise hosted recovery

Use an isolated Linux x64 test runner separate from the build machine.
Check out the exact SHA, stage the lobby in `platform/cloudflare/public`
and install the locked npm dependencies on that runner. In Actions the
following paths are independent of the step's working directory.

```sh
test "$(git -C "$GITHUB_WORKSPACE" rev-parse HEAD)" = "$GITHUB_SHA"
cloud="$GITHUB_WORKSPACE/platform/cloudflare"
npm --prefix "$cloud" run check
npm --prefix "$cloud" test
```

Run the last command in a network namespace with only loopback up.
The hosted server binds all interfaces on port 8080. The [native suite](test.mjs)
requires this isolation and the staged package. It uses the Worker's
actual private store via Miniflare and a separate loopback callback for
each writer. The seed comes from the room directory. Both an unspecified
seed and the unsigned maximum must survive process replacement and
Durable Object eviction with the same chart, checkpoint, history and
four tickets. The [crew probe](probe.mjs) checks content rejection,
the fifth join, advancing ticks and full snapshot repair. The test invokes
the room alarm directly after all four departures. Use `npm run test:native`
in this directory to run just the Miniflare and packaged server tests.

For local recovery tests, a build ID zero server with the exact
[native Editor pin](../../tools/player/build.py) can run in the same
loopback-only namespace. The test verifies a copy under
`target/loopback-<digest>/Server`. It has no image recipe. GitHub Actions,
image staging, smoke checks and deployment still require image receipts.

On an authorized Linux x64 Docker runner with the pinned Ubuntu base
already available locally, use `npm --prefix "$cloud" run smoke`.
The [image check](smoke.mjs) builds only the verified context. It runs
the unmodified entrypoint by immutable image ID as 65534, with a
read-only root and a 64 MiB tmpfs at `/tmp`. The separate [diagnostic
process](smoke-guest.mjs) uses the runner's standalone Node binary and
the Worker fixture. They share a loopback-only network with no published
ports. The server gets no host files. This check observes the real idle
exit after the four guests disconnect. Neither check contacts a hosted
room or establishes production readiness.

## Compare an isolated rehearsal

`python3 -B platform/cloudflare/promotion.py` reads a sanitized JSON
rehearsal report from standard input. The [fixture](test_server_image.py)
shows the fields. Supply authenticated format-2 desktop manifest summaries
and three independent inventories named `installed`, `reopened` and
`rechecked`. Capture the drained source, open isolated copies with C#,
then read the source again. Include counts, opaque key and ownership
digests, the original seed choice, chart and checkpoint digests, generation,
writer epoch, profile progress and ledger digest. Preserve never-visited
rooms and interrupted first publications. Record the candidate package
digest and observed runtime settings on the reopened copy.

The check requires a newer release, matched Apple Silicon and Linux x64
desktop identities plus every installed target, unchanged source data
and a fresh writer for each restored save. Unknown or incompatible state
blocks the check. This local comparison supplies no signing, conversion,
native launch or rollout authorization. Keep the published service in
place until installed transitions, authenticated artifacts, four-client
joins and restart have been verified under the protected delivery workflow.

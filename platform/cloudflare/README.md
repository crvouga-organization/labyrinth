# Labyrinth rooms

One [Worker](wrangler.example.json) named `labyrinth` serves
`labyrinth.chrisvouga.dev`. Keep the `ROOMS` namespace, SQLite `Room`
class, pinned Container application `labyrinth-rooms-room` and D1
`TROPHIES` binding to `labyrinth-trophies` together. Moving any of these
can separate a returning crew from its progress.

Keep published changes in the [protected delivery workflow](../../docs/deployment.md).
The [configuration step](configure.mjs) checks the database identity and
[custom domain](domain.mjs) before applying migrations. Keep room names,
owner cookies and return tickets out of configuration files and logs.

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

## Offline checks

From the repository root with Node 26 and Python 3, run

```sh
node --test --test-concurrency=1 platform/cloudflare/*.offline.test.mjs platform/cloudflare/domain.test.mjs platform/lobby/lobby.test.mjs
python3 -B -m unittest discover -s platform/cloudflare
```

These use built-in modules, in-memory SQLite and disposable files under
`platform/cloudflare/target`. The Worker, private callbacks and SQL run
against synthetic records. The [diagnostic guest](room-probe.mjs) accepts
an already-open socket. Its offline test supplies a fixed transcript and
opaque chart and frame bytes. This checks framing, cache agreement, ticket
recovery and the four-seat relay. It cannot validate a game chart, run a
simulation or prove native startup. The separate Miniflare suite uses
the locked dependencies and local bindings.

## Prepare a candidate without publishing

`python3 -B platform/cloudflare/server_image.py` requires the existing
`.local/headless/server.json` receipt and complete `Unity/Builds/Server`
directory. It checks the Git trees, editor, package lock, build identity,
server subtarget, executable, runtime, assemblies, catalogue and the
[shared package digest](../../tools/player/package.py). Only a verified
copy becomes visible under `platform/cloudflare/target/server-<digest>`.
The context contains `Server/`, the [pinned recipe](Server.Dockerfile)
and its allowlist. Keep the data directory, runtime and native libraries
together. The process runs as 65534 with no positional seed.

Use the emitted `runOptions` for an isolated smoke run with a verified
local image and a private store. The root filesystem must be read-only
with a 64 MiB tmpfs at `/tmp`. The image recipe alone cannot enforce those
mounts. Check the runtime settings independently. The configuration check
changes only the server image path in memory. No staging step changes
the deployment template, installed data or channel pointer.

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

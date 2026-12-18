# Labyrinth rooms

One [Worker](wrangler.example.json) named `labyrinth` serves
`labyrinth.chrisvouga.dev`, including `/play`. Keep the `ROOMS` namespace,
SQLite `Room` class, pinned Container application `labyrinth-rooms-room`
and D1 `TROPHIES` binding to `labyrinth-trophies` together. Moving any of
these can separate a returning crew from its progress. Browser rooms keep
their own tables and owner cookie on that same database.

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

Serve the [room lobby](../lobby/index.html) from the Worker's
[static assets](https://developers.cloudflare.com/workers/static-assets/).
The base public files are `index.html`, `lobby.js`, `invites.js`, `style.css`,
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
waiting up to 120 seconds for a seeded room and 30 seconds for a bundled
one. The [startup benchmark](../../tools/benchmark/README.md) still flags
a bundled launch over 12 seconds. The extra time lets a slow first start
finish without asking the crew to reconnect. The
[Container timeout](https://developers.cloudflare.com/containers/api/durable-object-container/)
and an independent alarm stop an empty room after 60 seconds. If the old
listener exits with new joins in flight, the waiting guests share one
replacement within the original deadline. A canceled join frees only its
own reservation. A failed new server cannot repeatedly restart from the
same request, and an established socket is never replayed.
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

## Browser player

The existing lobby offers **Play in browser** after a room is selected
when a verified Web player is staged. Its link is `/play/#<id>`. The room ID
stays in the fragment until the player connects to the same origin at
`/rooms/<id>/join`. A bare `/play/` offers the lobby. The page passes only
`--join` and the validated ID to the Unity loader. Room management, the five
desktop downloads and the ticket export remain available without a Web build.

From the project root, run `python3 -IB platform/cloudflare/web_player.py --validation`
for a private build. It verifies `Builds/Web` against `.local/headless/web.json`
and the current checkout, including the local Editor and Web module pins.
Build ID zero stages only under `platform/cloudflare/target/web-validation/public`.
The approved release path uses the same command without `--validation`. It
requires a positive build ID, a protected image receipt and the complete
package digest. It replaces generated lobby files in `public/` and preserves
`desktop/current.json`. Neither staging command deploys. The configuration
step reconstructs the approved static files before deployment and compares
the browser identity to the staged room authority, including the full
64-bit build ID. A lobby-only release uses `python3 -IB tools/lobby.py` as before.

The [Web stager](web_player.py) publishes the original loader with subresource
integrity, verified indexes and the eleven reusable ingredient files. The
authority provides the guest chart. No bundled island pages or private build
records enter the public directory. The checksummed gzip data, framework and
WebAssembly files become 8 MiB SHA-256-addressed parts. Each is smaller than
Cloudflare’s [25 MiB limit per static file](https://developers.cloudflare.com/workers/platform/limits/).
The [Worker](web.ts) serves the ordinary Unity file URLs through the
[asset binding](https://developers.cloudflare.com/workers/static-assets/binding/),
verifies each part before streaming it and preserves
[Unity’s gzip and MIME requirements](https://docs.unity3d.com/6000.0/Documentation/Manual/webgl-deploying.html).
Only the player gets [WebAssembly permission in its CSP](https://developers.cloudflare.com/workers/static-assets/headers/).

### Private browser session

On Linux x64, use matching validation builds of the server and Web player
from the same clean revision with the locked Node dependencies available.
Run `node platform/cloudflare/web-local.mjs` and open
`http://127.0.0.1:8787/`. Create a room or paste its invitation, then select
**Play in browser**. For another session with its own staged files, add
`--port 8788` or choose 8789, 8790 or 8791. The launcher uses noninteractive sudo only to create a
network namespace, enable loopback and drop all privileges. The Worker,
local D1, private store and packaged Linux server run as the caller in the
isolated namespace. An HTTP and WebSocket relay binds only 127.0.0.1 and
connects over a socket in a private temporary directory. Up to four rooms can
run concurrently. Each Durable Object gets its own loopback port and private
file store. Rejoining after the idle timeout reopens the same save. The
separate hosted recovery test exercises the outbound Worker store on port
8080. By default Ctrl+C discards these temporary rooms.

To keep a private playtest across restarts, use
`node platform/cloudflare/web-local.mjs --port 8790 --session harbor`.
Use 1–32 lowercase letters, digits, underscores or hyphens, starting with
a letter or digit. Stop with Ctrl+C and wait for the process to exit. Run the
same command with the same verified Web and server packages. Use the same
host and browser profile to recover the owner cookie and saved crew seat.
The launcher locks the named directory and refuses a different build or port.
Choose a new name for a new build.

The D1 room directory, Durable Objects, charts and checkpoints stay under
`$XDG_STATE_HOME/labyrinth/web-validation/harbor`, defaulting to
`~/.local/state/labyrinth/web-validation/harbor`. Keep this directory private
and outside the checkout. The launcher's temporary sockets and process
homes are removed on exit.

`npm --prefix platform/cloudflare run test:web` exercises the relay and
Miniflare with inert assets and a WebSocket echo. It needs neither
elevated access nor an Editor. The real player still needs its own browser
run before release.

Keep the same host through a session. Chromium [trusts loopback IP addresses](https://chromium.googlesource.com/chromium/src/+/refs/heads/main/net/base/url_util.cc#477)
for [Secure and host-only cookies](https://chromium.googlesource.com/chromium/src/+/refs/heads/main/net/cookies/cookie_util.cc#110).
The lobby sends only the [origin](https://fetch.spec.whatwg.org/#origin-header)
on same-origin room requests. HTTP 409 on creation means the owner cookie
was missing. Allow site data and try again. The next attempt repeats the
owner lookup before submission. HTTP 403 indicates an origin or site
mismatch. Never remove Secure or HttpOnly or share a cookie between hosts.

### Adding the player to the hosted site

[Each static asset set belongs to a Worker version](https://developers.cloudflare.com/workers/static-assets/direct-upload/).
Adding a player requires the complete reviewed manifest, including the
current lobby and signed desktop channel. Reusing an asset set does not
merge additional paths. Before an authorized publication, verify the live
version, all asset paths, the named server image digest and the bindings
against authenticated records. Confirm that the existing authority admits
this exact browser identity and that the prior Worker version remains
available for rollback.

The [Durable Object scheduling policy](https://developers.cloudflare.com/containers/configuration/scheduling-policy/)
binds named images to Worker versions. Running rooms can retain an earlier
image while new rooms use the map in the active version. A rollout flag
alone cannot prove compatibility. The current configuration builds the
server from a verified package. It cannot be used as an assets-only patch
to an unknown live version. The [production workflow](../../.github/workflows/deploy.yml)
currently builds private candidates only and has no Web publication job.
Follow the [production checks](../../docs/deployment.md) before any live change.

### Compare a browser addition with the active service

Use [web_review.py](web_review.py) for the **first** browser addition when
the release authority is already installed. This offline comparison has
no write access to the site, no signing step and no authority to release.
Stage the authenticated release Web player and existing desktop pointer
first. Supply the production server and Web receipts from the same clean
checkout under `.local/headless/`. Obtain the independent SHA-256 pins for
both receipts from the protected builder. Keep two independently
authenticated operator observations of the live service outside the checkout. Never use a digest
taken from the input being checked as its trust anchor.

```sh
python3 -IB platform/cloudflare/web_review.py "$REVIEW/installed.json" "$REVIEW/rechecked.json" \
  --installed-sha256 "$INSTALLED_SHA256" --rechecked-sha256 "$RECHECKED_SHA256" \
  --server-sha256 "$SERVER_RECEIPT_SHA256" --web-sha256 "$WEB_RECEIPT_SHA256"
```

Both JSON observations use the following fields. Only `observedAt` may
change between them. Capture them in order within the last five minutes,
the same freshness window as the [desktop inventory](../desktop/retention.py).

| Field | Required evidence |
| --- | --- |
| `format`, `observedAt` | Integer 1 and the observation time in Unix seconds |
| `host`, `version`, `trafficPercent` | `labyrinth.chrisvouga.dev`, one active Worker version UUID and integer 100 |
| `identity`, `serverPackageSha256` | Active build identity and complete server package digest from the authenticated image record |
| `image` | The active [named image](https://developers.cloudflare.com/containers/guides/image-management/) in Cloudflare's registry, pinned by digest |
| `bindings` | SHA-256 of the authenticated binding records keyed by `ROOMS`, `TROPHIES` and `LABYRINTH_ROOM`. Use the secret's opaque version reference. Never include its value or a hash of its value. |
| `serviceSha256` | SHA-256 of the deployed Wrangler configuration in the [project template](wrangler.example.json) form. Use the active `image` in place of the Dockerfile and omit the new asset binding. Keep account-specific binding identities in `bindings`. |
| `sources` | Map the deployed `worker.ts`, `rooms.ts`, `chart.ts` and `package-lock.json` filenames to the SHA-256 of their exact source bytes. The comparison permits only the player import, the optional `ASSETS` binding, and the two `/play` returns for allowlisted static files and compressed builds. |
| `assets` | Complete map of public input paths to SHA-256, including `_headers` and `desktop/current.json`. Exclude the leading slash. Unknown paths stop review. |
| `downloads` | Sorted list of all five desktop ZIP URLs from the active lobby |

Configuration and report digests use sorted compact ASCII JSON. The
review rebuilds the staged static files privately and returns the matching
build and Worker version plus digests for the proposed sources, configuration,
bindings and assets. The operator must independently confirm signatures,
backups, the preserved named image and bindings, rollback and the exact
version receiving traffic. A mismatch in the running authority requires
the [full promotion review](promotion.py). Do not use the Dockerfile-based
deployment command to publish this comparison.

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
It verifies the exact [Dockerfile](Dockerfile), [launcher](room.sh) and [allowlist](.dockerignore)
before publishing a private `platform/cloudflare/target/server-<digest>`
context containing those three files and `Server/`. A prior staged copy
cannot substitute for a missing or changed source. The [configuration step](configure.mjs)
selects that context's Dockerfile for the existing Room image. It keeps
the service bindings and the checked-in template intact. A validation
build cannot be published.

The hosted launcher chooses the first processor from the process's
[allowed list](https://man7.org/linux/man-pages/man5/proc_pid_status.5.html).
On a wider mask it runs [taskset](https://man7.org/linux/man-pages/man1/taskset.1.html)
before Unity creates its threads. The player runs with one job worker.
This keeps the threads from consuming a small CPU quota in parallel and
delaying socket replies until the next period. The CPU and memory limits
stay unchanged. The browser and recovery fixtures run the same launcher.
Use the [four-client benchmark](../../tools/benchmark/README.md) for
matched comparisons. Hosted timing requires separate measurement.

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

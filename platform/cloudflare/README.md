# Labyrinth room adapter

The Worker serves the native desktop quick start at `GET /` and `HEAD /`.
Wrangler bundles `landing.html` as a text module, including the original
inline mill illustration. These requests use no room, storage or Container.

A single public `GET /rooms/<name>/join` WebSocket route accepts the exact
`LABYRINTH_ROOM` binding. The Worker rejects unknown names before looking
up a Durable Object. One SQLite object owns this room, its saved expedition
and one `lite` server. Four reservations include pending upgrades. A full
room returns 409 and a failed start returns 503. Retry a cold start with
backoff. Binary messages from the client are capped at 256 bytes.

Rust handles Hello, tickets, player slots, idle sockets and every tick.
Keep invitation URLs and room names private. Anyone who knows the name can
try to join or keep the room active. Treat return tickets as credentials
and keep message bodies out of logs. Changing the room name selects
different persistent data.

The [Durable Object scheduling policy](https://developers.cloudflare.com/containers/guides/migrate-to-durable-object-scheduling-policy/)
requires enforcing the instance limit in code. The only public lookup uses
the configured name and simultaneous joins share one startup. Connections
keep the Durable Object active. Sixty seconds after the last reservation
closes, an alarm rechecks membership and stops the empty room. The configured
[Container timeout](https://developers.cloudflare.com/containers/api/durable-object-container/)
also protects an inactive object. Reservations clear on object restart. Players reconnect with
their own saved tickets.

## Local checks

From this directory with Node 26 and npm, install the locked dependencies.
Use `npm ci --offline --ignore-scripts` on a primed cache.

```sh
npm ci --ignore-scripts
cargo build --locked --release -p server --target-dir target
npm run check
npm test
npm run smoke
```

Miniflare exercises the actual Worker, SQLite, private entrypoint and local
D1. The fixture substitutes Container startup and networking. The native
test uses an ephemeral loopback HTTP bridge to exercise the server's store
callbacks. It exchanges input past the upgrade timeout, kills the process,
and checks the ticket after a fresh process loads the checkpoint. It uses
`LABYRINTH_SERVER`, then `target/release/server`, then `target/debug/server`
and skips if neither default exists and no path was specified.

The separate Docker smoke test needs a Linux amd64 release binary at
`target/release/server`. It builds the actual image, runs the non-root
entrypoint with a read-only filesystem and a loopback port, then checks
successive ticks. This catches dynamic loader and entrypoint failures
before upload. The image runs in memory during this check. Verify the
provider's actual scheduling and private intercept with a WSS join and a
return after container shutdown when deploying.

## Authorized deployment

Use an existing D1 database. Supply its UUID in `LABYRINTH_D1_ID` and one
name matching `[a-z0-9_-]{1,32}` in `LABYRINTH_ROOM`. Optional
`LABYRINTH_WORKER_NAME` and `LABYRINTH_D1_NAME` default to
`labyrinth-rooms` and `labyrinth-trophies`. Keep the same environment
through the release. Generated configuration is ignored, enables the
Worker's public workers.dev endpoint and disables preview URLs.

```sh
npm run dry-run
```

This generates `wrangler.generated.json`, runs Docker smoke and bundles
with Wrangler locally. Run `npm run config` to generate configuration alone.
Only a release owner with publication approval should run the remote steps.

```sh
./node_modules/.bin/wrangler d1 migrations apply TROPHIES --remote --config wrangler.generated.json
npm run deploy
LABYRINTH_CUSTOM_DOMAIN=labyrinth.chrisvouga.dev node domain.mjs
```

Run the last command only in the production deploy step with its existing
`CLOUDFLARE_ACCOUNT_ID` and `CLOUDFLARE_API_TOKEN`. It checks the exact
[Worker domain](https://developers.cloudflare.com/api/workers/domains/methods/list/)
and attaches it to `labyrinth-rooms` only if missing. Cloudflare manages
[DNS and TLS](https://developers.cloudflare.com/workers/configuration/routing/custom-domains/).
Keep custom domains out of Wrangler routes. The pinned CLI enables DNS and
origin replacement in noninteractive deployments. The script uses the same
domain endpoint with all overrides disabled. Stop on conflicts.

Keep [workers.dev](https://developers.cloudflare.com/workers/configuration/routing/workers-dev/)
enabled for existing invitations. Clients save return tickets per host,
so returning players should keep using the address they first joined.

## Private storage

The server starts as `/usr/local/bin/server 0.0.0.0:8080 7` with
`LABYRINTH_STORE=http://store.internal`. Public egress is disabled.
A [host-specific HTTP intercept](https://developers.cloudflare.com/containers/configuration/outbound-traffic/)
binds the caller to a room and writer epoch at startup. No public storage
routes exist. Use binary bodies with Content-Length.

| Request | Body and response |
| --- | --- |
| `GET /checkpoint` before accepting players | 200 with the complete server save, or 204 for a new room. Fail closed on any other result or invalid save. |
| `PUT /checkpoint` on save | Exact bincode file bytes, at most 1 MiB. Leading little-endian u64 generation must increase from 1 through 2^53 − 1. 204 also accepts an identical retry. |
| `POST /claim/<run>` after a saved win | Decimal u32 run. Send each winner's nonzero u128 ticket as 16 little-endian bytes. 204 includes duplicates. D1 keys on room, run and SHA-256 of the ticket. |

A 409 fences a stale writer or save. Rust retries ambiguous writes with
identical bytes and stores pending claims in the checkpoint because SQLite
and D1 commit separately.

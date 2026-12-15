# Labyrinth room adapter

The `labyrinth` Worker serves the Bevy client at `/` using
[Static Assets](https://developers.cloudflare.com/workers/static-assets/).
Wrangler uploads the [browser build](../../docs/deployment.md#browser-build)
with this Worker. A matching static file bypasses the room code. Missing
files fall through to the handler and get 404. Opening the site uses no seat.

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

Use the [infrastructure bootstrap](../../docs/deployment.md#infrastructure-as-code)
for D1 identity, Vault initialization and GitHub environments. The checked-in
Wrangler template owns the Worker, static client, room namespace, Container,
D1 binding and preview settings. Build the client first. From this directory:

```sh
python3 ../../tools/web.py
npm run dry-run
```

The dry run uses fixture values. The deploy workflow runs `npm run deploy`
with four production environment secrets. It verifies the database and hostname,
applies the SQL migrations, and publishes the assets and encrypted room binding
with the Worker. The room travels through a private temporary file. A missing
hostname is attached after publication with every override disabled. Conflicts
stop the job. DNS and TLS are managed by the custom domain attachment.

The public page and the private room share the `labyrinth` Worker. Check the
existing [domain](https://developers.cloudflare.com/api/workers/domains/methods/list/)
before deploying. Use the [Worker edit API](https://developers.cloudflare.com/api/workers/methods/edit/)
to rename by immutable ID. Keep the existing Container application name
`labyrinth-rooms-room` pinned. Wrangler derives it from the Worker name if
omitted and rejects an application name that differs from the saved Room.
Use `labyrinth.chrisvouga.dev` for invitations so that future Worker renames
do not change the client’s ticket location.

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

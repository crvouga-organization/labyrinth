# Labyrinth room adapter

`GET /rooms/<name>/join` upgrades to WebSocket. Names match `[a-z0-9_-]{1,32}`.
One named SQLite Durable Object reserves up to four connections including
pending upgrades (full → 409, unavailable → 503). Each connects to the same
room Container's `/room` on port 8080. Only binary messages pass, up to 256
bytes from the client. Rust still handles Hello, tickets, player slots and
every tick. Socket pairs keep the object active. On object restart their
reservations are cleared. Cloudflare stops the Container after inactivity.

## Rust integration

When `LABYRINTH_STORE` is set, use plain HTTP/1.1 to that base URL
(`http://store.internal`). The Container has public egress disabled. An
outbound intercept binds requests to the room and process epoch. No callback
is reachable via the public router. Never log bodies or tickets.

| Request | Body and response |
| --- | --- |
| `GET /checkpoint` before accepting players | 200 with the complete server save, or 204 for a new room. Fail closed on any other result or invalid save. |
| `PUT /checkpoint` on save | Exact bincode file bytes, at most 1 MiB. Leading little-endian u64 generation must increase (1 through 2^53 − 1). 204 also accepts an identical retry. |
| `POST /claim/<run>` after a saved win | Decimal u32 run. Send each winner's existing nonzero u128 ticket as 16 little-endian bytes. 204 includes duplicates. D1 keys on room, run and SHA-256 of the ticket. |

Use binary bodies with Content-Length. A 409 fences a stale writer or save.
Stop that writer. Retry ambiguous failures with the same bytes. SQLite and
D1 commit separately, so Rust must retain and retry pending claims for
crash-safe delivery. No per-tick HTTP.

## Local checks

From this directory with Node 26 and the pinned development dependencies
available (`npm install --offline --no-package-lock` with a populated cache):

```sh
cargo build --offline --locked -p server --target-dir target
npm run check
npm test
```

Miniflare runs the Worker, SQLite, the private Worker entrypoint and local
D1. The fixture replaces Container startup, port lookup and intercept
registration. The native socket test uses `target/debug/server` or
`LABYRINTH_SERVER` and skips if no default binary exists.

The base Rust server still needs the HTTP calls and the native client needs
a remote WSS join URL. The example configuration has no D1 ID or public
route. It expects the D1 migration and a compatible Linux amd64 server binary
at `target/release/server` in this directory. No image or hosted service is
required for the tests.

Cloudflare references cover [Container startup and inactivity](https://developers.cloudflare.com/containers/api/durable-object-container/),
[WebSocket forwarding](https://developers.cloudflare.com/containers/examples/websocket/),
[private HTTP intercepts](https://developers.cloudflare.com/containers/configuration/outbound-traffic/),
[SQLite](https://developers.cloudflare.com/durable-objects/api/sqlite-storage-api/)
and [D1 statements](https://developers.cloudflare.com/d1/worker-api/prepared-statements/).

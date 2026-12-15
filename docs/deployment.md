# Deploying Labyrinth

Open a feature PR into `main`. Its one check verifies the committed world
and artwork, runs the Python tests and checks Rust formatting. A merge
publishes the [browser client](https://labyrinth.chrisvouga.dev/) and
authority together. Multiplayer invitations stay private.

The room runs a native Rust authority inside Cloudflare Containers. The
[adapter](../platform/cloudflare/README.md) describes saved rooms,
data model, local image test and storage fences. A deployment uses an existing
account with [metered Containers](https://developers.cloudflare.com/containers/platform/pricing/).
Anyone can create a room and share a private invitation. Anyone with the
link can occupy a seat. A random HttpOnly owner cookie grants management
in the creating browser. Never publish return tickets, cookies, private
links or traffic dumps. The legacy Vault room remains invite-only.

## Infrastructure as code

Use the checked-in definitions for production. Do not create resources in a
dashboard or copy secrets by hand. Use a trusted checkout with a GitHub
admin session and an authorized operator session at [Vault](https://vault.chrisvouga.dev).
The existing Cloudflare account and parent zone, Vault service and GitHub
organization are shared foundations outside the game's ownership.

```bash
python3 tools/infra.py plan
python3 tools/infra.py apply
python3 tools/infra.py plan
```

The [bootstrap](../tools/infra.py) verifies the existing D1 UUID and name.
On a fresh account with no project identity, matching database or host, it
creates the [trophies database](https://developers.cloudflare.com/api/d1/methods/create/),
generates the private room and records both in [KV v2](https://developer.hashicorp.com/vault/api-docs/secret/kv/kv-v2)
with create-only semantics. A missing record alongside existing infrastructure
requires recovery from Vault history. Never invent a replacement room.

[GitHub reconciliation](../tools/github_env.py) creates missing environments,
applies the [main branch rule](https://docs.github.com/en/rest/deployments/branch-policies),
and checks both scopes before piping missing values to GitHub. Unexpected
policies stop the run. An unchanged apply performs reads only.
[GitHub](https://docs.github.com/en/rest/actions/secrets) returns secret
metadata only. Use `python3 tools/infra.py apply --sync` after Vault rotation.
Use `--recovery-stdin` with a private pipe for first setup of the isolated
recovery credential. Only pass it when setting or rotating that credential.
No workflow reads it or logs into Vault.

| GitHub environment | Values | Source |
|---|---|---|
| labyrinth-production | CLOUDFLARE_ACCOUNT_ID, CLOUDFLARE_API_TOKEN | Vault secret/personal/prd |
| labyrinth-production | LABYRINTH_D1_ID, LABYRINTH_ROOM | Vault secret/projects/labyrinth |
| labyrinth-vault | VAULT_PASSWORD | Operator's recovery input |

Keep credentials out of arguments, workflow inputs, logs, public assets
and artifacts. Do not grant deployments or secrets to fork or feature builds.
For the local native launcher use the existing private invitation in
`.local/hosted-room` or `LABYRINTH_JOIN` as described in the [network guide](../net/README.md).

Use the custom hostname for all invitations. A Worker rename changes its
workers.dev address. The client stores separate tickets per host, so changing
hosts may assign a new seat. The expedition stays in the same Room namespace.

## Browser build

The same Worker serves the static client and accepts the private WebSocket
upgrade. The browser runs the native game's Bevy scene, controls and mixer
with WebGPU and Web Audio. Physics and persistent state stay in the room.
Use a desktop browser with hardware acceleration. Create a room or paste
a private invite at [Labyrinth](https://labyrinth.chrisvouga.dev/).
The client stores a return ticket in browser storage for this origin and
room. Clearing site data loses the ticket. Native tickets stay separate.

```bash
rustup target add wasm32-unknown-unknown
cargo install --locked wasm-bindgen-cli --version 0.2.130
python3 tools/web.py
```

The command assembles only runtime files in ignored `platform/cloudflare/public/`.
It uses the same precompiled packs as the desktop. The browser streams
the compressed module through DecompressionStream. Keep the gzip file intact
as an asset under the [per-file limit](https://developers.cloudflare.com/workers/static-assets/platform/limits/).
Build before any manual Wrangler deploy. No room name or credential belongs
in the bundle. A normal desktop or server build skips this target.

## Continuous deployment

Each push to `main` starts **Deploy Labyrinth**. GitHub keeps one deployment
running and the latest push queued. Use the manual run on `main` to retry.
The runner verifies precompiled content, builds the server with cached Rust
dependencies, builds the static client and tests the Worker against the server.
Only the publish step receives
production credentials. It applies D1 migrations, deploys the Worker and
Container, and checks the custom domain. The nightly **Expedition** workflow
and manual runs cover the Docker smoke test, replay and desktop builds.

Join, disconnect and rejoin with the [real probe](../net/README.md). After
the idle timeout, confirm a fresh process restores the same ticket and tick.
Monitor startup, authority disconnects and storage errors without logging
message bodies. To recover, redeploy a known compatible revision after
checking its checkpoint reader and D1 schema. Never delete state to recover
from an incompatible release.

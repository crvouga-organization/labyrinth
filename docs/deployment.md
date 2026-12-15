# Deploying Labyrinth

Open a feature PR into `main`. Its one check verifies the committed world
and artwork, runs the Python tests and checks Rust formatting. Merge to
deploy. The [public page](https://labyrinth.chrisvouga.dev/) explains how
to start the native game. Multiplayer invitations stay private.

The room runs a native Rust authority inside Cloudflare Containers. The
[adapter](../platform/cloudflare/README.md) describes its one-room limit,
data model, local image test and storage fences. A deployment uses an existing
account with [metered Containers](https://developers.cloudflare.com/containers/platform/pricing/).
A room name is a discovery barrier. Anyone with the link can occupy a seat.
Use the bounded pilot for invited play only. Do not publish room names,
return tickets, private links or traffic dumps.

## Credentials and rotation

[Vault](https://vault.chrisvouga.dev) is the operator's source of credentials.
Use an authorized individual login or a short-lived, scoped Vault token.
The KV v2 mount is `secret`. Operators seed GitHub Actions environment
secrets from Vault. The deployment needs no Vault session. Never put a
credential in a prompt, command argument, workflow input, repository file,
log or build artifact. Disable shell tracing. Never grant fork builds access.

| GitHub environment | Values | Source |
|---|---|---|
| labyrinth-production | CLOUDFLARE_ACCOUNT_ID, CLOUDFLARE_API_TOKEN | Operator's Cloudflare record in Vault |
| labyrinth-production | LABYRINTH_D1_ID, LABYRINTH_ROOM | Vault path secret/projects/labyrinth |
| labyrinth-vault | VAULT_PASSWORD | Operator-supplied recovery credential, isolated from deployment |

Both environments allow deployments from the `main` branch only. Preserve this
restriction during rotation. No repository workflow consumes the recovery
password. Keep the operator password out of routine automation. Prefer a
dedicated Cloudflare token scoped to the Worker, Containers and D1 when
rotating. Verify GitHub environment policies before writing. In a private
operator shell with the appropriate Vault session and GitHub access, the pattern
for a single value is

```bash
set -euo pipefail
set +x
export VAULT_ADDR=https://vault.chrisvouga.dev
value="$(vault kv get -field=LABYRINTH_D1_ID secret/projects/labyrinth)"
test -n "$value"
printf '%s' "$value" | gh secret set LABYRINTH_D1_ID --env labyrinth-production
unset value
```

Confirm the secret name and update time only. Protect the generated Wrangler
config, temporary Docker registry credentials and local invitation. For a
new trusted checkout on Linux, populate the invitation in a private shell.

```bash
set -euo pipefail
set +x
umask 077
export VAULT_ADDR=https://vault.chrisvouga.dev
room="$(vault kv get -field=LABYRINTH_ROOM secret/projects/labyrinth)"
test -n "$room"
mkdir -p .local
printf 'wss://labyrinth.chrisvouga.dev/rooms/%s/join\n' "$room" > .local/hosted-room
unset room
python3 tools/play.py online
```

Use the custom hostname for all invitations. A Worker rename changes its
workers.dev address. The client stores separate tickets per host, so changing
hosts may assign a new seat. The expedition stays in the same Room namespace.

## Browser build

The same Worker serves the static client and accepts the private WebSocket
upgrade. The browser runs the native game's Bevy scene, controls and mixer
with WebGPU and Web Audio. Physics and persistent state stay in the room.
Use a desktop browser with hardware acceleration. Paste the room name or
its custom-domain WSS invitation at [Labyrinth](https://labyrinth.chrisvouga.dev/).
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

# Continuous desktop delivery

Sail to the island, find the treasure and bring it back to your boat.
[Labyrinth](https://labyrinth.chrisvouga.dev/) serves invitations, room
management and starter downloads. Gameplay runs on the desktop. Players
install once. A hosted room and its world stay independent of the installer.

1. Download the archive for the **operating system currently running**.
   On the M5 MacBook Air use **Mac · Apple silicon**. On an ARM Mac Studio
   running Ubuntu use **Linux ARM64**. Intel Macs, Linux x64 and Windows
   x64 each have their own download.
2. Extract the ZIP. Open Labyrinth.app on macOS, Labyrinth.exe on Windows
   or Labyrinth on Linux. The first launch needs an internet connection
   for the signed game download. On Mac move the app to Applications.
3. Create a room or follow a private invitation and choose **Open in
   Labyrinth**. If the system has no registered opener yet, launch the
   downloaded starter and paste the invitation. Friends receive only
   `https://labyrinth.chrisvouga.dev/#<id>`. The site hands that room ID
   to `labyrinth://join/<id>`. Up to four people share an expedition.
4. Returning from the old browser game? In the same browser profile and
   origin, select the room or paste its invitation. Choose **Download
   private ticket** if offered. Open `return.labyrinth` with Labyrinth
   before joining. It contains your seat credential. Keep it private,
   including from the people you invite. The site leaves the original
   browser record untouched.

Rooms autosave. A separate HttpOnly owner cookie controls the list and
permanent deletion. Manage rooms in the browser used to create them.
Clearing cookies can lose access to management. A ticket grants a player
seat only. Never publish tickets, cookies, invitations or traffic dumps.
The original Vault room stays invite-only.

The [Cloudflare adapter](../platform/cloudflare/README.md) runs one Rust
authority per active room in [metered Containers](https://developers.cloudflare.com/containers/platform/pricing/).
The same Worker serves the lobby, activation pointer and WebSocket route.
Keep the existing namespace, application, custom domain, D1 and checkpoints.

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

## Signing credentials

The optional Apple credentials below belong in the same project record
`secret/projects/labyrinth` in Vault. The infrastructure command copies
this exact set to the main-only GitHub environment `labyrinth-production`.
Use the existing operator workflow and `apply --sync` after rotating a key.
An incomplete set fails closed. Never paste these values into a workflow,
issue, command line or terminal transcript.

| Vault field | Purpose |
|---|---|
| APPLE_CERTIFICATE_BASE64 | Base64 Developer ID Application identity and private key in PKCS#12 |
| APPLE_CERTIFICATE_PASSWORD | Password for that PKCS#12 container |
| APPLE_NOTARY_KEY_BASE64 | Base64 App Store Connect team API key in .p8 format |
| APPLE_NOTARY_KEY_ID | Team API key identifier |
| APPLE_NOTARY_ISSUER_ID | Team issuer UUID |

The [Mac packager](../tools/desktop_macos.py) uses a temporary keychain,
hardened runtime and signed timestamps. It submits the app and the exact game
executables to Apple's [notary service](https://developer.apple.com/documentation/security/customizing-the-notarization-workflow),
then staples and validates the app before packaging. An absent Apple identity
produces an explicit warning and local ad-hoc signatures. **Gatekeeper may
block these downloads.** Sigstore authentication applies to all five targets.
It cannot provide Apple notarization or Microsoft Authenticode reputation.
Do not claim a frictionless public Mac install until a quarantined archive
opens normally on a clean Mac.

## What ships on each push to main

[Deploy Labyrinth](../.github/workflows/deploy.yml) accepts only this
repository's main branch. Keep the filename and branch stable. The installed
[trust policy](../desktop/src/channel.rs) pins both.

- The fast check validates existing compiled content, art and test fixtures.
  CI creates the single `desktop` channel when missing. It must accept asset
  uploads. Each build ID is `GITHUB_RUN_ID * 1000 + GITHUB_RUN_ATTEMPT`.
  One setup job shares it across all jobs and any partial retry.
- Five native [runner types](https://docs.github.com/en/actions/reference/workflows-and-actions/workflow-syntax#jobsjob_idruns-on)
  build optimized Rust executables in parallel. The launcher has an isolated
  lockfile and target cache. The game ZIP contains `bin/client`, `bin/server`,
  `bin/launcher` (with .exe on Windows), shaders and runtime art under
  `client/assets`. Rust embeds the offline packs. The game never runs the
  offline generators. The build command gives Cargo a distinct fingerprint
  for each executable, computed from its role, platform, build ID, revision,
  protocol and content. Packaging checks the three staged executables before
  signing. A stale binary or a changed pack requires a fresh build. These
  checks establish consistency. Signatures establish authenticity.
  The shipping client opens a private loopback save, loads the settlement,
  fields, weighing gear and masonry, checks four acknowledged inputs and
  closes the room.
- The job [signs](https://docs.sigstore.dev/cosign/signing/signing_with_blobs/)
  the starter ZIP and the exact manifest bytes with GitHub OIDC. No stored
  update-signing key is needed. The manifest binds commit, protocol, content
  fingerprint, archive and per-file digests and sizes. The actual starter's
  `--verify-channel FILE ARCHIVE` verifies identity, transparency proof and
  extraction before upload. A signature or package failure blocks that target.
- Every target uploads `game-<id>-<platform>.zip` and
  `channel-<id>-<platform>.json` once. Only `Labyrinth-<platform>.zip` and
  its detached `.sigstore.json` bundle are replaced. The tag is a stable
  download location. The signed manifest identifies the actual commit.
- **Only macOS ARM64 and Linux x64 gate the hosted rollout.** The deploy
  job rechecks both published proofs against the source and extracts the
  exact Linux server from its authenticated archive. It upgrades a v7
  checkpoint, tests the Worker and verifies persistence and reconnect
  before applying D1 migrations and deploying the
  Worker, Container and `/desktop/current.json` together. Only the deploy
  step receives Cloudflare credentials. Late retries cannot overwrite a
  newer live build. Public smoke checks verify the pointer and lobby files.
- Linux ARM64, Intel Mac and Windows publish independently. Until a matching
  channel exists, those clients can use an already installed local game.
  First install and hosted joins wait for a verified matching channel.
  After a verified rollout CI retains 30 older builds per platform, the live
  build and all newer uploads. Cleanup only considers matching CI-owned
  game and channel names under the [release asset limit](https://docs.github.com/en/repositories/releasing-projects-on-github/about-releases).
  It has no access to player data.

A failed publication leaves the prior pointer in place until the Worker is
deployed. If an immutable filename was already used, rerun the **whole**
workflow for a fresh ID. Do not overwrite a signed build or force an old
pointer. Deliver rollback code as a new green main commit after checking
checkpoint and schema compatibility. Leave the existing saves in place.

## Installed behavior and verification

The launcher checks on startup, periodically while open and before online
play. It stages into a fresh directory. A running expedition continues on its
current version. The next safe launch tests a copy of the local profile
before committing. The previous working version stays available. A rejected
hosted join can be retried. A stale protocol or content fingerprint prevents
joining an incompatible room. Local development uses `cargo xtask play 7`
and never updates the installed copy.

To reproduce packaging on Linux x64, start with a clean checkout. Replace
the platform in these commands for another OS. The sample local ID is
only for testing. Local packaging grants no production signature.

```sh
python3 tools/content.py check
python3 tools/lobby.py
python3 -m unittest discover -s tools -p 'test_desktop.py'
python3 tools/desktop.py build --platform linux-x64 --id 1230001
python3 tools/desktop.py package --platform linux-x64 --id 1230001
node tools/desktop_migration.mjs target/release/server
cargo test --locked --manifest-path desktop/Cargo.toml
```

After a failed first launch the launcher keeps the last working installation.
Automatic checks skip the failed candidate. **Check for updates** allows an
explicit retry after verification, including when the working client is too old
to join a hosted room. A deliberate rollback stays in force. Check both paths
in [the recovery tests](../desktop/src/tests/recovery.rs). Launchers installed
before this change retain their earlier recovery behaviour until upgraded.

The [upgrade check](../tools/desktop_migration.mjs) uses a synthetic room
saved by the v7 server under four connected clients. Only generated test
seats 1–4 and zeroed disconnect timestamps are retained in the fixture.
The shipping server must reject an older protocol, restore the original
seed and all four tickets, advance time, save and do it again after a
restart. To regenerate the fixture, use Node 26 and
`node tools/desktop_migration.mjs --record-v7 PATH_TO_V7_SERVER`.
This creates a disposable loopback room. Never use player data.

The pre-island objective had no physical treasure to transfer. That
migration clears the old discovery and victory flags and rebuilds sites.
Existing trophy records remain in D1. Review objective and geometry changes
separately from seat continuity. Container updates can require reconnection.
An active socket and a live host changing in lockstep are not guaranteed.

The staging area is `.local/delivery`. The lobby builder replaces the
generated Worker asset directory. Run it **before** staging the pointer.
The desktop launcher and game do not require Python on players' machines.
To check a downloaded starter independently, place its matching signature
bundle alongside the archive and run [Cosign](https://docs.sigstore.dev/cosign/verifying/verify/).

```sh
file=Labyrinth-macos-arm64.zip
cosign verify-blob "$file" --bundle "$file.sigstore.json" \
  --certificate-identity https://github.com/crvouga-organization/labyrinth/.github/workflows/deploy.yml@refs/heads/main \
  --certificate-oidc-issuer https://token.actions.githubusercontent.com
```

## Native performance gate

**The M5 MacBook Air running macOS must sustain at least 60 FPS.** The
frame budget is 16.67 ms. CI's 15-second offscreen sample is an early signal.
A hosted runner can lack Metal. Its availability and speed cannot certify
the Air. Keep broad gameplay and generation sweeps in the separate
[Expedition](../.github/workflows/verify.yml) and
[content](../.github/workflows/content.yml) workflows.

```sh
python3 tools/desktop.py benchmark --seconds 60
python3 tools/desktop.py benchmark --seconds 306 --retina
python3 tools/desktop.py benchmark --seconds 306 --onscreen --require-60
```

Run after rebuilding the optimized client and server. For an installed
version, add `--game PATH` pointing to its folder containing `bin` and
`client/assets`. The check opens a disposable local save on an OS-assigned
port and runs the seed 7 harbor route with four players. Use `--solo`
only for comparison. Default offscreen size is 1280×720. `--retina` selects
2560×1440 offscreen. `--onscreen` uses the actual display, input window and
mix. Compare identical route, dimensions, display mode, power state and
hardware. Do not resize, record or compile during timing runs. Check visual
quality and motion with sound separately.

The first two seconds warm up. Each run writes the raw log and JSON under
`.local/review/harbor-*`. Report p50, p95, p99, frames over budget, hitches
over 33 and 50 ms, whole-run FPS and the slowest full five-second window.
`--require-60` rejects a whole-run or complete window below 60 FPS. Inspect
the missed frames even on passing runs. CPU timing covers the main schedule.
GPU timing covers the primary opaque pass where available. They overlap.
Do not add them or infer full GPU cost. Only the actual sustained on-screen
Air measurement can satisfy the player-facing floor.

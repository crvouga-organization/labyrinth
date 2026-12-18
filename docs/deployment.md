# Browser, desktop and room delivery

[Labyrinth](https://labyrinth.chrisvouga.dev/) serves the room directory,
invitations and standalone downloads. Each expedition has one authority.
Keep the hostname, Worker, room namespace, D1 database, room keys and player
tickets stable. A seat ticket grants play. The browser's private owner
cookie controls the room list and deletion. A public invitation contains
only a room ID, as in `https://labyrinth.chrisvouga.dev/#<id>`.
The desktop URL is `labyrinth://join/<id>`. Keep exported `.labyrinth`
tickets private. Joining a friend must never require sharing one.

## Current release status

**Browser rooms use the same Worker.** The [browser lobby](https://labyrinth.chrisvouga.dev/play/rooms/)
creates expeditions under `/play/`. Each invitation opens `/play/#<id>`.
These rooms run on Basic. The [deployment](../platform/cloudflare/browser-deploy.md)
publishes them on `labyrinth`, with a separate directory and award ledger
in the same D1 database. Roll back with the previous Worker version.

**Desktop publication remains closed.** The [Unity module list](https://docs.unity.com/en-us/engine/6000.7/manual/building-and-publishing/docker/requirements-reference)
offers only `mac-coreclr` for this editor. Unity classifies
[CoreCLR](https://docs.unity.com/en-us/engine/6000.7/manual/programming-environment/scripting-backends/coreclr)
as experimental. A Mac validation build can inform testing. It cannot
authorize publication. Keep the current downloads and service running.
The [supervisor](../Bootstrap/README.md) independently refuses installation.

| Target | Required evidence before delivery |
| --- | --- |
| Apple Silicon | Supported production backend, verified native libraries, signed and notarized bundle, installed activation and recovery, sustained M5 Air review |
| Linux x64 | Verified IL2CPP package, signed channel, installed activation and recovery |
| Dedicated Linux x64 | Server BuildReport, Burst libraries, four-client recovery with the real Worker in isolation, room state and payment checks |
| WebGL | Matching server and browser receipts, verified static assets, two browser sessions sharing an interaction, recovery, capacity and rollback checks |
| Intel Mac, Linux ARM64, Windows x64 | No approved production build path in this project. Preserve the current downloads. Require independent compatibility and continuity evidence before switching the channel. |

## What runs in Actions

The required [PR job](../.github/workflows/pr.yml) runs the game, presentation,
package, Worker and recovery checks in one checkout. Before merging into
main, bring the branch up to date and verify that `check`, every CodeQL
language analysis (currently C#, JavaScript/TypeScript and Python) and the
combined `CodeQL` result have passed on the latest commit. A missing or
pending result still blocks the merge.

[Expedition](../.github/workflows/verify.yml)
runs longer surveys nightly and on request. The
[offline bake](../.github/workflows/content.yml) records exact source and
content hashes. A [private validation request](../.github/validation/README.md)
can use a reviewed PR commit without merging it. Build ID zero belongs to
isolated validation. Use [worktree import](../tools/player/README.md) for
local play and review.

[Deploy Labyrinth](../.github/workflows/deploy.yml) reserves a browser build
on protected main. A push or `reserve-web` checks the signed desktop head,
reads deployment access, verifies gameplay and repeats the content bake.
The reservation records the build number and digest in the successful run.
Keep Personal on the trusted Linux host. Never expose the login to Actions
or publish private build products as workflow artifacts.

1. From a clean checkout of this exact main commit run
   `python3 -IB tools/headless/browser_release.py build --run RUN_ID`.
   The pinned native Headless Editor compiles fresh IL2CPP server and Web
   products using the positive reserved build number. Preserve the printed
   handoff digest independently of the packages.
2. Use a GitHub draft release named `browser-intake-BUILD` targeting the full
   commit ID. From `.local/browser-release/BUILD/handoff/` upload only
   `server/product.tar.gz`, `server/receipt.json` and their Web counterparts.
   Replace the slash in each asset name with a hyphen. Keep this draft private.
3. As the same operator, dispatch `publish-web` on main with the reservation
   run ID, numeric draft ID and independent handoff digest. An isolated job
   verifies all four files and exercises both players. A fresh job checks the
   same inputs before sending the Worker and room image to
   Cloudflare. Only production steps receive the existing credentials.
   Confirm real invitation, movement and rejoin before retiring the intake
   draft. Never delete the desktop release or reuse its tag.

To leave `labyrinth` as the only Worker before the next browser release,
dispatch `retire-web` on main. It publishes nothing and deletes only the
`labyrinth-web` `/play/*` route and script. `/play` then serves no game until
`publish-web` deploys the browser player on `labyrinth`.

### Private runner candidates

After admission, the workflow verifies the portable game and the room and update fixtures,
compares two bakes and checks every required backend before requesting any
licensed host. The default desktop candidate stops at the unsupported Mac backend.
The private candidate jobs have read access. They cannot issue signatures,
change a room, move the pointer or delete a download.

When all required backends qualify, the candidate jobs need an independently
authorized, isolated Linux x64 group named by `LABYRINTH_UNITY_RELEASE_GROUP`.
Restrict access to this workflow at the protected main ref. Desktop delivery
requires `LABYRINTH_PREVIOUS_RELEASE_ID` from an authenticated channel
observation. Browser rehearsal reads the signed sequence directly and
rejects any observation below a configured floor. Never copy this value
from a PR artifact. An increasing signed
64-bit ID comes from the Actions run ID (`GITHUB_RUN_ID`) times 1,000
plus the attempt. All jobs share the prepared ID, exact commit, catalogue
and ingredient digests. A retry cannot downgrade the channel.

Edit Mode and Play Mode must execute their required tests. Each native
product has its own receipt and complete private archive. Preserve both
builder hashes independently. Confirm the [floating lease](../tools/headless/README.md)
has returned after each job, including interrupted jobs. An exit code
cannot attest to lease return. A successful candidate job alone does
not authorize a release.

### Browser rehearsal on main

The [sequence check](../platform/desktop/channel_head.py) reads
[the current ID](https://labyrinth.chrisvouga.dev/desktop/current.json)
to locate five manifest proofs on the [desktop release](https://github.com/crvouga-organization/labyrinth/releases/tag/desktop).
The read token is confined to the download step. Each exact manifest must
verify against the GitHub Actions issuer, the main deploy workflow and its
signed commit. All five platforms must agree on the build, commit, content,
protocol and format. The check reads the pointer again before returning a
number. Both reads must match byte for byte. Preflight also passes the exact
pointer (up to 1 KiB, encoded as Base64) and its SHA-256 to the fresh browser
job. It stages `desktop/current.json` after the lobby and checks the original
ID and bytes again after Web staging and the Worker dry run. The pointer
keeps the previous desktop ID throughout rehearsal. The separate Web review
still requires the running authority, desktop channel and browser to agree.
This authorizes neither a download replacement nor a service switch.
The game archives and the live server require independent verification.

The check uses the official [Cosign v3.1.6 release](https://github.com/sigstore/cosign/releases/tag/v3.1.6)
for Linux amd64 ([Apache 2.0](https://github.com/sigstore/cosign/blob/v3.1.6/LICENSE)).
The script checks its pinned SHA-256 before execution. For a pin change,
check the release digest, published checksum and [Sigstore installation proof](https://docs.sigstore.dev/cosign/system_config/installation/).
Only the hosted preparation job uses this download. It never enters a
game archive or supplies an installed trust pin.

Choose `browser` in the manual delivery workflow for a separate WebGL and
Linux server candidate. This runs the same content checks, Edit Mode and
Play Mode and checks the two required production modules. A clean Ubuntu
job checks both archives and both receipts against the four digests returned
by the builders. It requires the same revision, positive release ID and
content on both sides. It then exercises the server with a bundled room
and a new seed in an isolated Worker. [Two WebGL players](../tools/browser/README.md)
then create a room, share a crossing and check rejoin through the same Worker
code. The job verifies the lobby and Web assets and runs a Wrangler dry run.
It has no production credentials.

The private [local playtest](../platform/cloudflare/README.md) uses build
ID zero. Its room IDs and invitations work only on its own origin. Keep
the owner's Personal installation and all private validation artifacts
out of the release jobs.

Before switching the existing desktop authority, check the running authority
against the proposed client. Use the [Web review](../platform/cloudflare/web_review.py)
with independent, authenticated deployment inventories. An incompatible
service requires the full state transition below. Verify four active players
at the approved room size, including a cold survey, a shared action and
rejoin. Keep a verified rollback version and the existing desktop downloads.
The browser candidate does not change the room size or route traffic.

## Publication requirements

1. Verify each complete, clean product against its committed inputs and
   the prepared build. Reopen the server using the
   [isolated room tests](../platform/cloudflare/README.md). Exercise a seeded
   room, a bundled room, reconnect, duplicate payout and interrupted state.
2. Build the [desktop components](../platform/desktop/components.md) from
   authenticated verifier, root and notice inputs. Use separate trusted
   signing infrastructure for the [desktop channel](../platform/desktop/README.md).
   Sign the exact manifest and final ZIP independently. Reproduce both
   inputs and verify both signed bundles with the packaged bootstrap.
   Only the fixed main delivery identity is eligible.
3. Exercise a real first installation, offline solo, a new seeded island,
   live invitation, two consecutive releases, interrupted download and
   rollback. Review the complete trip with the [frame budget](performance.md)
   and [live mix](review.md). Account for each supported platform.
4. Require authorized backups, a drained source inventory, a successful
   isolated reopen of every saved history and a fresh independent check
   immediately before switching writers. [Compare](../platform/cloudflare/promotion.py)
   all charts, profiles, owner bindings, ledger entries and generations.
   Keep functioning rollback versions. A missing inventory or unknown
   record blocks the entire change.
5. A separately reviewed and explicitly authorized publication must stage
   immutable downloads before moving the single hosted pointer. Recheck the
   current channel just before cutover. Confirm install, join, save, restart
   and return on the public service. Retain the live build, rollback build,
   all pending builds and at least 30 earlier releases per supported platform.
   Use the [offline retention review](../platform/desktop/retention.md)
   to compare independently verified inventories before any cleanup.
   Do not remove files with unknown ownership or active references.

## Infrastructure as code

Only an authorized operator may reconcile production. Do not create resources in a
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


Require the [native signing checks](../platform/desktop/README.md) and
[Apple notarization](https://developer.apple.com/documentation/security/customizing-the-notarization-workflow)
on the final app. Test a quarantined download on a clean Mac without an
Editor. Mac application signing and update authenticity are separate checks.

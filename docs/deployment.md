# Browser and room delivery

[Labyrinth](https://labyrinth.chrisvouga.dev/) is played in the browser only.
The site serves the room directory, invitations and the Web player. Each
expedition has one authority. Keep the hostname, Worker, room namespace,
D1 database, room keys and player tickets stable. A seat ticket grants play.
The browser's private owner cookie controls the room list and deletion.
A public invitation contains only a room ID, as in
`https://labyrinth.chrisvouga.dev/play/#<id>`. Joining a friend must never
require sharing a ticket.

## Current release status

**Browser rooms use the same Worker.** [The game](https://labyrinth.chrisvouga.dev/play/)
opens directly. Its menu creates and joins expeditions under `/play/`.
Each invitation opens `/play/#<id>`. These rooms run on Basic.
The [deployment](../platform/cloudflare/browser-deploy.md) publishes them on
`labyrinth`, with a separate directory and award ledger in the same D1
database. Roll back with the previous Worker version.

**There is no desktop game.** The desktop launcher, update channel, signing
and packaging were removed. The site offers no downloads, `labyrinth://`
links or ticket files, and staging rejects any `desktop/` file or archive.
The historical GitHub `desktop` release is left untouched; never delete it
or reuse its tag.

| Target | Required evidence before delivery |
| --- | --- |
| Dedicated Linux x64 | Server BuildReport, Burst libraries, four-client recovery with the real Worker in isolation, room state and payment checks |
| WebGL | Matching server and browser receipts, verified static assets, two browser sessions sharing an interaction, recovery, capacity and rollback checks |

The private Linux validation player is a local review tool for Play Mode
tests and `./lab review`. It is never published.

## What runs in Actions

The required [PR job](../.github/workflows/pr.yml) runs the game, presentation,
package, Worker and recovery checks in one checkout. Before merging into
main, bring the branch up to date and verify that `check`, every CodeQL
language analysis (currently C#, JavaScript/TypeScript and Python) and the
combined `CodeQL` result have passed on the latest commit. The analyses run
from [codeql.yml](../.github/workflows/codeql.yml). Leave GitHub's default
CodeQL setup off, since it refuses results from that file. A missing or
pending result still blocks the merge.

[Expedition](../.github/workflows/verify.yml)
runs the longer surveys on every PR, nightly and on request. Its `expedition`
result covers every suite, so treat it like `check` before merging. A failed
night on main opens an issue, which the next green night closes. The
[offline bake](../.github/workflows/content.yml) records exact source and
content hashes. A [private validation request](../.github/validation/README.md)
can use a reviewed PR commit without merging it. Build ID zero belongs to
isolated validation. Use [worktree import](../tools/player/README.md) for
local play and review.

[Deploy Labyrinth](../.github/workflows/deploy.yml) reserves a browser build
on protected main. A push or `reserve-web` reads the release floor and
deployment access, verifies gameplay and repeats the content bake.
The reservation records the build number and digest in the successful run.
Keep Personal on trusted Linux x64 machines. The worker account owns the
standalone session. Never put the login in workflow inputs, logs or secrets.
Never publish private build products as public Actions artifacts.

### Homelab build preparation

Every PR rehearses the double content bake and both production backend
policies on GitHub-hosted Ubuntu. Only protected main can select homelab
for the portable game build, tests and release bake. The production
environment, private draft and Worker credentials stay on separate jobs.

Before enabling this public repository, restrict the organization runner
group to the protected workflow
`crvouga-organization/labyrinth/.github/workflows/deploy.yml@refs/heads/main`.
Require all four labels `self-hosted`, `linux`, `x64` and `homelab`.
Keep the group inaccessible to PR workflows. If workflow restrictions are
unavailable, keep using GitHub-hosted preparation.

Run **Deploy Labyrinth** on main with **reserve-web** and **homelab**
selected. Check the runner assignment, both bakes and the reservation
digest. Manual reservations build and publish nothing.
After a successful rehearsal, set the repository variable
`LABYRINTH_HOMELAB=true` to route push preparation there. To roll back,
clear the variable and start a fresh run. Cancel a queued rehearsal if no
runner picks it up, since job timeouts start only after assignment.

### Release on every push

GitHub Actions builds and publishes each push to protected main in one run of
**Deploy Labyrinth**, titled **Build and publish browser release**.

| Job | Where |
| --- | --- |
| Tests, double bake and reservation | GitHub-hosted |
| Server and Web build | The Unity runner |
| Two-browser voyage | The Unity runner, on its GPU |
| Deploy and live page check | GitHub-hosted |

`release/browser` on the commit turns green only when the live site serves that
build. Runs queue one at a time, and GitHub keeps only the newest waiting push.
A merge during a release does not stop it. The running build ships if its commit
is still on main and its number is above the release floor, then the newest
waiting push follows.
To retry, rerun **all jobs**. A partial retry cannot reuse another attempt's
reservation. If deployment succeeded but the floor was not written, reconcile
`LABYRINTH_PREVIOUS_RELEASE_ID` against the deployed ID first. Keep the last
working Worker version available for traffic rollback.

The repository needs `LABYRINTH_UNITY_RELEASE_GROUP=labyrinth-release` and
`LABYRINTH_PREVIOUS_RELEASE_ID`. The `labyrinth-production` environment needs
`LABYRINTH_FLOOR_TOKEN`, a fine-grained token for this repository with Actions
variables read/write, because the job token cannot write variables. Releases
stop when it expires.

### The Unity runner

One trusted Linux x64 host runs the build, under the account that holds the
verified [Headless Editor](../tools/headless/README.md) and its standalone
Unity sign-in. It needs .NET, Git, the GitHub CLI and Python 3, and a lingering
systemd user manager. The runner belongs to the organization group
`labyrinth-release`, restricted to this repository and to
`crvouga-organization/labyrinth/.github/workflows/deploy.yml@refs/heads/main`.
The repository is public, so never widen that group: its jobs run as that
account. To install it, an organization owner creates the group, then runs
this on the host from the repository root with a token that may manage
organization runners:

```sh
LABYRINTH_RUNNER_TOKEN=$(gh api -X POST \
  orgs/crvouga-organization/actions/runners/registration-token --jq .token) \
  ansible-playbook -i localhost, tools/release/runner.yml
systemctl --user status labyrinth-runner.service
```

The voyage draws on the host's GPU, because software rendering is too slow to
keep a player seated. It runs in a private network namespace, so the account
needs passwordless `sudo`. Deployment credentials stay on hosted jobs.

The build and the voyage wait for their turn among the [other expensive
jobs](../tools/headless/README.md#share-the-computer) of that account.

Run **browser-ci** to rehearse a build without publishing. With **compare** it
needs a second runner in the group on a distinct host.

### Unity sign-in

Expect to sign in only when the pinned Editor or its packages change, or on a
new host. Builds pass on a renewed session as long as every Unity package is
already in `~/.local/share/labyrinth/upm-cache`. That cache stays outside
`~/.cache`, which host cleanup empties when disk space is short. Never delete it.
If a build reports `ERR_UPM_UNAUTHORIZED`, sign in on the runner and rerun all
jobs:

```sh
~/.local/bin/unity auth logout && ~/.local/bin/unity auth login
```

`loggedIn` in `unity auth status` does not prove that downloads will work.

### Manual recovery

Cancel or finish any release run before manual operation.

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
   draft. Then set the repository variable `LABYRINTH_PREVIOUS_RELEASE_ID`
   to the published build so an older reservation can never be published.

To leave `labyrinth` as the only Worker before the next browser release,
dispatch `retire-web` on main. It publishes nothing and deletes only the
`labyrinth-web` `/play/*` route and script. `/play` then serves no game until
`publish-web` deploys the browser player on `labyrinth`.

### Private runner candidates

After admission, the workflow verifies the portable game and the room
service, compares two bakes and checks both required backends before
requesting any licensed host. The private candidate jobs have read access.
They cannot change a room or publish anything.

The candidate jobs need an independently authorized, isolated Linux x64
group named by `LABYRINTH_UNITY_RELEASE_GROUP`. Restrict access to this
workflow at the protected main ref. An increasing 64-bit build ID comes
from the Actions run ID (`GITHUB_RUN_ID`) times 1,000 plus the attempt.
It must exceed the repository variable `LABYRINTH_PREVIOUS_RELEASE_ID`
(0 when unset). Never copy this value from a PR artifact. All jobs share
the prepared ID, exact commit, catalogue and ingredient digests. A retry
cannot publish an older build than the floor.

Edit Mode and Play Mode must execute their required tests. Each native
product has its own receipt and complete private archive. Preserve both
builder hashes independently. Confirm the [floating lease](../tools/headless/README.md)
has returned after each job, including interrupted jobs. An exit code
cannot attest to lease return. A successful candidate job alone does
not authorize a release.

### Browser rehearsal on main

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

Before switching the running authority, check it
against the proposed client. Use the [Web review](../platform/cloudflare/web_review.py)
with independent, authenticated deployment inventories. An incompatible
service requires the full state transition below. Verify four active players
at the approved room size, including a cold survey, a shared action and
rejoin. Keep a verified rollback version.
The browser candidate does not change the room size or route traffic.

## Publication requirements

1. Verify each complete, clean product against its committed inputs and
   the prepared build. Reopen the server using the
   [isolated room tests](../platform/cloudflare/README.md). Exercise a seeded
   room, a bundled room, reconnect, duplicate payout and interrupted state.
2. Exercise offline solo, a new seeded island, live invitation, two
   consecutive releases, a reload mid-voyage and rollback in the browser.
   Review the complete trip with the [frame budget](performance.md) and
   [live mix](review.md).
3. Require authorized backups, a drained source inventory, a successful
   isolated reopen of every saved history and a fresh independent check
   immediately before switching writers. [Compare](../platform/cloudflare/promotion.py)
   all charts, profiles, owner bindings, ledger entries and generations.
   Keep functioning rollback versions. A missing inventory or unknown
   record blocks the entire change.
4. A separately reviewed and explicitly authorized publication runs
   `publish-web`. Confirm join, save, reload and return on the public
   service and keep the previous Worker version for rollback.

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

## Retired signing credentials

The infrastructure command still copies the optional Apple signing fields
(`APPLE_*`) from `secret/projects/labyrinth` to `labyrinth-production` if
they exist, so reconciliation does not treat existing secrets as unexpected.
No workflow uses them since the desktop game was removed. Never paste these
values into a workflow, issue, command line or terminal transcript.

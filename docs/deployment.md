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
digest. Manual reservations do not trigger the automatic publisher.
After a successful rehearsal, set the repository variable
`LABYRINTH_HOMELAB=true` to route push preparation there. To roll back,
clear the variable and start a fresh run. Cancel a queued rehearsal if no
runner picks it up, since job timeouts start only after assignment.

### Homelab browser build

The public repository can run **Deploy Labyrinth** with **browser-ci** on
protected main. Configure `LABYRINTH_UNITY_RELEASE_GROUP` only after the
organization admits this repository to a dedicated group restricted to
`crvouga-organization/labyrinth/.github/workflows/deploy.yml@refs/heads/main`.
The group needs a Linux x64 worker with the `unity-6000.7` capability label,
the verified Headless Editor and modules, and an active standalone Unity
sign-in under the worker account. Prove fork isolation before admission.

Keep the repository public. The runner writes the products to private scratch.
For a push release it sends only the four frozen files to the existing private
GitHub draft with its job token. This preserves isolation between ephemeral
machines without a shared filesystem. The browser test requires a privileged
network namespace on a fresh hosted runner. Production credentials stay on a
separate hosted job. Neither job trusts a digest supplied by the draft.
Never publish an intake draft.

1. Check the runner group allows only this repository and the exact workflow
   ref above. From a test fork submit a PR requesting the group and confirm
   no pool job is assigned. Keep the group disabled if the organization
   cannot restrict workflows. Install GitHub CLI on both workers.
2. Run **browser-ci** with **compare** on main. Two parallel builds share a
   single build number and bake digest. The comparison requires distinct
   hostnames and equal SHA-256 digests over both archives and both receipts.
   Configure one Unity slot per machine with a stable, unique hostname.
   Separate dispatches have different build IDs and cannot prove this.
   Manual rehearsals upload nothing and never deploy.
3. Set the existing repository variable `LABYRINTH_PREVIOUS_RELEASE_ID` to
   the last live ID. Give the production environment a repository-scoped
   `LABYRINTH_FLOOR_TOKEN` with Actions variables read/write permission.
   The default job token cannot advance repository variables.
4. Stop the publisher timer, wait for its service to finish and set
   `LABYRINTH_BROWSER_CI=true`. Keep the timer off while CI owns publication.
   On each protected push, check **Build and publish browser release**.
   The reservation and access checks precede compilation. The builder
   passes the draft ID and independent digest through job outputs.
   Both hosted jobs reopen the pair against that reservation and current
   protected main. Only a successful two-browser voyage allows deployment.
5. Verify two consecutive merges. Each must advance the floor after deployment
   and report a green `release/browser` after the live package and rooms API
   respond. Record both run IDs, package digests and previous Worker versions.
   If deployment succeeded but the variable write failed, reconcile the floor
   against the deployed ID before retrying. Rerun **all jobs** for a new
   attempt. A partial retry cannot reuse another attempt's reservation.

To revert, drain the workflow, clear `LABYRINTH_BROWSER_CI` and use a fresh
**reserve-web** for [manual recovery](#manual-recovery), or restart the
trusted publisher for the next push. Keep the last working Worker version
available for traffic rollback independently of the build route.

### Automatic publication

With `LABYRINTH_BROWSER_CI` unset, pushes use the original timer path.

On **one** trusted, signed-in Linux x64 host with the verified native
installation, .NET, Git, authenticated GitHub CLI, Python 3 and a persistent
systemd user manager, install the reviewed publisher from the repository root.
The GitHub CLI account needs Actions read/write, contents write and repository
variable read/write. Keep the host separate from untrusted Actions jobs.

```sh
ansible-playbook -i localhost, tools/release/install.yml
systemctl --user list-timers labyrinth-publisher.timer
journalctl --user -u labyrinth-publisher.service
```

The timer checks protected main every five minutes when idle. Only a successful
push reservation can start a fresh checkout and native build. The build waits
for its turn among the [other expensive
jobs](../tools/headless/README.md#share-the-computer) of that account, for up to
45 minutes. It then steps back and asks again after five, without using up an
attempt. Each wait starts at the end of the line. A build whose commit is no
longer the newest stops before its next target. The same account uploads the
private draft and dispatches the existing verification and production jobs. The
publisher advances the floor only after the matching publish job succeeds. The
service never updates itself. When main carries a newer publisher, the release
status asks for a reinstall. Review the change, then run the playbook again.

A push to main goes through these stages, usually in 30 to 45 minutes:

| Stage | Where | `release/browser` on the commit |
| --- | --- | --- |
| Prepare: tests, double bake, reservation | Actions run titled **Prepare release** | none yet |
| Build server and Web player | Release host | pending |
| Browser voyage, then deploy | Actions run titled **Publish reservation** | pending, links to the run |
| Confirm the live page serves this build and rooms answer | Release host | green, or red after 15 minutes |

A green **Prepare release** run is not a release. Only a green
`release/browser` status is. Each of the first three stages gets one automatic
second attempt. After that the status turns red and names the place to look.
If main moves on first, the older commit is marked as not released and the
newest one continues. Commits merged while another release is running may get
no status, since only the newest is built.

### Unity sign-in

Expect to sign in only when the pinned Editor or its packages change, or on a
new host. The CLI renews its session by itself, and builds pass on a renewed
session as long as every Unity package is already in
`~/.local/share/labyrinth/upm-cache`. In every refusal logged so far the cache
was empty and the session was a renewed one. The cache stays outside `~/.cache`,
which host cleanup empties when disk space is short. Never delete it to save space.

When a download is refused, the commit turns red and asks for one command on
the release host:

```sh
labyrinth-sign-in
```

It opens Unity's browser sign-in and then starts the waiting release at once,
which refills the cache while the new sign-in is accepted. Otherwise the
publisher tries the same commit again every 30 minutes. Run it too before the
first build after changing the pinned Editor or packages. `loggedIn` in
`unity auth status` does not prove that downloads will work.

The private journal is `~/.local/state/labyrinth-publisher/state.json`.
After a host reboot the timer repeats an interrupted build from a fresh
checkout if the same reservation still leads protected main. A recorded build
failure still counts against its two attempts. A crash on the same boot also
counts. Older journals without a boot ID retain their original retry count.
After an interrupted draft or dispatch the publisher looks in GitHub for the
result by its tag or run title before asking again. To try a red commit again,
rerun its failed **Prepare release** run in GitHub. For a failed build or
publication stop the timer, wait for the service to finish, delete
`state.json` and start the timer. That builds the same commit again. Retain the
private intake for troubleshooting until the live session has been checked.

### Manual recovery

Stop the timer and wait for any active publication before manual operation.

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

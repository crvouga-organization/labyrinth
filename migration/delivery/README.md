# Desktop and hosted baseline

The [versioned fixture](baseline-v1.json) records observations from 15 December
2026 against `4df38544ff5f5e661dcd310b4c503804f9bf8c7c`. This is the first
commit on the local first-parent history of main that includes a desktop
starter. Its parent built the browser client. Treat the merged starter as
the oldest candidate until the published and installed bytes are identified.
The standard Linux x64 application directory had no starter, registration
marker, version directory or installer state. A read-only M5 Air inventory
found no app in the system or user Applications, Desktop or Downloads, and
no named support folder. Neither search rules out other installation paths.
No game was launched or private profile opened.

The anonymous pointer read returned HTTP 404. A no-cache request returned
HTTP 403 for the pointer and lobby. Neither response identified a build.
GitHub reported [the main deploy](https://github.com/crvouga-organization/labyrinth/actions/runs/49675133784)
completed successfully for the pinned revision on the 16 December 2026
status check. This is workflow evidence only. Verification of the public
pointer, downloaded bytes and installed application remains separate.

An earlier untracked build on the Mac17,3 M5 Air ran a four-player
508.223-second offscreen voyage on Metal at 1280 × 720 with Retina disabled.
It recorded p50/p95/p99 frame times of 2.827/4.355/5.475 ms and one stall
of 1,035.227 ms. No GPU durations were recorded. The hardware, build and
display requirements for a sustained 60 FPS result remain open.

## Repeat from the repository root

```sh
python3 migration/baseline.py
dotnet run --project migration/delivery
node --test migration/delivery/*.test.mjs
```

The first command checks each payload against its receipt. The Node 26
checks combine all 34 receipts with the five domain definitions using the
[installed content identity](../../tools/desktop.py). They execute the
retained lobby tests and Worker callback code with in-memory SQLite and
local substitutes for Cloudflare bindings. Four intentional listener failures
exercise reservation cleanup. The .NET 10 runner reads the sanitized
[authority v7](../../tools/fixtures/authority-v7.gz) and uses only synthetic
seats, in-memory archives and an ephemeral test key. Nothing is activated.

| Owner and target test | Baseline assertion and observed evidence | Required before retirement |
|---|---|---|
| Persistence · `save.read` | [C# envelope](LegacyAuthority.cs) preserved the generation, four seats and 174,259 simulation bytes in v7. A synthetic pending award retained the original absent winner. | Decode and validate every embedded simulation revision and compare logical state after restart. Validate the claim runs against the recovered voyage. |
| Delivery · `ota.transition` | [Profile reader](LegacyProfiles.cs) distinguished interrupted and ready trials. [Archive tests](StarterFixture.cs) exercised five layouts, a damaged package, changed manifest, wrong test key, absent server, wrong ID and direct app replacement. | Run the actual signed starter through delegation, conversion and recovery. Require Sigstore, Apple signing and notarization evidence separately. |
| Hosting · `host.compat` | [Worker fixtures](worker.test.mjs) checked owner and seed preservation, immutable chart retries, the checkpoint ceiling, writer replacement, tombstones and deduplicated awards across two rooms. | Verify the protected Worker and complete Linux image with an isolated store, restart and interrupted claims. |
| Session · `room.rejoin` | Captured the 108-byte catalogue greeting. Four pending upgrades reserved all seats and a fifth was refused. | Exchange real snapshots and inputs with four clients. Reconnect after eviction, verify the seat and observe idle shutdown. |
| Verification · `clean.build` | The saved T3 **Play Labyrinth** action runs `python3 tools/play.py` and does not run on worktree creation. | Point the action at the independently tested one-click Unity launch after it is ready. |

## External state and omitted build inputs

- Preserve the [Worker identity and bindings](../../platform/cloudflare/wrangler.example.json),
  custom hostname, D1 trophies and rooms, room namespace, private store
  interception and deployment workflow path. The Worker owns reservation and
  writer lifetimes. The authority owns actual seat issuance and simulation.
  The 512 KiB chart rows, 32 KiB transfer chunks and 256-byte client limit
  belong to different boundaries.
- Regenerate the ignored Worker public directory from the lobby and the
  verified channel pointer. Recover environment bindings from the existing
  protected environment. No generated Wrangler configuration, local caches,
  `target` trees, `.local/delivery`, downloaded artifacts, tickets or
  credentials belong in the Unity project. The current Docker context admits
  one executable. Replace that allowlist when the full server directory and
  its native libraries have passed a non-root, read-only startup test.
- Preserve all five [deployment targets](../../.github/workflows/deploy.yml).
  Mac arm64 and Linux x64 gate the current rollout. The other three targets
  publish independently. Existing macOS packaging permits ad-hoc signing if
  credentials are absent. Public Unity delivery must fail in that case.
  Keep the existing GitHub issuer, deploy workflow and main ref. A test key
  cannot prove the required identity or transparency inclusion.

## One-time handoff constraints

The [starter](../../desktop/src/main.rs) delegates only after a version is
active. The [first launch](../../desktop/src/session.rs) runs `bin/server`
then `bin/client` for local play and only `bin/client --online` for a hosted
join. Seed selection can invoke `bin/server --create-world` before a trial.
It must preserve the selected survey. The [archive verifier](../../desktop/src/package.rs)
also requires `bin/launcher` and a nonempty `client/assets/gouache.wgsl`.
The fixture uses an inert receipt for that path. It supplies no executable
or shader. A real bridge needs C# entry points for all three roles, followed
by a valid frame, authority response and progress read before readiness.

A dormant starter reads only `id` from the current pointer and insists the
signed manifest carry that exact ID. One proposal is to pin `id` to the
immutable transition release and add a separate Unity build number in the
same pointer. Update retention and the delayed-deploy guard together. Test
both clients across multiple promotions and rollbacks before choosing
this design. Nothing here changes the pointer or release workflow.

Inventory the active, previous, trial and dormant copies under `saves/<profile>`,
including `islands/<seed>`. Keep original `island.save`, `solo.ticket` and
`chart.digest` bound to the original chart under
`islands/<seed>/cartography/island.pack`. Remote tickets are separate
private 48-byte records. A matching host, room and profile key must be
derived using the [original binding](../../net/src/remote.rs) before import.
The local test supplies a synthetic binding. Validate BLAKE3 chart and
ticket keys, preserve interrupted writes, stage copies and publish one
durable conversion receipt per profile before any activation. No code in
this migration-only directory belongs in the final player or normal updater.

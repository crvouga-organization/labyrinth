# One-time desktop handoff rehearsal

**Disposable, external C# tooling.** Keep this directory out of Unity, the
normal updater, the desktop channel and release packages. Retire it after
the authorized migration. Only a private fixture can run here. No installer
discovery, customer data, hosted connection, gameplay, ready signal or
release promotion is part of the check.

The oldest **source candidate** is `4df38544ff5f5e661dcd310b4c503804f9bf8c7c`.
The [inventory](../delivery/README.md) does not identify the oldest installed
bytes. Relative to that candidate the sole desktop change through
`2a08692caf20555404e3c1bfd0f77a358d68de13` moves the title image include.
The executable caller in this rehearsal is new C#. It never executes the
old game, launcher or toolchain.

## What can cross the boundary

| Observed source | Consequence for the handoff |
| --- | --- |
| [Channel](../../desktop/src/channel.rs) and [package](../../desktop/src/package.rs) | The numeric pointer must equal the signed format-1 manifest ID. The old verifier binds its workflow and issuer. It checks the platform, exact file set, SHA-256 and sizes with limits of 2 MiB proof, 768 MiB ZIP, 4096 files and 2 GiB expanded. Only `bin/launcher`, `bin/client`, `bin/server` and narrowly named `client/assets/` files fit. Windows adds `.exe`. A nonempty `client/assets/gouache.wgsl` is mandatory. |
| [Stable entry](../../desktop/src/main.rs) | After opening the installation, a starter outside `versions` checks the **active** version, compares its own bytes to that launcher, then releases `session.lock` before passing zero or one unchanged argument to a different launcher. It inherits the working directory. A nonzero exit or spawn failure lets the old launcher reopen the installation. The rehearsal stops at that return boundary. |
| [Install](../../desktop/src/install.rs) and [driver](../../desktop/src/driver.rs) | Staging alone never delegates. The old owner clears the marker and allocates a new numbered trial, copying the active solo files and canonical seeded saves. Original charts live separately. On restart a testing slot with exact ASCII `ready` is confirmed, otherwise it is rejected. The utility never performs that recovery, writes a marker or edits a pointer. The settled active case is an independent starting fixture. |
| [Survey](../../desktop/src/session/chart.rs) | Before trial, `server --create-world SEED ROOT/islands/SEED/cartography` must check the cached survey or produce it. The old caller compares the final 32 bytes of the pack to the saved stamp. The rehearsal checks one pinned synthetic cache hit. A missing or changed pack fails. New survey creation, BLAKE3 and real seeded handoff remain open. |
| [Local session](../../desktop/src/session.rs) | Under the old lease, cwd is the version. `server 127.0.0.1:0 NUMBER PROFILE/island.save` gets `LAB_DESKTOP_PIPE=1`, stdin ownership and the first stdout line for its loopback address. Default NUMBER is entropy. Seeded play sets `LAB_DESKTOP_WORLD_ID=1` on the server and `LAB_ISLAND` on both roles. `client ADDRESS "" PROFILE/solo.ticket` gets `LAB_STATE_DIR` and `LAB_READY_FILE`. The new roles pair only to cancel, using the parent PID, state digest and selected path. A zero client exit **before** readiness is the old driver's closed case. Stdin EOF releases the server. |
| [Hosted client](../../client/src/main.rs) and [seat import](../../net/src/remote.rs) | Hosted launch has no server or profile argument. `client --online` receives a fixed-origin `LABYRINTH_JOIN` and the state and ready paths. The optional `LAB_TICKET_STDIN=1` ordinarily signals 16 little-endian bytes. The rehearsal leaves that pipe open and empty, reads nothing and returns the old retriable rejection code 75. There is no room join. The old client normally reports startup after 20 updates with a positive acknowledgement. |
| [New desktop contract](../../Bootstrap/README.md) | Public room codes and recognized URLs become `--join labyrinth://join/ROOM`. A local document or file URL becomes a length-prefixed UTF-8 path on `--open-stream`. Neither role nor probe opens that file. The probe independently reports its process ID, received manifest hash and normalized request. The real Bootstrap is invoked separately only with `--policy`, which must refuse activation. |

## Ownership and import contract

[Handoff](Handoff.cs) derives its identity from the running role's canonical
version path. [Local](Local.cs) checks directory ancestry, owner, regular
files, hard links and the original lock inode. It uses the Linux
[statx](https://man7.org/linux/man-pages/man2/statx.2.html) layout and
[nonblocking flock](https://man7.org/linux/man-pages/man2/flock.2.html).
A contended lock can only support a read-only trial. For delegation the
utility acquires the **existing** exclusive lock and holds it through the
installer callback. An absent, busy or replaced lease blocks recovery.
The private root must be 0700. The bounded strict state parser requires a
settled active transition matching the high-water mark and authenticated
proof, distinct existing profile slots, no pending trial or rollback and
no block on this release. This is a conservative subset of legacy state.

The import owner supplies a configured `DesktopRehearsal.Prepare` as
`Func<string, string, ulong, ulong, string>`. It takes the original root,
SHA-256 of the exact state bytes, active build and active profile. It owns
the reviewed inventory, every inactive history, chart and account binding,
backups, candidate receipts and atomic publication to a separate private
directory. A failure throws. Two calls under one lease must return the
same lowercase 64-hex manifest SHA-256. The caller rechecks the lease,
state and transition bytes. A different current release, wrong batch,
unverified candidate or failed read-back cannot authorize dispatch.

Verification of both releases is supplied in process. The installer owner
must verify all files, bind a newer approved distribution to the exact
batch and keep the new selection separate from the original. The launch
adapter must await the checked process and throw on failure. A batch
receipt alone grants no right to activate a player. There is no CLI for
choosing a root, verifier, publisher, source, executable or ticket.

## Repeat offline

Run the block in Bash from the repository root with an installed Linux x64
.NET 10 SDK. The first run needs only this branch. The second additionally
requires the local import-owner commit
`98d01906b0dea48dd98c667f61e63212cd653c3b`. It builds from a private export
and reads the pinned fixture data there. No checkout or shared project
receives build outputs. The export needs about 325 MiB plus temporary
builds and conversion copies. Both runs use a single MSBuild worker and
at most two .NET processors. Each child has a 15-second limit.

```bash
(
  set -euo pipefail
  umask 077
  ulimit -c 0
  sdk="$(dotnet --list-sdks | sed -n 's/^10\.[^ ]* \[\(.*\)\]$/\1/p' | tail -n 1)"
  test -n "$sdk"
  host="$(dirname "$sdk")"
  work="$(mktemp -d /tmp/lab-starter-build-XXXXXXXX)"
  trap 'rm -rf -- "$work"' EXIT
  offline_dotnet() {
    env -i HOME="$work" TMPDIR="$work" PATH=/usr/bin:/bin DOTNET_ROOT="$host" \
      DOTNET_PROCESSOR_COUNT=2 DOTNET_CLI_HOME="$work" DOTNET_EnableDiagnostics=0 \
      DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1 DOTNET_GENERATE_ASPNET_CERTIFICATE=false \
      DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE=true DOTNET_ADD_GLOBAL_TOOLS_TO_PATH=false \
      MSBUILDDISABLENODEREUSE=1 NUGET_PACKAGES="$work/packages" \
      timeout 180 "$host/dotnet" "$@"
  }
  check_starter() (
    source_dir="$1/migration/starter"
    out="$work/out-$2"
    cd "$3"
    offline_dotnet build "$source_dir/Checks/Checks.csproj" -c Release --artifacts-path "$out" \
      --disable-build-servers -m:1 -p:NuGetAudit=false -p:WithDesktopImport="$2" \
      -p:RestoreConfigFile="$source_dir/NuGet.Config" --verbosity quiet
    offline_dotnet "$out/bin/Checks/release/StarterChecks.dll"
  )
  check_starter "$PWD" false "$work"
  # Optional integrated run with the actual conversion coordinator.
  mkdir "$work/source"
  GIT_NO_LAZY_FETCH=1 git archive 98d01906b0dea48dd98c667f61e63212cd653c3b -- \
    Assets/Labyrinth Bootstrap migration/Portable migration/delivery/LegacyAuthority.cs \
    migration/delivery/LegacyProfiles.cs tools/catalogue/islands.sha256 \
    migration/reference/survey-v1.json content/current content/islands | tar -x -C "$work/source"
  cp -R migration/starter "$work/source/migration/"
  check_starter "$work/source" true "$work/source"
)
```

## Evidence and remaining gates

- [Standalone check](Checks/Suite.cs) uses SDK apphosts that resolve the
  test assemblies under `client/assets/`. It extracts nine files from a
  test ZIP, including an inert text receipt for the material path. An
  ephemeral P-256 signature authenticates the test manifest. The installer
  probe's four files are separately pinned in that manifest's payload.
  Seven launches reuse one opaque test record. Thirty refusal cases include
  aliases, invalid links, changed installer bytes, busy and replaced leases,
  an equivalent state JSON rewrite, a changing digest and a damaged receipt.
  Trial checks cover default and maximum-seed loopback, hosted rejection
  and survey failure. The opaque record exercises the callback shape only.
- [Integrated check](Checks/ImportChecks.cs) adds a tenth file, the
  [test-only Portable fixture library](Import/Import.csproj). Its
  [inputs](Import/Histories.cs) use the archived 101,328-byte third-landfall
  simulation, synthetic accounts and three explicit history assignments.
  The real `Prepare` and `ReopenBatch` preserve active, previous and dormant
  histories at generation 42, including seat zero. The active checkpoint
  retains displays 7 and 12, two personal trophies and zero pending claims.
  Two installer probe processes observe the same manifest. An interrupted
  write, an aliased slot and changed dormant bytes stop the batch.
- Both checks kill a launcher before and after publication, deny a second
  owner, retain the unpublished partial work and verify the entire synthetic
  source tree and prior selection. The integrated cut after rename precedes
  parent-directory sync. Hardware power loss remains untested.
- Only Linux x64 was exercised. The framework-dependent test hosts require
  an installed runtime. No self-contained target, Sigstore identity, Apple
  signature, notarization, Gatekeeper, quarantine, OS registration, physical
  disk failure or installed starter execution was verified. Other desktop
  platforms need native lease and file identity evidence.
- **The first automatic transition remains blocked.** No real candidate
  has demonstrated seated rendering, an authority exchange and readable
  converted progress. An old starter cannot delegate an unconfirmed trial.
  Its fallback, rollback, stale and dormant update routes still require
  actual signed releases, retained transition assets and an authorized
  channel plan. The current Bootstrap has no authorized activation or
  batch adoption here. Resolve ownership of overlapping data directories
  before any cutover. Never point the current installer at the old state.

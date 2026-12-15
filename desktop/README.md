# Installed desktop game

The player target is the Apple silicon MacBook Air with an M5. Sustain
**60 FPS** on the playable harbor trip. The frame budget is 16.67 ms.
Compare startup, hitches and p50, p95 and p99 on the same Air, route,
resolution and settings. Keep Apple hardware evidence separate from CI,
the Linux ARM64 Studio and other desktops. A launch check measures startup
and compatibility. Only a real play session can show sustained performance.

## Starting an expedition

Use [Labyrinth](https://labyrinth.chrisvouga.dev/) to get the starter for
your platform. Extract it before opening. On a Mac, move Labyrinth.app to
Applications. Linux and Windows register the installed launcher for this
user. A new installation needs a network connection for the first signed
download. Later, a verified local expedition can run offline.

- **Play solo** starts the native authority on a private loopback port.
  **Continue solo** returns to the same saved island.
- **World by seed** accepts a decimal integer from 0 to 18446744073709551615.
  **Create world** builds a private chart once on this computer. Return by
  entering the same seed. Each seed has its own save, separate from solo.
- **Create or manage rooms** opens the room page in your browser. Enter
  an optional **Island seed** to start a shared chart. The
  browser that created a room keeps the owner cookie. Send the invitation
  to friends. They can use **Open in Labyrinth** or paste it under **Join
  friends**. A room holds up to four people.
- **Returning from the browser game** requires your existing private seat.
  Before joining, download it from the room page in your original browser.
  Open `return.labyrinth` with Labyrinth or drop it onto the title.
  Keep it private. The ticket goes through a private pipe to the hosted
  client. A different existing seat stays intact.
- **Use previous build** starts the previous known working client and local
  server with a copy of your latest local progress. The original save stays
  intact. Newer save formats can prevent an older server from starting.
  Hosted play requires a current compatibility check.
- **Check for updates** lets you retry the latest signed update after a
  failed launch. Automatic checks leave a failed build blocked. A retry
  verifies the candidate again and keeps the working build and save
  available until the new game starts. Choosing the previous build
  deliberately keeps that choice in effect for the rolled-back version.

## Delivery contract

[The delivery workflow](../.github/workflows/deploy.yml) builds the native
executables and matching content. [Packaging](../tools/desktop.py) creates
one signed manifest per build and platform. The existing Worker serves
`/desktop/current.json` alongside the room service. Only its numeric build
identifier is used. Each desktop downloads its signed channel and game ZIP
from the repository's `desktop` assets. Every archive contains
`bin/client`, `bin/server`, `bin/launcher` and `client/assets`.
The three Windows programs have an `.exe` extension.

For **World by seed**, the [creation worker](src/session/chart.rs) calls
the paired server before starting the trial clock. It checks the chart
identity against the saved profile and passes the same `LAB_ISLAND`
directory to both processes. See the [chart contract](../docs/content.md).
Updates leave player charts, private tickets and progress in user data.

For a new default solo game the launcher sends 64 bits of entropy over the existing
local launch interface (`LAB_DESKTOP_PIPE=1`). The paired server chooses from
its own compiled catalogue. An existing save supplies the world on restore.
The package smoke test and benchmark also set `LAB_DESKTOP_WORLD_ID=1` to
request island 7 explicitly. The migration check uses this mode to verify
that the saved world and its four seats survive a different launch argument.

| Owner | Invariant |
|---|---|
| [channel](src/channel.rs) | Authenticate exact manifest bytes against the embedded Sigstore production trust root, GitHub Actions issuer and this repository's main deployment workflow. Check platform, wire protocol and content fingerprint. |
| [package](src/package.rs) | Verify the bounded archive before opening it. Reject unlisted paths, links, duplicate files, unexpected sizes or SHA-256 mismatches. Recheck files before launch. |
| [install](src/install.rs) | Use a single process lease, isolated version directories, independent profile copies and an atomically replaced state file. Reject older or conflicting channel updates. |
| [driver](src/driver.rs) | Check at launch, before hosted join and every ten minutes. Stage silently during play. Activate only at the next launch. A failed trial falls back to the working build. |
| [session](src/session.rs) | Require a joined room and running game frames for activation. Release the private authority on exit. Never send ticket bytes to a user-supplied host. |
| [window](src/window.rs) and [platform integration](src/os.rs) | Close the title renderer when play begins. Lower the monitor thread's priority after starting the game. Leave the client's scheduling unchanged. |

A partial download is discarded and fetched again on the next check. A
failed first launch can be retried with **Check for updates**. A stale
client may join only if its protocol and content match the live release.
The starter delegates to an authenticated active launcher on later starts.
Each version's receipt travels with the files it verifies. The starter's
detached signature is published by the delivery workflow. Platform signing
and Apple notarization are separate from the update signature.

Data stays in the platform's local application directory from
`ProjectDirs::from("dev", "ChrisVouga", "Labyrinth")`. Only old program
versions can be pruned automatically. Private remote tickets and local
profiles stay outside those directories. No checkout runs an installed
updater. Use `cargo xtask play 7` for development.

## Local verification

The launcher has its own Cargo workspace. Installing or building the game
authority never compiles the updater. From the repository root run

```sh
cargo test --locked --manifest-path desktop/Cargo.toml
cargo clippy --locked --manifest-path desktop/Cargo.toml --all-targets -- -D warnings
cargo fmt --manifest-path desktop/Cargo.toml -- --check
```

The focused tests change a signed byte, truncate the download, corrupt a
staged file and interrupt activation on either side of the readiness signal.
The independent Cosign control below checks the verifier with an upstream
signature, then rejects its valid signer under the production identity rule.
The fixture ships with the pinned verifier crate.

```sh
LAB_SIGSTORE_FIXTURE=$(echo "${CARGO_HOME:-$HOME/.cargo}"/registry/src/*/sigstore-verify-0.18.0/test_data/bundles) \
  cargo test --locked --manifest-path desktop/Cargo.toml authentic_cosign -- --ignored
```

The delivery job checks a freshly signed package by running the extracted
starter with `--verify-channel FILE ARCHIVE`. That command uses the
production signer policy, extracts the ZIP into an isolated directory,
verifies the installed files and exits without activating any code.

### Explicit Linux studies

- `python3 desktop/title.py` checks MIME and protocol registration in a
  temporary XDG home. It types an invitation into a private Xvfb window
  and captures `.local/review/desktop-title.png`. It needs Xvfb, xdotool,
  desktop-file-utils, shared-mime-info, xdg-utils, software GL and FFmpeg.
- `python3 desktop/trial.py .local/island/ota` expects two distinct
  optimized Linux snapshots under `v1/` and `v2/`. Each contains
  `client`, `server` and its matching `assets/` folder copied from
  `client/assets`. Build each with
  `cargo build --release --locked -p client --features remote -p server`.
  The trial uses the [review compositor](../tools/record.py), an isolated
  profile and ephemeral test signatures. It walks into the village, stages
  the update during play, checks the private ticket and coordinates after
  reconnect, then starts an intentionally broken build to prove rollback.
  Inspect `.local/review/installed-trial.log`. For a busy GPU add `--software`
  to use Xvfb and Mesa lavapipe. This writes `installed-trial-software.log`.
  This test never publishes a release or contacts a production room.

Reference methods include [Sigstore's verification policy](https://docs.sigstore.dev/cosign/verifying/verify/),
[Apple's background QoS guidance](https://developer.apple.com/library/archive/documentation/Performance/Conceptual/power_efficiency_guidelines_osx/PrioritizeWorkAtTheTaskLevel.html),
[Windows background thread mode](https://learn.microsoft.com/en-us/windows/win32/api/processthreadsapi/nf-processthreadsapi-setthreadpriority)
and the [freedesktop entry specification](https://specifications.freedesktop.org/desktop-entry/latest/exec-variables.html).

# Unity Headless Editor

The build host is a trusted Ubuntu x86-64 GitHub Actions runner. The game,
local C# checks and Mac signing machine need no Editor installation.
No command here publishes an image or a build, enrolls a user, accepts terms,
or activates a personal license.

## Check the plan without a license

Run from the repository root. The policy checks and plans stay offline.
The optional metadata checks read the public Unity release record and
verify the signature attached to the Docker Hub index without pulling layers.

```sh
python3 -m unittest discover -s migration/headless
./lab doctor --policy
./lab doctor --packages
./lab doctor --metadata --target server
./lab doctor --signature
./lab build server --plan
./lab build mac --plan
./lab test play --plan
```

A graphical installer shares its filename with the dedicated archive.
[The release API](https://services.api.unity.com/unity/editor/release/v1/releases?version=6000.7.0f1&limit=1)
gives the dedicated Linux x86-64 archive under `headlessEditor`. Its parent
`url` is forbidden. Before network work the runner simulates that substitution,
a missing `--headless` selector, a virtual display and a Hub invocation.
Each must fail. The [standalone CLI](https://docs.unity.com/en-us/unity-cli/reference/editor-project-commands)
uses a private download cache. During image construction we verify the exact
archive set against Unity’s published lengths and MD5 transfer checksums and
record independent SHA-256 digests. The released metadata supplies no SHA-256
for these installers. Authenticity depends on HTTPS, the pinned signed base,
the trusted CLI and an isolated build cache. A SHA-256 computed after transfer
does not authenticate the publisher.

The [package audit](packages.md) separates the version checks from the pending
first import. The December 2026 preflight also matched Unity's release metadata
for each of the three modules. A separate Notation 1.3.2 run verified the
pinned base and inspected the signing leaf. These checks fetched public
metadata only. No image layers or Unity installers were pulled.

## Authorized runner

Provisioning and terms acceptance stay with the operator. Use a fresh checkout
on a runner isolated from untrusted PR jobs, with a trusted Docker cache and
no signing credentials. Keep only the operator’s existing version-specific
Unity terms data in `/etc/unity/terms/6000.7.0f1/` in XDG data layout. Mount
the [floating configuration](https://docs.unity.com/en-us/engine/6000.7/manual/building-and-publishing/docker/run-build)
from `/etc/unity/services-config.json`. Both mounts are read-only. Protect
the runner using the Actions environment. The environment variables checked
by the script identify the job and cannot establish authorization alone.

The runner needs the Notation CLI. The doctor creates an isolated strict trust
policy for Unity’s repository, using the [DigiCert Trusted Root G4 fingerprint](https://knowledge.digicert.com/general-information/digicert-trusted-root-authority-certificates)
to select the root from system certificates. [Unity’s base signature procedure](https://docs.unity.com/en-us/engine/6000.7/manual/building-and-publishing/docker/verify-signature)
requires both chain verification and inspection of every signing certificate’s
organization, serial number and issuer. The base is pinned by the
[1.0.0 index digest](https://hub.docker.com/v2/repositories/unity/editor-base/tags/1.0.0).
The [image recipe](https://docs.unity.com/en-us/engine/6000.7/manual/building-and-publishing/docker/build-image)
is generated per target. It copies two scripts, installs one supported module,
matches the executable against the verified archive’s `Editor/Unity` member
and rechecks its SHA-256 before use.

The [PR workflow](../../.github/workflows/pr.yml) uses an ordinary hosted
runner. It checks the frozen Git objects, project sources and portable
fixtures without access to a licensing server. The separate
[manual validation workflow](../../.github/workflows/unity-validation.yml)
stays inactive unless a repository administrator explicitly approves the
current protected main SHA in `LABYRINTH_UNITY_APPROVED_SHA`. Before that
approval the infrastructure owner must restrict the `labyrinth-unity-headless`
runner group to this workflow on main and configure the `unity-validation`
environment with required reviewers and main-only branch protection.
[GitHub retains these approvals with deployment creation disabled](https://docs.github.com/en/actions/how-tos/deploy/configure-and-manage-deployments/control-deployments).
The job accepts only a target selection. It publishes no artifacts and
has no signing or deployment permissions. This repository change does not
provision a runner, environment or license.

```sh
./lab doctor --ci --target server
./lab test edit
./lab test play
./lab build server
./lab build linux
./lab build mac
```

Each invocation holds the checkout lock, provides 8 GiB shared memory and
writes private evidence to `.local/headless/`. Only the verified local
image ID is accepted. The container receives an isolated project copy
with empty generated asset and build folders. It shares only the checkout's
private Library across invocations. Source and package bytes must still match
after import. Keep the private project copy for diagnosis on any drift.
The prior output in `Unity/Builds/` moves into private evidence only after
its replacement passes report and file checks. Keep raw logs private.

## Desktop and server identity

Every player builds the same `Resources/Labyrinth/Build.json` TextAsset from
a read-only job input and the compiled contract constants. The generated file
exists only under the private project's `Assets/Generated`. The generated
resource, `identity.json` and the identity in `job.json` must agree. Its fields
are `id`, `revision`, `protocol`, `content`, `generator` and `schema`. Validation
always uses ID zero. A local source checkout never receives the compiled
resource or an installed release ID.

[identity.py](identity.py) hashes compact, sorted-key JSON containing format
1, the Git tree IDs of Assets, Packages and ProjectSettings, the SHA-256 of
the verified `islands.index` bytes and the reusable asset bank receipt.
No platform, target, build time or user profile participates. The content
recipe is saved as `content.json`. With the catalogue pin present, the .NET 10
stager must verify the catalogue before the Editor starts. The runner then
compares the index and every page with the resulting player directory.
A missing bank uses the explicit `validation-only:missing` marker. A broken
bank always fails. The reusable bank has no verified stager yet, so all
release builds remain blocked.

Only the existing protected main deploy workflow may provide a nonzero ID.
The runner checks the checkout against `GITHUB_SHA`, validates the prepare
job's shared `BUILD` against the Actions run number encoded as
`GITHUB_RUN_ID * 1000 + GITHUB_RUN_ATTEMPT`, and requires it to exceed
`LABYRINTH_PREVIOUS_RELEASE_ID`. That floor must come from the last verified
signed channel pointer, with zero reserved for a confirmed empty channel.
The validation workflow supplies neither input. Promotion must independently
recheck the floor to reject a delayed run. No release workflow is changed here.

## Editor entry points

[Build.cs](../../Unity/Assets/Labyrinth/Editor/Build.cs) checks the actual
active platform, fixed step and runtime startup methods. It creates an
empty bootstrap scene and a one-scene build list. The player owns runtime
startup. The build checks [compiled assembly references](https://docs.unity.com/en-us/engine/6000.7/script-reference/unityeditor/compilation/compilationpipeline/getassemblies)
before invoking `BuildPipeline.BuildPlayer`. Any Editor or test assembly,
or a presentation assembly on the server, blocks the build. A fresh
BuildReport, executable header, expected runtime and server managed
assembly checks are required before a local product can replace its predecessor.
The Linux x64 server requests Mono with dedicated server optimizations.
The Linux desktop player uses IL2CPP. The Mac check explicitly selects
[Apple Silicon](https://docs.unity.com/en-us/engine/6000.7/script-reference/unityeditor/osxstandalone/userbuildsettings/architecture)
and Metal.

[Presentation.cs](../../Unity/Assets/Labyrinth/Editor/Presentation.cs)
generates an [URP 17.7](https://docs.unity3d.com/Packages/com.unity.render-pipelines.universal@17.7/api/UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset.html)
Forward+ renderer and pipeline with linear lighting, HDR, 2× MSAA, native
render scale, depth, SRP batching and a 2048-pixel main shadow map.
The logical material names `Labyrinth/Lit` and `Labyrinth/Unlit` keep both
URP shader families reachable from the empty scene. No generated reference
is saved in a chart or in a tracked asset. Two clean imports must still
confirm generated asset identity and shader retention.

For [Play Mode](https://docs.unity.com/en-us/engine/6000.7/manual/programming-environment/test-framework-introduction/reference-command-line)
the runner prepares this same scene and pipeline first, then launches a
second process with the same staged assets for a built Linux x64 player.
Edit Mode uses its own assembly. Both jobs require the named NUnit case,
nonzero successful counts and zero skipped tests on fresh XML. A Linux
test player launch without a display remains unverified. No virtual display
fallback is permitted.

## Open gates

- The [public licensing health check](https://docs.unity.com/en-us/licensing-server/server-setup-test)
  establishes service availability. A real lease and return, including an
  interrupted build, require independent server evidence. Preserve a
  sanitized record of that run. A normal exit alone cannot establish return.
- The [6.7 target matrix](https://docs.unity.com/en-us/engine/6000.7/manual/building-and-publishing/docker/requirements-reference)
  supports `linux-server` and `linux-il2cpp`. For Mac it offers only
  [experimental CoreCLR](https://docs.unity.com/en-us/engine/6000.7/manual/programming-environment/scripting-backends/coreclr).
  `build mac --release` must fail even on a licensed runner. Keep arm64
  validation builds isolated. [Burst’s platform reference](https://docs.unity.com/en-us/engine/6000.7/manual/programming-environment/script-compilation/burst/building-projects)
  describes desktop cross-compilation and warns that a build can succeed
  without Burst. Inspect the generated library and actual native execution.
- The offline tests cannot prove Unity import, archive-cache layout, a
  signed player, lease return, rendering, stereo sound or sustained frame
  time. On the M5 Air keep validation offscreen and silent until the user
  schedules an onscreen run. Preserve the 60 FPS requirement.
- The executable inventory, installer receipts and process lines present in
  Editor logs cover the controlled commands. An independent trace of every
  subprocess and transfer on a real runner remains outstanding. Preserve
  that evidence privately along with clean and incremental measurements.

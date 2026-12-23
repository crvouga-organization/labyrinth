# Unity Headless Editor

Protected builds use a trusted Ubuntu x86-64 GitHub Actions runner. Private
Server and Web validation can also run on an approved Linux x86-64 machine.
The game and local C# checks need no Editor installation.
No command here publishes an image or a build, enrolls a user, accepts terms,
or activates a personal license.

## Check the plan without a license

Run from the repository root. The policy checks and plans stay offline.
The optional metadata checks read the public Unity release record and
verify the signature attached to the Docker Hub index without pulling layers.

```sh
python3 -m unittest discover -s tools/headless
./lab doctor --policy
./lab doctor --packages
./lab doctor --metadata --target server
./lab doctor --signature
./lab build server --plan
./lab build web --plan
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

The [package audit](packages.md) records the 38 packages resolved during
a Linux Server import. The December 2026 preflight matched Unity's release metadata
for Server, Linux, Mac and WebGL. A separate Notation 1.3.2 run verified the
pinned base and inspected the signing leaf. These checks fetched public
metadata only. No image layers or Unity installers were pulled.

## Private offscreen Editor tests

On the trusted Linux x64 installation described below, run either suite
from a clean project root. Both commands require an existing signed-in
session. They remove the display variables and request no graphics or audio.

```sh
python3 -IB tools/headless/native.py --test edit
python3 -IB tools/headless/native.py --test play
```

Each command exports the current commit to a fresh private directory under
`.local/tests/`, bakes all content and stages a separate Unity project.
Edit Mode runs `Labyrinth.Tests` with ID-zero validation inputs. Play Mode
first runs `Build.PreparePlay` for the Linux player and verifies its generated
identity before and after `Labyrinth.PlayTests`. This local Play Mode run
uses the Editor. The protected runner tests a standalone Linux player.

The Edit Mode journey surveys the same pair twice and checks byte equality
on that Editor. It reopens the issued chart before running Unity Physics.
The footing test walks to the market, buys supplies and stops on the slope
for 30 seconds, reloading halfway through. It checks for less than 1 cm of
horizontal drift and walks back to verify the purchase.
Find `journey-7-unity-v1.chart` beside the JSON trace and CSV commands under
`Source/.local/headless/edit/review/`. Compare its SHA-256 with the trace's
`chartSha256` before using those coordinates. For a cross-runtime check,
mount that file with `./lab world --seed 7 --mount PATH`. Add `--study` to
export both landfalls to `.local/survey/` with the axes and origin for the
recorded positions. A fresh survey on another runtime can differ even when
it starts from the same seed.

Success prints a JSON summary and writes `tests.json` beside the private
`Source` directory. It records the requested suite, passing count, source
revision, content identity and SHA-256 of the NUnit report. The suite must
contain every [required case](trace.py), and its passing count must cover
the entire report. Skipped cases, failed tests and unexpected import
changes block success. Keep the XML and logs under
`Source/.local/headless/<edit-or-play>/` private. The tests produce no
player package or visual performance measurements.

## Private Server and Web validation

From a clean project root, as the signed-in owner of the approved Linux x64
Personal installation, run

```sh
python3 -IB tools/headless/native.py
```

For two shorter jobs, start with

```sh
python3 -IB tools/headless/native.py --server-only
```

This creates a new private copy and stops after validating the server.
Keep the returned JSON's `source` field. From the **original clean root at
the same commit**, pass that directory as an absolute or root-relative path
in the second job. Replace the example path with the one you received.

```sh
python3 -IB tools/headless/native.py --finish-web .local/pairs/0123456789ab-abcdefgh/Source
```

The first job writes `server-only.json` beside `Source`. The second verifies
that original directory, its detached revision, Git metadata, source bytes
and executable bits against the caller's commit. It rechecks the content
bake, both server receipts, packaged files and installed tools before Web
compilation. It uses the caller's Python tools and never invokes Git inside
the supplied copy. Leave that copy undisturbed between jobs. If it moved,
the inputs changed or Web compilation already started, start a fresh pair.
Only a completed pair gets `verified.json`.

This command has no release mode or CI entry point. It expects the existing
standalone CLI at `~/.local/bin/unity`, the dedicated 6000.7.0f1 Headless
Editor under `~/Unity/Hub/Editor/6000.7.0f1/Editor/`, Linux Server support
and WebGL support. It verifies the binary hashes, the install receipt at
`~/.local/share/labyrinth/unity-personal/headless-6000.7.0f1.json` and three
WebGL module files before use. The user manages enrollment and sign-in.
The wrapper uses the CLI's `run` and `test` commands with display variables
removed. Unity handles its existing session and package restore.
The offline content compilers require .NET 10. The protected
[homelab release build](../../docs/deployment.md#homelab-browser-build) uses
the same verified installation under the runner account. If Package Manager
reports `ERR_UPM_UNAUTHORIZED`, refresh that account's standalone Unity
sign-in before starting a fresh run.

Use **browser-ci** with **compare** to rehearse the same reservation on two
workers. Native release receipts exclude wall time, retained in the private
report. [Unity NoUniqueIdentifier](https://docs.unity3d.com/6000.0/Documentation/ScriptReference/BuildOptions.NoUniqueIdentifier.html)
zeros the random build GUID for releases. The reserved ID, revision, content
and exact package hashes still identify the pair. Validation builds keep
their GUIDs. With `LABYRINTH_BROWSER_CI=true`, protected pushes upload the
pair to a private intake draft and continue through hosted verification
and deployment in that run. For [manual recovery](../../docs/deployment.md#manual-recovery)
use `reserve-web` and `python3 -IB tools/headless/browser_release.py build --run RUN_ID`
on the trusted host.

Each build exports the current commit locally under
`.local/pairs/<revision-prefix>-<unique>/Source` with no Git remote. If a pair
of this commit is still there, the command checks its source and both packages
byte for byte again and returns it without a build. If another worktree of this
repository has one, the command exports the source afresh, copies the products,
receipts and logs and puts them through the same checks. Worktrees that ask for
the same commit together share one build. Add `--rebuild` for a
fresh pair. One
content bake feeds two sequential, separate Unity project imports. The
packaged server keeps the complete catalogue. After checking all 38 pages
against the index, the Web player keeps the index and obtains its chart
from the authority. Both players share one content identity and build ID
zero. No prior Library, build or receipt is imported.

Success writes `verified.json` beside `Source` and prints the same JSON,
including the absolute `source` directory and both package hashes. In that
directory, `Builds/Server` and `Builds/Web` match the private receipts under
`.local/headless/`. Keep this directory private, including the CLI and
Editor logs. A failed run leaves no verified pair. The command never starts
a room or replaces a running session. See the
[private browser session instructions](../../platform/cloudflare/README.md#private-browser-session)
for using the matching pair with the locked Node dependencies.

### Build without another clone

Never clone the repository to build it. Commit, then run the command in your
own worktree. Every run already makes its own private copy of that commit.

`--server-only`, `--finish-web` and `--test` need the worktree to stay clean
and at the same commit until they end. To keep editing meanwhile, use **one**
extra worktree and move it to each commit you want to build:

```sh
git worktree add --detach .local/builder HEAD                 # once
git -C .local/builder checkout --detach "$(git rev-parse HEAD)"  # each new commit
(cd .local/builder && python3 -IB tools/headless/native.py)
git worktree remove .local/builder                            # when finished
```

Before the last step copy out any result you want to keep. Reusing the same
builder matters, since the limits below apply to each worktree.

### What stays on disk

Each target's Unity project, import cache and debug output go as soon as its
product is verified. The content bake goes once nothing else needs it. After
that a run keeps:

| Run | Newest kept | Contents |
|---|---|---|
| Verified pair or passing test | 3 | Source, `Builds/`, receipts, test results and logs |
| Server waiting for `--finish-web` | 2, and all under a day old | The same, with the content bake |
| Failed | 2 | Source, logs, receipts and the staged project without its import cache |

Pairs and tests are counted separately. Older copies are removed at the start
and end of each run in that worktree. `python3 -IB tools/headless/native.py --clean`
does only that. `--clean-all` applies the same rules in every worktree of this
repository, for those whose last run was killed. Copy a pair elsewhere to keep it longer.

A copy that another process uses is left alone. A copy with changed or extra
files, or a commit that this checkout has not seen on GitHub, is never removed.
Past the limit it loses its products and staging and keeps its source and logs.
Push a commit to let its old copies go. Only `--clean-all` cleans another
worktree. No command here touches another clone.

`usage.json` beside `Source` gives the bytes each stage wrote and the space
the copy holds. Git objects are links to the caller's, so they cost nothing
while the caller keeps the same pack. `du` counts them again in every copy.

[supervise.py](supervise.py) runs each command and stops everything it started
before the next step, on success, failure or interruption, and also when the
runner itself is killed. Unity's licensing client and compiler server answer
every Editor of the same user. They stay while another build runs, and the last
build stops them.
Unity's data store leaves up to 1 GiB of shared memory behind when it is
interrupted. The supervisor removes the one its own build made.

Validation servers are compiled without native debug information, which was
most of what a build wrote. Release servers keep it, in `server-debug`.

### Share the computer

Every worktree of one user on one computer takes turns with expensive work.
These commands wait by themselves:

| Kind | Commands | Counts as | At once |
|---|---|---|---|
| `unity` | `native.py` builds and tests, and the publisher's release build | 4 processors, 12 GiB | 2 |
| `render` | `./lab review`, `./lab play --offscreen`, `capture.sh`, `air.py` | 4 processors, 6 GiB | 1 |
| `browser` | `./lab turn browser -- COMMAND` | 4 processors, 4 GiB | As room allows |
| `verify` | `./lab verify` without `--contracts`, `./lab content`, and `./lab check` with `--sweep`, `--overnight`, `--survey` or `--recorded` | 2 processors, 4 GiB | As room allows |

Two Unity jobs can prepare and verify products concurrently. Native Editor
launches sharing a Unity preferences directory take an exclusive file lock
through shutdown, including launches from CI. Overlapping writers have left
trailing bytes after the XML root in `unity3d/prefs`, hiding the existing
terms record. If the file is malformed, stop all Editors for that account,
back it up, restore valid preferences and check `unity terms status 6000.7.0f1`
before retrying. The launcher never changes the operator's terms record.

Everything else starts at once, including contracts, single suites and
interactive play. Wrap other expensive commands in the kind that fits. `./lab turn`
alone lists what is running and waiting.

```sh
./lab turn
./lab turn browser -- node --test path/to/session.test.mjs
./lab turn verify --wait 600 -- dotnet run --project tools/budget -c Release
```

[turns.py](turns.py) starts jobs in order while their counts fit the processors
and 85% of the memory. A later job may pass an earlier one only when both fit.
One job always fits. A new job also waits for 10 seconds after the last start,
while too little memory is free, or while Linux reports that work was held up
in the last 10 seconds for more than 60% of the time by processors, 25% by
storage or 5% by memory. Without those reports it uses the load average. It looks
again after half a second at first and ten at most. These numbers are estimates
to revise when a measured peak disagrees.

A job is a file in `~/.local/share/labyrinth/turns/` that its process keeps
locked. The kernel drops the lock when that process ends in any way. The next job to
look then stops what the lost one left running. It recognizes those processes only by the
job's random token in their environment, never by name. Interrupting a job
passes the signal on, gives the command 45 seconds to save and then stops the
rest. A waiting job that is interrupted just leaves. `--wait SECONDS` gives up
with status 75. Nothing ever stops a live job of another worktree.

Hosted runners never wait. A command inside a turn uses that turn. Set
`LABYRINTH_TURN=off` to skip the wait when the computer is yours alone. The
[publisher's](../../docs/deployment.md#automatic-publication) release build waits like
any other. A release build under the Actions runner's own account takes no turn, but
its load holds others back. A processor quota on a job's own service counts only
against that job.
Containers and other users keep separate lists.

### Building in memory

Each target's Unity project is staged in a private folder under `/dev/shm` when
the run may still use 12 GiB there and in its processes (20 GiB for a release).
[scratch.py](scratch.py) takes the smallest of the host's free memory and every
limit above the run. Otherwise it uses the disk, with the same checks. The run
prints which one it chose. Products are copied to disk before they are verified.
A failed project comes back without its import cache and products. A project left
by a killed runner goes at the start of the next target built on that host.
A measured Server and Web pair wrote 0.78 GB this way, against 10.96 GB on disk.
Its staged project reached at least 6.3 GiB and the run's memory peaked at 10.3 GiB.
Swap is not in those bytes. Under memory pressure the host moved up to 0.5 GiB there.

Unity's `Library` is never carried from one run or target to another. Doing so
would save the package extraction and part of the compilation, but a passing
build would no longer prove that its commit builds from a cold import.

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
is generated per target. It copies two scripts and, for Web, the module
digests. It installs one supported module,
matches the executable against the verified archive’s `Editor/Unity` member
and rechecks its SHA-256 before use.

The [PR workflow](../../.github/workflows/pr.yml) runs C# gameplay,
assembly and platform checks on ordinary hosted machines without access to
a license server. Follow the [private validation guide](../../.github/validation/README.md)
to authorize a single reviewed draft commit and runner group. Choose the
target in [Expedition](../../.github/workflows/verify.yml). Server validation
also passes a short-lived, verified copy to a separate unprivileged recovery
test. Licensing records, raw logs and credentials stay off the artifact.
The workflow has no signing or deployment permissions.

```sh
./lab doctor --ci --target server
./lab test edit
./lab test play
./lab build server
./lab build web
./lab build linux
```

Each invocation holds the checkout lock, provides 8 GiB shared memory and
writes private evidence to `.local/headless/`. Only the verified local
image ID is accepted. The container receives an isolated project copy
with empty generated asset and build folders. It shares only the checkout's
private Library across invocations. Source and package bytes must still match
after import. Keep the private project copy for diagnosis on any drift.
The prior output in `Builds/` moves into private evidence only after
its replacement passes report and file checks. Keep raw logs private.

Two disposable Server imports created `Assets/DefaultVolumeProfile.asset`
and `Assets/UniversalRenderPipelineGlobalSettings.asset`, each with a
`NativeFormatImporter` sidecar. The shared import check accepts either no
such output or all four files in the private project only. It verifies the
profile link, the two managed reference tables, the script identities and
the remaining YAML bytes. Only the generated GUIDs and managed reference
numbers may vary. These paths must stay absent from the source checkout.
The build's separate `Assets/Generated` and `Assets/StreamingAssets` trees
remain reserved for generated and staged products.

## Evidence retained from a job

On an eligible Actions runner the existing test and build commands create
a separate host directory in `RUNNER_TEMP`. The Editor cannot mount it.
Set `TARGET` to the actual job name, one of `edit`, `play`, `server`, `web`
or `linux`. Check the exact file set before retaining any evidence, including
on a failed job.

```sh
directory="$RUNNER_TEMP/labyrinth-evidence-$GITHUB_RUN_ID-$GITHUB_RUN_ATTEMPT-$TARGET"
python3 -IB tools/headless/trace.py verify "$TARGET"
```

The verifier accepts a valid failure report. Keep the original command's
exit status. Retain only `$directory/outcome.json` and, for test jobs,
`$directory/results.xml`. Plans write nothing. A hard interruption or failure
to create a fresh evidence directory may leave no verifiable report.

- The JSON records schema 1, the full workflow SHA, run ID and attempt,
  job, build target, start and end in Unix seconds, status and final phase.
  Edit and Play Mode both target Linux. The `originals` map gives SHA-256
  digests of available private files, including the image build log,
  container and Editor logs, receipts, original test XML and build report
  where applicable. Test jobs bind the retained XML with `resultsSha256`.
  No tool arguments, paths from logs, failure messages or credentials are
  copied into the report.
- The host validates the complete Editor receipt against the image pins.
  Play Mode preparation and execution must agree byte for byte. The
  `toolchain` field holds the Docker image, Editor executable and both
  archive digests. The verifier reconstructs the expected receipt digest.
  Missing or invalid receipts cannot support a passing job.
- Each Docker attempt in `invocations` gives start and end in Unix
  milliseconds, the client's exit code and a SHA-256 of the lowercase
  container ID without a newline. The temporary ID file stays outside the
  container mounts and is removed after hashing. An unavailable code or
  ID is null. Correlate each attempt, including Play Mode preparation,
  against independent host and floating-server records. These times cover
  the Docker client. They cannot establish when a lease was held.
  The record always says `leaseReturn: unverified`.
- The `observations` counters cover `Launching`, `Starting process` and
  `Downloading` lines in each Editor log, including indented entries.
  Only reviewed tools under the pinned Editor and locked registry downloads
  are recognized. Unknown events fail even after a counter reaches 65,535.
  A readable log without a process event is `unobserved` and cannot pass.
  Even `checked` means only the observed lines passed. Coverage is partial.
- The XML repeats the job identity, required full case names, counts,
  results and available durations in seconds. Additional case names
  become numbered labels. Missing or malformed XML produces a failed
  summary with zero observed cases. A passing test report alone cannot
  establish success of the surrounding job.
- The verifier reconstructs the allowed bytes and rejects altered fields,
  extra files and links. JSON is limited to 16 KiB and XML to 32 KiB.
  Collection limits each original to 512 MiB, an observed line to
  256 Ki characters and the input XML to 2 MiB and 128 cases.

## Player and server identity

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
recipe is saved as `content.json`. Every target stages all 38 pages, both
indexes and the fourteen shared ingredient families before invoking Unity.
The runner checks every staged digest against the packaged bytes. Test
the same inputs without a license with `./lab content NEW_DIRECTORY --rebuild`.
The receipt binds the source trees, both index digests and each payload.
A missing or damaged bank stops the build.

Only the existing protected main deploy workflow may provide a nonzero ID.
The runner checks the checkout against `GITHUB_SHA`, validates the prepare
job's shared `BUILD` against the Actions run number encoded as
`GITHUB_RUN_ID * 1000 + GITHUB_RUN_ATTEMPT`, and requires it to exceed
`LABYRINTH_PREVIOUS_RELEASE_ID`. Browser preparation reads that floor from
the repository variable of the same name (0 when unset) and passes it to
every builder and the independent consumer.
The validation workflow supplies neither input. Promotion must independently
recheck the floor to reject a delayed run.

## Editor entry points

[Build.cs](../../Assets/Labyrinth/Editor/Build.cs) checks the actual
active platform, fixed step and runtime startup methods. It creates an
empty bootstrap scene and a one-scene build list. The player owns runtime
startup. The build checks [compiled assembly references](https://docs.unity.com/en-us/engine/6000.7/script-reference/unityeditor/compilation/compilationpipeline/getassemblies)
before invoking `BuildPipeline.BuildPlayer`. Any Editor or test assembly,
or a presentation assembly on the server, blocks the build. A fresh
BuildReport, executable header and expected runtime are required before
a local product can replace its predecessor. Both Linux targets use IL2CPP.
The [dedicated server check](../player/server_payload.py) verifies the
native game library, metadata, six project assemblies and both startup
methods in the stripped product. Local server builds compile one C++ file
at a time to keep peak compiler memory down.

[Presentation.cs](../../Assets/Labyrinth/Editor/Presentation.cs)
generates an [URP 17.7](https://docs.unity3d.com/Packages/com.unity.render-pipelines.universal@17.7/api/UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset.html)
Forward+ renderer and pipeline with linear lighting, HDR, 2× MSAA, native
render scale, depth, SRP batching and a 2048-pixel main shadow map.
The build imports the Tideglass UI theme and checks Unity's
[shader diagnostics](https://docs.unity.com/en-us/engine/6000.7/script-reference/unityeditor/shaderutil/shaderhaserror).
The district and sky templates reference the actual Tide and Timber
and High Water Sky shaders. The runtime copies these materials for each
island. A packaged Play Mode test checks both names, instancing, cloud
and pigment inputs and the theme. Actual lighting still requires a
rendered player on the target device.

For [Play Mode](https://docs.unity.com/en-us/engine/6000.7/manual/programming-environment/test-framework-introduction/reference-command-line)
the runner prepares this same scene and pipeline first, then launches a
second process with the same staged assets for a built Linux x64 player.
Edit Mode uses its own assembly. Both jobs require every named NUnit case,
nonzero successful counts and zero skipped tests on fresh XML. A Linux
test player launch without a display remains unverified. No virtual display
fallback is permitted.

## Open gates

- The [public licensing health check](https://docs.unity.com/en-us/licensing-server/server-setup-test)
  establishes service availability. A real lease and return, including an
  interrupted build, require independent server evidence. Preserve a
  sanitized record of that run. A normal exit alone cannot establish return.
- The [6.7 target matrix](https://docs.unity.com/en-us/engine/6000.7/manual/building-and-publishing/docker/requirements-reference)
  supports `linux-server`, `linux-il2cpp` and `webgl`, the only targets
  this project builds. [Burst’s platform reference](https://docs.unity.com/en-us/engine/6000.7/manual/programming-environment/script-compilation/burst/building-projects)
  warns that a build can succeed without Burst. Inspect the generated library and actual native execution.
- The offline tests cannot prove Unity import, archive-cache layout, a
  signed player, lease return, rendering, stereo sound or sustained frame
  time. On the M5 Air keep validation offscreen and silent until the user
  schedules an onscreen run. Preserve the 60 FPS requirement.
- The executable inventory, installer receipts and process lines present in
  Editor logs cover the controlled commands. An independent trace of every
  subprocess and transfer on a real runner remains outstanding. Preserve
  that evidence privately along with clean and incremental measurements.

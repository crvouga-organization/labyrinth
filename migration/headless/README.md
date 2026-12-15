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

```sh
./lab doctor --ci --target server
./lab test edit
./lab test play
./lab build server
./lab build linux
./lab build mac
```

Each invocation holds the checkout lock, mounts the project, provides 8 GiB
of shared memory and writes private evidence to `.local/headless/`. Build
outputs stay under `Unity/Builds/`. A prior target directory moves into that
job’s private evidence before a build. Keep raw logs private. Sign and test
the product separately. [Play Mode](https://docs.unity3d.com/Packages/com.unity.test-framework@1.3/manual/reference-command-line.html)
targets a built Linux x64 player. The required NUnit methods, successful
counts and zero skipped cases are checked on fresh results.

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

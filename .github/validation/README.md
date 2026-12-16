# Private validation

Use the [manual Expedition workflow](../workflows/verify.yml) with the approved
branch selected. Its normal choice and the existing schedule run the expedition.
Choosing one of `edit`, `play`, `server`, `linux` or `mac` requests exactly one
licensed job. A verified server build also runs the room recovery check
on a fresh GitHub-hosted machine. The [reusable workflow](../workflows/unity-validation.yml)
comes from that same commit. Start a fresh request for each review.

## Authorization

The infrastructure owner must already have authorized the private repository,
the specific workflow and the runner. Three repository or organization
variables identify the permitted request.

| Variable | Approved value |
| --- | --- |
| `LABYRINTH_UNITY_APPROVED_REF` | Full `refs/heads/…` name of the open draft branch |
| `LABYRINTH_UNITY_APPROVED_SHA` | All 40 lowercase hexadecimal digits of its reviewed head commit |
| `LABYRINTH_UNITY_RUNNER_GROUP` | Exact name of the isolated, authorized Linux x64 runner group |

The group must allow the job defined in
`crvouga-organization/labyrinth/.github/workflows/unity-validation.yml` at
the approved revision. Restrict it to that reusable workflow by full SHA
where supported. Access policy is enforced by GitHub. A group name alone
cannot establish eligibility. Never share a privileged runner or cache with
untrusted pull request jobs.

A hosted job checks the caller, request, draft head and existing
`unity-validation` environment using read-only access. It runs no project
code. Missing authorization, protection or API access stops validation.
The environment must allow the approved branch and require reviewers.
Review the target and SHA shown on the job before authorizing the runner.
[Required reviewers still apply with deployment creation disabled](https://docs.github.com/en/actions/how-tos/deploy/configure-and-manage-deployments/control-deployments).
The workflow creates no infrastructure and requests no signing, deployment
or repository write permissions.

The dedicated Ubuntu x86-64 host needs Docker Engine 23+, eight effective
cores, 16 GB RAM, adequate storage, Notation, existing terms data and a
[reachable floating license server](https://docs.unity.com/en-us/engine/6000.7/manual/building-and-publishing/docker/requirements-reference).
Confirm lease return in the server records after every run, including failure
or cancellation. The build receipt intentionally leaves that fact unverified.

## Retrieving a build

Successful builds retain a private player artifact for one day. Repository
readers can download it. Raw logs, editor caches, configuration and the
checkout stay outside the artifact. The helper uses
the same validation checks as the player launcher, freezes a verified copy,
preserves executable bits and internal links, and removes host ownership
from archive entries.

```sh
gh run download "$RUN_ID" --repo crvouga-organization/labyrinth \
  --name "validation-$TARGET-$SHA-$RUN_ID" --dir "$EMPTY_PRIVATE_DIRECTORY"
```

Compare the SHA-256 of `player.tar.gz` with both the run's verified archive
digest and `archiveSha256` in `receipt.json`. Compare the SHA-256 of
`receipt.json` with the builder's separate receipt digest. These are
integrity checks.
The artifact carries no release signature. Verify the matching revision,
target and validation ID zero before unpacking the target directory into
the matching checkout's `Builds` folder. Place its receipt at
`.local/headless/<target>.json`. Keep the build separate from installed apps
and production channels. The launcher checks the entire package again.

## Inspect a test or build

The [evidence step](evidence/action.yml) runs after both successful and
failed Editor commands. It verifies a separate one-day private artifact named
`evidence-<target>-<sha>-<run>-<attempt>`. Check the run and attempt, revision,
status, phase and timestamps in `outcome.json`. Test jobs also include a
sanitized `results.xml` with the required cases, counts and outcomes. The
record supplies SHA-256 digests for the private originals and the sanitized
test file. A failed test remains a failed job even if the report verifies.

The counts describe only process and download lines observed in Editor logs.
They cannot establish a complete process inventory or license return. Check
both against independent host and floating-server records. A cancellation,
runner failure or unsafe report may leave no artifact. Treat that as missing
evidence. Never attach a raw log as a substitute.

## Isolated server recovery

After the local guest and checkpoint probe succeeds, the builder passes the
two SHA-256 values as job outputs. A separate Ubuntu x64 job checks out the
same commit, copies the six public lobby assets and checks the locked Worker
dependencies. The [artifact action](https://github.com/actions/download-artifact/releases/tag/v8.0.2)
downloads just that run's private server bundle.

The [receiver](receive.py) verifies both hashes, a clean checkout, the
validation identity and the room contract before extraction. It restores the
package into a new directory, preserves internal links and executable bits,
and verifies every byte against the receipt before exposing the server.
Existing builds are never replaced.

Only [network setup](loopback.sh) uses the hosted runner's passwordless
sudo. It creates a disposable network namespace and brings up loopback.
It then drops privileges, supplementary groups and capabilities and starts
the [Worker and lobby tests](../../platform/cloudflare/README.md#exercise-hosted-recovery)
as the runner with an empty home and offline npm. The packaged server and
Miniflare must recover four guests after replacement for both bundled and
seeded rooms. A failure fails the server request. Recovery uploads nothing
and uses no Unity installation, Docker daemon, production account or tokens.

Run `python3 -B -m unittest discover -s .github/validation` for offline tests.

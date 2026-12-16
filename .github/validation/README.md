# Private validation

Use the [manual Expedition workflow](../workflows/verify.yml) with the approved
branch selected. Its normal choice and the existing schedule run the expedition.
Choosing one of `edit`, `play`, `server`, `linux` or `mac` requests exactly one
validation job. The [reusable workflow](../workflows/unity-validation.yml)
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

Successful builds retain a single private artifact for one day. Repository
readers can download it. Test jobs upload nothing. Raw logs, editor caches,
configuration and the checkout stay outside the artifact. The helper uses
the same validation checks as the player launcher, freezes a verified copy,
preserves executable bits and internal links, and removes host ownership
from archive entries.

```sh
gh run download "$RUN_ID" --repo crvouga-organization/labyrinth \
  --name "validation-$TARGET-$SHA-$RUN_ID" --dir "$EMPTY_PRIVATE_DIRECTORY"
```

Compare the SHA-256 of `player.tar.gz` with both the run's verified archive
digest and `archiveSha256` in `receipt.json`. These are integrity checks.
The artifact carries no release signature. Verify the matching revision,
target and validation ID zero before unpacking the target directory into
the matching checkout's `Builds` folder. Place its receipt at
`.local/headless/<target>.json`. Keep the build separate from installed apps
and production channels. The launcher checks the entire package again.

Run `python3 -B -m unittest discover -s .github/validation` for offline tests.

# Review desktop download retention

[The planner](retention.py) reads two private local observations and prints a
review list to stdout. It has no service client, credentials, signing step or
write mode. It cannot authorize cleanup. Follow the [delivery rules](../../docs/deployment.md)
for publication and rollback.

## Run offline

Use Python 3.11+ and canonical absolute paths to regular files without links.
Obtain both lowercase SHA-256 values independently from the trusted observers.
Each digest covers the original bytes including any trailing newline. Deriving
the expected hashes from the local copies would defeat the check.

```sh
python3 -ISB platform/desktop/retention.py "$pointer" "$inventory" \
  --channel-sha256 "$pointer_pin" --inventory-sha256 "$inventory_pin"
python3 -B -m unittest discover -s platform/desktop -p test_retention.py -v
```

Use the exact hosted `/desktop/current.json` response, a JSON object containing
only `id` (at most 1 KiB). Release numbers are positive signed 64-bit JSON
integers. Preserve their full precision, including values above 2⁵³.

An independent inventory observer must authenticate the release, account for
all pages, consult the active, pending and rollback owners and verify the
publication records. Check the channel and inventory again after collecting
them. Discard an observation if either changed. Supply one UTF-8 JSON object
of at most 8 MiB with exactly these fields.

| Field | Meaning |
| --- | --- |
| `format`, `repository`, `tag`, `releaseId` | `1`, `crvouga-organization/labyrinth`, `desktop` and the positive repository release ID that owns the assets |
| `observedAt`, `complete` | Unix time in whole seconds at observation and `true` only after a complete, consistent read |
| `current`, `channelSha256` | Hosted build number and SHA-256 of the exact pointer observed with the inventory |
| `active`, `pinned`, `pending`, `rollback` | Four arrays of distinct build numbers. Include current in active, every in-flight build in pending and at least one working earlier build in rollback. Protect references across all platforms. |
| `assetCount`, `assets` | Total count and complete array of assets, including unrelated files. Each object has exactly `id`, `name`, `uploader` (login), `state`, `size` (bytes) and `digest` (`sha256:` plus lowercase hex). Keep unknown uploader or digest as `null`. |
| `published` | Array of authenticated [channel finalization summaries](README.md#protected-channel-jobs), one per published build and platform. Copy `identity`, `platform`, `archive`, `manifestSha256`, `proofSha256` and `verified` exactly. Omit a summary if verification is unavailable. Preserve the assets in the inventory. |

The planner rejects stale observations over five minutes old, future timestamps,
changed or mismatched inputs, duplicate records, contradictory build identities
and incomplete current evidence. It rereads both files before printing. A
failure exits nonzero without a list. A digest confirms the observed bytes.
The observer remains responsible for completeness, signature verification and
freshness at the source. Repeat the review after any channel or inventory change.

## Read the result

Each build needs exactly the finalized `channel-<id>-<platform>.json` and
`game-<id>-<platform>.zip` pairs, fully uploaded by `github-actions[bot]`.
The proof and archive digests and archive length must agree. A missing
member, unknown target, unexpected sidecar, different owner or partial upload
keeps that entire build out of the count. The pointer, starter downloads,
signature files and proofs are never review candidates.

For each of Linux x64 and ARM64, both Mac architectures and Windows x64,
`coverage` reports whether the current pair exists, which rollback builds
are available and how many additional unreferenced complete predecessors
stay. Missing current or rollback coverage preserves every build on that
platform. Keep the current build, every newer build, all references and the
30 most recent complete unreferenced predecessors, or all if fewer exist.

`review` lists only older archive identities, sorted by platform and build,
with archive length, digest and the associated proof digest for comparison.
The two evidence digests bind the list to this observation. An empty list
means no archive qualified for review. The tests use synthetic records only.

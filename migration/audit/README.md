# Independent retirement review

Run the strict gate on a clean candidate. Keep this directory and the
adjacent `baseline.py` in the archived review checkout. The candidate does
not need these tools, the previous game or its compiler. The reviewer needs
local Git objects for the frozen base and an up-to-date `origin/main`.
No command fetches, builds, executes package contents or changes Git state.

```sh
python3 migration/audit/check.py --self-test
python3 migration/audit/check.py --report-only
python3 /review/migration/audit/check.py --tree /clean/game --evidence /review/run
```

The default tree is the script's checkout. The default evidence directory
is its sibling named `<checkout>-evidence`. The strict gate returns 1 for
open items and 2 when it cannot inspect the baseline or candidate.
`--report-only` returns 0 after a completed inspection and prints the
full JSON report. Its `status` still says `blocked` until every gate passes.
Never use report-only mode as a release check.

## Review record

Supply `report.json` outside the candidate. The report-only output gives
the exact 753 source mappings, 69 required check IDs and owners, expected
assertions, main changes and reviewed attribution digests. A mapping describes
responsibility. It does not establish successful replacement.

- Set `version` to 1. Bind `baseline`, `revision` and `main` to the full Git
  SHAs. Every `mainChanges` path needs a test ID and reason. Include
  `attributions` as a file-to-SHA-256 map of reviewed notices and
  `risks` as an array. Only legal text can retain necessary historical credits.
- Each `resolutions` row groups `paths` under a single frozen `test`, an actual
  tracked `target` file and a `reason`. Use `action` of `replaced`, `retained`
  for an in-place platform or operational responsibility, or `withdrawn`
  with an `approval` artifact for an explicit user decision. Each source must
  appear once. The lobby must leave the retired client directory.
- Each `checks` row includes `id`, `owner`, `baseline` observation, `reference`
  artifact path, `test` matching a passing NUnit case's full name, `result`
  of `passed`, measured `seconds`, `observed` outcome and `artifact` path.
  Record failures as observations. Use separate `reviewer` and `implementer`
  identities for the independent run. Artistic approval needs an approval
  artifact. Each bank also names its frozen `sourceSha256`.
- Each `artifacts` entry contains a relative `path`, positive `bytes`,
  lowercase `sha256` and `kind`. Keep reference and review evidence private.
  Use `reference`, `observation` or `approval` for those attachments.

## Reusable package checks

Keep [quality.py](quality.py) with normal build tools. It works without
the historical checker. Pass the trusted candidate SHA and the digest of
the expanded catalogue from independent build records.

```sh
python3 quality.py /review/run --revision "$REVISION" --catalogue "$CATALOGUE"
```

The package roles are `mac`, `linux`, `server` and `container`. Supply inspectable
ZIP, tar or OCI exports. The visitor follows nested archives by signature,
checks executables and runtime libraries, and compares every shipped
catalogue. Inventory names use `!` between nested members and `!payload`
for a compressed stream. The input and expanded catalogue digests identify
the independently checked 38-page collection. Both hash compact sorted-key
JSON mapping basenames to lowercase file SHA-256 values. Only the expanded
map includes `islands.index`. A changed collection requires another independent
review. The gate checks pinned Brotli bytes without running a decompressor
from the candidate.

Provide `tests` NUnit XML and four revision-bound JSON records. The `manifest`
contains the shared ID, protocol, schema, generator, content digest and a
package role-to-digest map. `dependencies` contains the assembly names,
package versions and a `binaries` array of paths, digests and resolved
dependency lists. `processes` contains the complete `commands` array of argv
arrays. `metrics` follows the measured fields in `quality.measure` for the
warm four-player release voyage. An offscreen study cannot pass this test.

## Limits

Trust the independent collector and verify signatures and approval identity
outside this parser. File hashes establish which evidence was reviewed.
They do not attest to the operator, completeness of a trace or the quality
of a playthrough. Static inspection can find known signatures, dependencies
and mismatched inventories. It cannot prove the origin of arbitrary stripped
machine code. Encrypted, unknown or excessive archive inputs need review.
Limits are eight nested levels, 100,000 entries, 256 MiB per nested ZIP
and 16 GiB of expanded leaves per package. Zstandard requires a Python
interpreter with `compression.zstd`.

# Protected Linux desktop components

Use the [protected channel job](README.md#protected-channel-jobs) on a clean
Linux x64 builder at the exact deployment SHA. Supply its protected GitHub
context, shared `BUILD`, authenticated previous release ID and independently
issued `LABYRINTH_PLAYER_RECEIPT_SHA256`. The builder checks the full IL2CPP
player, package lock, catalogue, ingredients and native libraries. A validation
build or the experimental Mac backend cannot enter this job.

Before the job, authenticate the [verifier and root](../../Bootstrap/README.md#release-verification)
and approve the redistribution text. Use a directory with exactly these
regular files. Pass lowercase SHA-256 values from that independent approval.

| File | Protected digest | Approved contents |
| --- | --- | --- |
| `cosign` | `LABYRINTH_COSIGN_SHA256` | Executable Linux x64 Cosign v3.1.6 |
| `trusted_root.json` | `LABYRINTH_SIGSTORE_ROOT_SHA256` | Authenticated public Sigstore root |
| `notices.txt` | `LABYRINTH_NOTICES_SHA256` | UTF-8 Apache 2.0 license, applicable runtime and dependency notices, attribution and provenance including sigstore-go v1.4.1 |

The verifier version is vouched for by its approved digest. The builder never
runs the incoming verifier or reads expected hashes from the input directory.
Only `cosign` may be executable. Keep upstream authentication evidence private.

Set `DOTNET_ROOT` to the approved .NET 10 SDK directory. Have the corresponding
self-contained Linux x64 runtime and SDK packs installed or in a protected
`NUGET_PACKAGES` cache. Package sources are cleared. The local icon command
requires FFmpeg with librsvg in the system path. Supply the tested minimum
Linux kernel version as `minimum_kernel` and canonical absolute paths.

```bash
stage=$(mktemp -d "$RUNNER_TEMP/desktop.XXXXXXXX")
python3 -ISB platform/desktop/components.py \
  --product "$builds/Linux/Labyrinth" --receipt "$receipts/linux.json" \
  --trust "$trust" --minimum-os "$minimum_kernel" --output "$stage/components" \
  > "$stage/summary.json"
```

Pass the summary's `desktopReceiptSha256` as the independent protected
`LABYRINTH_DESKTOP_RECEIPT_SHA256` output. Preserve executable modes when
transferring `$stage/components/parts` and `$stage/components/desktop.json`
to the channel job as `--parts` and `--parts-receipt`. The receipt binds the
raw player receipt, icon master, trust pins and every shipped sidecar.
The signed ZIP includes `notices.txt`. SDK debugging tools stay out of it.
This step grants no signing, activation or publication authority.

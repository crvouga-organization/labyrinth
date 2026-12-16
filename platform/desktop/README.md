# Labyrinth desktop packages

**Release is blocked.** The [pinned Headless Editor](https://docs.unity.com/en-us/engine/6000.7/manual/building-and-publishing/docker/requirements-reference)
offers [experimental CoreCLR](https://docs.unity.com/en-us/engine/6000.7/manual/programming-environment/scripting-backends/coreclr)
for Mac. The validation player has build ID zero and skips installed activation.
The development command has no signing, installation, activation or publication
path. A local receipt checks consistency. It cannot prove who built a file.

## Offline checks

From the repository root, with Python 3 and Swift 6 already available, run

```sh
python3 -B -m unittest discover -s platform/desktop -v
work=$(mktemp -d)
swiftc -parse-as-library -swift-version 6 -j1 -warnings-as-errors \
  -module-cache-path "$work/modules" platform/desktop/OpenStream.swift \
  platform/desktop/tests/OpenChecks.swift -o "$work/OpenChecks"
TMPDIR="$work" "$work/OpenChecks"
platform/desktop/icon.sh "$work/icons"
```

The tests use temporary files, inert headers, synthetic records, a pipe and
simulated Apple tool output. They need neither an Editor nor a game install.
The icon command uses local FFmpeg with librsvg. [Icon.svg](Icon.svg) adapts
the original `HarborPrint.Cutter` geometry and inks to a square viewport.
The 1024 px PNG also supplies Linux. On Mac, `iconutil` compiles the ten
[standard and Retina images](https://developer.apple.com/library/archive/documentation/Xcode/Reference/xcode_ref-Asset_Catalog_Format/IconSetType.html).
Keep the SVG, iconset and other build inputs out of the app.

## Inputs

Pass canonical absolute paths to isolated build outputs. The directory
containing the product must hold only that target's complete player build.
Use the matching headless job receipt from the same checkout. The
[player checks](../../tools/player/build.py) bind the source trees, package
lock, target, editor, runtime, build identity, executable, indexes, ingredient
files and full product digest. The product is copied once into fresh staging.
Only this copy receives the registration keys and additional files.

```sh
python3 -B platform/desktop/bundle.py --dry-run \
  --product "$builds/Mac/Labyrinth.app" --receipt "$receipts/mac.json" \
  --parts "$parts" --parts-receipt "$receipts/desktop.json"
```

For Linux x64 use `$builds/Linux/Labyrinth`, `linux.json` and Linux parts.
The command returns counts and SHA-256 digests and removes its temporary
archive. The validation ZIP cannot activate a player.

| Input or output | Mac arm64, relative to Labyrinth.app/Contents | Linux x64, relative to package root |
| --- | --- | --- |
| Player from build | `MacOS/Labyrinth`, Unity resources and libraries | `Labyrinth`, `Labyrinth_Data`, Unity and IL2CPP libraries |
| App entry | `MacOS/Launcher` | `Labyrinth.Bootstrap` |
| Supervisor | `Helpers/Labyrinth.Bootstrap` | `Labyrinth.Bootstrap` |
| Pinned verifier | `Helpers/cosign` | `cosign` |
| Pinned trust data | `Resources/trusted_root.json` | `trusted_root.json` |
| Icon | `Resources/Labyrinth.icns` | `Labyrinth.png` |

The parts directory mirrors the table excluding the player. Include every
required bootstrap sidecar there. Keep [Mac code and data in their proper
locations](https://developer.apple.com/documentation/bundleresources/placing-content-in-a-bundle).
Bundle managed dependencies in the Mac apphost. Native dylibs can accompany
it in Helpers. Linux also accepts managed sidecars at the package root.

The trusted builder supplies a separate `desktop.json` with these fields.

| Field | Expected value |
| --- | --- |
| `format`, `revision`, `selfContained` | `1`, the full checkout SHA and `true` |
| `platform`, `runtime`, `minimumOs` | `macos-arm64`, `osx-arm64`, at least `13.0` and the player's deployment target. For Linux use `linux-x64` for both names and its verified minimum kernel version. |
| `playerReceiptSha256`, `iconSourceSha256` | Raw SHA-256 of the job receipt and Icon.svg |
| `cosignVersion` | `v3.1.6` |
| `LabyrinthCosignSha256`, `LabyrinthSigstoreRootSha256`, `LabyrinthAppleTeam` | Exact protected bootstrap build properties. Team is required on Mac. |
| `files` | Every parts-relative path mapped to its lowercase SHA-256, including sidecars |
| `signedAppSha256` | For Apple preflight only, [package_digest](../../tools/player/package.py) of the stapled `Labyrinth.app` directory |

## Protected build order

1. Independently authenticate the target's official cosign v3.1.6 binary
   (sigstore-go v1.4.1) and trusted root before use. Preserve provenance and
   redistribution notices with release evidence. On Mac the authorized
   signer signs the verifier first. Pin the resulting executable bytes and
   root bytes in the bootstrap build. Never re-sign the pinned verifier.
2. Publish [Bootstrap](../../Bootstrap/README.md) with .NET 10, Release,
   `--self-contained true -p:PublishSingleFile=true`, the target RID and
   the exact `-p:LabyrinthCosignSha256`, `-p:LabyrinthSigstoreRootSha256`
   and Mac `-p:LabyrinthAppleTeam` values above. Keep debug symbols separate.
   Compile only the two Swift sources into the Mac entry, using
   `xcrun swiftc -parse-as-library -O -target arm64-apple-macosx13.0 Launcher.swift OpenStream.swift -o "$parts/MacOS/Launcher"`
   from this directory. No shell runs inside the bundle.
3. Use `bundle.stage` with a fresh output directory on an isolated builder.
   The signing owner follows [Apple's inside-out procedure](https://developer.apple.com/documentation/xcode/creating-distribution-signed-code-for-the-mac)
   in `macos.signing_order`, verifying the already signed cosign. Require
   Developer ID Application, the approved team, hardened runtime and secure
   timestamps. Apply [CoreCLR.entitlements](CoreCLR.entitlements) only to
   the [self-contained .NET apphost](https://learn.microsoft.com/en-us/dotnet/core/deploying/macos)
   and CoreCLR validation player. Seal the app last. Keep secrets out of
   arguments, logs and the output tree.
4. [Notarize and staple](https://developer.apple.com/documentation/security/customizing-the-notarization-workflow)
   the complete app in the protected job. Record the final digest. Replace
   `--dry-run` with `--signed-app "$sealed/Labyrinth.app"` for read-only
   comparison, [signature requirements](https://developer.apple.com/documentation/technotes/tn3127-inside-code-signing-requirements/),
   runtime, entitlement, stapler and Gatekeeper checks on Apple Silicon.
   Test a clean quarantined extraction and a second updated copy separately.
5. Only a future approved release job with a supported player and a monotonic
   positive signed 64-bit ID can use the sealed tree for delivery. Use
   `artifacts.archive` on its parent to create `game-<id>-<platform>.zip`
   and return the exact format-2 manifest bytes. Sign manifest and whole
   archive independently through the protected main workflow. Require
   `Labyrinth.Bootstrap --verify-channel <channel-file> <game-zip>` on
   the final bytes before promotion. No development command enables this.

The ZIP uses regular nonempty files, mode 100755 or 100644, no directory
entries, SHA-256 per file and per 1 MiB archive chunk, at most 4096 files,
2 GiB expanded and 768 MiB compressed. The full signed proof must fit 2 MiB.
Framework symlinks, hard links and case collisions block packaging. Preserve
that failure for review if the real toolchain needs a different file format.

## Open events

[AppKit](https://developer.apple.com/documentation/appkit/nsapplicationdelegate/application(_:open:))
delivers a single invitation or document to the accessory launcher. It
creates its [stdin pipe](https://developer.apple.com/documentation/foundation/process/standardinput)
before the first event and starts only the fixed helper with `--open-stream`.
Four outstanding writes are allowed. Each message is a 4-byte little-endian
length from 1 to 8192 and exactly that many UTF-8 bytes, with no delimiter.
Only `labyrinth://join/[a-z0-9_-]{1,32}` or an absolute local path to a
regular 1–256 byte `.labyrinth` file can pass. The launcher never reads
ticket contents or passes a path or invitation on the command line.

The bootstrap leaves stdin to the verified player only, with
`LABYRINTH_BOOTSTRAP_OPEN=1`. Close stdin for all other children. Keep
activation and recovery on their own pipes. The installed player reads
frames off-thread, validates again at use, and drains a bounded queue into
`DesktopPlayer.OpenDocument` on the main thread when the UI is ready.
Preserve the busy-session refusal and fresh hosted admission check. EOF or
invalid framing ends only the optional stream. Never log its values.

AppKit delivery, Finder and Dock drops, window drops, Gatekeeper, installed
admission and update recovery require real native evidence. Linux still
needs its own desktop entry, MIME and single-instance routing rehearsal.

"""Publish the Linux supervisor and its authenticated desktop components."""

import argparse
from hashlib import sha256
import json
import os
from pathlib import Path
import re
import subprocess
import sys
import tempfile
from types import SimpleNamespace

sys.path.insert(0, str(Path(__file__).resolve().parent))
import artifacts
from artifacts import files, read, require
import bundle
import channel
import release
from player.build import git, local
from player.package import file_digest, package_digest


TRUST = {"cosign": "LABYRINTH_COSIGN_SHA256", "trusted_root.json": "LABYRINTH_SIGSTORE_ROOT_SHA256",
         "notices.txt": "LABYRINTH_NOTICES_SHA256"}
SUPERVISOR = "Labyrinth.Bootstrap"
# The Linux single-file apphost carries the managed assemblies. Keep the
# runtime's native libraries alongside it so startup needs no extraction.
REQUIRED = {SUPERVISOR, "libcoreclr.so", "libclrjit.so", "libSystem.Native.so",
            "libSystem.Security.Cryptography.Native.OpenSsl.so", "libSystem.Globalization.Native.so",
            "libSystem.IO.Compression.Native.so", "libSystem.Net.Security.Native.so"}
OPTIONAL = {"libclrgc.so", "libclrgcexp.so", "libcoreclrtraceptprovider.so", "libmscordaccore.so",
            "libmscordbi.so", "libhostpolicy.so", "libhostfxr.so", "createdump"}


def player(args):
    target = bundle.target_of(args.product)
    release.policy.module(target, release=True)
    require(target == release.desktop() == "linux", "A Linux x64 release host is required")
    revision = os.environ["GITHUB_SHA"]
    require(re.fullmatch("[0-9a-f]{40}", revision), "Missing protected revision")
    build = release.identity.release_id(revision)
    checkout = bundle.Checkout.inspect(bundle.ROOT)
    require(not checkout.dirty and checkout.revision == revision, "Expected a clean protected checkout")
    approved = release.pin("LABYRINTH_PLAYER_RECEIPT_SHA256")
    job = bundle.record(args.receipt, expected=approved)
    receipt_hash = file_digest(args.receipt)
    require(receipt_hash == approved, "Player receipt changed while reading")
    release.check_report(checkout, target, job, build)

    # Authenticate the full incoming player before any tool runs. The channel
    # assembler checks the same files again against the finished receipt.
    root = local(args.product.parent)
    inventory = files(root)
    executable, data = bundle.executable_in(root, target)
    for name in ("Labyrinth", "UnityPlayer.so", "GameAssembly.so"):
        bundle.native(root / name, False)
    expected = bundle.content_files(data, job["contentInputs"])
    expected[executable] = job["executableSha256"]
    require(package_digest(root, expected_files=expected) == job["packageSha256"],
            "Unverified Linux release player")
    release.check_player(root, inventory, job, {"files": {}}, checkout)
    return checkout, job, receipt_hash


def trust(source, parts):
    # The release owner authenticates the upstream files. Never obtain the
    # expected digests or a verifier command from the incoming directory.
    pins = {name: release.pin(var) for name, var in TRUST.items()}
    directories = []
    inventory = files(source, directories)
    require(not directories and inventory.keys() == pins.keys() and
            all(bool(info.st_mode & 0o111) == (name == "cosign") for name, info in inventory.items()),
            "Unexpected trust inputs")
    entries = artifacts.copy(source, parts, inventory)
    actual = {name: entry["file"]["sha256"] for name, entry in entries.items()}
    require(actual == pins, "Changed release trust inputs")
    bundle.native(parts / "cosign", False)
    root = bundle.record(parts / "trusted_root.json")
    require(all(isinstance(root.get(k), list) and root[k] for k in ("tlogs", "certificateAuthorities")),
            "Missing Sigstore trust data")
    notices = read(parts / "notices.txt", 16 << 20).decode("utf-8")
    require(notices.strip() and "\x00" not in notices, "Missing redistribution notices")
    return actual


def publish(checkout, work, pins):
    # Build only committed Bootstrap sources in a private project, free of
    # previous obj/bin products and runner-specific MSBuild configuration.
    source = work / "Bootstrap"
    names = git(checkout.root, "ls-tree", "--name-only", checkout.revision + ":Bootstrap").splitlines()
    inputs = {n for n in names if n == "Bootstrap.csproj" or n.endswith(".cs")}
    require("Bootstrap.csproj" in inputs and "Program.cs" in inputs, "Missing Bootstrap source")
    require(all(re.fullmatch(r"[A-Za-z0-9_.-]+", name) for name in inputs), "Unexpected Bootstrap source name")
    bootstrap = local(checkout.root / "Bootstrap")
    artifacts.copy(bootstrap, source, {name: artifacts.regular(bootstrap / name, 1 << 20) for name in inputs})
    (source / "NuGet.Config").write_text("<configuration><packageSources><clear/></packageSources></configuration>")
    (source / "global.json").write_text(json.dumps({
        "sdk": {"version": "10.0.100", "rollForward": "latestFeature", "allowPrerelease": False}}))
    sdk = local(Path(os.environ["DOTNET_ROOT"]))
    cache = local(Path(os.environ.get("NUGET_PACKAGES", work / "packages")))
    require(local(sdk / "dotnet").is_file() and os.access(sdk / "dotnet", os.X_OK),
            "Missing approved .NET SDK")
    env = {"HOME": str(work), "TMPDIR": str(work), "PATH": "/usr/bin:/bin", "LC_ALL": "C",
           "DOTNET_ROOT": str(sdk), "DOTNET_CLI_HOME": str(work), "NUGET_PACKAGES": str(cache),
           "DOTNET_CLI_TELEMETRY_OPTOUT": "1", "DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE": "1",
           "DOTNET_NOLOGO": "1"}

    def run(command):
        subprocess.run(command, cwd=source, env=env, check=True, timeout=180, stdin=subprocess.DEVNULL,
                       stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)

    output = work / "published"
    run([sdk / "dotnet", "publish", "Bootstrap.csproj", "-c", "Release", "-r", "linux-x64",
         "--self-contained", "true", "--output", output, "--disable-build-servers",
         "-p:PublishSingleFile=true", "-p:IncludeNativeLibrariesForSelfExtract=false",
         "-p:DebugType=None", "-p:DebugSymbols=false", "-p:NuGetAudit=false",
         "-p:ImportDirectoryBuildProps=false", "-p:ImportDirectoryBuildTargets=false",
         "-p:RestoreConfigFile=" + str(source / "NuGet.Config"),
         "-p:LabyrinthCosignSha256=" + pins["cosign"],
         "-p:LabyrinthSigstoreRootSha256=" + pins["trusted_root.json"]])
    run(["/bin/sh", bundle.HERE / "icon.sh", work / "icons"])
    return output


def collect(published, parts, icon):
    directories = []
    inventory = files(published, directories)
    require(not directories and REQUIRED <= inventory.keys() <= REQUIRED | OPTIONAL,
            "Unexpected self-contained Linux publish inventory")
    # createdump is an SDK diagnostic executable. Never add it to the game.
    inventory.pop("createdump", None)
    require(inventory[SUPERVISOR].st_mode & 0o111, "Missing executable apphost")
    artifacts.copy(published, parts, inventory)
    bundle.check_icon(icon, False)
    artifacts.copy(icon.parent, parts, {icon.name: artifacts.regular(icon, 16 << 20)})


def component_record(parts, revision, minimum_os, player_receipt):
    """Derive public metadata from final files, independently of the build environment."""
    expected = REQUIRED | TRUST.keys() | {"Labyrinth.png"}
    names = files(parts).keys()
    require(expected <= names <= expected | (OPTIONAL - {"createdump"}), "Unexpected component receipt files")
    inventory = {name: file_digest(parts / name) for name in names}
    require(re.fullmatch("[a-f0-9]{40}", revision), "Invalid component revision")
    return dict(format=1, revision=revision, runtime="linux-x64", platform="linux-x64",
                minimumOs=minimum_os, selfContained=True, cosignVersion="v3.1.6",
                LabyrinthCosignSha256=inventory["cosign"],
                LabyrinthSigstoreRootSha256=inventory["trusted_root.json"],
                noticesSha256=inventory["notices.txt"], playerReceiptSha256=file_digest(player_receipt),
                iconSourceSha256=file_digest(bundle.HERE / "Icon.svg"), files=inventory)


def produce(args):
    require(bundle.macos.version(args.minimum_os)[0] > 0, "Missing verified minimum Linux kernel")
    paths = SimpleNamespace(output=args.output, product=args.product, parts=args.trust, signed_app=None)
    parent = channel.destination(paths)
    checkout, job, receipt_hash = player(args)
    icon_hash = file_digest(bundle.HERE / "Icon.svg")
    with tempfile.TemporaryDirectory(dir=parent, prefix=".components-") as temp:
        work = Path(temp)
        output = work / "desktop"
        parts = output / "parts"
        parts.mkdir(parents=True, mode=0o700)
        pins = trust(args.trust, parts)
        published = publish(checkout, work, pins)
        collect(published, parts, work / "icons/Labyrinth.png")
        companion = component_record(parts, checkout.revision, args.minimum_os, args.receipt)
        require(companion["iconSourceSha256"] == icon_hash and companion["playerReceiptSha256"] == receipt_hash and
                all(companion["files"][name] == digest for name, digest in pins.items()), "Component inputs changed")
        record = json.dumps(companion, sort_keys=True, separators=(",", ":")).encode("ascii") + b"\n"
        paths.parts = parts
        release.Release(checkout, job, receipt_hash, companion).stage(paths, work)
        (output / "desktop.json").write_bytes(record)
        require(bundle.Checkout.inspect(bundle.ROOT) == checkout
                and bundle.record(args.receipt, expected=receipt_hash) == job
                and channel.destination(paths) == parent and
                component_record(parts, checkout.revision, args.minimum_os, args.receipt) == companion and
                read(output / "desktop.json", 1 << 20) == record, "Component inputs or outputs changed")
        output.rename(args.output)
    return {"desktopReceiptSha256": sha256(record).hexdigest(), "playerReceiptSha256": receipt_hash,
            "platform": "linux-x64", "identity": job["identity"]}


def main(argv=None):
    parser = argparse.ArgumentParser(description=__doc__, allow_abbrev=False)
    for option in ("product", "receipt", "trust", "output"):
        parser.add_argument("--" + option, type=Path, required=True)
    parser.add_argument("--minimum-os", required=True)
    args = parser.parse_args(argv)
    try:
        result = produce(args)
    except release.policy.Blocked as error:
        parser.exit(1, f"Desktop components blocked. {error}\n")
    except (ValueError, OSError, KeyError, TypeError, RuntimeError, subprocess.SubprocessError):
        parser.exit(1, "Desktop components failed. Check protected pins, player, SDK, runtime packs and icon tools.\n")
    print(json.dumps(result, sort_keys=True))


if __name__ == "__main__":
    os.environ["PATH"] = "/usr/bin:/bin"
    main()

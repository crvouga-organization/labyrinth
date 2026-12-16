"""Prepare an isolated desktop archive from an explicit product and two receipts."""

import argparse
from hashlib import sha256
import json
import os
from pathlib import Path
import plistlib
import re
import subprocess
import sys
import tempfile
from xml.parsers.expat import ExpatError

import macos
from artifacts import archive, copy, document, files, read, regular, require

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[1]
sys.path.insert(0, str(ROOT / "tools"))
from player.build import Checkout, check_report, content_files, executable_in, local
from player.package import file_digest, package_digest


def record(path, *, expected=None):
    raw = read(path, 1 << 20)
    if expected is not None:
        require(sha256(raw).hexdigest() == expected, "Receipt differs from the protected job output")
    return document(raw)


def target_of(product):
    require(product.name in {"Labyrinth.app", "Labyrinth"}, "Expected an explicit desktop product")
    return "mac" if product.name == "Labyrinth.app" else "linux"


def native(path, mac):
    with path.open("rb") as stream:
        header = stream.read(32)
    require(len(header) == 32 and (header.startswith(macos.ARM64) if mac else
            header.startswith(b"\x7fELF\x02\x01") and header[18:20] == b"\x3e\x00"),
            "Expected an arm64 Mach-O or x86-64 ELF for the selected desktop")


def check_icon(path, mac):
    size = regular(path, 16 << 20).st_size
    with path.open("rb") as stream:
        if mac:
            require(stream.read(8) == b"icns" + size.to_bytes(4, "big"), "Invalid application icon")
            sizes = set()
            while stream.tell() < size:
                kind, length = stream.read(4), int.from_bytes(stream.read(4), "big")
                require(8 < length <= size - stream.tell() + 8, "Invalid icon element")
                sizes.add(kind)
                stream.seek(length - 8, 1)
            require({b"ic08", b"ic09", b"ic10"} <= sizes, "Missing high-resolution icons")
        else:
            require(stream.read(24) == bytes.fromhex("89504e470d0a1a0a0000000d494844520000040000000400"),
                    "Expected a 1024 px PNG")


def components(source, destination, receipt, mac, *, release=False):
    helpers, resources = ("Helpers/", "Resources/") if mac else ("", "")
    bootstrap, verifier = helpers + "Labyrinth.Bootstrap", helpers + "cosign"
    trust = resources + "trusted_root.json"
    icon = resources + ("Labyrinth.icns" if mac else "Labyrinth.png")
    programs = {bootstrap, verifier}
    if mac:
        programs.add("MacOS/Launcher")
    inventory = files(source)
    required = programs | {trust, icon}
    expected = receipt.get("files")
    if not mac and (release or "notices.txt" in inventory or "noticesSha256" in receipt):
        notices = "notices.txt"
        require(isinstance(expected, dict) and notices in inventory and not inventory[notices].st_mode & 0o111 and
                receipt.get("noticesSha256") == expected.get(notices),
                "Missing or unapproved redistribution notices")
        required.add(notices)
    require(required <= inventory.keys(), "Missing desktop component")
    for name in inventory.keys() - required:
        # Mac single-file publish may leave native runtime libraries beside the apphost.
        require(re.fullmatch(r"Helpers/[^/]+\.dylib" if mac else
                             r"[^/]+\.(so(\.\d+)*|dll|deps\.json|runtimeconfig\.json)", name),
                "Unexpected bootstrap sidecar")
    require(isinstance(expected, dict) and inventory.keys() == expected.keys() and
            receipt.get("LabyrinthCosignSha256") == expected[verifier] and
            receipt.get("LabyrinthSigstoreRootSha256") == expected[trust],
            "Bootstrap pins or component inventory changed")
    entries = copy(source, destination, inventory)
    require({name: item["file"]["sha256"] for name, item in entries.items()} == expected,
            "Desktop component digest mismatch")
    for name in (trust, icon):
        require(not inventory[name].st_mode & 0o111, "Unexpected executable resource")
    for name in inventory:
        if name in programs:
            require(inventory[name].st_mode & 0o111, "Missing executable mode")
        if name in programs or name.endswith(".dylib") or re.search(r"\.so(\.\d+)*$", name):
            native(destination / name, mac)
    root = record(destination / trust)
    require(all(isinstance(root.get(key), list) and root[key] for key in ("certificateAuthorities", "tlogs")),
            "Incomplete Sigstore trust root")
    check_icon(destination / icon, mac)
    return entries


def stage(checkout, product, receipt, parts, parts_receipt, output):
    """Build only a fresh private copy. Never run code from an incoming artifact."""
    player_bytes, parts_bytes = read(receipt, 1 << 20), read(parts_receipt, 1 << 20)
    job, companion = document(player_bytes), document(parts_bytes)
    check_report(checkout, target_of(product), job)
    assemble(checkout, product, job, sha256(player_bytes).hexdigest(), parts, companion, output)
    require(read(receipt, 1 << 20) == player_bytes and read(parts_receipt, 1 << 20) == parts_bytes,
            "Receipt changed during packaging")
    return job["identity"], companion["platform"], companion["minimumOs"], companion


def assemble(checkout, product, job, receipt_hash, parts, companion, output):
    """Copy a checked player and its matching components into a new directory."""
    target = target_of(product)
    mac = target == "mac"
    platform = "macos-arm64" if mac else "linux-x64"
    identity = job["identity"]
    require(set(identity) == {"id", "revision", "protocol", "content", "generator", "schema"} and
            max(identity["protocol"], identity["schema"]) < 2**16,
            "Invalid channel identity")
    team = companion.get("LabyrinthAppleTeam")
    minimum = companion.get("minimumOs")
    require(type(companion.get("format")) is int and companion["format"] == 1 and
            companion.get("revision") == checkout.revision and companion.get("platform") == platform and
            companion.get("runtime") == ("osx-arm64" if mac else "linux-x64") and
            companion.get("selfContained") is True and companion.get("cosignVersion") == "v3.1.6" and
            companion.get("iconSourceSha256") == file_digest(HERE / "Icon.svg") and
            companion.get("playerReceiptSha256") == receipt_hash and
            (not mac or isinstance(team, str) and re.fullmatch("[A-Z0-9]{10}", team)),
            "Missing or stale desktop component receipt")
    macos.version(minimum)
    source = local(product.parent)
    allowed = {"Labyrinth.app"} if mac else {"Labyrinth", "Labyrinth_Data", "UnityPlayer.so", "GameAssembly.so"}
    with os.scandir(source) as entries:
        require(all(entry.name in allowed for entry in entries), "Expected a dedicated build directory")
    directories = []
    inventory = files(source, directories)
    # The standalone build contains compiled shaders. Reject loose source
    # for every shading language, even in a validation-only package.
    private = {".labyrinth", ".ticket", ".save", ".pem", ".p8", ".p12"}
    source_files = {".cs", ".asmdef", ".shader", ".cginc", ".metal", ".compute", ".shadergraph"}
    require(not any(Path(name).suffix.lower() in private | source_files
                    or re.fullmatch(r"\.[a-z]*sl", Path(name).suffix.lower())
                    or name.startswith("Labyrinth.app/Contents/Helpers/") for name in inventory),
            "Unexpected private or non-player artifact")
    output.mkdir(mode=0o700)
    entries = copy(source, output, inventory, directories=directories)
    if mac:
        require(macos.info(output / product.name).get("CFBundleExecutable") == "Labyrinth",
                "Unexpected Unity executable")
    executable, data = executable_in(output, target)
    native(executable, mac)
    for name in inventory:
        if name.endswith("/libcoreclr.dylib") or name in {"UnityPlayer.so", "GameAssembly.so"}:
            native(output / name, mac)
    expected = content_files(data, job["contentInputs"])
    expected[executable] = job.get("executableSha256")
    require(package_digest(output, expected_files=expected) == job.get("packageSha256"),
            "Packaged player differs from the build receipt")
    destination = output / "Labyrinth.app/Contents" if mac else output
    added = components(parts, destination, companion, mac, release=job["release"])
    if mac:
        macos.register(output / product.name, minimum)
        # The pre-signing inventory cannot authorize a finished Mac ZIP.
        return None
    return {**entries, **added}


def sealed_product(app, original, companion):
    # The protected signer records the digest after stapling. Changing the
    # product, the sidecars or the final app invalidates the correspondence.
    before = files(original)
    after = files(app)
    require(before.keys() <= after.keys() and
            all(name == "Contents/CodeResources" or name.endswith("/_CodeSignature/CodeResources")
                for name in after.keys() - before.keys()), "Sealed bundle inventory changed")
    require(package_digest(app) == companion.get("signedAppSha256"), "Missing or stale sealed app digest")
    code = set(macos.signing_order(original)) | {original / "Contents/MacOS/Launcher"}
    for name, info in before.items():
        require(bool(after[name].st_mode & 0o111) == bool(info.st_mode & 0o111), "Changed executable mode")
        if original / name not in code or name == "Contents/Helpers/cosign":
            require(file_digest(original / name) == file_digest(app / name), "Signed resources changed")
    macos.verify(app, companion["LabyrinthAppleTeam"], companion["minimumOs"])
    require(package_digest(app) == companion["signedAppSha256"], "App changed during Apple preflight")


def run(args, checkout):
    with tempfile.TemporaryDirectory(prefix="labyrinth-package-") as directory:
        work = Path(directory).resolve()
        output = work / "product"
        identity, platform, minimum, companion = stage(checkout, args.product, args.receipt,
                                                       args.parts, args.parts_receipt, output)
        if args.signed_app:
            require(platform == "macos-arm64", "Apple preflight requires a Mac build")
            sealed_product(args.signed_app, output / "Labyrinth.app", companion)
            return {"applePreflight": True, "release": False}
        message = archive(output, work / f"game-{identity['id']}-{platform}.zip", identity, platform, minimum)
        product = json.loads(message)["platforms"][platform]
        result = {"platform": platform, "release": False, "dryRun": True,
                  "files": len(product["files"]), "chunks": len(product["chunks"]),
                  "archive": product["archive"], "manifestSha256": sha256(message).hexdigest()}
        if platform == "macos-arm64":
            result["codeObjects"] = len(macos.signing_order(output / "Labyrinth.app"))
        return result


def main(argv=None):
    parser = argparse.ArgumentParser(description=__doc__, allow_abbrev=False)
    mode = parser.add_mutually_exclusive_group(required=True)
    mode.add_argument("--dry-run", action="store_true", help="assemble, measure and discard a validation ZIP")
    mode.add_argument("--signed-app", type=Path, help="read-only Apple preflight on a sealed validation app")
    mode.add_argument("--release", action="store_true", help="check release availability")
    for name in ["product", "receipt", "parts", "parts-receipt"]:
        parser.add_argument("--" + name, type=Path)
    args = parser.parse_args(argv)
    if args.release:
        parser.exit(1, "Release blocked. Mac CoreCLR is experimental. Protected signing and approval are required.\n")
    if not all((args.product, args.receipt, args.parts, args.parts_receipt)):
        parser.error("Supply the product, parts directory and both receipts")
    try:
        result = run(args, Checkout.inspect(ROOT))
    except (OSError, ValueError, TypeError, KeyError, RecursionError, plistlib.InvalidFileException, ExpatError,
            subprocess.SubprocessError):
        parser.exit(1, "Desktop preflight failed. Check the receipts, package contents and platform.\n")
    print(json.dumps(result, sort_keys=True))


if __name__ == "__main__":
    main()

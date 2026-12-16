"""Prepare a private Linux server build context. No image or service operations."""

from hashlib import sha256
import json
from pathlib import Path
import re
import shutil
import socket
import subprocess
import sys
import tempfile

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[1]
sys.path.insert(0, str(ROOT / "tools"))
from player.build import Checkout, check_builder, content_digest, content_files, git, local, receipt_path
from player.package import file_digest, package_digest

CONTRACT = json.loads((HERE / "room-contract.json").read_bytes())
# Pin the entire recipe, including COPY, launch arguments and the context allowlist.
RECIPE = {
    "Dockerfile": "e469c72fc468fe9d3dbe71f1098a56ed1f3717f834eeb1531bdce152701386ee",
    ".dockerignore": "8439c11641123fa76a0640267f45151267a5d9c5ddf9c85d4ba2c7629c60022d",
}
# Apply these options to the isolated runtime after verifying the image ID.
# A Dockerfile cannot make the root mount read-only or bound a tmpfs.
SCRATCH = "rw,nodev,nosuid,size=67108864,mode=1777"
RUN_OPTIONS = ["--pull=never", "--platform=linux/amd64", "--read-only", "--tmpfs=/tmp:" + SCRATCH]
REQUIRED = {"Labyrinth.Session", "Labyrinth.Simulation"}
EXCLUDED = {"Labyrinth.Editor", "Labyrinth.Tests", "Labyrinth.PlayTests", "Labyrinth.Art",
            "Labyrinth.Audio", "Labyrinth.Rendering", "Labyrinth.Motion", "Labyrinth.Player"}


def require(ok, message):
    if not ok:
        raise ValueError(message)


def digest(value):
    return isinstance(value, str) and re.fullmatch("[a-f0-9]{64}", value)


def canonical(value):
    return json.dumps(value, sort_keys=True, separators=(",", ":"), allow_nan=False).encode("ascii")


def unique(pairs):
    fields = dict(pairs)
    require(len(fields) == len(pairs), "Duplicate JSON field")
    return fields


def check_receipt(receipt, source, *, loopback=False):
    build, identity, inputs = (receipt[name] for name in ("build", "identity", "contentInputs"))
    release = receipt["release"]
    require(receipt["job"] == "server" and type(release) is bool and
            receipt["revision"] == source.revision == identity["revision"] and
            receipt["packagesSha256"] == source.packages and inputs["trees"] == source.trees,
            "Different server build or source")
    check_builder(source, receipt, local_server=loopback)
    require(isinstance(receipt.get("burstLibraries"), list) and
            all(isinstance(name, str) and Path(name).name == name for name in receipt["burstLibraries"]),
            "Missing or invalid server Burst library inventory")
    require(set(identity) == {"id", "revision", "content", *CONTRACT} and
            type(identity["id"]) is int and 0 <= identity["id"] < 2**63 and
            release == (identity["id"] > 0), "Invalid server build number")
    require(content_digest(inputs, source.trees) == identity["content"], "Missing or changed server content")
    expected = dict(CONTRACT, platform="StandaloneLinux64", subtarget="Server", editor=source.editor,
                    release=release, output="Builds/Server/LabyrinthServer", backend="Mono2x", hz=30)
    require(all(type(build[k]) is type(v) and build[k] == v for k, v in expected.items()) and
            all(type(identity[k]) is int and identity[k] == v for k, v in CONTRACT.items()) and
            re.fullmatch("[a-fA-F0-9]{32}", build["unityBuildId"]) and
            isinstance(build["assemblies"], list) and
            type(build["size"]) is int and build["size"] > 0,
            "Incompatible dedicated server receipt")
    check_assemblies(set(build["assemblies"]))


def check_assemblies(names):
    require(REQUIRED <= names and not names & EXCLUDED, "Incorrect dedicated server assemblies")


def check_package(server, receipt):
    product = server / "LabyrinthServer"
    runtime = server / "UnityPlayer.so"
    data = server / "LabyrinthServer_Data"
    expected = content_files(data, receipt["contentInputs"])
    expected[product] = receipt["executableSha256"]
    require(package_digest(server, expected_files=expected) == receipt["packageSha256"],
            "Server package digest mismatch")
    require(all(p.is_file() and not p.is_symlink() for p in (product, runtime)),
            "Missing server executable or runtime")
    for binary in (product, *server.rglob("*.so")):
        require(binary.is_file(), "Missing native library")
        with binary.open("rb") as stream:
            header = stream.read(20)
        require(header[:6] == b"\x7fELF\x02\x01" and header[18:] == b"\x3e\x00", "Expected Linux x64 ELF")
    require(sorted(p.name for p in server.rglob("*burst_generated*") if p.is_file()) == receipt["burstLibraries"],
            "Server and build report have different Burst libraries")
    require(product.stat().st_mode & 0o111, "Invalid server executable")
    assemblies = list((data / "Managed").glob("Labyrinth.*.dll"))
    require(all(p.is_file() and p.stat().st_size for p in assemblies), "Empty server assembly")
    check_assemblies({p.stem for p in assemblies})
    # C# owns the catalogue reader. Bind its staged index and the complete
    # package, including every installed page, native library and plug-in.
    collection = data / "StreamingAssets/Labyrinth"
    require(sum(p.is_file() and p.stat().st_size > 0 for p in collection.glob("*.island")) >= 2,
            "Incomplete installed island collection")


def read_receipt(path):
    require(local(path).is_file() and path.stat().st_size <= 1 << 20,
            "Missing or oversized .local/headless/server.json receipt for Builds/Server")
    return json.loads(path.read_bytes(), object_pairs_hook=unique)


def context_name(receipt):
    key = sha256(canonical([receipt, *RECIPE.values()])).hexdigest()
    return ("loopback-" if "nativeEditor" in receipt else "server-") + key


def check_recipe(directory):
    for name, expected in RECIPE.items():
        path = directory / name
        require(local(path).is_file() and file_digest(path) == expected, f"Unexpected server recipe in {name}")


def check_context(context, receipt):
    require("nativeEditor" not in receipt and context.name == context_name(receipt) and local(context).is_dir() and
            {item.name for item in context.iterdir()} == {"Server", *RECIPE}, "Changed server build context")
    check_recipe(context)
    check_package(context / "Server", receipt)


def stage(source, server, receipt_path, target, *, loopback=False):
    """Freeze a verified copy. A local test can never produce an image recipe."""
    receipt = read_receipt(receipt_path)
    check_receipt(receipt, source, loopback=loopback)
    native = "nativeEditor" in receipt
    if native:
        require([name for _, name in socket.if_nameindex()] == ["lo"],
                "Native Worker tests require an isolated loopback network")
    check_recipe(HERE)
    require(local(server).is_dir(), "Missing Builds/Server package")
    local(target).mkdir(mode=0o700, parents=True, exist_ok=True)
    context = target / context_name(receipt)

    def verify(directory):
        if native:
            require(local(directory).is_dir() and {p.name for p in directory.iterdir()} == {"Server"},
                    "Changed loopback server directory")
            check_package(local(directory / "Server"), receipt)
        else:
            check_context(directory, receipt)

    if not context.exists():
        with tempfile.TemporaryDirectory(dir=target) as tmp:
            pending = Path(tmp) / context.name
            pending.mkdir(mode=0o700)
            # Preserve links as links. package_digest rejects any escape, and
            # checks the copied bytes before they become visible to a builder.
            shutil.copytree(server, pending / "Server", symlinks=True)
            if not native:
                for name in RECIPE:
                    shutil.copyfile(HERE / name, pending / name)
            verify(pending)
            pending.rename(context)
    else:
        require(package_digest(server) == receipt["packageSha256"], "Server package digest mismatch")
        verify(context)
    require(read_receipt(receipt_path) == receipt, "Server receipt changed during staging")
    return context, receipt


if __name__ == "__main__":
    try:
        require(sys.argv[1:] in ([], ["--loopback"]), "Use server_image.py [--loopback]")
        checkout = Checkout.inspect(ROOT)
        directory, record = stage(checkout, ROOT / "Builds/Server", receipt_path(ROOT, "server"), HERE / "target",
                                  loopback=bool(sys.argv[1:]))
        require(git(ROOT, "rev-parse", "HEAD") == checkout.revision, "Checkout changed during staging")
        result = {"context": str(directory.relative_to(HERE)), "identity": record["identity"],
                  "packageSha256": record["packageSha256"]}
        if "nativeEditor" not in record:
            result["runOptions"] = RUN_OPTIONS
        print(json.dumps(result))
    except (ValueError, TypeError, KeyError, OSError, subprocess.CalledProcessError) as error:
        raise SystemExit(f"Server staging failed: {error}")

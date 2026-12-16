"""Prepare a private Linux server build context. No image or service operations."""

from dataclasses import dataclass
from hashlib import sha256
import json
from pathlib import Path
import re
import shutil
import subprocess
import sys
import tempfile

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[1]
sys.path.insert(0, str(ROOT / "tools"))
from player.package import file_digest, package_digest

CONTRACT = json.loads((HERE / "room-contract.json").read_bytes())
RECIPE = {"Dockerfile": HERE / "Server.Dockerfile", ".dockerignore": HERE / "Server.Dockerfile.dockerignore"}
# Apply these options to the isolated runtime after verifying the image ID.
# A Dockerfile cannot make the root mount read-only or bound a tmpfs.
SCRATCH = "rw,nodev,nosuid,size=67108864,mode=1777"
RUN_OPTIONS = ["--pull=never", "--platform=linux/amd64", "--read-only", "--tmpfs=/tmp:" + SCRATCH]
TREES = ("Assets", "Packages", "ProjectSettings")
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


@dataclass(frozen=True)
class Source:
    revision: str
    trees: dict
    packages: str
    editor: str

    @staticmethod
    def checkout():
        # The Editor baked these same Git trees into the content identity.
        revision, *trees = subprocess.check_output(
            ["git", "rev-parse", "HEAD", *("HEAD:Unity/" + name for name in TREES)],
            cwd=ROOT, text=True).splitlines()
        project = ROOT / "Unity"
        editor = (project / "ProjectSettings/ProjectVersion.txt").read_text().splitlines()[0]
        return Source(revision, dict(zip(TREES, trees, strict=True)),
                      file_digest(project / "Packages/packages-lock.json"), editor.removeprefix("m_EditorVersion: "))


def check_receipt(receipt, source):
    build, identity, inputs = (receipt[name] for name in ("build", "identity", "contentInputs"))
    release = receipt["release"]
    require(receipt["job"] == "server" and type(release) is bool and
            receipt["revision"] == source.revision == identity["revision"] and
            receipt["packagesSha256"] == source.packages and inputs["trees"] == source.trees and
            re.fullmatch("sha256:[0-9a-f]{64}", receipt["image"]), "Different server build or source")
    require(set(identity) == {"id", "revision", "content", *CONTRACT} and
            type(identity["id"]) is int and 0 <= identity["id"] < 2**63 and
            release == (identity["id"] > 0), "Invalid server build number")
    require(type(inputs["format"]) is int and inputs["format"] == 1 and digest(inputs["islands.index"]) and
            (digest(inputs["reusable"]) or (not release and inputs["reusable"] == "validation-only:missing")) and
            sha256(canonical(inputs)).hexdigest() == identity["content"], "Missing or changed server content")
    expected = dict(CONTRACT, platform="StandaloneLinux64", subtarget="Server", editor=source.editor,
                    release=release, output="Builds/Server/LabyrinthServer", backend="Mono2x", hz=30)
    require(all(type(build[k]) is type(v) and build[k] == v for k, v in expected.items()) and
            all(type(identity[k]) is int and identity[k] == v for k, v in CONTRACT.items()) and
            re.fullmatch("[a-f0-9]{32}", build["unityBuildId"]) and
            type(build["size"]) is int and build["size"] > 0,
            "Incompatible dedicated server receipt")
    check_assemblies(set(build["assemblies"]))


def check_assemblies(names):
    require(REQUIRED <= names and not names & EXCLUDED, "Incorrect dedicated server assemblies")


def check_package(server, receipt):
    require(package_digest(server) == receipt["packageSha256"], "Server package digest mismatch")
    product = server / "LabyrinthServer"
    runtime = server / "UnityPlayer.so"
    require(all(p.is_file() and not p.is_symlink() for p in (product, runtime)),
            "Missing server executable or runtime")
    for binary in (product, *server.rglob("*.so")):
        require(binary.is_file(), "Missing native library")
        with binary.open("rb") as stream:
            header = stream.read(20)
        require(header[:6] == b"\x7fELF\x02\x01" and header[18:] == b"\x3e\x00", "Expected Linux x64 ELF")
    require(sorted(p.name for p in server.rglob("*burst_generated*") if p.is_file()) == receipt["burstLibraries"],
            "Server and build report have different Burst libraries")
    require(product.stat().st_mode & 0o111 and file_digest(product) == receipt["executableSha256"],
            "Invalid server executable")
    data = server / "LabyrinthServer_Data"
    assemblies = list((data / "Managed").glob("Labyrinth.*.dll"))
    require(all(p.is_file() and p.stat().st_size for p in assemblies), "Empty server assembly")
    check_assemblies({p.stem for p in assemblies})
    # C# owns the catalogue reader. Bind its staged index and the complete
    # package, including every installed page, native library and plug-in.
    collection = data / "StreamingAssets/Labyrinth"
    require(file_digest(collection / "islands.index") == receipt["contentInputs"]["islands.index"] and
            sum(p.is_file() and p.stat().st_size > 0 for p in collection.glob("*.island")) >= 2,
            "Incomplete installed island collection")


def read_receipt(receipt_path):
    require(not receipt_path.is_symlink() and receipt_path.is_file() and receipt_path.stat().st_size <= 1 << 20,
            "Missing or oversized server receipt")
    return json.loads(receipt_path.read_bytes(), object_pairs_hook=unique)


def context_name(receipt):
    key = sha256(canonical([receipt, *(file_digest(p) for p in RECIPE.values())])).hexdigest()
    return "server-" + key


def check_context(context, receipt):
    require(context.name == context_name(receipt) and context.is_dir() and not context.is_symlink() and
            {item.name for item in context.iterdir()} == {"Server", *RECIPE} and
            all(not (context / k).is_symlink() and file_digest(context / k) == file_digest(v)
                for k, v in RECIPE.items()), "Changed server build context")
    check_package(context / "Server", receipt)


def stage(source, server, receipt_path, target):
    """Publish a complete, content-addressed context without replacing a prior one."""
    receipt = read_receipt(receipt_path)
    check_receipt(receipt, source)
    require(not server.is_symlink() and server.is_dir(), "Missing server package")
    require(not target.is_symlink(), "Linked server staging area")
    target.mkdir(mode=0o700, parents=True, exist_ok=True)
    context = target / context_name(receipt)
    if not context.exists():
        with tempfile.TemporaryDirectory(dir=target) as tmp:
            pending = Path(tmp) / context.name
            pending.mkdir(mode=0o700)
            # Preserve links as links. package_digest rejects any escape, and
            # checks the copied bytes before they become visible to a builder.
            shutil.copytree(server, pending / "Server", symlinks=True)
            for name, path in RECIPE.items():
                shutil.copyfile(path, pending / name)
            check_context(pending, receipt)
            pending.rename(context)
    else:
        require(package_digest(server) == receipt["packageSha256"], "Server package digest mismatch")
        check_context(context, receipt)
    return context, receipt


if __name__ == "__main__":
    try:
        directory, record = stage(Source.checkout(), ROOT / "Unity/Builds/Server",
                                  ROOT / ".local/headless/server.json", HERE / "target")
        print(json.dumps({"context": str(directory.relative_to(HERE)), "identity": record["identity"],
                          "packageSha256": record["packageSha256"], "runOptions": RUN_OPTIONS}))
    except (ValueError, TypeError, KeyError, OSError, subprocess.CalledProcessError) as error:
        raise SystemExit(f"Server staging failed: {error}")

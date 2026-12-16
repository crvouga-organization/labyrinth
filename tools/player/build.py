"""Verify the selected checkout and its packaged desktop or server build."""

from dataclasses import dataclass
import hashlib
import json
import os
from pathlib import Path
import platform
import plistlib
import re
import shutil
import struct
import subprocess
import zlib

from .package import file_digest, package_digest


SERVER_MODULES = ("Contracts", "Life", "Persistence", "Session", "Simulation", "World")
SERVER_ASSEMBLIES = tuple("Labyrinth." + name for name in SERVER_MODULES)


def server_assemblies(names):
    return (isinstance(names, list) and all(isinstance(n, str) for n in names)
            and sorted(names) == list(SERVER_ASSEMBLIES))


def require(condition, message):
    if not condition:
        raise ValueError(message)


def local(path):
    """Paths owned by the launcher or builder must not redirect to other roots."""
    require(path.resolve() == path, "Unexpected link in a worktree path")
    return path


def read_json(path, limit=1024 * 1024):
    def unique(pairs):
        obj = dict(pairs)
        require(len(obj) == len(pairs), f"Duplicate key in {path.name}")
        return obj

    def invalid_constant(_):
        raise ValueError(f"Non-finite value in {path.name}")

    require(local(path).is_file() and path.stat().st_size <= limit, f"Missing or oversized {path.name}")
    value = json.loads(path.read_text(encoding="utf-8"), object_pairs_hook=unique,
                       parse_constant=invalid_constant)
    require(isinstance(value, dict), f"Expected an object in {path.name}")
    return value


def desktop():
    system, machine = platform.system(), platform.machine().lower()
    if system == "Linux" and machine == "x86_64":
        return "linux"
    if system == "Darwin" and machine == "arm64":
        return "mac"
    raise ValueError(f"No native validation player for {system} {machine}")


def git(root, *args):
    # Never let a caller's GIT_DIR, index or worktree override the launcher root.
    env = {key: os.environ[key] for key in ("HOME", "PATH") if key in os.environ}
    return subprocess.check_output(["git", "--no-optional-locks", "-C", root, *args],
                                   text=True, env=env, timeout=30).strip()


@dataclass(frozen=True)
class Checkout:
    root: Path
    revision: str
    editor: str
    trees: dict
    packages: str
    dirty: bool

    @classmethod
    def inspect(cls, root):
        require(Path(git(root, "rev-parse", "--show-toplevel")).resolve() == root,
                "Expected the Labyrinth worktree root")
        revision = git(root, "rev-parse", "HEAD")
        require(re.fullmatch("[0-9a-f]{40}", revision), "Invalid checkout revision")
        status = git(root, "status", "--porcelain=v1", "--untracked-files=all",
                     "--", "Assets", "Packages", "ProjectSettings", "content/islands", "tools/player", "tools/ingredients",
                     "tools/catalogue", "tools/headless", "lab")
        require(not status, "Commit changed build inputs before using a packaged player")
        trees = {name: git(root, "rev-parse", f"{revision}:{name}")
                 for name in ("Assets", "Packages", "ProjectSettings")}
        version = local(root / "ProjectSettings/ProjectVersion.txt").read_text()
        editor = re.search(r"^m_EditorVersion: (\S+)$", version, flags=re.MULTILINE)
        require(editor, "Missing Unity project version")
        lock = file_digest(local(root / "Packages/packages-lock.json"))
        dirty = bool(git(root, "status", "--porcelain=v1", "--untracked-files=normal"))
        return cls(root, revision, editor[1], trees, lock, dirty)


# Only the worktree validation products have the review and graceful exit hooks.
# Never resolve an executable from the receipt, a search path or an installed app.
PRODUCTS = {
    "linux": ("Linux", "Labyrinth", "StandaloneLinux64", "IL2CPP"),
    "mac": ("Mac", "Labyrinth.app", "StandaloneOSX", "CoreCLR"),
    "server": ("Server", "LabyrinthServer", "StandaloneLinux64", "IL2CPP"),
    "web": ("Web", "", "WebGL", "IL2CPP"),
}

# Only the isolated Linux authority tests may consume a native validation
# receipt. The editor, its launcher and both source archives form one pin.
NATIVE_EDITOR = {
    "version": "6000.7.0f1",
    "revision": "ea2b73bb28cf",
    "editorSha256": "a33efdaf964280781f1235adbfbf29baae9028d1f994d816a3a70864f200a5f5",
    "cliSha256": "6b2e2faf63b068d0b46316bf6a98c81fb1402b7b3587f55dd5d70e25f3c38fd0",
    "archives": {
        "headlessEditor": "665d23b3c7d1e01eb2c7064caddb37f0944b675d47a3951ed548b7d11eb5017a",
        "linux-server": "26b8c13a9b8d99da3394c6694f7f6b73d678773c68b4e4007e9e1f3d2cf34cdc",
    },
}


def receipt_path(root, target):
    return local(root / ".local/headless" / f"{target}.json")


def content_digest(recipe, trees):
    require(isinstance(recipe, dict) and recipe.get("trees") == trees and
            type(recipe.get("format")) is int and recipe["format"] == 1,
            "Build content does not match the selected Unity sources")
    for key in ("islands.index", "reusable"):
        value = recipe.get(key)
        require(isinstance(value, str) and re.fullmatch("[0-9a-f]{64}", value),
                f"Invalid content input for {key}")
    canonical = json.dumps(recipe, sort_keys=True, separators=(",", ":")).encode("ascii")
    return hashlib.sha256(canonical).hexdigest()


def catalogue_files(collection, digest):
    """Read IslandIndex's page table. The receipt also binds the settlement records."""
    index = local(collection / "islands.index")
    require(index.is_file(), "Missing island index")
    index_limit = 2 << 20
    with index.open("rb") as stream:
        data = stream.read(index_limit + 1)
    require(len(data) <= index_limit and hashlib.sha256(data).hexdigest() == digest,
            "Island index digest mismatch")
    header = struct.Struct("<8sQI32si")
    page = struct.Struct("<Qi32s")
    require(len(data) >= header.size + 32 and hashlib.sha256(data[:-32]).digest() == data[-32:],
            "Damaged island index")
    tag, first, revision, _, count = header.unpack_from(data)
    # Match the 38-page shipping collection enforced by tools/catalogue/Catalogue.cs.
    require(tag == b"LABIDX02" and revision and count == 38 and
            header.size + count * page.size < len(data) - 32, "Unexpected island catalogue")
    expected = {index: digest}
    previous = -1
    for i in range(count):
        seed, size, sha = page.unpack_from(data, header.size + i * page.size)
        require(seed > previous and 0 < size <= (12 << 20), "Invalid island page record")
        previous = seed
        path = collection / f"{seed}.island"
        require(not path.is_symlink() and path.is_file() and path.stat().st_size == size,
                f"Missing or wrong-sized island page {path.name}")
        expected[path] = sha.hex()
    require((collection / f"{first}.island") in expected and set(collection.iterdir()) == expected.keys(),
            "Unexpected island collection contents")
    return expected


def content_files(data, recipe):
    streaming = data / "StreamingAssets"
    ingredients = local(streaming / "Ingredients")
    index = ingredients / "ingredients.index"
    expected = catalogue_files(streaming / "Labyrinth", recipe["islands.index"])
    expected[index] = recipe["reusable"]
    require(ingredients.is_dir(), "Missing packaged ingredients")
    payloads = [path for path in ingredients.iterdir() if path != index]
    require(len(payloads) == 11, "Expected eleven packaged ingredients")
    for path in payloads:
        require(re.fullmatch(r"[0-9a-f]{64}\.ingredient", path.name),
                "Unexpected packaged ingredient name")
        expected[path] = path.stem
    return expected


WEB_CHUNK = 8 << 20
WEB_PARTS = 48
WEB_INFLATED_LIMIT = WEB_PARTS * WEB_CHUNK


def check_web_resource(path):
    """Require one complete gzip member, including its checksum and size."""
    require(path.is_file() and 0 < path.stat().st_size <= WEB_PARTS * WEB_CHUNK,
            "Web resource outside the static chunk budget")
    decoder = zlib.decompressobj(16 + zlib.MAX_WBITS)
    header = b""
    size = 0
    try:
        with path.open("rb") as source:
            while block := source.read(64 << 10):
                require(not decoder.eof, "Trailing compressed Web player data")
                while block:
                    # One extra byte detects overflow. A zero zlib limit means unlimited.
                    piece = decoder.decompress(block, min(1 << 20, WEB_INFLATED_LIMIT - size + 1))
                    size += len(piece)
                    require(size <= WEB_INFLATED_LIMIT, "Inflated Web resource exceeds budget")
                    require(not decoder.unused_data, "Trailing compressed Web player data")
                    header += piece[:8 - len(header)]
                    block = decoder.unconsumed_tail
    except zlib.error as exc:
        raise ValueError("Damaged compressed Web player") from exc
    require(decoder.eof, "Truncated compressed Web player")
    require(len(header) == 8 and (not path.name.endswith(".wasm.gz") or header == b"\x00asm\x01\x00\x00\x00"),
            "Unexpected compressed Web player header")


WEB_MODULE = {
    "UnityEditor.WebGL.Extensions.dll": "e06b6480968f4c600cc4bf12d0baf1bd24487db5ceeb9b0cad216618b4bbcd43",
    "WebGLPlayerBuildProgram.exe": "7a4f80c88923535a6efbd66b043e5564d77f736637721452160b02d7827ea06c",
    "BuildTools/Emscripten/emscripten/emcc": "b0c9551f9155fa9c028efa24591acdfd30f02f32fb247cf9266f5f0f2ede7589",
}


def check_builder(checkout, job, *, local_server=False, local_web=False):
    """Validate the producer. Publication separately checks the authorized handoff and run."""
    if "browserEditor" in job:
        identity = job.get("identity")
        require("nativeEditor" not in job and "image" not in job and job.get("release") is True and
                checkout.editor == NATIVE_EDITOR["version"] and job["browserEditor"] == NATIVE_EDITOR and
                isinstance(identity, dict) and identity.get("revision") == checkout.revision and
                type(identity.get("id")) is int and 0 < identity["id"] < 2**63 and
                type(job.get("reservation")) is int and job["reservation"] > 0 and
                identity["id"] // 1000 == job["reservation"] and identity["id"] % 1000 and
                (job.get("job") == "server" and "webModule" not in job or
                 job.get("job") == "web" and job.get("webModule") == WEB_MODULE),
                "Expected the pinned browser pair for a protected build")
        return
    if "nativeEditor" not in job:
        require(isinstance(job.get("image"), str) and re.fullmatch(r"sha256:[0-9a-f]{64}", job["image"]),
                "Missing headless build image identity")
        return
    identity = job.get("identity")
    allowed = (local_server and job.get("job") == "server" or
               local_web and job.get("job") == "web" and job.get("webModule") == WEB_MODULE)
    require(allowed and "GITHUB_ACTIONS" not in os.environ and "image" not in job and
            job.get("release") is False and
            isinstance(identity, dict) and type(identity.get("id")) is int and identity["id"] == 0 and
            checkout.editor == NATIVE_EDITOR["version"] and job["nativeEditor"] == NATIVE_EDITOR and
            desktop() == "linux", "Expected a pinned local Linux validation build")


def check_report(checkout, target, job, *, local_server=False, local_web=False):
    folder, product, platform_name, backend = PRODUCTS[target]
    require(job.get("job") == target and job.get("release") is False and
            job.get("revision") == checkout.revision and job.get("packagesSha256") == checkout.packages,
            "Stale build, wrong target or changed package lock")
    check_builder(checkout, job, local_server=local_server, local_web=local_web)
    content = content_digest(job.get("contentInputs"), checkout.trees)
    identity = job.get("identity")
    report = job.get("build")
    require(isinstance(identity, dict) and isinstance(report, dict) and
            identity.get("revision") == checkout.revision and
            identity.get("content") == content and
            type(identity.get("id")) is int and identity["id"] == 0, "Invalid validation build identity")
    for key in ("protocol", "generator", "schema"):
        require(type(identity.get(key)) is int and identity[key] > 0 and
                type(report.get(key)) is int and report[key] == identity[key],
                f"Build identity and report disagree on {key}")
    require(report.get("output") == (Path("Builds") / folder / product).as_posix() and
            report.get("platform") == platform_name and report.get("backend") == backend and
            report.get("subtarget") == ("Server" if target == "server" else "Player") and
            report.get("release") is False and report.get("editor") == checkout.editor and
            report.get("hz") == 30 and isinstance(report.get("unityBuildId"), str) and
            re.fullmatch("[0-9a-fA-F]{32}", report["unityBuildId"]) and
            type(report.get("size")) is int and report["size"] > 0,
            "Unexpected Unity BuildReport")
    assemblies = report.get("assemblies")
    require(isinstance(assemblies, list) and "Labyrinth.Session" in assemblies and
            "Labyrinth.Simulation" in assemblies and
            (target != "server" or server_assemblies(assemblies)) and
            ("Labyrinth.Player" in assemblies) == (target != "server") and
            not {"Labyrinth.Editor", "Labyrinth.Tests", "Labyrinth.PlayTests"}.intersection(assemblies),
            "Unexpected assemblies in local package")
    return identity


def reported_burst(source):
    """The builder reports sorted native leaf names, including an explicit empty list."""
    names = source.get("burstLibraries")
    suffix = r"(?:\.dylib|\.bundle)?" if source["job"] == "mac" else r"\.so(?:\.[0-9]+)*"
    require(isinstance(names, list) and
            all(isinstance(n, str) and re.fullmatch(r"[A-Za-z0-9_-]*burst_generated[A-Za-z0-9_-]*" + suffix, n)
                for n in names) and names == sorted(names), "Invalid Burst library inventory")
    return names


def burst_libraries(folder, source):
    names = reported_burst(source)
    paths = [p for p in folder.rglob("*burst_generated*") if p.is_file()]
    require(sorted(p.name for p in paths) == names, "Packaged Burst libraries differ from the receipt")
    for path in paths:
        require(not path.is_symlink(), "Expected a regular Burst library")
        native_header(path, source["job"])
    return names


def native_header(path, target):
    with path.open("rb") as stream:
        header = stream.read(32)
    if target == "mac":
        require(header[:8] == bytes.fromhex("cffaedfe0c000001"), "Expected native arm64 Mach-O")
    else:
        require(header[:6] == b"\x7fELF\x02\x01" and header[18:20] == b"\x3e\x00",
                "Expected native x86-64 ELF")


def executable_in(folder, target):
    product = folder / PRODUCTS[target][1]
    if target == "mac":
        contents = local(product / "Contents")
        info = plistlib.loads(local(contents / "Info.plist").read_bytes())
        name = info.get("CFBundleExecutable")
        require(info.get("CFBundleIdentifier") == "dev.chrisvouga.labyrinth" and
                isinstance(name, str) and name not in ("", ".", "..") and Path(name).name == name and
                any(p.is_file() for p in contents.rglob("libcoreclr.dylib")), "Invalid Apple Silicon package")
        executable = contents / "MacOS" / name
        data = contents / "Resources/Data"
    else:
        executable = product
        data = product.with_name(product.name + "_Data")
        require((folder / "UnityPlayer.so").is_file(), "Linux Unity runtime missing")
    require(local(executable).is_file() and os.access(executable, os.X_OK) and local(data).is_dir(),
            "Required player executable or data directory missing")
    native_header(executable, target)
    if target == "server":
        from .server_payload import check_server_runtime
        check_server_runtime(folder)
    return executable, data


@dataclass(frozen=True)
class Build:
    target: str
    executable: Path
    identity: dict
    digest: str
    unity_build_id: str
    editor: str
    receipt_sha256: str

    @property
    def compatibility(self):
        return {key: self.identity[key] for key in ("schema", "generator", "protocol")}

    @classmethod
    def stage(cls, checkout, target, staging, *, local_server=False):
        """Freeze a private copy before launch so a newer build can arrive safely."""
        root = checkout.root
        folder = PRODUCTS[target][0]
        receipt = receipt_path(root, target)
        source = local(root / "Builds" / folder)
        hint = (f"Run ./lab build {target} for this commit on an authorized Headless Editor "
                f"runner with a floating license. Place Builds/{folder} and "
                f".local/headless/{target}.json together in this checkout.")
        require(receipt.is_file() and source.is_dir(), f"Missing local {target} build. {hint}")
        receipt_hash = file_digest(receipt)
        job = read_json(receipt)
        require(job.get("revision") == checkout.revision, f"Stale local {target} build. {hint}")
        identity = check_report(checkout, target, job, local_server=local_server)
        digest = job.get("packageSha256")
        require(digest == package_digest(source), "Packaged files differ from the build receipt")
        frozen = staging / folder
        shutil.copytree(source, frozen, symlinks=True)
        burst_libraries(frozen, job)
        executable, data = executable_in(frozen, target)
        expected = content_files(data, job["contentInputs"])
        expected[executable] = job.get("executableSha256")
        require(package_digest(frozen, expected_files=expected) == digest and
                file_digest(receipt) == receipt_hash and
                git(root, "rev-parse", "HEAD") == checkout.revision,
                "Build or checkout changed while preparing launch")
        return cls(target, executable, identity, digest, job["build"]["unityBuildId"], checkout.editor, receipt_hash)

"""Read-only checks for package contents, build records and test results."""

import bz2
import gzip
import hashlib
import io
import json
import lzma
import math
import posixpath
from pathlib import Path, PurePosixPath
import re
import stat
import tarfile
import xml.etree.ElementTree as ET
import zipfile


def require(ok, message):
    if not ok:
        raise ValueError(message)


def unique(rows, key):
    result = {}
    for row in rows:
        name = row[key]
        require(isinstance(name, str) and name.strip() and name not in result, f"duplicate or empty {key}")
        result[name] = row
    return result


def read_json(path):
    def distinct(pairs):
        record = dict(pairs)
        require(len(record) == len(pairs), "duplicate JSON field")
        return record

    require(path.stat().st_size <= 64 << 20, "oversized record")
    return json.loads(path.read_bytes(), object_pairs_hook=distinct)


def inventory_digest(items):
    return hashlib.sha256(json.dumps(items, sort_keys=True, separators=(",", ":")).encode()).hexdigest()


def relative(name):
    path = PurePosixPath(name)
    require(path.parts and not path.is_absolute() and ".." not in path.parts and str(path) == name
            and not re.search(r"[\x00-\x1f!:\\]", name), "invalid package path")
    return path


def artifact(root, entry):
    path = root
    for part in relative(entry["path"]).parts:
        path /= part
        require(not path.is_symlink(), "linked evidence")
    require(path.is_file() and path.stat().st_size == entry["bytes"] > 0, "missing or truncated evidence")
    digest = hashlib.sha256()
    with path.open("rb") as source:
        for block in iter(lambda: source.read(1 << 20), b""):
            digest.update(block)
    require(digest.hexdigest() == entry["sha256"], "evidence digest mismatch")
    return path


def passed_tests(stream):
    root = ET.parse(stream).getroot()
    cases = list(root.iter("test-case"))
    require(root.tag == "test-run" and root.get("result") == "Passed" and cases
            and int(root.get("total", -1)) == int(root.get("passed", -1)) == len(cases)
            and not any(int(root.get(k, 0)) for k in ("failed", "skipped", "inconclusive"))
            and all(case.get("result") == "Passed" and case.get("fullname") for case in cases),
            "empty, incomplete or unsuccessful test run")
    return {case.get("fullname") for case in cases}


def executable(header):
    if header.startswith(b"\x7fELF"):
        require(len(header) >= 52 and header[6] == 1 and header[16:18] in (b"\2\0", b"\3\0"),
                "invalid ELF image")
        return "elf-x64" if header[4:6] == b"\2\1" and header[18:20] == b"\x3e\0" else "elf"
    if header[:4] in (b"\xcf\xfa\xed\xfe", b"\xce\xfa\xed\xfe", b"\xfe\xed\xfa\xcf",
                      b"\xca\xfe\xba\xbe", b"\xca\xfe\xba\xbf"):
        require(len(header) >= 32, "truncated Mach-O")
        return "mach-arm64" if header[4:8] == b"\x0c\0\0\1" else "mach"
    if header.startswith(b"MZ"):
        offset = int.from_bytes(header[60:64], "little")
        require(offset >= 64 and header[offset:offset + 4] == b"PE\0\0", "invalid PE image")
        return "pe"
    if header.startswith(b"\0asm"):
        return "wasm"


class Contents:
    """Visit real bytes recursively, independent of extensions. Never extract or run."""

    def __init__(self, inspect, container=False):
        self.inspect = inspect
        self.files = {}
        self.binaries = {}
        self.entries = set()
        self.remaining = 16 << 30
        self.archives = 0
        self.container = container

    def link(self, name, target):
        # Inspect the alias itself. Never follow it on the reviewer machine.
        if target.startswith("/"):
            require(self.container, "absolute package link")
            target = target.lstrip("/")
        else:
            target = posixpath.join(posixpath.dirname(name.split("!")[-1]), target)
        self.inspect(name, str(relative(posixpath.normpath(target))).encode())

    def scan(self, name, stream, depth=0):
        require(depth <= 8 and len(self.entries) < 100000 and name not in self.entries,
                "duplicate or excessive archive nesting")
        self.entries.add(name)
        source = io.BufferedReader(stream, 65536)
        head = source.peek(65536)
        self.inspect(name, b"")
        codecs = {b"\x1f\x8b": lambda f: gzip.GzipFile(fileobj=f), b"\xfd7zXZ\0": lzma.LZMAFile,
                  b"BZh": bz2.BZ2File}
        if head.startswith(b"\x28\xb5\x2f\xfd"):
            from compression import zstd
            codecs[b"\x28\xb5\x2f\xfd"] = zstd.ZstdFile
        for magic, codec in codecs.items():
            if head.startswith(magic):
                with codec(source) as nested:
                    self.scan(name + "!payload", nested, depth + 1)
                return
        if head.startswith(b"PK\x03\x04"):
            self.archives += 1
            if depth:
                # ZIP requires random access. Never spill an unbounded nested
                # member to disk when reading a streamed container layer.
                data = source.read((256 << 20) + 1)
                require(len(data) <= 256 << 20, "nested ZIP exceeds inspection limit")
                source = io.BytesIO(data)
            with zipfile.ZipFile(source) as archive:
                for entry in archive.infolist():
                    if entry.is_dir():
                        continue
                    require(not entry.flag_bits & 1, "encrypted ZIP member")
                    child = name + "!" + str(relative(entry.filename))
                    if stat.S_ISLNK(entry.external_attr >> 16):
                        require(entry.file_size <= 4096, "oversized link")
                        self.link(child, archive.read(entry).decode())
                        continue
                    with archive.open(entry) as member:
                        self.scan(child, member, depth + 1)
            return
        if head[257:262] == b"ustar":
            self.archives += 1
            with tarfile.open(fileobj=source, mode="r|") as archive:
                for entry in archive:
                    if entry.isdir():
                        continue
                    child = name + "!" + str(relative(entry.name.removeprefix("./")))
                    if entry.issym() or entry.islnk():
                        self.link(child, entry.linkname)
                        continue
                    require(entry.isfile(), "non-file tar member")
                    with archive.extractfile(entry) as member:
                        self.scan(child, member, depth + 1)
            return
        require(not head.startswith((b"7z\xbc\xaf\x27\x1c", b"Rar!", b"PK\x05\x06")),
                "empty or unsupported archive")
        kind = executable(head)
        digest = hashlib.sha256()
        tail = b""
        for block in iter(lambda: source.read(1 << 20), b""):
            self.remaining -= len(block)
            require(self.remaining >= 0, "package exceeds inspection limit")
            digest.update(block)
            window = tail + block
            if not kind:
                require(not any(marker in window for marker in (b"\x7fELF", b"\xcf\xfa\xed\xfe",
                            b"PK\x03\x04", b"\x00asm\x01\x00\x00\x00"))
                        and not (b"MZ" in window and b"PE\0\0" in window), "embedded executable or archive")
            self.inspect(name, window)
            tail = window[-512:]
        self.files[name] = digest.hexdigest()
        if kind:
            self.binaries[name] = (kind, digest.hexdigest())

    def require_product(self, kind, catalogue=None):
        require(self.archives and self.files, "expected an inspectable package")
        if kind == "container":
            require(self.archives > 1 and any(name.endswith(("!index.json", "!manifest.json")) for name in self.files),
                    "container index or layers missing")
            kind = "server"
        product, platform = {"server": ("LabyrinthServer", "elf-x64"), "linux": ("Labyrinth", "elf-x64"),
                             "mac": ("Labyrinth.app/Contents/MacOS/Labyrinth", "mach-arm64")}[kind]
        require(any(name.replace("!", "/").endswith("/" + product) and fmt == platform
                    for name, (fmt, _) in self.binaries.items()), "required player or server missing")
        runtime = "UnityPlayer.dylib" if kind == "mac" else "UnityPlayer.so"
        require(any(name.replace("!", "/").endswith("/" + runtime)
                    and (fmt == platform or kind == "mac" and fmt == "mach")
                    for name, (fmt, _) in self.binaries.items()),
                "missing native runtime")
        if kind == "server":
            names = {name.replace("!", "/").rsplit("/", 1)[-1] for name, (fmt, _) in self.binaries.items()
                     if fmt == "pe"}
            require({"Labyrinth.Session.dll", "Labyrinth.Simulation.dll"} <= names
                    and not names.intersection({"Labyrinth.Rendering.dll", "Labyrinth.Player.dll",
                                                "Labyrinth.Editor.dll", "Labyrinth.Tests.dll"}),
                    "incomplete or contaminated server assemblies")
        if catalogue:
            pages = {}
            for path, digest in self.files.items():
                if "/StreamingAssets/Labyrinth/" in path and path.endswith((".island", "/islands.index")):
                    name = path.rsplit("/", 1)[-1]
                    require(name not in pages, "duplicate island asset")
                    pages[name] = digest
            require(pages and inventory_digest(pages) == catalogue, "incomplete or changed player catalogue")


def measure(record):
    """Validate the acceptance run separately from any offscreen studies."""
    require(record["hardware"] == "MacBook Air M5" and record["api"] == "Metal"
            and record["players"] == 4 and record["onscreen"] is True and record["audio"] is True
            and record["release"] is True and record["fullVoyage"] is True and record["preset"].strip(),
            "wrong performance run")
    for key in ("physical", "internal"):
        require(len(record[key]) == 2 and all(type(v) is int and v > 0 for v in record[key]),
                "missing resolution")
    for key in ("warmupSeconds", "durationSeconds", "fps", "p50", "p95", "p99", "worstFiveSecondsMs",
                "cpuMs", "gpuMs", "residentBytes", "startupMs", "serverP99", "bytesPerSecondPerPlayer",
                "missedFrames", "allocationBytes", "gcMs", "creationMs", "streamingStallMs"):
        value = record[key]
        require(type(value) in (float, int) and math.isfinite(value) and value >= 0, f"invalid {key}")
    require(0 < record["p50"] <= record["p95"] <= record["p99"] and record["warmupSeconds"] > 0
            and record["durationSeconds"] >= 5 and record["fps"] >= 60 and record["serverHz"] == 30
            and 0 < record["serverP99"] < 33.33 and 0 < record["worstFiveSecondsMs"] <= 16.67,
            "frame or server budget failed")


def release(root, rows, revision, inspect, catalogue):
    """Bind the packaged programs, dependency inventory, test reports and traces."""
    records = unique(rows, "path")
    kinds = {}
    programs = {}
    packages = {}
    tests = set()
    for name, entry in records.items():
        kind = entry["kind"]
        path = artifact(root, entry)
        if kind in ("mac", "server", "linux", "container"):
            require(kind not in packages, "duplicate package role")
            package = Contents(inspect, container=kind == "container")
            with path.open("rb") as stream:
                package.scan(name, stream)
            package.require_product(kind, catalogue)
            packages[kind] = entry["sha256"]
            programs.update({p: digest for p, (_, digest) in package.binaries.items()})
        elif kind == "tests":
            require(entry["bytes"] < 64 << 20, "oversized test report")
            tests.update(passed_tests(path))
        elif kind in ("manifest", "dependencies", "processes", "metrics"):
            require(kind not in kinds, "duplicate build record")
            data = read_json(path)
            require(data["revision"] == revision, "stale build evidence")
            kinds[kind] = data
            if kind != "metrics":
                inspect(name, path.read_bytes())
        else:
            require(kind in ("reference", "observation", "approval"), "unknown evidence role")
    require(set(packages) == {"mac", "linux", "server", "container"}, "incomplete package set")
    require(tests and set(kinds) == {"manifest", "dependencies", "processes", "metrics"},
            "missing tests or build records")
    manifest = kinds["manifest"]
    require(manifest["packages"] == packages and all(type(manifest[k]) is int and manifest[k] > 0
            for k in ("id", "protocol", "generator", "schema"))
            and re.fullmatch("[0-9a-f]{64}", manifest["content"]), "wrong release identity or package digests")
    graph = kinds["dependencies"]
    binaries = unique(graph["binaries"], "path")
    require({name: entry["sha256"] for name, entry in binaries.items()} == programs
            and all(isinstance(entry["dependencies"], list) and all(isinstance(dep, str) and dep
                    for dep in entry["dependencies"]) for entry in binaries.values())
            and {"Labyrinth.Player", "Labyrinth.Session", "Labyrinth.Simulation"} <= set(graph["assemblies"])
            and isinstance(graph["packages"], dict) and "com.unity.render-pipelines.universal" in graph["packages"],
            "incomplete dependency graph")
    commands = kinds["processes"]["commands"]
    require(isinstance(commands, list) and commands, "missing process trace")
    for argv in commands:
        require(isinstance(argv, list) and argv and all(isinstance(s, str) and s for s in argv),
                "malformed process trace")
        inspect("command", " ".join(argv).encode())
    launched = {PurePosixPath(argv[0]).name for argv in commands}
    require({"Unity", "LabyrinthServer", "Labyrinth"} <= launched, "incomplete build and player trace")
    measure(kinds["metrics"])
    return records, tests


if __name__ == "__main__":
    import argparse

    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("directory", type=Path)
    parser.add_argument("--revision", required=True)
    parser.add_argument("--catalogue", required=True)
    args = parser.parse_args()
    report = read_json(args.directory / "report.json")
    require(report["revision"] == args.revision and re.fullmatch("[0-9a-f]{40}", args.revision)
            and re.fullmatch("[0-9a-f]{64}", args.catalogue), "invalid source or catalogue identity")
    entries, passed = release(args.directory, report["artifacts"], args.revision, lambda *_: None, args.catalogue)
    print(len(entries), "verified artifacts and", len(passed), "passing test cases")

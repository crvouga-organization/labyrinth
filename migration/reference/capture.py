"""Reobserve the pinned pre-migration game. Never invoked by Unity or ordinary builds."""

import argparse
import gzip
import hashlib
import json
import lzma
import os
from pathlib import Path
import shutil
import struct
import subprocess
import tarfile
import tempfile

BASE = "4df38544ff5f5e661dcd310b4c503804f9bf8c7c"
HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[1]
PRIVATE = ROOT / ".local" / "reference"
TARGET = PRIVATE / "target"
TEST_MODULE = (b'\n#[cfg(test)]\n#[path="../../tools/examples/reference/history.rs"]\n'
               b'mod reference_history;\n')
HISTORY = {f"synthetic-{i:02}" for i in range(1, 14)} | {
    "historical", "early-04", "paid-12", "passenger", "outcrop", "stowing", "banked",
}


def unpack_history(out):
    """An offline converter can extract the frozen samples without Git or Cargo."""
    index = json.loads((HERE / "history-v1.json").read_bytes())
    cases = index["cases"]
    if index["schema"] != 1 or index["base"] != BASE or cases.keys() != HISTORY:
        raise SystemExit("Unexpected history index")
    decoder = lzma.LZMADecompressor(format=lzma.FORMAT_XZ, memlimit=32 << 20)
    raw = decoder.decompress((HERE / "history-v1.bin.xz").read_bytes(), max_length=(4 << 20) + 1)
    if not decoder.eof or decoder.unused_data or len(raw) > 4 << 20:
        raise SystemExit("Truncated, trailing or oversize history bundle")
    offset = 0
    for name in sorted(HISTORY):
        case = cases[name]
        size = case["bytes"]
        if type(size) is not int or not 0 < size <= 1 << 20:
            raise SystemExit(f"Invalid length for {name}")
        value = raw[offset:offset + size]
        if len(value) != size or hashlib.sha256(value).hexdigest() != case["sha256"]:
            raise SystemExit(f"Corrupt history sample {name}")
        (out / f"{name}.bin").write_bytes(value)
        offset += size
    if offset != len(raw):
        raise SystemExit("Unexpected history suffix")
    print(f"Verified {len(HISTORY)} checkpoints in {out}")


def extract(source):
    with subprocess.Popen(
        ["git", "archive", BASE], stdout=subprocess.PIPE, cwd=ROOT
    ) as archive:
        with tarfile.open(fileobj=archive.stdout, mode="r|") as tree:
            tree.extractall(source, filter="data")
        if archive.wait() != 0:
            raise SystemExit("Cannot extract the exact baseline commit")


def prepare():
    # Cargo's local package cache is path-sensitive. Verify the private archive on reuse.
    source = PRIVATE / "base"
    if not source.exists():
        with tempfile.TemporaryDirectory(dir=PRIVATE) as tmp:
            stage = Path(tmp) / "source"
            stage.mkdir()
            extract(stage)
            stage.rename(source)
    observer = source / "tools/examples/reference"
    paths = subprocess.check_output(["git", "ls-tree", "-rz", BASE], cwd=ROOT)
    expected = {}
    for entry in paths.split(b"\0")[:-1]:
        metadata, name = entry.split(b"\t", 1)
        mode, kind, digest = metadata.split()
        if kind != b"blob" or mode not in (b"100644", b"100755"):
            raise SystemExit(f"Unexpected baseline entry {name!r}")
        expected[source / os.fsdecode(name)] = digest.decode()
    for path in source.rglob("*"):
        if path.is_symlink():
            raise SystemExit(f"Unexpected symlink in private reference tree {path}")
        if path.is_dir():
            continue
        if path.parent == observer and (HERE / "capture" / path.name).is_file():
            continue
        data = path.read_bytes()
        if path == source / "sim/src/lib.rs" and data.endswith(TEST_MODULE):
            # A terminated history capture might have left its test module registered.
            data = data[:-len(TEST_MODULE)]
            path.write_bytes(data)
        key = hashlib.sha1(f"blob {len(data)}\0".encode() + data).hexdigest()
        if expected.pop(path, None) != key:
            raise SystemExit(f"Reference input differs from {BASE} at {path}")
    if expected:
        raise SystemExit(f"Incomplete baseline archive. Missing {next(iter(expected))}")
    observer.mkdir(exist_ok=True)
    for path in (HERE / "capture").glob("*.rs"):
        target = observer / path.name
        if not target.exists() or path.read_bytes() != target.read_bytes():
            shutil.copyfile(path, target)
    return source


def build(source, env, chart=False):
    target = ["-p", "server", "--bin", "server"] if chart else ["-p", "tools", "--example", "reference"]
    subprocess.run(
        ["cargo", "build", "--locked", "--release", "--jobs", "1", *target],
        cwd=source, env=env, check=True,
    )


def chart(out, env, seed):
    # Exercise the release's real creation worker and validator, including cache reopen.
    server = TARGET / "release/server"
    create = [server, "--create-world", str(seed)]
    def run(*args, **kwargs):
        return subprocess.run(args, env=env, cwd=out, **kwargs)

    first, second = out / "first", out / "second"
    run(*create, first, check=True)
    data = (first / "island.pack").read_bytes()
    run(*create, first, check=True)
    assert (first / "island.pack").read_bytes() == data
    run(*create, second, check=True)
    assert (second / "island.pack").read_bytes() == data

    def signature(payload, valid):
        result = run(server, "--chart-signature", input=payload, capture_output=True)
        if valid and (result.returncode != 0 or len(result.stdout) != 88):
            raise SystemExit("The release rejected its own chart")
        if not valid and (result.returncode != 1 or result.stdout):
            raise SystemExit("The release failed to reject a malformed chart")
        return result.stdout

    survey = signature(data, True)
    signature(data[:-1], False)
    damaged = bytearray(data)
    damaged[24] ^= 1
    signature(damaged, False)
    (second / "island.pack").write_bytes(damaged)
    if run(*create, second, capture_output=True).returncode != 1:
        raise SystemExit("Damaged chart reopened successfully")
    assert (second / "island.pack").read_bytes() == damaged
    magic, generation, actual_seed = struct.unpack_from("<8sIQ", data)
    assert (magic, generation, actual_seed) == (b"MILLc101", 1, seed)
    assert len(data) <= 64 << 20
    cursor = 20
    banks = []
    for _ in range(24):
        size, = struct.unpack_from("<I", data, cursor)
        cursor += 4
        bank = data[cursor:cursor + size]
        assert size == len(bank) and size > 40
        banks.append({"tag": bank[:8].decode("ascii"), "offset": cursor,
                      "bytes": size, "blake3": bank[-32:].hex()})
        cursor += size
    assert cursor == len(data) - 32
    ids = struct.unpack_from("<QQ", data, banks[0]["offset"] + 8)
    assert ids == tuple(sorted((seed, (seed + 1) % (1 << 64))))
    return (json.dumps({
        "schema": 1, "base": BASE, "seed": str(seed), "generation": generation,
        "ids": [str(i) for i in ids], "bytes": len(data),
        "sha256": hashlib.sha256(data).hexdigest(), "blake3": data[-32:].hex(),
        "survey_le_hex": survey.hex(), "banks": banks,
    }, indent=2) + "\n").encode()


def compare(name, data, record):
    expected = HERE / name
    if record:
        expected.write_bytes(data)
    elif not expected.exists() or data != expected.read_bytes():
        raise SystemExit(f"Observation differs from {name}. Inspect {PRIVATE} before recording.")
    print(f"{name} {len(data):,} bytes", flush=True)


def history(source, out, env, record):
    raw = gzip.decompress((source / "tools/fixtures/authority-v7.gz").read_bytes())
    size, = struct.unpack_from("<Q", raw, 104)
    if len(raw) != 112 + size:
        raise SystemExit("Unexpected authority-v7 envelope")
    (out / "historical.bin").write_bytes(raw[112:])
    # Private unit test only. Register it long enough to exercise the existing
    # non-public fixture writers, with no changes to the checkpoint implementation.
    library = source / "sim/src/lib.rs"
    original = library.read_bytes()
    try:
        library.write_bytes(original + TEST_MODULE)
        subprocess.run([
            "cargo", "test", "--locked", "--release", "--jobs", "1", "-p", "sim",
            "--lib", "--", "--exact", "reference_history::capture",
        ], cwd=source, env=dict(env, REFERENCE_OUT=str(out)), check=True)
    finally:
        library.write_bytes(original)
    cases = {}
    for result in sorted(out.glob("*.txt")):
        name = result.stem
        payload = (out / f"{name}.bin").read_bytes()
        case = {
            "bytes": len(payload), "sha256": hashlib.sha256(payload).hexdigest(),
            "terrain_archive": payload.startswith(b"LROCK001"), "ranges": {},
        }
        position = 0
        for line in result.read_text().splitlines():
            key, value = line.split(maxsplit=1)
            if key == "range":
                group, start, end = value.split()
                if int(start) != position or int(end) <= position or group in case["ranges"]:
                    raise SystemExit(f"Invalid checkpoint field boundaries at {name}.{group}")
                position = int(end)
                case["ranges"][group] = [int(start), position]
            else:
                case[key] = value if key in ("draw", "seed", "grip") or key.endswith("blake3") else int(value)
        case["expanded_bytes"] = position
        if not case["terrain_archive"] and position != len(payload):
            raise SystemExit(f"Incomplete checkpoint measurement for {name}")
        cases[name] = case
    if HISTORY != cases.keys():
        raise SystemExit(f"Unexpected historical fixtures {HISTORY ^ cases.keys()}")
    data = (json.dumps({"schema": 1, "base": BASE, "cases": cases}, indent=2) + "\n").encode()
    (out / "history-v1.json").write_bytes(data)
    compare("history-v1.json", data, record)
    if record:
        raw = b"".join((out / f"{name}.bin").read_bytes() for name in sorted(HISTORY))
        (HERE / "history-v1.bin.xz").write_bytes(lzma.compress(raw, preset=6))
    with tempfile.TemporaryDirectory(dir=out) as check:
        unpack_history(Path(check))


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("group", choices=[
        "golden", "landing", "voyage", "replay", "life", "chart", "wrap", "history", "extract", "survey",
    ])
    parser.add_argument("--room", type=Path, help="survey the pinned room chart in a private copy")
    parser.add_argument("--record", action="store_true", help="refresh the named fixture only")
    args = parser.parse_args()
    if args.room and args.group != "survey":
        parser.error("--room only applies to survey")
    if args.group in ("replay", "extract") and args.record:
        parser.error(f"{args.group} consumes the checked-in fixtures")
    PRIVATE.mkdir(mode=0o700, parents=True, exist_ok=True)
    out = Path(tempfile.mkdtemp(prefix=f"{args.group}-", dir=PRIVATE))
    if args.group == "extract":
        unpack_history(out)
        return
    # Serialize access to this checkout's archive and private target directory.
    import fcntl
    with (PRIVATE / "observer.lock").open("a") as lock:
        fcntl.flock(lock, fcntl.LOCK_EX)
        observe(args, out)


def observe(args, out):
    env = {
        key: value for key, value in os.environ.items()
        if not key.startswith(("LAB_", "LABYRINTH_"))
    }
    env["CARGO_TARGET_DIR"] = str(TARGET)
    source = prepare()
    print(f"Private capture {out}", flush=True)
    if args.group == "history":
        history(source, out, env, args.record)
        return
    is_chart = args.group in ("chart", "wrap")
    build(source, env, is_chart)
    if is_chart:
        data = chart(out, env, 1082 if args.group == "chart" else (1 << 64) - 1)
        name = f"{args.group}-v1.json"
        (out / name).write_bytes(data)
        compare(name, data, args.record)
        return
    observer = TARGET / "release/examples/reference"
    if args.room:
        if args.room.stat().st_size > 64 << 20:
            raise SystemExit("Room exceeds the chart limit")
        raw = args.room.read_bytes()
        sha = hashlib.sha256(raw).hexdigest()
        for kind in ("chart", "wrap"):
            receipt = json.loads((HERE / f"{kind}-v1.json").read_bytes())
            if receipt["base"] == BASE and len(raw) == receipt["bytes"] and sha == receipt["sha256"]:
                break
        else:
            raise SystemExit("Room differs from the pinned charts")
        private = out / "room"
        private.mkdir()
        (private / "island.pack").write_bytes(raw)
        env["LAB_ISLAND"] = str(private)
    if args.group == "replay":
        shutil.copyfile(HERE / "voyage-v1.json", out / "voyage-v1.json")
        (out / "inputs.ndjson").write_bytes(gzip.decompress((HERE / "inputs-v1.ndjson.gz").read_bytes()))
    subprocess.run([observer, args.group, out], cwd=out, env=env, check=True)
    if args.group == "replay":
        print("Replayed the stored inputs from a new expedition through both landfalls")
        return
    name = f"{args.group}-v1.json"
    data = (out / name).read_bytes()
    assert json.loads(data)["base"] == BASE
    if args.group == "survey":
        inventory = json.loads(data)
        if args.room:
            if [row["seed"] for row in inventory["islands"]] != receipt["ids"]:
                raise SystemExit("Original room mounted a different island collection")
            name = "room-v1.json" if kind == "chart" else "wrap-room-v1.json"
            inventory["source_sha256"] = receipt["sha256"]
        else:
            digest = hashlib.sha256()
            for bank in ("worlds", "inlet", "town", "commerce", "grove", "husbandry",
                         "valley", "biome", "basin", "tracks", "haven"):
                with (source / "content" / "current" / f"{bank}.pack").open("rb") as payload:
                    digest.update(hashlib.file_digest(payload, "sha256").digest())
            inventory["source_sha256"] = digest.hexdigest()
            extra = hashlib.sha256()
            for bank in ("millrace", "lanes"):
                with (source / "content" / "current" / f"{bank}.pack").open("rb") as payload:
                    extra.update(hashlib.file_digest(payload, "sha256").digest())
            inventory["settlement_sources_sha256"] = extra.hexdigest()
        for row in inventory["islands"]:
            for group in ("natural", "occupied", "geometry", "trees", "settlement"):
                part = out / f"{row['seed']}-{group}.bin"
                row[group] = hashlib.sha256(part.read_bytes()).hexdigest()
        data = (json.dumps(inventory, separators=(",", ":")) + "\n").encode()
        (out / name).write_bytes(data)
    if args.group == "voyage":
        inputs = (out / "inputs.ndjson").read_bytes()
        trace = HERE / "inputs-v1.ndjson.gz"
        if args.record:
            trace.write_bytes(gzip.compress(inputs, mtime=0))
        elif gzip.decompress(trace.read_bytes()) != inputs:
            raise SystemExit(f"Route inputs differ from {trace.name}")
        print(f"Trace {len(inputs.splitlines()):,} operations")
    compare(name, data, args.record)


if __name__ == "__main__":
    main()

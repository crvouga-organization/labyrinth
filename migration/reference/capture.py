"""Reobserve the pinned pre-migration game. Never invoked by Unity or ordinary builds."""

import argparse
import json
import os
from pathlib import Path
import shutil
import subprocess
import tarfile
import tempfile

BASE = "4df38544ff5f5e661dcd310b4c503804f9bf8c7c"
HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[1]
PRIVATE = ROOT / ".local" / "reference"
TARGET = PRIVATE / "target"


def build(source, env):
    # Prevent later changes, ignored files and developer overrides entering the capture.
    with subprocess.Popen(
        ["git", "archive", BASE], stdout=subprocess.PIPE, cwd=ROOT
    ) as archive:
        with tarfile.open(fileobj=archive.stdout, mode="r|") as tree:
            tree.extractall(source, filter="data")
        if archive.wait() != 0:
            raise SystemExit("Cannot extract the exact baseline commit")
    shutil.copytree(HERE / "capture", source / "tools/examples/reference")
    subprocess.run(
        ["cargo", "build", "--locked", "--release", "--jobs", "1",
         "-p", "tools", "--example", "reference"],
        cwd=source, env=env, check=True,
    )


def compare(name, data, record):
    expected = HERE / name
    if record:
        expected.write_bytes(data)
    elif not expected.exists() or data != expected.read_bytes():
        raise SystemExit(f"Observation differs from {name}. Inspect {PRIVATE} before recording.")
    print(f"{name} {len(data):,} bytes", flush=True)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("group", choices=["golden"])
    parser.add_argument("--record", action="store_true", help="refresh the named fixture only")
    args = parser.parse_args()
    env = {
        key: value for key, value in os.environ.items()
        if not key.startswith(("LAB_", "LABYRINTH_"))
    }
    env["CARGO_TARGET_DIR"] = str(TARGET)
    PRIVATE.mkdir(mode=0o700, parents=True, exist_ok=True)
    with tempfile.TemporaryDirectory(dir=PRIVATE) as tmp:
        build(Path(tmp), env)
    out = Path(tempfile.mkdtemp(prefix=f"{args.group}-", dir=PRIVATE))
    print(f"Private capture {out}", flush=True)
    observer = TARGET / "release/examples/reference"
    subprocess.run([observer, args.group, out], cwd=out, env=env, check=True)
    name = f"{args.group}-v1.json"
    data = (out / name).read_bytes()
    assert json.loads(data)["base"] == BASE
    compare(name, data, args.record)


if __name__ == "__main__":
    main()

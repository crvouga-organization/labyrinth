"""Local authority gate. Never require Bevy, Blender, an editor, or a display."""
import argparse
import json
import os
from pathlib import Path
import shlex
import subprocess
import sys
import time


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--sweep", action="store_true", help="certify every distinct district")
    parser.add_argument("--client", action="store_true", help="also test the native presentation")
    parser.add_argument("--release", action="store_true", help="use optimized binaries for the headless voyage and replay")
    args = parser.parse_args()
    os.chdir(Path(__file__).resolve().parents[1])
    os.environ.setdefault("CARGO_BUILD_JOBS", "2")
    steps = [
        [sys.executable, "tools/content.py", "check"],
        [sys.executable, "tools/test_content.py"],
        [sys.executable, "-m", "unittest", "discover", "-s", "tools", "-p", "test_systemic.py"],
        ["cargo", "fmt", "--all", "--", "--check"],
        [sys.executable, "tools/boundaries.py"],
        [sys.executable, "tools/art.py"],
        [sys.executable, "tools/test_art.py"],
        [sys.executable, "tools/test_play.py"],
        [sys.executable, "tools/test_record.py"],
        [sys.executable, "tools/test_desktop_bench.py"],
        ["cargo", "test", "--locked", "--workspace", "--exclude", "client", "--exclude", "houses"],
        ["cargo", "xtask", "packs"],
    ]
    for method in ("barrel", "fruit"):
        steps.extend([["cargo", "xtask", "sim", "7", method], ["cargo", "xtask", "replay", "7"]])
    if args.sweep:
        steps.extend([
            ["cargo", "test", "--locked", "-p", "tools", "--example", "islands"],
            ["cargo", "run", "--locked", "-p", "tools", "--example", "islands"],
        ])
        steps.append(["cargo", "test", "--locked", "-p", "sim", "--test", "voyage",
                      "--test", "first_ring", "--", "--ignored", "--nocapture", "--test-threads=1"])
        steps.append(["cargo", "test", "--locked", "-p", "sim", "layout_sweep",
                      "--", "--ignored", "--nocapture"])
        steps.extend([
            ["cargo", "test", "--locked", "-p", "domain", "day_across_installed_islands",
             "--", "--ignored", "--nocapture"],
            ["cargo", "test", "--locked", "-p", "sim", "--test", "field_day",
             "--", "--ignored", "--nocapture"],
            ["cargo", "test", "--locked", "-p", "server", "--test", "creation",
             "--", "--ignored", "--nocapture"],
        ])
    if args.client:
        steps.append(["cargo", "test", "--locked", "-p", "client"])
    steps.extend([["cargo", "build", "--locked", "-p", "server"],
                  ["cargo", "run", "--locked", "-p", "server", "--example", "probe"]])
    start = time.monotonic()
    for step in steps:
        if args.release and step[:2] == ["cargo", "xtask"]:
            step = ["cargo", "run", "--locked", "--release", "-p", "tools", "--", *step[2:]]
        elif args.release and step[0] == "cargo" and step[1] in {"test", "build", "run"}:
            step.insert(2, "--release")
        print("+", shlex.join(step), flush=True)
        status = subprocess.call(step)
        if status:
            print(json.dumps({"failed": step, "status": status}), file=sys.stderr)
            return status
    print(json.dumps({"verified": "headless", "sweep": args.sweep, "steps": len(steps),
                      "release": args.release, "seconds": round(time.monotonic() - start, 2)}))
    return 0


if __name__ == "__main__":
    sys.exit(main())

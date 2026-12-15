"""Installed-client trial. Use only two trusted locally built Linux snapshots."""
import os
from pathlib import Path
import platform
import subprocess
import sys

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT / "tools"))
import record


def main():
    if platform.system() != "Linux":
        raise SystemExit("This review uses the Linux headless compositor.")
    if len(sys.argv) != 2:
        raise SystemExit("Use python3 desktop/trial.py DIRECTORY containing v1 and v2")
    snapshots = Path(sys.argv[1]).resolve()
    for build in ("v1", "v2"):
        for file in ("client", "server", "assets/gouache.wgsl"):
            if not (snapshots / build / file).is_file():
                raise SystemExit(f"Missing {build}/{file}")
    cargo = ["cargo", "test", "--locked", "--manifest-path", "desktop/Cargo.toml", "-j", "1"]
    subprocess.run([*cargo, "--no-run"], check=True)
    with record.display(record.OUT / "installed-trial") as (env, spawn, log, _):
        env["LAB_TEST_BUILDS"] = str(snapshots)
        cmd = [*cargo, "installed_native_reconnect", "--", "--ignored", "--nocapture"]
        trial = spawn(cmd, stdout=log)
        status = trial.wait(timeout=180)
        log.flush()
        print(f"Installed voyage review saved to {log.name}.")
        if status:
            raise SystemExit("Native trial failed. Inspect the review log.")


if __name__ == "__main__":
    main()

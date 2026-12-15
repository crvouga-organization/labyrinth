"""Installed-client trial. Use only two trusted locally built Linux snapshots."""
import os
import argparse
from pathlib import Path
import platform
import subprocess
import sys

from display import software

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT / "tools"))
import record


def main():
    if platform.system() != "Linux":
        raise SystemExit("This review uses the Linux headless compositor.")
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("directory", type=Path, help="Directory containing v1 and v2")
    parser.add_argument("--software", action="store_true", help="Use Xvfb and Mesa lavapipe")
    args = parser.parse_args()
    snapshots = args.directory.resolve()
    for build in ("v1", "v2"):
        for file in ("client", "server", "assets/gouache.wgsl"):
            if not (snapshots / build / file).is_file():
                raise SystemExit(f"Missing {build}/{file}")
    cargo = ["cargo", "test", "--locked", "--manifest-path", "desktop/Cargo.toml", "-j", "1"]
    subprocess.run([*cargo, "--no-run"], check=True)
    cmd = [*cargo, "installed_native_reconnect", "--", "--ignored", "--nocapture"]
    stem = record.OUT / ("installed-trial-software" if args.software else "installed-trial")
    logfile = stem.with_suffix(".log")
    record.keep_previous(logfile)
    if args.software:
        driver = next(Path("/usr/share/vulkan/icd.d").glob("lvp_icd*.json"), None)
        if not driver:
            raise SystemExit("Software review needs Mesa lavapipe. No hardware fallback.")
        with software(1280, 720) as env, logfile.open("w") as log:
            env.update(VK_DRIVER_FILES=str(driver), VK_ICD_FILENAMES=str(driver),
                       LAB_TEST_BUILDS=str(snapshots), WGPU_BACKEND="vulkan")
            status = subprocess.run(cmd, env=env, stdout=log, stderr=log, timeout=240).returncode
    else:
        with record.display(stem) as (env, spawn, log, _):
            env["LAB_TEST_BUILDS"] = str(snapshots)
            status = spawn(cmd, stdout=log).wait(timeout=180)
    print(f"Installed voyage review saved to {logfile}.")
    if status:
        raise SystemExit("Native trial failed. Inspect the review log.")


if __name__ == "__main__":
    main()

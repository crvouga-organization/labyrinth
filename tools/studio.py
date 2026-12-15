"""One private preview environment per worktree. Does not touch the interactive display."""
import os
from pathlib import Path
import re
import shutil
import subprocess as sp
import sys

import art
import play
import record


def compositor():
    if shutil.which("weston"):
        return
    if not shutil.which("apt-cache") or not shutil.which("dpkg-architecture"):
        sys.exit("Install Weston with GL, Xwayland and FFmpeg for Linux review")
    base = play.LOCAL / "review/native"
    base.mkdir(parents=True, exist_ok=True)
    arch = sp.check_output(["dpkg-architecture", "-qDEB_HOST_MULTIARCH"], text=True).strip()
    lib = base / "usr/lib" / arch
    if not (base / "usr/bin/weston").exists():
        deps = sp.check_output(["apt-cache", "depends", "weston"], text=True)
        package = re.search(r"libweston-[0-9]+-[0-9]+", deps)
        if not package:
            sys.exit("Install Weston with its headless and GL modules, then retry")
        sp.run(["apt-get", "download", "weston", package.group()], cwd=base, check=True)
        for deb in base.glob("*.deb"):
            sp.run(["dpkg-deb", "-x", deb, base], check=True)
    os.environ["PATH"] = f"{base}/usr/bin:" + os.environ["PATH"]
    os.environ["LD_LIBRARY_PATH"] = f"{lib}:{lib}/weston:" + os.getenv("LD_LIBRARY_PATH", "")
    module = next(lib.glob("libweston-*/headless-backend.so")).parent
    paths = [module / "headless-backend.so", module / "gl-renderer.so", lib / "weston/kiosk-shell.so"]
    os.environ["WESTON_MODULE_MAP"] = ";".join(f"{p.name}={p}" for p in paths)
    os.environ["WESTON_DATA_DIR"] = str(base / "usr/share/weston")


def main():
    if sys.platform != "linux":
        sys.exit("For desktop review use cargo xtask still 7 entry day. Private capture requires Linux.")
    action = sys.argv[1] if len(sys.argv) > 1 else "entry"
    choices = "overview basin pond forest farm fold plain entry cradle market cloth crossing mill edge road valley oak overlook ridge quiet call hollow field trail crest threshold inside bend yard cistern chest return hold sheet film"
    if action not in choices.split():
        sys.exit(f"Use python3 tools/studio.py ACTION [seed] [day|home|dusk|night|watch|interrupt]. Choose from {choices}")
    seed = int(sys.argv[2]) if len(sys.argv) > 2 else 7
    if art.main():
        return 1
    play.linux_dependencies()
    compositor()
    if not shutil.which("Xwayland"):
        sys.exit("Install Xwayland for isolated review")
    os.environ.setdefault("CARGO_BUILD_JOBS", "2")
    # Separate builds keep rendering features out of the authority's dependency cache.
    for packages in (["-p", "tools", "-p", "server"], ["-p", "client"]):
        sp.run(["cargo", "build", "--locked", *([] if record.PROFILE == "debug" else ["--release"]), *packages], check=True)
    os.environ["LAB_CLIENT_PREBUILT"] = "1"
    if action == "film":
        record.record(seed, sys.argv[3] if len(sys.argv) > 3 else "day")
        return 0
    with record.display(record.OUT / "studio") as (env, _, _, _):
        if action == "sheet":
            sp.run([sys.executable, "tools/sheet.py"], env=env, check=True)
            print(record.OUT / "sheet.html")
        else:
            for light in (["day"] if action in {"quiet","call","basin"} else ["day","night"]):
                output = play.LOCAL / "photos" / f"{seed}-{action}-{light}.png"
                record.keep_previous(output)
                sp.run([record.BIN / "tools","still",str(seed),action,light], env=env, check=True)
                if not output.is_file():
                    sys.exit(f"No capture at {output}. Retry python3 tools/studio.py {action} {seed}")
                print(output, flush=True)
    return 0


if __name__ == "__main__":
    sys.exit(main())

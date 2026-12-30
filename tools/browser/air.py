"""Render a single private test room on an SSH-linked MacBook Air.

The packaged Linux authority only sees loopback. Only its pinned HTTPS
test origin and a new headless Chrome process cross the SSH connection.
Never attach to an existing profile or expose a debugging listener.
"""
import argparse
import json
import os
from pathlib import Path
import re
import secrets
import shlex
import socket
import subprocess
import sys
import tempfile
import time

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[1]
sys.path.insert(0, str(ROOT / "tools/headless"))
import turns
ISOLATE = """
/usr/sbin/ip link set dev lo up
uid=$1 gid=$2 scratch=$3 path=$4 turn=$5
shift 5
exec /usr/bin/setpriv --reuid "$uid" --regid "$gid" --clear-groups --no-new-privs \
  --bounding-set=-all --inh-caps=-all --ambient-caps=-all /usr/bin/env -i \
  HOME="$scratch" PATH="$path" DOTNET_PROCESSOR_COUNT=2 PLAYWRIGHT_BROWSERS_PATH=0 \
  DOTNET_CLI_TELEMETRY_OPTOUT=1 WRANGLER_SEND_METRICS=false LABYRINTH_TURN="$turn" node tools/browser/profile.mjs "$scratch" "$@"
"""

CHROME = r"""
set -eu
umask 077
profile=$(mktemp -d -t labyrinth-browser)
trap 'rm -rf -- "$profile"' EXIT
"/Applications/Google Chrome.app/Contents/MacOS/Google Chrome" \
  --user-data-dir="$profile" --headless --enable-gpu --use-angle=metal \
  --mute-audio --no-first-run --no-default-browser-check --no-startup-window \
  --use-mock-keychain --password-store=basic \
  --disable-background-networking --disable-component-update --disable-sync \
  --disable-extensions --disable-default-apps --disable-renderer-backgrounding \
  --disable-background-timer-throttling --disable-backgrounding-occluded-windows \
  --disable-features=Translate,MediaRouter,OptimizationHints \
  --no-proxy-server --host-resolver-rules="$1" --ignore-certificate-errors-spki-list="$2" \
  $3 --remote-debugging-pipe 3<&0 4>&1 </dev/null >/dev/null 2>"$profile/chrome.log"
"""

# A quiet fanless laptop on AC can still be in Low Power Mode. Record
# aggregate pressure without listing other applications or changing power
# settings. Keep these observations outside the timed interval.
CONDITIONS = ("pmset -g batt | head -n1; pmset -g | grep -E 'lowpowermode|powermode'; "
              "/usr/sbin/sysctl vm.loadavg vm.swapusage; pmset -g therm")


def run(args):
    if not os.getuid() or not os.getgid():
        raise ValueError("Use an unprivileged runner")
    if not re.fullmatch(r"[A-Za-z0-9][A-Za-z0-9._-]*", args.mac):
        raise ValueError("Supply a configured SSH host alias")
    ssh = ["ssh", "-T", "-oBatchMode=yes", "-oStrictHostKeyChecking=yes", "-oConnectTimeout=15",
           "-oExitOnForwardFailure=yes", "-oForwardAgent=no"]
    os.umask(0o077)
    hardware = subprocess.check_output(ssh + [args.mac,
        "uname -m; sw_vers -productVersion; /usr/sbin/sysctl -n machdep.cpu.brand_string hw.model "
        "hw.memsize hw.ncpu; " + CONDITIONS], text=True, timeout=30)
    print(hardware, flush=True)
    with tempfile.TemporaryDirectory(prefix="air-", dir="/tmp") as work:
        path = Path(work)
        (path / "machine").write_text(hardware, encoding="utf-8")
        launch = ["sudo", "-n", "/usr/bin/unshare", "--net", "--", "/bin/sh", "-eu", "-c", ISOLATE,
                  "sh", str(os.getuid()), str(os.getgid()), work, os.environ["PATH"],
                  os.environ.get(turns.TOKEN, ""),
                  str(args.pair.resolve()), args.seed, args.route, str(args.output.resolve()),
                  str(args.crew), args.mode, str(args.width), str(args.height), str(args.dpr),
                  args.omit, "1" if args.uncapped else "",
                  str(args.patch.resolve()) if args.patch else "",
                  "1" if args.crowd else "", str(args.minutes), args.quality]
        game = subprocess.Popen(launch, cwd=ROOT, stdin=subprocess.DEVNULL)
        remote = None
        try:
            deadline = time.monotonic() + 180
            while not (path / "ready").exists():
                if game.poll() is not None:
                    raise RuntimeError("Test origin exited before startup")
                if time.monotonic() > deadline:
                    raise TimeoutError("No ready signal from test origin")
                time.sleep(0.1)
            host, key = json.loads((path / "ready").read_text(encoding="utf-8"))
            port = 49152 + secrets.randbelow(16384)
            resolver = f"MAP {host} 127.0.0.1:{port}, MAP * ~NOTFOUND"
            command = shlex.join(["/bin/sh", "-c", CHROME, "sh", resolver, key,
                                  "--disable-gpu-vsync --disable-frame-rate-limit" if args.uncapped else ""])
            with socket.socket(socket.AF_UNIX) as control:
                control.connect(str(path / "control"))
                remote = subprocess.Popen(ssh + ["-R", f"127.0.0.1:{port}:{path}/site", args.mac, command],
                                          stdin=control, stdout=control)
            if game.wait(timeout=3600) != 0:
                raise RuntimeError("Game measurement failed")
        finally:
            if game.poll() is None:
                game.terminate()
                game.wait(timeout=20)
            if remote is not None:
                try:
                    remote.wait(timeout=15)
                except subprocess.TimeoutExpired:
                    remote.terminate()
                    remote.wait(timeout=10)
                try:
                    print("After Chrome closed", subprocess.check_output(ssh + [args.mac, CONDITIONS],
                          text=True, timeout=30), sep="\n", flush=True)
                except subprocess.SubprocessError:
                    print("Could not read conditions after the run", file=sys.stderr)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("mac")
    parser.add_argument("pair", type=Path)
    parser.add_argument("seed")
    parser.add_argument("route", choices=("berth", "deck", "crossing", "market", "ruins", "voyage", "sight", "watch",
                                          "timeline", "voyage-timeline", "fieldbook", "voyage-fieldbook",
                                          *(f"flight0{i}" for i in range(1, 7))))
    parser.add_argument("output", type=Path)
    parser.add_argument("--crew", type=int, choices=(1, 4), default=1)
    parser.add_argument("--mode", choices=("timing", "detail", "stills", "movie"), default="timing")
    parser.add_argument("--width", type=int, default=1280)
    parser.add_argument("--height", type=int, default=720)
    parser.add_argument("--dpr", type=int, choices=(1, 2), default=1)
    parser.add_argument("--uncapped", action="store_true", help="measure throughput without waiting for a refresh")
    parser.add_argument("--omit", choices=("", "shadows", "foliage", "opaque", "pixels", "scene"), default="",
                        help="leave one kind of GPU work out to measure its cost")
    parser.add_argument("--crowd", action="store_true", help="ten times the scenery, lamps, residents and animals")
    parser.add_argument("--minutes", type=int, default=0, help="stay on deck this long, standing still for berth")
    parser.add_argument("--quality", choices=("", "low", "medium", "auto", "high", "ultra"), default="",
                        help="choose the picture quality in Settings first")
    parser.add_argument("--patch", type=Path, help="JSON pairs of exact text to replace in translated shaders")
    options = parser.parse_args()
    if turns.outside():
        run(options)
    else:
        sys.exit(turns.run("render", f"{ROOT.name}, air", [sys.executable, "-B", __file__, *sys.argv[1:]]))

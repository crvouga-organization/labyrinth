"""Launch this checkout. On a bad build, keep the last working expedition playable."""
from pathlib import Path
import os
import platform
import art
import re
import shutil
import signal
import subprocess
import sys
import time
import uuid

ROOT = Path(__file__).resolve().parents[1]
LOCAL = ROOT / ".local"

def check_desktop():
    """Bevy uses X11 or XWayland on Linux. Never guess a display number."""
    if sys.platform != "linux":
        return
    if not os.environ.get("DISPLAY") and shutil.which("systemctl"):
        try:
            session = subprocess.run(
                ["systemctl", "--user", "show-environment"], capture_output=True,
                text=True, timeout=3, check=True)
            desktop = dict(line.split("=", 1) for line in session.stdout.splitlines()
                           if line.startswith(("DISPLAY=", "WAYLAND_DISPLAY=", "XAUTHORITY=")))
            explicit = os.environ.get("WAYLAND_DISPLAY")
            if not os.getenv("WAYLAND_SOCKET") and (not explicit or desktop.get("WAYLAND_DISPLAY") == explicit):
                for name in ("DISPLAY", "XAUTHORITY"):
                    if desktop.get(name):
                        os.environ.setdefault(name, desktop[name])
        except (OSError, subprocess.SubprocessError):
            pass
    display = os.getenv("DISPLAY")
    if display:
        try:
            if shutil.which("xrandr"):
                result = subprocess.run(["xrandr", "--listactivemonitors"],
                                        capture_output=True, text=True, timeout=4, check=True)
                if re.search(r"Monitors:\s*[1-9]", result.stdout):
                    return
            elif shutil.which("xdpyinfo"):
                result = subprocess.run(["xdpyinfo"], capture_output=True,
                                        text=True, timeout=4, check=True)
                if re.search(r"dimensions:\s+[1-9]\d*x[1-9]\d*", result.stdout):
                    return
            else:
                print("Install xrandr or xdpyinfo to check monitor availability.", flush=True)
                return
        except (OSError, subprocess.SubprocessError):
            pass
    raise SystemExit(
        f"Play Labyrinth needs a visible Linux desktop (DISPLAY={display or 'unset'}, no active output).\n"
        "Connect to this machine's desktop or GNOME Remote Desktop and keep the session open.\n"
        "Then run Play Labyrinth again, or run python3 tools/play.py from a terminal in that desktop.\n"
        "For a display-free check use cargo xtask sim 7."
    )

def linux_dependencies():
    """Unpack missing Ubuntu desktop libraries privately. No sudo or global changes."""
    if sys.platform != "linux" or not shutil.which("dpkg-architecture"):
        return
    arch = subprocess.check_output(["dpkg-architecture", "-qDEB_HOST_MULTIARCH"], text=True).strip()
    deps = LOCAL / "native"
    lib = deps / "usr/lib" / arch
    pc = lib / "pkgconfig/alsa.pc"
    pkgs = []
    if not (Path("/usr/lib") / arch / "pkgconfig/alsa.pc").exists() and not pc.exists():
        pkgs.append("libasound2-dev")
    if not (Path("/usr/lib") / arch / "libxkbcommon-x11.so.0").exists() and not (lib / "libxkbcommon-x11.so.0").exists():
        pkgs.extend(["libxkbcommon-x11-0", "libxcb-xkb1"])
    if pkgs:
        deps.mkdir(parents=True, exist_ok=True)
        subprocess.run(["apt-get", "download", *pkgs], cwd=deps, check=True)
        for pkg in deps.glob("*.deb"):
            subprocess.run(["dpkg-deb", "-x", pkg, deps], check=True)
        if pc.exists():
            pc.write_text(pc.read_text().replace("prefix=/usr", f"prefix={deps}/usr"))
            link = lib / "libasound.so"
            if not link.exists():
                link.unlink(missing_ok=True)
                link.symlink_to(Path("/usr/lib") / arch / "libasound.so.2")
    for var, path in [("PKG_CONFIG_PATH", pc.parent), ("LD_LIBRARY_PATH", lib)]:
        os.environ[var] = os.pathsep.join(filter(None, [str(path), os.getenv(var)]))

def sources(live=False):
    roots = (p for p in ROOT.iterdir() if (p / "Cargo.toml").is_file())
    paths = [ROOT / "Cargo.toml", ROOT / "Cargo.lock", ROOT / "rust-toolchain.toml"]
    paths.extend((ROOT / "content/current").glob("*.pack"))
    for base in roots:
        paths.extend(p for p in base.rglob("*") if "generators" not in p.parts and (p.suffix in {".rs", ".toml"} or p.name in {"pack.json", "asset.json", "model.glb", "bake.json"}))
    # Existing JSON definitions are revalidated by xtask and applied at the next tick.
    # A new path or a deletion changes the embedded index and needs a build.
    return {p: (0 if live and p.name == "pack.json" else p.stat().st_mtime_ns)
            for p in paths if p.exists()}

def main():
    os.chdir(ROOT)
    check_desktop()
    LOCAL.mkdir(exist_ok=True)
    os.environ.setdefault("CARGO_BUILD_JOBS", "4")
    linux_dependencies()
    profile = [] if os.getenv("LAB_FAST_DEV") == "1" else ["--release"]
    launch = ["cargo", "run", "--quiet", "--locked", *profile, "-p", "tools", "--"]
    if sys.argv[1:2] == ["online"]:
        return subprocess.call(["cargo", "run", "--locked", *profile, "-p", "client",
                                "--features", "remote", "--", "--online"])
    stop = LOCAL / f"close-{uuid.uuid4().hex}"
    os.environ["LAB_STOP"] = str(stop)
    os.environ["LAB_DEV"] = "1"
    seed = str(int(sys.argv[1] if len(sys.argv)>1 else 7))
    def finish(*_):
        # A terminal can signal both the process group and the foreground
        # command. Let the first request finish checkpointing uninterrupted.
        signal.signal(signal.SIGTERM, signal.SIG_IGN)
        raise KeyboardInterrupt
    signal.signal(signal.SIGTERM, finish)
    print(f"Play Labyrinth | {ROOT} | seed {seed} | {platform.system()}", flush=True)
    current = None
    def close():
        if current and current.poll() is None:
            stop.touch()
            try:
                current.wait(timeout=12)
            except subprocess.TimeoutExpired:
                current.terminate()
                current.wait()
        stop.unlink(missing_ok=True)
    try:
        last = None
        live = False
        while True:
            if current and current.poll() is not None:
                return current.returncode
            signature = sources(live)
            if signature != last:
                time.sleep(.35)
                # Until a successful start, no watcher handles JSON fixes.
                live = False
                last = sources()
                print("Checking changes before relaunch…", flush=True)
                if art.main():
                    print("Invalid hanging art. Keeping current session.", flush=True)
                elif subprocess.call(["cargo", "build", "--locked", *profile, "-p", "tools", "-p", "client"]):
                    print("Build failed. Edit a source to retry.", flush=True)
                elif subprocess.call([*launch, "packs"]):
                    print("Invalid content. Keeping current session.", flush=True)
                else:
                    close()
                    current = subprocess.Popen([*launch, "play", seed],
                                               env=dict(os.environ, LAB_CLIENT_PREBUILT="1"))
                    live = True
                    last = {p: 0 if p.name == "pack.json" else stamp for p, stamp in last.items()}
            time.sleep(.5)
    except KeyboardInterrupt:
        return 0
    finally:
        close()

if __name__ == "__main__":
    sys.exit(main())

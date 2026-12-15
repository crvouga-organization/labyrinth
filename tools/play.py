"""Launch this checkout. On a bad build, keep the last working expedition playable."""
from pathlib import Path
import os
import platform
import shutil
import signal
import subprocess
import sys
import time
import uuid

ROOT = Path(__file__).resolve().parents[1]
LOCAL = ROOT / ".local"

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

def sources():
    roots = (p for p in ROOT.iterdir() if (p / "Cargo.toml").is_file())
    paths = [ROOT / "Cargo.toml", ROOT / "Cargo.lock", ROOT / "rust-toolchain.toml"]
    for base in roots:
        paths.extend(p for p in base.rglob("*") if p.suffix in {".rs", ".toml"} or p.name == "pack.json")
    return {p: p.stat().st_mtime_ns for p in paths if p.exists()}

def main():
    os.chdir(ROOT)
    LOCAL.mkdir(exist_ok=True)
    os.environ.setdefault("CARGO_BUILD_JOBS", "4")
    linux_dependencies()
    stop = LOCAL / f"close-{uuid.uuid4().hex}"
    os.environ["LAB_STOP"] = str(stop)
    os.environ["LAB_DEV"] = "1"
    seed = str(int(sys.argv[1] if len(sys.argv)>1 else 7))
    def finish(*_):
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
        while True:
            if current and current.poll() is not None:
                return current.returncode
            signature = sources()
            if signature != last:
                time.sleep(.35)
                last = sources()
                print("Checking changes before relaunch…", flush=True)
                if subprocess.call(["cargo", "build", "--locked", "-p", "tools", "-p", "client"]):
                    print("Build failed. Edit a source to retry.", flush=True)
                elif subprocess.call(["cargo", "xtask", "packs"]):
                    print("Invalid content. Keeping current session.", flush=True)
                else:
                    close()
                    current = subprocess.Popen(["cargo", "xtask", "play", seed])
            time.sleep(.5)
    except KeyboardInterrupt:
        return 0
    finally:
        close()

if __name__ == "__main__":
    sys.exit(main())

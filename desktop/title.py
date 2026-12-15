"""Check the real native invitation field and capture the title in isolated Xvfb."""
from pathlib import Path
import os
import subprocess as sp
import tempfile
import time

ROOT = Path(__file__).resolve().parents[1]
OUT = ROOT / ".local/review"
CARGO = ["cargo", "test", "--locked", "--manifest-path", "desktop/Cargo.toml", "-j", "1"]


def main():
    os.chdir(ROOT)
    OUT.mkdir(parents=True, exist_ok=True)
    build = sp.check_output([*CARGO, "--no-run", "--message-format=json"], text=True)
    import json
    executable = next(data["executable"] for data in map(json.loads, build.splitlines())
                      if data.get("executable") and data["target"]["name"] == "labyrinth-desktop")
    with tempfile.TemporaryDirectory(prefix="Labyrinth entry ") as base:
        env = dict(os.environ, LAB_XDG_TRIAL=base, HOME=base + "/home",
                   XDG_DATA_HOME=base + "/data", XDG_CONFIG_HOME=base + "/config",
                   XDG_CURRENT_DESKTOP="generic", DBUS_SESSION_BUS_ADDRESS="disabled:")
        for key in ("HOME","XDG_DATA_HOME","XDG_CONFIG_HOME"):
            Path(env[key]).mkdir()
        sp.run([executable, "desktop_associations", "--ignored", "--nocapture"], check=True, env=env)
    with sp.Popen(["Xvfb", "-displayfd", "1", "-screen", "0", "920x556x24",
                   "-nolisten", "tcp", "-noreset"], stdout=sp.PIPE) as x:
        try:
            number = x.stdout.readline().decode().strip()
            if not number.isdecimal():
                raise RuntimeError("Private Xvfb failed to start")
            env = dict(os.environ, DISPLAY=":" + number, LIBGL_ALWAYS_SOFTWARE="1")
            env.pop("WAYLAND_DISPLAY", None)
            with sp.Popen([executable, "native_title_controls", "--ignored", "--nocapture"],
                          env=env) as title:
                try:
                    def xdo(*args):
                        return sp.check_output(["xdotool", *args], env=env, timeout=5)

                    handle = xdo("search", "--onlyvisible", "--sync", "--name",
                                 "^Labyrinth$").decode().splitlines()[0]
                    xdo("windowfocus", "--sync", handle)
                    time.sleep(.65)
                    path = OUT / "desktop-title.png"
                    sp.run(["ffmpeg", "-loglevel", "error", "-y", "-f", "x11grab", "-draw_mouse", "0", "-video_size",
                            "920x556", "-i", env["DISPLAY"], "-frames:v", "1", str(path)],
                           env=env, check=True, timeout=5)
                    xdo("mousemove", "140", "374", "click", "1")
                    xdo("type", "salt_7")
                    xdo("key", "Return")
                    if title.wait(timeout=10):
                        raise RuntimeError("Invitation did not reach the game launcher.")
                    print(f"Title controls passed. See {path}.")
                finally:
                    if title.poll() is None:
                        title.terminate()
        finally:
            x.terminate()


if __name__ == "__main__":
    main()

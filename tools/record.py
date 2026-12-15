"""Linux review capture. Always isolate X11 recording from the operator's desktop."""
from contextlib import ExitStack, contextmanager
import json
import os
from pathlib import Path
import subprocess as sp
import sys
import tempfile
import time
import uuid

ROOT = Path(__file__).resolve().parents[1]
OUT = ROOT / ".local/review"
os.chdir(ROOT)
OUT.mkdir(parents=True, exist_ok=True)

@contextmanager
def display(stem):
    env = dict(os.environ, WAYLAND_DISPLAY="mill-" + uuid.uuid4().hex,
               WGPU_BACKEND="vulkan")
    env.pop("DISPLAY", None)
    with ExitStack() as close:
        log = close.enter_context(stem.with_suffix(".log").open("w"))
        work = Path(close.enter_context(tempfile.TemporaryDirectory(dir=OUT)))
        def spawn(cmd, **opts):
            p = sp.Popen(cmd, env=env, stderr=log, **opts)
            def stop():
                if p.poll() is None:
                    p.terminate()
                    p.wait(timeout=10)
            close.callback(stop)
            return p
        weston = spawn(["weston", "-B", "headless", "--renderer=gl", "--shell=kiosk-shell.so",
                        "--width=1280", "--height=720", "--socket=" + env["WAYLAND_DISPLAY"],
                        "--no-config"])
        time.sleep(.65)
        if weston.poll() is not None:
            raise RuntimeError(f"Weston startup failed, see {log.name}")
        x = spawn(["Xwayland", "-geometry", "1280x720", "-noreset", "-nolisten", "tcp",
                   "-displayfd", "1"], stdout=sp.PIPE)
        display = x.stdout.readline().strip().decode()
        if not display.isdecimal() or x.poll() is not None:
            raise RuntimeError(f"No private display, see {log.name}")
        env["DISPLAY"] = ":" + display
        yield env, spawn, log, work


def record(seed, light):
    if light not in {"day", "night", "dusk"}:
        raise SystemExit("Use day, dusk or night")
    stem = OUT / f"walk-{seed}-{light}"
    with display(stem) as (env, spawn, log, work):
        server = spawn(["target/debug/server", "127.0.0.1:0", str(seed), "-", str(work / "ticks"), light],
                       stdout=sp.PIPE)
        addr = server.stdout.readline().strip().decode()
        assert addr.startswith("127.0.0.1:")
        raw = str(work / "sound.pcm")
        env["LAB_AUDIO"] = raw
        capture = spawn(["ffmpeg", "-nostdin", "-loglevel", "error", "-f", "x11grab",
                         "-framerate", "30", "-video_size", "1280x720", "-draw_mouse", "0",
                         "-i", env["DISPLAY"], "-t", "63", "-c:v", "libx264", "-threads", "3",
                         "-preset", "veryfast", "-crf", "17", "-pix_fmt", "yuv420p",
                         str(work / "walk.mkv")])
        mode = "walk-fruit-friend-film" if light == "day" else "walk-friend-film"
        client = spawn(["target/debug/client", addr, mode], stdout=log)
        if client.wait(timeout=85) or capture.wait(timeout=20):
            raise RuntimeError(f"Capture failed, see {log.name}")
        log.flush()
        frames = Path(log.name).read_text()
        result = next((line for line in frames.splitlines() if line.startswith("frames=")), "")
        if not result:
            raise RuntimeError("No client measurements")
        # Drop initial pipeline warmup equally from the two real-time streams.
        sp.run(["ffmpeg", "-nostdin", "-loglevel", "error", "-y", "-ss", "2", "-i",
                str(work / "walk.mkv"), "-f", "s16le", "-ar", "48000", "-ac", "2", "-ss", "2",
                "-i", raw, "-c:v", "libx264", "-threads", "3", "-preset", "veryfast",
                "-crf", "18", "-c:a", "aac", "-movflags", "+faststart", "-shortest",
                str(stem.with_suffix(".mp4"))], check=True)
        meta = {"seed":seed, "clock":light, "preset":"native 1280x720", "input":"synthetic",
                "route":mode, "entrance":os.getenv("LAB_ENTRANCE","swifts"),
                "dirty":bool(sp.check_output(["git","status","--porcelain"])),
                "source":sp.check_output(["git", "rev-parse", "HEAD"],text=True).strip(),
                "render":next((l for l in frames.splitlines() if "AdapterInfo" in l), "unknown"),
                "client":result}
        stem.with_suffix(".json").write_text(json.dumps(meta, indent=2))
        print(json.dumps(meta),flush=True)

if __name__ == "__main__":
    record(int(sys.argv[1]) if len(sys.argv) > 1 else 7,
           sys.argv[2] if len(sys.argv)>2 else "day")

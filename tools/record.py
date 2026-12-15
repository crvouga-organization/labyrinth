"""Linux review capture. Always isolate X11 recording from the operator's desktop."""
from contextlib import ExitStack, contextmanager
import json
import os
import re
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

def keep_previous(path):
    if path.is_file():
        previous = OUT / "previous"
        previous.mkdir(exist_ok=True)
        path.replace(previous / path.name)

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
    if light not in {"day", "night", "dusk", "watch"}:
        raise SystemExit("Use day, dusk, watch or night")
    watch = light=="watch"
    seconds = int(os.getenv("LAB_SECONDS", "316" if watch else "306" if light=="day" else "272"))
    if seconds < 6:
        raise SystemExit("Set LAB_SECONDS to at least six seconds")
    stem = OUT / f"walk-{seed}-{light}"
    for suffix in [".mp4", ".log", ".json"]:
        keep_previous(stem.with_suffix(suffix))
    source = sp.check_output(["git", "rev-parse", "HEAD"], text=True).strip()
    dirty = bool(sp.check_output(["git","status","--porcelain"]))
    with display(stem) as (env, spawn, log, work):
        server = spawn(["target/debug/server", "127.0.0.1:0", str(seed), "-", str(work / "ticks"), "day" if watch else light],
                       stdout=sp.PIPE)
        addr = server.stdout.readline().strip().decode()
        assert addr.startswith("127.0.0.1:")
        raw = str(work / "sound.pcm")
        env["LAB_AUDIO"] = raw
        env["LAB_AUDIO_CLOCK"] = "1"
        capture = spawn(["ffmpeg", "-nostdin", "-loglevel", "info", "-nostats", "-f", "x11grab",
                         "-framerate", "30", "-video_size", "1280x720", "-draw_mouse", "0",
                         "-i", env["DISPLAY"], "-t", str(seconds - 1), "-c:v", "libx264", "-threads", "3",
                         "-preset", "veryfast", "-crf", "17", "-pix_fmt", "yuv420p",
                         str(work / "walk.mkv")])
        mode = "walk-watch-film" if watch else "walk-fruit-friend-ramble-film" if light == "day" else "walk-friend-film"
        client = spawn(["target/debug/client", addr, mode], stdout=log)
        if client.wait(timeout=seconds+27) or capture.wait(timeout=20):
            raise RuntimeError(f"Capture failed, see {log.name}")
        log.flush()
        frames = Path(log.name).read_text()
        result = next((line for line in frames.splitlines() if line.startswith("frames=")), "")
        if not result:
            raise RuntimeError("No client measurements")
        # X11 timestamps use Unix time. Match the audio callback to the first
        # frame instead of assuming two spawned processes start simultaneously.
        video_start = float(re.search(r"Duration: N/A, start: ([0-9.]+)", frames)[1])
        audio_start = float(re.search(r"audio_start=([0-9.]+)", frames)[1])
        offset = audio_start - video_start
        if abs(offset) > 1.9:
            raise RuntimeError(f"Capture clocks differ by {offset}s, see {log.name}")
        sp.run(["ffmpeg", "-nostdin", "-loglevel", "error", "-y", "-ss", "2", "-i",
                str(work / "walk.mkv"), "-f", "s16le", "-ar", "48000", "-ac", "2", "-ss", f"{2 - offset:.6f}",
                "-i", raw, "-c:v", "libx264", "-threads", "3", "-preset", "veryfast",
                "-crf", "18", "-c:a", "aac", "-movflags", "+faststart", "-shortest",
                str(stem.with_suffix(".mp4"))], check=True)
        meta = {"seed":seed, "clock":"day" if watch else light, "preset":"native 1280x720", "input":"synthetic",
                "route":mode, "entrance":os.getenv("LAB_ENTRANCE","forbidden"),
                "dirty":dirty, "source":source, "audio_offset_s":offset,
                "render":next((l for l in frames.splitlines() if "AdapterInfo" in l), "unknown"),
                "client":result}
        level = sp.run(["ffmpeg", "-nostdin", "-i", str(stem.with_suffix(".mp4")),
                        "-vn", "-af", "ebur128=peak=true", "-f", "null", "-"],
                        capture_output=True, text=True, check=True).stderr.split("Summary:")[-1]
        meta["lufs"] = float(re.search(r"I:\s+([-0-9.]+) LUFS",level)[1])
        meta["peak_db"] = float(re.search(r"Peak:\s+([-0-9.]+) dBFS",level)[1])
        if meta["peak_db"] > -1.0:
            raise RuntimeError("Insufficient mix headroom. Check the live capture and repeat tools/studio.py film")
        stem.with_suffix(".json").write_text(json.dumps(meta, indent=2))
        print(json.dumps(meta),flush=True)

if __name__ == "__main__":
    record(int(sys.argv[1]) if len(sys.argv) > 1 else 7,
           sys.argv[2] if len(sys.argv)>2 else "day")

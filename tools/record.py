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
PROFILE = "debug" if os.getenv("LAB_FAST_DEV") == "1" else "release"
BIN = Path(os.getenv("CARGO_TARGET_DIR", ROOT / "target")) / PROFILE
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
               WGPU_BACKEND="vulkan", LAB_CAPTURE_ONLY="1")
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


def voyage_result(frames, players):
    """Only the room can confirm the cargo and the moving boat's position."""
    status = re.search(r"^voyage players=(\d+) secured=(true|false) aboard=(true|false)$", frames, re.M)
    finish = re.search(r"^frames=\d+ .*tick=(\d+) won=true found=true$", frames, re.M)
    if not status or not finish or int(status[1]) != players or status.groups()[1:] != ("true", "true"):
        return None
    return int(finish[1])


def farm_transfer(frames, pose, rehearsal):
    """Use live packets. A rehearsal alone cannot prove the film saw work."""
    samples = re.findall(
        r"^farm witness tick=(\d+) resident=(\d+) crop=(\d+) fodder_grams=(\d+)$",
        frames, re.M)
    for sample in samples:
        tick, resident, crop, grams = map(int, sample)
        if resident != rehearsal["resident"]:
            continue
        if (pose == "fold" and grams > 0) or (pose == "farm" and crop < rehearsal["crop"][0]):
            return {"tick": tick, "resident": resident, "crop": crop,
                    "fodder_grams": grams, "delta_ticks": tick - rehearsal["event_tick"]}
    return None


def record(seed, light):
    visits = {"farm": 33, "fold": 33, "cradle": 12, "chest": 14, "hold": 12}
    if light not in visits and light not in {"day","home","crew","ramble","night","dusk","watch","interrupt","inner","outer","dawn","arrival","last-turn"}:
        raise SystemExit("Use day, home, crew, ramble, dusk, watch, interrupt, night, farm, fold, cradle, chest, hold, inner, outer, dawn, arrival or last-turn")
    watch = light in {"watch","interrupt"}
    voyage = light in {"day", "home", "crew", "ramble"}
    clock = "day" if watch or light in {"crew", "ramble"} else light
    length = 670 if voyage else {**visits,"last-turn":36,"inner":17,"outer":17,"dawn":17,"arrival":43,"watch":335, "interrupt":95}.get(light,272)
    start = int(os.getenv("LAB_WATCH_FROM", "0")) if light == "watch" else 0
    if start and not 10 <= start <= length - 6:
        raise SystemExit("Use LAB_WATCH_FROM=10..310 for a partial market recording")
    seconds = int(os.getenv("LAB_SECONDS",str(length - start)))
    if seconds < 6:
        raise SystemExit("Set LAB_SECONDS to at least six seconds")
    if light in {"farm", "fold", "chest"} and seconds < 11:
        raise SystemExit("Allow at least 11 seconds for the approach and transfer")
    stem = OUT / (f"walk-{seed}-{light}" + (f"-from-{start}" if start else ""))
    for suffix in [".mp4", ".log", ".json"]:
        keep_previous(stem.with_suffix(suffix))
    if (ROOT / ".git").exists():
        source = sp.check_output(["git", "rev-parse", "HEAD"], text=True).strip()
        dirty = bool(sp.check_output(["git","status","--porcelain"]))
    else:
        # A private native runner can receive only the source archive.
        source, dirty = os.getenv("LAB_REVIEW_SOURCE"), None
    visit = None
    with display(stem) as (env, spawn, log, work):
        if start:
            server = spawn([BIN / "tools", "watch-from", str(seed), str(start)], stdout=sp.PIPE)
            addr = server.stdout.readline().strip().decode()
        elif light == "home":
            server = spawn([BIN / "tools", "dusk-return", str(seed)], stdout=sp.PIPE)
            addr, departure = server.stdout.readline().decode().split()
            clock = int(departure)
        elif light == "last-turn":
            server = spawn([BIN / "tools","last-turn",str(seed)], stdout=sp.PIPE)
            addr, step, tick = server.stdout.readline().decode().split()
            env["LAB_REVIEW_STEP"] = step
            print(f"Resuming the final approach at tick {tick}, walk step {step}", flush=True)
        elif light in visits:
            server = spawn([BIN / "tools", "observe", str(seed), light], stdout=sp.PIPE)
            addr, _, report = server.stdout.readline().decode().partition(" ")
            if not report:
                raise RuntimeError(f"Failed to prepare {light} on {seed}, see {log.name}")
            visit = json.loads(report)
            clock = visit["clock"]
            if light == "chest":
                env["LAB_REVIEW_STEP"] = str(visit["evidence"]["step"])
            print(f"Observing {light} at tick {visit['tick']} on {visit['active_seed']}", flush=True)
        else:
            server = spawn([BIN / "server", "127.0.0.1:0", str(seed), "-", str(work / "ticks"), clock],
                           stdout=sp.PIPE)
            addr = server.stdout.readline().strip().decode()
        assert addr.startswith("127.0.0.1:")
        raw = str(work / "sound.pcm")
        env["LAB_AUDIO"] = raw
        env["LAB_AUDIO_CLOCK"] = "1"
        capture = spawn(["ffmpeg", "-loglevel", "info", "-nostats", "-f", "x11grab",
                         "-framerate", "30", "-video_size", "1280x720", "-draw_mouse", "0",
                         "-i", env["DISPLAY"], "-t", str(seconds - 1), "-c:v", "libx264", "-threads", "3",
                         "-preset", "veryfast", "-crf", "17", "-pix_fmt", "yuv420p",
                         str(work / "walk.mkv")], stdin=sp.PIPE)
        if light in {"last-turn", "chest"}:
            mode="walk-return-film"
        elif visit and "resident" in visit["evidence"]:
            mode="walk-sill-farmer-film"
        elif visit or start or light in {"inner","outer","dawn"}:
            mode="walk-sill-film"
        elif light == "ramble":
            mode="walk-ramble-fruit-film"
        elif light == "crew":
            mode="walk-fruit-crew-film"
        elif light == "arrival":
            mode="walk-fruit-film"
        elif watch:
            mode = "walk-watch-film" + ("-call" if light=="interrupt" else "")
        elif light in {"day","home"}:
            mode = "walk-fruit-film"
        else:
            mode = "walk-friend-film"
        if voyage:
            mode += "-record"
        env["LAB_SECONDS"] = str(seconds)
        client = spawn([BIN / "client", addr, mode], stdout=log)
        if client.wait(timeout=seconds+27):
            raise RuntimeError(f"Client failed, see {log.name}")
        # An actual homecoming ends the client before the safety timeout.
        # Flush the recorder's last group of pictures and the live mix.
        capture.communicate(input=b"q\n", timeout=20)
        if capture.returncode:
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
        meta = {"seed":seed, "clock":clock, "players":4 if light=="crew" else (2 if "friend" in mode else 1), "preset":f"native {PROFILE} 1280x720", "input":"synthetic",
                "route":mode, "entrance":os.getenv("LAB_ENTRANCE","forbidden"),
                "dirty":dirty, "source":source, "audio_offset_s":offset,
                "render":next((l for l in frames.splitlines() if "AdapterInfo" in l), "unknown"),
                "client":result}
        stills = re.findall(r"walk tick=(\d+) x=(\S+) z=(\S+) y=(\S+) yaw=(\S+)",frames)
        if visit:
            meta["witness"] = visit
            if "resident" in visit["evidence"]:
                meta["live_transfer"] = farm_transfer(frames, light, visit["evidence"])
                if not meta["live_transfer"]:
                    raise RuntimeError(f"The client missed the {light} transfer. Inspect {log.name}")
            if light == "chest" and "found=true" not in result:
                raise RuntimeError(f"The walker did not lift the prize. Inspect {log.name}")
        if light=="last-turn":
            meta.update(resume_tick=int(tick), resume_step=int(step))
        if start:
            meta["resume_tick"] = start * 30
        if watch:
            if not stills:
                raise RuntimeError(f"Missing player samples. Inspect {log.name}")
            last = stills[-1][1:]
            changed = max((int(r[0]) for r in stills if r[1:] != last), default=start * 30)
            meta["stationary_seconds"] = round((int(stills[-1][0]) - changed) / 30 - 1, 2)
            minimum = 300 if light == "watch" else 60
            if start:
                minimum = length - start - 4
            if seconds >= length - start and meta["stationary_seconds"] < minimum:
                raise RuntimeError(f"Watch was too short. Inspect {log.name}")
        if voyage or light == "last-turn":
            meta["finished_tick"] = voyage_result(frames, meta["players"])
            if seconds >= length and (not stills or not meta["finished_tick"]):
                raise RuntimeError(f"Walk did not reach home. Inspect {log.name}")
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

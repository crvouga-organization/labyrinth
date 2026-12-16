"""Capture the reviewed C# landing route in two explicit offline stages."""
import argparse
from datetime import datetime, timezone
import hashlib
from importlib.metadata import version
import json
import os
from pathlib import Path
import platform
import shutil
import subprocess
import tempfile
import wave

import moderngl
from PIL import Image

import render


ROOT = render.ROOT.parents[1]
REVIEW = ROOT / ".local/review"
REFERENCE = ROOT / "migration/reference/landing-v1.json"
SHOTS = (0, 139, 300, 409, 500, 551)
SIZE = (1280, 720)


def command(*args):
    return subprocess.check_output(args, cwd=ROOT, text=True).strip()


def sha(path):
    with path.open("rb") as source:
        return hashlib.file_digest(source, "sha256").hexdigest()


def check_mix(directory, frames):
    wav = directory / "landing.wav"
    record = directory / "landing.mix.json"
    mix = json.loads(record.read_bytes())
    with wave.open(str(wav), "rb") as audio:
        if (audio.getnchannels(), audio.getsampwidth(), audio.getframerate(), audio.getnframes()) != (
                2, 2, 48000, frames * 48000 // render.RATE):
            raise ValueError("Expected a matching PCM16 stereo crossing")
    if (mix["schema"] != 1 or mix["ticks"] != frames or mix["hz"] != render.RATE or
            mix["rate"] != 48000 or mix["stereo_frames"] * render.RATE != frames * 48000 or
            mix["lost"] or mix["limited"] or mix["wav_sha256"] != sha(wav) or
            mix["route_sha256"] != sha(directory / "landing.json") or
            mix["wheel_sha256"] != sha(directory / "harbor.wheel.json")):
        raise ValueError("Mix does not match the verified replay")
    return wav, record


def inspect(path, frames, sound=False):
    if path.suffix == ".png":
        with Image.open(path) as image:
            if image.size != SIZE or image.mode != "RGB":
                raise ValueError("Expected a 720p RGB study")
            image.verify()
    else:
        info = json.loads(command("ffprobe", "-v", "error", "-show_streams", "-of", "json", str(path)))
        if sound:
            stream, audio = info["streams"]
            if (audio["codec_name"] != "aac" or audio["sample_rate"] != "48000" or audio["channels"] != 2 or
                    abs(float(audio["start_time"]) - float(stream["start_time"])) > 1 / 48000 or
                    abs(float(audio["duration"]) - frames / render.RATE) > 0.001):
                raise ValueError("Audio does not span the exact camera observations")
        else:
            stream, = info["streams"]  # Fail an unintended audio track.
        if (stream["codec_name"] != "h264" or stream["pix_fmt"] != "yuv420p" or
                (stream["width"], stream["height"]) != SIZE or stream["avg_frame_rate"] != f"{render.RATE}/1" or
                int(stream["nb_frames"]) != frames or abs(float(stream["duration"]) - frames / render.RATE) > 0.001):
            raise ValueError("The offline movie did not preserve the full sample range")
    return {"file": path.name, "sha256": sha(path), "bytes": path.stat().st_size, "frames": frames}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("stage", choices=("stills", "clip"))
    parser.add_argument("--revision", default="HEAD", help="tested Git commit for both stages")
    parser.add_argument("--scale", type=int, choices=(1, 2), default=2)
    parser.add_argument("--inputs", type=Path, default=REVIEW, help="C# study export directory")
    parser.add_argument("--sound", action="store_true", help="include the matching offline SoundMix export")
    args = parser.parse_args()
    revision = command("git", "rev-parse", "--verify", "--end-of-options", args.revision + "^{commit}")
    trace = json.loads(REFERENCE.read_bytes())
    directory = args.inputs.resolve()
    mesh = directory / "harbor.mesh"
    cameras = directory / "landing.json"
    poses = render.camera_path(cameras)
    survey = directory / "survey.json"
    seed = trace["seed"]
    if survey.exists():
        chart = json.loads(survey.read_bytes())
        seed = chart["seed"]
        if (chart["schema"] != 1 or chart["chart_sha256"] != sha(directory / "survey.chart") or
                chart["second"] != str((int(seed) + 1) % 2**64)):
            parser.error("Invalid generated chart or seed pair")
    actors = mesh.with_suffix(".cast")
    life = directory / "landing.life.json"
    populated = actors.exists()
    if (trace["seed"] != "7" or trace["hz"] != render.RATE or len(trace["steps"]) != 551 or
            len(poses) < 552 or [p["tick"] for p in poses] != list(range(len(poses)))):
        parser.error("Expected all 552 consecutive observations of the seed 7 landing")
    if populated:
        census = json.loads(life.read_bytes())
        if (census["ticks"] != len(poses) or census["route_sha256"] != sha(cameras) or
                any(dict(p, tick=551) != poses[551] for p in poses[552:])):
            parser.error("The dock watch requires consecutive motion and the last legal camera")
    elif len(poses) != 552:
        parser.error("Extra camera ticks require a recorded village")
    label = ("offline-shore-seed-" if survey.exists() else
             "offline-dock-seed-" if populated else "offline-landing-seed-") + seed
    destination = Path.home() / ".local/share/labyrinth/review/unity" / revision
    destination.mkdir(mode=0o700, parents=True, exist_ok=True)
    sources = [REFERENCE, mesh, cameras, render.ROOT / "render.py", render.ROOT / "residents.py",
               *sorted(render.ROOT.glob("*.glsl"))]
    if populated:
        sources.extend([actors, life])
        if census.get("wild_sha256"):
            sources.extend([mesh.with_suffix(".wild"), render.ROOT / "animals.py"])
    if survey.exists():
        sources.extend([survey, directory / "survey.chart"])
    wheel = mesh.with_suffix(".wheel.json")
    if wheel.exists():
        sources.append(wheel)
    inputs = {str(p.relative_to(ROOT)): sha(p) for p in sources}
    if args.stage == "clip":
        stills = destination / (label + "-stills.json")
        if not stills.is_file() or json.loads(stills.read_bytes())["inputs_sha256"] != inputs:
            parser.error("Review stills for this exact mesh, route and renderer first")
    sound = args.sound
    if sound:
        if args.stage != "clip":
            parser.error("--sound is only for a clip")
        wav, record = check_mix(directory, len(poses))
        for path in (wav, record, ROOT / "migration/Portable/Studies/CrossingStudy.cs", Path(__file__).resolve()):
            inputs[str(path.relative_to(ROOT))] = sha(path)

    ctx = moderngl.create_standalone_context(require=330, backend="egl")
    capture = render.Capture(ctx, mesh, SIZE, args.scale)
    if capture.wheel is not None and capture.wheel.get("seed") != seed:
        parser.error("The wheel and landing must describe the same seed")
    receipt = {
        "schema": 1, "tested_commit": revision, "baseline": trace["base"], "seed": seed,
        "captured_utc": datetime.now(timezone.utc).isoformat(), "stage": args.stage,
        "worktree_head": command("git", "rev-parse", "HEAD"),
        "tracked_or_untracked_changes": bool(command("git", "status", "--porcelain")),
        "label": "Offline EGL mesh study, " + ("C# SoundMix." if sound else "silent.") +
                 " No Unity player, Metal or gameplay timing evidence.",
        "route": "C# level-deck replay of merged legal input. Exported 1.6 m eye. No camera smoothing.",
        "camera": {"vertical_fov_rad": render.FOV, "near_m": render.NEAR, "far_m": render.FAR},
        "light": "Procedural sunrise with cloud shade", "wheel": capture.wheel or "static exported pose",
        "renderer": ctx.info["GL_RENDERER"], "opengl": ctx.info["GL_VERSION"],
        "host": f"{platform.system()} {platform.release()} {platform.machine()}",
        "software": {name: version(name) for name in ("moderngl", "glcontext", "numpy", "pillow")},
        "output_pixels": SIZE, "internal_pixels": capture.size, "tick_hz": render.RATE,
        "first_tick": poses[0]["tick"], "last_tick": poses[-1]["tick"], "clip_cuts": 0,
        "inputs_sha256": inputs, "outputs": [],
    }
    if args.stage == "clip":
        receipt["ffmpeg"] = command("ffmpeg", "-version").splitlines()[0]
        jobs = [(label + ("-uncut-mix.mp4" if sound else "-uncut-silent.mp4"), poses)]
    else:
        ticks = sorted(set(SHOTS) | set(range(551, len(poses), render.RATE * 5)) | {len(poses) - 1})
        jobs = [(f"{label}-t{tick:03d}.png", [poses[tick]]) for tick in ticks]
    if populated:
        receipt["village"] = {"residents": len(census["people"]), "ticks": census["ticks"],
                              "observed_events": census["counts"], "limits": census["limits"],
                              "animal_skins": census["animals"] if census.get("wild_sha256") else {},
                              "idle_ticks": len(poses) - 552}
    if survey.exists():
        receipt["survey"] = chart
        receipt["route"] = "Original 552 command observations on a newly mounted C# chart. Level deck, 1.6 m eye."

    # Publish only finished, verified captures to the private local gallery.
    with tempfile.TemporaryDirectory(dir=destination) as staging:
        temp = Path(staging)
        if sound:
            for path, suffix in ((wav, "-mix.wav"), (record, "-contacts.json")):
                shutil.copyfile(path, temp / (label + suffix))
            receipt["audio"] = {"pcm": label + "-mix.wav", "contacts": label + "-contacts.json",
                                "codec": "AAC stereo, 48 kHz, 256 kbit/s"}
        for name, samples in jobs:
            video = temp / ("video.mp4" if sound else name)
            elapsed = render.save(capture, samples, video)
            if sound:
                command("ffmpeg", "-nostdin", "-v", "error", "-i", str(video), "-i", str(wav),
                        "-map", "0:v", "-map", "1:a", "-c:v", "copy", "-c:a", "aac", "-b:a", "256k",
                        "-movflags", "+faststart", str(temp / name))
            artifact = inspect(temp / name, len(samples), sound)
            artifact.update(first_tick=samples[0]["tick"], last_tick=samples[-1]["tick"],
                            offline_capture_seconds=round(elapsed, 3))
            receipt["outputs"].append(artifact)
        if any(sha(ROOT / key) != digest for key, digest in inputs.items()):
            raise RuntimeError("Source or export changed while rendering")
        for name, _ in jobs:
            os.replace(temp / name, destination / name)
        if sound:
            for key in ("pcm", "contacts"):
                name = receipt["audio"][key]
                os.replace(temp / name, destination / name)
        metadata = label + "-" + ("mix" if sound else args.stage) + ".json"
        (temp / metadata).write_text(json.dumps(receipt, indent=2) + "\n")
        os.replace(temp / metadata, destination / metadata)
    ctx.release()
    print("Verified offline evidence", destination / metadata)


if __name__ == "__main__":
    main()

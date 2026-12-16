"""Capture the reviewed C# landing route in two explicit offline stages."""
import argparse
from datetime import datetime, timezone
import hashlib
from importlib.metadata import version
import json
import os
from pathlib import Path
import platform
import subprocess
import tempfile

import moderngl
from PIL import Image

import render


ROOT = render.ROOT.parents[1]
REVIEW = ROOT / ".local/review"
MESH = REVIEW / "harbor.mesh"
CAMERAS = REVIEW / "landing.json"
REFERENCE = ROOT / "migration/reference/landing-v1.json"
SHOTS = (0, 139, 300, 409, 551)
SIZE = (1280, 720)


def command(*args):
    return subprocess.check_output(args, cwd=ROOT, text=True).strip()


def sha(path):
    with path.open("rb") as source:
        return hashlib.file_digest(source, "sha256").hexdigest()


def inspect(path, frames):
    if path.suffix == ".png":
        with Image.open(path) as image:
            if image.size != SIZE or image.mode != "RGB":
                raise ValueError("Expected a 720p RGB study")
            image.verify()
    else:
        info = json.loads(command("ffprobe", "-v", "error", "-show_streams", "-of", "json", str(path)))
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
    args = parser.parse_args()
    revision = command("git", "rev-parse", "--verify", "--end-of-options", args.revision + "^{commit}")
    trace = json.loads(REFERENCE.read_bytes())
    poses = render.camera_path(CAMERAS)
    if (trace["seed"] != "7" or trace["hz"] != render.RATE or len(trace["steps"]) != 551 or
            [p["tick"] for p in poses] != list(range(552))):
        parser.error("Expected all 552 consecutive observations of the seed 7 landing")
    label = "offline-landing-seed-" + trace["seed"]
    destination = Path.home() / ".local/share/labyrinth/review/unity" / revision
    destination.mkdir(mode=0o700, parents=True, exist_ok=True)
    sources = [REFERENCE, MESH, CAMERAS, render.ROOT / "render.py", *sorted(render.ROOT.glob("*.glsl"))]
    wheel = MESH.with_suffix(".wheel.json")
    if wheel.exists():
        sources.append(wheel)
    inputs = {str(p.relative_to(ROOT)): sha(p) for p in sources}
    if args.stage == "clip":
        stills = destination / (label + "-stills.json")
        if not stills.is_file() or json.loads(stills.read_bytes())["inputs_sha256"] != inputs:
            parser.error("Review stills for this exact mesh, route and renderer first")

    ctx = moderngl.create_standalone_context(require=330, backend="egl")
    capture = render.Capture(ctx, MESH, SIZE, args.scale)
    if capture.wheel is not None and capture.wheel.get("seed") != trace["seed"]:
        parser.error("The wheel and landing must describe the same seed")
    receipt = {
        "schema": 1, "tested_commit": revision, "baseline": trace["base"], "seed": trace["seed"],
        "captured_utc": datetime.now(timezone.utc).isoformat(), "stage": args.stage,
        "worktree_head": command("git", "rev-parse", "HEAD"),
        "tracked_or_untracked_changes": bool(command("git", "status", "--porcelain")),
        "label": "Offline EGL mesh study, silent. No Unity player, Metal or gameplay timing evidence.",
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
        jobs = [(label + "-uncut-silent.mp4", poses)]
    else:
        jobs = [(f"{label}-t{tick:03d}.png", [poses[tick]]) for tick in SHOTS]

    # Publish only finished, verified captures to the private local gallery.
    with tempfile.TemporaryDirectory(dir=destination) as staging:
        temp = Path(staging)
        for name, samples in jobs:
            elapsed = render.save(capture, samples, temp / name)
            artifact = inspect(temp / name, len(samples))
            artifact.update(first_tick=samples[0]["tick"], last_tick=samples[-1]["tick"],
                            offline_capture_seconds=round(elapsed, 3))
            receipt["outputs"].append(artifact)
        if any(sha(ROOT / key) != digest for key, digest in inputs.items()):
            raise RuntimeError("Source or export changed while rendering")
        for name, _ in jobs:
            os.replace(temp / name, destination / name)
        metadata = label + "-" + args.stage + ".json"
        (temp / metadata).write_text(json.dumps(receipt, indent=2) + "\n")
        os.replace(temp / metadata, destination / metadata)
    ctx.release()
    print("Verified offline evidence", destination / metadata)


if __name__ == "__main__":
    main()

"""Review a recorded first voyage with actual public room poses on exact chart bytes."""
import argparse
from datetime import datetime, timezone
import json
from pathlib import Path
import platform
import tempfile
import wave

import moderngl
import numpy as np

import render
from landing import ROOT, SIZE, command, inspect, sha


class Fittings:
    """Eleven local rigid meshes with C# world transforms and visibility for each step."""

    def __init__(self, capture, folder, ticks):
        chunks = render.load_mesh(capture.ctx, folder / "fittings.mesh",
                                  capture.depth, capture.surface, capture.water)
        if len(chunks) != 11 or any(part.group != 0 for part in chunks):
            raise ValueError("Unexpected mechanism set")
        for index, part in enumerate(chunks):
            part.group = index + 4
        capture.chunks.extend(chunks)
        kind = np.dtype([("visible", "u1"), ("pose", "<f4", (3, 4))])
        path = folder / "fittings.bin"
        if path.stat().st_size != ticks * len(chunks) * kind.itemsize:
            raise ValueError("Expected complete fitting samples")
        poses = np.fromfile(path, kind).reshape(ticks, len(chunks))
        self.visible = poses["visible"]
        self.matrices = np.empty((ticks, len(chunks), 4, 4), dtype="f4")
        self.matrices[:, :, :3, :] = poses["pose"]
        self.matrices[:, :, 3, :] = (0, 0, 0, 1)
        if (self.visible.max() > 1 or not np.isfinite(self.matrices).all() or
                not np.allclose(np.linalg.det(self.matrices[:, :, :3, :3]), 1, atol=1e-5)):
            raise ValueError("Invalid rigid transform or visibility")

    def placements(self, tick):
        if tick < 1 or tick > len(self.matrices):
            raise ValueError("No corresponding step")
        return tuple(m if shown else None for m, shown in
                     zip(self.matrices[tick - 1], self.visible[tick - 1]))


def load(folder):
    ledger = json.loads((folder / "voyage.json").read_bytes())
    if ledger["schema"] != 1 or ledger["hz"] != render.RATE:
        raise ValueError("Unexpected voyage data")
    for kind, name in (("mesh", "district.mesh"), ("wheel", "district.wheel.json"),
                       ("fittings", "fittings.mesh"), ("motion", "fittings.bin"), ("route", "poses.json"),
                       ("audio", "voyage.wav"), ("contacts", "contacts.json")):
        if ledger[kind + "_sha256"] != sha(folder / name):
            raise ValueError(f"Source changed after recorded journey: {name}")
    poses = render.camera_path(folder / "poses.json")
    if [p["tick"] for p in poses] != list(range(1, ledger["ticks"] + 1)) or not poses[-1]["won"]:
        raise ValueError("Need all observations through banking")
    return ledger, poses


def clip(capture, folder, poses, ranges, output):
    frames = [pose for first, last in ranges for pose in poses[first - 1:last]]
    contacts = json.loads((folder / "contacts.json").read_bytes())
    with tempfile.TemporaryDirectory(dir=output.parent) as tmp:
        root = Path(tmp)
        with wave.open(str(folder / "voyage.wav"), "rb") as source, wave.open(str(root / "cut.wav"), "wb") as cut:
            per_tick = 48000 // render.RATE
            if (source.getnchannels(), source.getsampwidth(), source.getframerate(),
                    source.getnframes()) != (2, 2, 48000, len(poses) * per_tick):
                raise ValueError("Expected continuous 48 kHz stereo PCM16 for this voyage")
            cut.setparams(source.getparams())
            for first, last in ranges:
                source.setpos((first - 1) * per_tick)
                cut.writeframes(source.readframes((last - first + 1) * per_tick))
        render.save(capture, frames, root / "film.mp4")
        command("ffmpeg", "-nostdin", "-v", "error", "-i", str(root / "film.mp4"),
                "-i", str(root / "cut.wav"), "-map", "0:v", "-map", "1:a", "-c:v", "copy",
                "-c:a", "aac", "-b:a", "256k", "-movflags", "+faststart", str(root / output.name))
        result = inspect(root / output.name, len(frames), sound=True)
        command("ffmpeg", "-nostdin", "-v", "error", "-xerror", "-threads", "2",
                "-i", str(root / output.name), "-f", "null", "-")
        result["ranges_inclusive"] = ranges
        result["clip_cuts"] = len(ranges) - 1
        result["soundmix_full_leg"] = {k: v for k, v in contacts.items() if k != "events"}
        (root / output.name).replace(output)
    return result


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("inputs", type=Path)
    parser.add_argument("output", type=Path)
    parser.add_argument("--ticks", type=int, nargs="+", default=[])
    parser.add_argument("--range", type=int, nargs=2, action="append", default=[], metavar=("FIRST", "LAST"))
    parser.add_argument("--engine-revision", default="HEAD", help="revision supplying the C# district and gameplay")
    parser.add_argument("--revision", default="HEAD", help="revision of the observation and rendering tools")
    args = parser.parse_args()
    ledger, poses = load(args.inputs)
    if not args.ticks and not args.range:
        parser.error("Choose still observations or inclusive excerpt ranges")
    if (any(not 1 <= t <= len(poses) for t in args.ticks) or
            any(not 1 <= a <= b <= len(poses) for a, b in args.range) or
            any(a[1] >= b[0] for a, b in zip(args.range, args.range[1:]))):
        parser.error("Expected consecutive observations within each chronological excerpt")
    args.output.mkdir(parents=True, exist_ok=True)
    label = f"voyage-{ledger['seed']}"
    metadata = args.output / (label + ("-mix.json" if args.range else "-stills.json"))
    if metadata.exists():
        parser.error("Use a fresh directory to retain previous evidence")
    sources = [render.ROOT / name for name in ("render.py", "journey.py", "landing.py")]
    sources += sorted(render.ROOT.glob("*.glsl"))
    sources += sorted((render.ROOT.parent / "Portable/Studies").glob("Voyage*.cs"))
    digests = {str(p.relative_to(ROOT)): sha(p) for p in sources}
    def revision(name):
        return command("git", "rev-parse", "--verify", "--end-of-options", name + "^{commit}")
    record = {
        "schema": 1, "study_revision": revision(args.revision), "engine_revision": revision(args.engine_revision),
        "source_sha256": digests, "observations": ledger,
        "captured_utc": datetime.now(timezone.utc).isoformat(), "host": platform.platform(),
        "label": "Offline EGL and C# SoundMix. Portable survey contacts. No Unity or Metal performance evidence.",
        "camera": "Seat zero, fixed 1.6 m eye and 1.17 rad vertical field, unaltered 30 Hz observations.",
        "limits": "Study sunrise, body meshes omitted. Contacts, cargo, shutters and lid use the public room view.",
        "resolution": SIZE, "outputs": []
    }
    ctx = moderngl.create_standalone_context(require=330, backend="egl")
    record.update(renderer=ctx.info["GL_RENDERER"], opengl=ctx.info["GL_VERSION"])
    capture = render.Capture(ctx, args.inputs / "district.mesh", SIZE, 2)
    if capture.wheel["seed"] != ledger["seed"]:
        raise ValueError("Seed mismatch")
    capture.fittings = Fittings(capture, args.inputs, len(poses))
    for tick in args.ticks:
        output = args.output / f"{label}-t{tick}.png"
        render.save(capture, [poses[tick - 1]], output)
        record["outputs"].append(dict(inspect(output, 1), tick=tick))
    if args.range:
        record["outputs"].append(clip(capture, args.inputs, poses, args.range, args.output / (label + "-mix.mp4")))
    if ctx.error != "GL_NO_ERROR":
        raise RuntimeError("OpenGL failure")
    ctx.release()
    if any(sha(ROOT / p) != digest for p, digest in digests.items()) or load(args.inputs)[0] != ledger:
        raise RuntimeError("Input changed during capture")
    metadata.write_text(json.dumps(record, indent=2) + "\n")
    print("Verified offline voyage", metadata)


if __name__ == "__main__":
    main()

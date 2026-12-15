"""Offline translation of licensed scan data into Labyrinth's material space.

Use `python3 tools/content.py bake glazes`. This module never runs on launch.
Inputs are pinned by sources.json, with no network access on the bake path.
"""
import argparse
import hashlib
import json
import os
from pathlib import Path
from tempfile import TemporaryDirectory
import urllib.request

import numpy as np
from PIL import Image

HERE = Path(__file__).resolve().parent
CACHE = Path(os.environ.get("LAB_SCAN_CACHE", "~/.cache/labyrinth-art/sources/polyhaven")).expanduser()
SIDE = 384
# Fixed sampler order. Diffuse contrast, chroma, mineral relief and AO wash
# respond independently to the material. Grain size lives in the shader.
MIX = {
    "mossy_stone_wall": (1.25, 1.68, 1.32, 0.88),
    "mossy_sandstone": (1.27, 1.55, 1.25, 0.72),
    "mossy_rock": (1.18, 1.74, 1.16, 0.81),
    "cliff_side": (1.31, 1.28, 1.36, 0.90),
    "forest_floor": (1.07, 1.43, 1.18, 0.79),
    "stony_dirt_path": (1.16, 1.45, 1.30, 0.78),
    "grassy_cobblestone": (1.22, 1.56, 1.16, 0.91),
    "old_planks_02": (1.16, 1.06, 1.17, 0.78),
    "pine_bark": (1.05, 1.12, 1.02, 0.77),
    "damaged_plaster": (1.27, 1.14, 1.20, 0.84),
}


def validate(path, sha):
    if not path.is_file() or hashlib.sha256(path.read_bytes()).hexdigest() != sha:
        raise SystemExit(f"{path} absent or changed. Run the glazes fetch step and check the source receipt.")


def sources(name, receipt, fetch):
    root = CACHE / name
    if receipt["license"] != "CC0-1.0" or receipt["source"] != "https://polyhaven.com/a/" + name:
        raise SystemExit(f"{name} missing origin or verified CC0 grant")
    paths = []
    for suffix in ("diff", "arm", "nor_gl"):
        filename = f"{name}_{suffix}_2k.jpg"
        url, sha = receipt["files"][filename]
        if url != f"https://dl.polyhaven.org/file/ph-assets/Textures/jpg/2k/{name}/{filename}":
            raise SystemExit(f"Unexpected source for {name}/{filename}")
        path = root / filename
        if fetch and not path.exists():
            root.mkdir(parents=True, exist_ok=True)
            with TemporaryDirectory(dir=root) as tmp:
                staged = Path(tmp) / filename
                print(f"Restoring {name}/{filename}", flush=True)
                with urllib.request.urlopen(url, timeout=60) as response:
                    staged.write_bytes(response.read(32 * 1024 * 1024))
                validate(staged, sha)
                staged.replace(path)
        validate(path, sha)
        paths.append(path)
    return paths


def sample(path):
    # Reduce in tile space prior to stylization. Keep the area mean and the
    # signed components of the normal, never re-normalize a distant mip.
    with Image.open(path) as src:
        if src.size != (2048, 2048) or src.mode != "RGB":
            raise SystemExit(f"Expected 2K RGB input at {path}")
        return np.asarray(src.resize((SIDE, SIDE), Image.Resampling.LANCZOS), dtype=np.float32) / 255.


def mean(a):
    return a.mean(axis=(0, 1), dtype=np.float64).astype(np.float32)


def pigment(name, paths):
    diffuse, arm, normal = [sample(p) for p in paths]
    contrast, chroma, relief, stain = MIX[name]
    # Broad, edge-preserving strokes in a five-point cross. Fractures,
    # knots and moss stay legible without salt and pepper noise on motion.
    weighted = diffuse.copy()
    weights = np.ones_like(diffuse[:, :, :1])
    for axis in (0, 1):
        for sign in (-1, 1):
            other = np.roll(diffuse, sign, axis=axis)
            w = np.maximum(0, 1. - 30. * np.sum((other - diffuse)**2, axis=2, keepdims=True))**2
            weighted += other * w
            weights += w
    rgb = weighted / weights
    luma = np.sum(rgb * np.array([.25, .65, .1], np.float32), axis=2, keepdims=True)
    # Normalize the middle grey to the hand-painted vertex colour. Stain,
    # mineral hue and silhouette follow the source rather than procedural noise.
    hue = (rgb - luma) / (.10 + luma)
    value = (luma - mean(luma)) / (.13 + mean(luma))
    ambient = arm[:, :, :1]
    dye = (1. + contrast * 1.68 * value + chroma * (hue - mean(hue))) * (1. + stain * (ambient - 1.))
    dye = np.clip(dye / mean(dye), .09, 1.97)
    lift = np.clip((normal[:, :, :2] * 2. - 1.) * relief, -.99, .99)
    # A separate vector field preserves highlights under low moving sun.
    # Alpha on the colour page measures pigment absorption in wet hollows.
    dark = np.clip(.42 - value * .82 + (1. - ambient) * .89, 0, 1)
    color = np.concatenate([dye * .5, dark], axis=2)
    detail = np.concatenate([lift * .5 + .5, arm[:, :, 1:2], ambient], axis=2)
    spread = float(color[:, :, :3].std())
    if not .035 < spread < .43 or not np.isfinite(detail).all():
        raise SystemExit(f"{name} contrast {spread:.3f} or normals outside the paint envelope")
    print(f"{name} contrast {spread:.3f} relief {float(lift.std()):.3f}")
    return color, detail


def mips(layer):
    # Box integrate over the full page at every level with a single rounding.
    data = np.floor(layer * 255. + .5).astype(np.uint8)
    yield data.tobytes()
    side = SIDE // 2
    while side:
        block = SIDE // side
        sums = data.reshape(side, block, side, block, 4).sum(axis=(1, 3), dtype=np.uint32)
        yield ((sums + block**2 // 2) // block**2).astype(np.uint8).tobytes()
        side //= 2


def main():
    cli = argparse.ArgumentParser(description=__doc__)
    cli.add_argument("--fetch", action="store_true", help="restore missing source inputs only")
    cli.add_argument("output", nargs="?", type=Path)
    args = cli.parse_args()
    if not args.output and not args.fetch:
        cli.error("supply a destination or --fetch")
    receipts = json.loads((HERE / "sources.json").read_text())
    paths = {n: sources(n, receipts[n], args.fetch) for n in MIX}
    if args.output:
        with args.output.open("wb") as out:
            for name in MIX:
                for layer in pigment(name, paths[name]):
                    out.writelines(mips(layer))


if __name__ == "__main__":
    main()

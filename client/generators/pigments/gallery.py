"""Bake one local bank and make a CPU eye-level study. Python standard library only."""
import argparse
import json
import os
from pathlib import Path
import struct
import subprocess
import zlib

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[2]
DEFAULT_SEED = json.loads((HERE / "recipe.json").read_text())["args"][0]
VIEWS = {
    "sun": "Sun",
    "shade": "Shade",
    "lantern": "Lantern",
    "cut": "Ancient stone",
    "dry": "Dry",
    "cloud": "Cloud brush",
    "spans": "12 m spans",
}
TILES = [
    "Folded bedrock", "Lime render", "Coursed masonry", "Long timber",
    "Sawn end", "Yard soil", "Woven twill", "Upright timber",
]


def png(path, width, height):
    """Encode the raw RGB8 proof with no image editing or grade."""
    pixels = path.read_bytes()
    line = width * 3
    assert len(pixels) == line * height
    # PNG Sub filter. Encode same-channel differences along each scanline.
    data = bytearray()
    for i in range(0, len(pixels), line):
        row = pixels[i:i + line]
        data.extend(b"\1" + row[:3])
        data.extend((v - prior) & 255 for v, prior in zip(row[3:], row))

    def chunk(tag, raw):
        return struct.pack(">I", len(raw)) + tag + raw + struct.pack(">I", zlib.crc32(tag + raw))

    ihdr = struct.pack(">2I5B", width, height, 8, 2, 0, 0, 0)
    path.with_suffix(".png").write_bytes(
        b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", ihdr) + chunk(b"IDAT", zlib.compress(data))
        + chunk(b"IEND", b""))
    path.unlink()


def page(folder, seed):
    buttons, views, swatches = [], [], []
    for name, label in VIEWS.items():
        selected = name == "sun"
        buttons.append(f'<button type="button" data-view="{name}" '
                       f'aria-pressed="{str(selected).lower()}">{label}</button>')
        alt = label if name in ("spans", "cut") else f"{label} · same yard at eye height"
        views.append(f'<img id="{name}" alt="{alt}" '
                     f'src="{folder / (name + ".png")}" {"" if selected else "hidden"}>')
    for i, label in enumerate(TILES, start=1):
        swatches.append(f'<figure><img src="{folder / f"tile-{i}.png"}" alt="{label}">'
                        f'<figcaption>{i} · {label}</figcaption></figure>')
    return f"""<!doctype html>
<html lang="en">
<head>
<meta charset="utf-8">
<meta name="viewport" content="width=device-width, initial-scale=1">
<title>Island yard · material study {seed}</title>
<style>
body{{margin:0 auto;max-width:1152px;font:14px/1.42 var(--font-sans,system-ui)}}
nav{{display:flex;flex-wrap:wrap;gap:5px;margin-bottom:10px}}
button{{cursor:pointer;background:var(--secondary,#e6ece8);color:var(--secondary-foreground,#224238);
 border:1px solid var(--border,#a7bdb0);border-radius:var(--radius,6px);padding:6px 10px;font:inherit}}
button[aria-pressed=true]{{background:var(--primary,#264744);color:var(--primary-foreground,white)}}
img{{display:block;width:100%;border-radius:var(--radius,6px)}}
img[hidden]{{display:none}}
p,figcaption{{color:var(--foreground,inherit);margin:8px 0}}
section{{display:grid;gap:8px;grid-template-columns:repeat(4,minmax(0,1fr))}}
figure{{margin:0}}figcaption{{font-size:13px}}
@media(max-width:520px){{
 nav{{display:grid;grid-template-columns:repeat(3,minmax(0,1fr))}}
 button{{padding:6px 2px}}section{{grid-template-columns:repeat(2,minmax(0,1fr))}}
}}
</style>
</head>
<body>
<nav aria-label="Illumination and controls">{"".join(buttons)}</nav>
<main>{"".join(views)}</main>
<p>CPU study · seed {seed} · 1.60 m eye · 1.17 rad vertical field · 1152 × 648.
Compare Sun and Dry for damp alone, then Dry and Cloud brush for the change of material.
Lighting is approximate. Ancient stone uses the same bedrock on pale caps
and sheltered cuts. The 12 m strips show bedrock, render, masonry,
timber, soil and upright timber from top to bottom.</p>
<section>{"".join(swatches)}</section>
<p>Long and upright timber share one cut. Square swatches show stored texels
before world projection and live dampness.</p>
<script>
for (const b of document.querySelectorAll('button')) b.onclick = () => {{
  for (const other of document.querySelectorAll('button')) other.setAttribute('aria-pressed', other === b);
  for (const view of document.querySelectorAll('main img')) view.hidden = view.id !== b.dataset.view;
}};
</script>
</body>
</html>"""


def gallery(seed):
    folder = ROOT / ".local" / "pigments" / str(seed)
    folder.mkdir(parents=True, exist_ok=True)
    env = dict(os.environ, CARGO_BUILD_JOBS="1", PIGMENT_STUDY=str(folder))

    def run(*args):
        subprocess.run(args, check=True, cwd=ROOT, env=env)

    if seed == DEFAULT_SEED:
        run("python3", "tools/content.py", "bake", "pigments", "--out", folder)
        run("python3", "tools/content.py", "check", "pigments", "--out", folder)
    else:
        run("cargo", "run", "--locked", "-p", "lab-paint", "--example", "pigments",
            "--", folder / "pigments.pack", str(seed))
    run("cargo", "test", "--locked", "-p", "lab-paint", "--example", "pigments",
        "--", "--ignored", "--exact", "compiler::proof::gallery")
    for name in VIEWS:
        png(folder / f"{name}.rgb", 1152, 648)
    for i in range(1, len(TILES) + 1):
        png(folder / f"tile-{i}.rgb", 320, 320)
    target = folder / "index.html"
    target.write_text(page(folder, seed), encoding="utf-8")
    print(target)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("seed", nargs="?", default=DEFAULT_SEED, type=int)
    gallery(parser.parse_args().seed)

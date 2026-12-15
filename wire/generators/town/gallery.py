"""Turn --study observations into local, self-contained SVG comparisons."""
import base64
import csv
import struct
import sys
import zlib
from pathlib import Path

WIDTH, HEIGHT = 225, 193
COLOUR = {
    "Mill": "#b85432", "Inn": "#fa9d38", "Fish": "#56a6ba",
    "Market": "#be7695", "Garden": "#84a943", "Grain": "#daab59",
    "Vacant": "#746d67",
}


def rows(path):
    with path.open(encoding="utf-8") as source:
        return list(csv.DictReader(source, delimiter="\t"))


def bitmap(pixels):
    def chunk(tag, body):
        return struct.pack(">I", len(body)) + tag + body + struct.pack(">I", zlib.crc32(tag + body))

    header = struct.pack(">2I5B", WIDTH, HEIGHT, 8, 2, 0, 0, 0)
    data = b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", header)
    data += chunk(b"IDAT", zlib.compress(pixels)) + chunk(b"IEND", b"")
    return base64.b64encode(data).decode("ascii")


def relief(grid, stage):
    heights = [s[stage * 2 + 1 if stage else 0] for s in grid]
    image = bytearray()
    for row in reversed(range(HEIGHT)):
        image.append(0)
        for col in range(WIDTH):
            i = row * WIDTH + col
            h, water, cover = heights[i], grid[i][1], grid[i][2] / 255
            dx = heights[i + (col < WIDTH - 1)] - heights[i - (col > 0)]
            dz = heights[i + WIDTH * (row < HEIGHT - 1)] - heights[i - WIDTH * (row > 0)]
            light = 64 * (dx - dz) - 10 * (h % 1 < .10)
            shore = max(0, 1 - (h - water) / 1.5)
            if water > h:
                depth = min(1, (water - h) / 2)
                rgb = [63 - 22 * depth, 150 - 42 * depth, 153 - 28 * depth]
            else:
                rgb = [173 - cover * 98 + shore * 61,
                       175 - cover * 60 + shore * 37,
                       117 - cover * 32 + shore * 14]
                wear = grid[i][stage * 2 + 2] / 255 if stage else 0
                rgb = [light + c * (1 - wear) + t * wear for c, t in zip(rgb, (255, 226, 158))]
            image.extend(max(0, min(255, round(c))) for c in rgb)
    return bitmap(image)


def buildings(records, stage, ox, oz):
    out = []
    for b in records:
        if b["stage"] != stage:
            continue
        x, z = float(b["x"]) - ox + 56, oz - float(b["z"]) + 48
        w, d = float(b["rx"]), float(b["rz"])
        use = b["use"]
        if b["vacant_for"] and int(b["vacant_for"]) > 0:
            use = "Vacant"
        colour = COLOUR.get(use, "#ead1a3")
        if use in ("Field", "Fallow"):
            colour = "url(#crop)" if use == "Field" else "#837447"
        if b["door_x"]:
            out.append(f'<rect x="{x-w+.5}" y="{z-d+.72}" width="{2*w}" height="{2*d}" fill="#233938" opacity=".5"/>')
        out.append(f'<rect x="{x-w}" y="{z-d}" width="{2*w}" height="{2*d}" fill="{colour}" stroke="#233938" stroke-width=".24"/>')
        if b["door_x"]:
            u, v = float(b["door_x"]) - ox + 56, oz - float(b["door_z"]) + 48
            out.append(f'<path d="M{x} {z}L{u} {v}" stroke="#fff0bb" stroke-width=".35"/>')
            if use == "Vacant":
                out.append(f'<path d="M{x-w} {z-d}l{2*w} {2*d}M{x-w} {z+d}l{2*w} {-2*d}" stroke="#fcf0d6" stroke-width=".28"/>')
    return "".join(out)


def text(x, y, label, size=16, colour="#304f50", bold=False):
    weight = "bold" if bold else "normal"
    return f'<text x="{x}" y="{y}" font-size="{size}" fill="{colour}" font-weight="{weight}">{label}</text>'


def sheet(root, pair, census):
    seed, key = pair["island"], pair["history"]
    here = root / f"{seed}-{key}"
    ox, oz = float(pair["origin_x"]), float(pair["origin_z"])
    plots = rows(here / "plots.tsv")
    grid = list(struct.iter_unpack("<ffBfBfBfB", (here / "relief.bin").read_bytes()))
    assert len(grid) == WIDTH * HEIGHT
    cohort = [g for g in census if g["island"] == seed and g["history"] == key]
    normal = [g for g in cohort if g["price"] == "100"]
    changed = [g for g in cohort if g["price"] != "100"]
    price = int(changed[0]["price"])
    doc = ['<svg xmlns="http://www.w3.org/2000/svg" xmlns:xlink="http://www.w3.org/1999/xlink" width="1232" height="1354" font-family="DejaVu Sans, sans-serif">',
           '<rect width="100%" height="100%" fill="#f5f1e7"/>',
           '<defs><clipPath id="frame"><rect width="112" height="96"/></clipPath>',
           '<pattern id="crop" width="1" height="1" patternUnits="userSpaceOnUse"><rect width="1" height="1" fill="#d1c877"/><rect width=".4" height="1" fill="#627635"/></pattern></defs>',
           text(40, 44, f"Island {seed}   /   A fishing port over eight generations", 27, "#173b40", True),
           text(40, 75, f"History {key}    ·    112 × 96 m    ·    inland (+z) up    ·    shaded relief and compiled foot traffic", 16)]
    for i, (stage, title, stats) in enumerate([
        ("natural", "Before settlement", None), ("first", "First census", normal[0]),
        ("mature", "Eighth census", normal[-1]),
        ("changed", f"Eighth census, export price {100-price}% lower", changed[-1]),
    ]):
        x, y = 40 + i % 2 * 592, 121 + (i // 2) * 558
        doc.append(text(x, y, title, 21, "#173b40", True))
        label = "Natural ground, plant cover and water"
        if stats:
            lots = sum(bool(b["door_x"]) for b in plots if b["stage"] == stage)
            label = (f'{stats["population"]} residents   ·   {lots} buildings   ·   {stats["vacant"]} vacant'
                     f'   ·   {stats["exports"]} sacks exported')
        doc += [text(x, y + 25, label, 15),
                f'<g transform="translate({x} {y+36}) scale(5)" clip-path="url(#frame)">',
                f'<image x="-.25" y="-.25" width="112.5" height="96.5" xlink:href="data:image/png;base64,{relief(grid, i)}"/>',
                buildings(plots, stage, ox, oz), '</g>']
    x = 40
    for name, colour in COLOUR.items():
        doc += [f'<rect x="{x}" y="1219" width="16" height="16" fill="{colour}" stroke="#233938"/>',
                text(x+25, 1233, name)]
        x += 117
    doc += ['<path d="M1060 1224v6h100v-6" stroke="#173b40" stroke-width="2" fill="none"/>',
            text(1076, 1221, "20 m", 14),
            text(40, 1274, f'Same land and weather   ·   {pair["same_sites"]} addresses retained   ·   {pair["lost_sites"]} lost   ·   {pair["new_sites"]} new   ·   {pair["changed_lane_m2"]} m² of lane changed', 17, "#173b40", True),
            text(40, 1314, "Striped plots are cultivated. Crossed roofs are empty. Bright ground saw the most journeys. Compiler study only.", 15),
            "</svg>"]
    path = here / "growth.svg"
    path.write_text("".join(doc), encoding="utf-8")
    return path.relative_to(root)


def main(root):
    census = rows(root / "census.tsv")
    html = ['<!doctype html><meta charset="utf-8"><title>Settlement records</title>',
            '<style>body{background:#193c40;margin:0 auto;max-width:1232px}img{display:block;width:100%;margin-bottom:2em}</style>']
    for pair in rows(root / "comparison.tsv"):
        path = sheet(root, pair, census)
        html.append(f'<img loading="lazy" src="{path}" alt="Settlement on island {pair["island"]}">')
    (root / "index.html").write_text("\n".join(html), encoding="utf-8")


if __name__ == "__main__":
    main(Path(sys.argv[1]))

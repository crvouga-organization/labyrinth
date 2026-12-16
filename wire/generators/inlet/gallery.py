"""Render the workshop's survey without a browser, third-party modules or a server."""
import argparse
import base64
import csv
import json
import math
from pathlib import Path
import struct
import zlib

W, H = 193, 102
CELL = struct.Struct("<fhhhBBBB")
HEADER = struct.Struct("<Q18f")
PAGE = HEADER.size + W * H * CELL.size
POINTS = ["origin", "landing", "beacon", "wheel", "bridge", "across", "well", "market", "exit"]
SEA = -6.18


def colour(a, b, t):
    t = min(1, max(0, t))
    return tuple(x + (y - x) * t for x, y in zip(a, b))


def png(rows):
    def word(n):
        return struct.pack(">I", n)

    def chunk(tag, data):
        return word(len(data)) + tag + data + word(zlib.crc32(tag + data))

    data = b"".join(b"\0" + row for row in rows)
    raw = (b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", word(W) + word(H) + bytes([8, 2, 0, 0, 0]))
           + chunk(b"IDAT", zlib.compress(data)) + chunk(b"IEND", b""))
    return "data:image/png;base64," + base64.b64encode(raw).decode("ascii")


def maps(page):
    # Each pixel is one measured vertex. North is up. Colour encodes ground
    # and rooted cover, or relative flood risk and fertility in the other views.
    cells = list(CELL.iter_unpack(page[HEADER.size:]))
    rasters = [[], [], []]
    for z in reversed(range(H)):
        rows = [bytearray(), bytearray(), bytearray()]
        for x in range(W):
            i = z * W + x
            y, stage, _, _, _, fertility, flood, cover = cells[i]
            h = y - SEA
            west, east = max(i - 1, z * W), min(i + 1, (z + 1) * W - 1)
            south, north = max(i - W, x), min(i + W, (H - 1) * W + x)
            dx = (cells[east][0] - cells[west][0]) / 4
            dz = (cells[north][0] - cells[south][0]) / 4
            shade = 0.48 + 0.55 * (1 + dx - dz) / math.sqrt(1 + dx*dx + dz*dz)
            if h < 0:
                tint = colour((83, 179, 177), (24, 55, 81), -h / 4.6)
                layers = [tint] * 3
            elif stage * 0.001 > y:
                layers = [(81, 205, 229)] * 3
            else:
                land = colour((184, 160, 111), (50, 104, 81), cover / 255)
                land = colour(land, (186, 171, 151), (h - 6) / 8)
                land = colour((235, 207, 143), land, h / 1.35)
                drain = colour((203, 200, 176), (188, 53, 27), flood / 255)
                soil = colour((201, 171, 129), (20, 115, 67), fertility / 192)
                layers = [tuple(c * shade for c in tint) for tint in [land, drain, soil]]
            for row, rgb in zip(rows, layers):
                row.extend(int(max(0, min(255, c))) for c in rgb)
        for image, row in zip(rasters, rows):
            image.append(row)
    return [png(r) for r in rasters]


def read(root):
    with (root / "survey.tsv").open() as table, (root / "survey.raw").open("rb") as bank:
        for metrics in csv.DictReader(table, delimiter="\t"):
            page = bank.read(PAGE)
            seed, *xy = HEADER.unpack_from(page)
            if len(page) != PAGE or str(seed) != metrics["seed"]:
                raise ValueError(f"incomplete survey at {metrics['seed']}")
            points = dict(zip(POINTS, zip(xy[::2], xy[1::2])))
            yield dict(metrics, points=points, maps=maps(page))
        if bank.read(1):
            raise ValueError("trailing pages in survey")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("study", type=Path)
    args = parser.parse_args()
    pages = list(read(args.study))
    template = Path(__file__).with_suffix(".html").read_text()
    ordered = sorted(pages, key=lambda p: float(p["score"] or "-inf"))
    weakest = ordered[0]
    ordinary = ordered[(len(pages) - 1) // 2]
    for name, group in [("index", pages), ("sample", [*pages[:2], ordinary, weakest])]:
        unique = {p["seed"]: p for p in group}
        content = template.replace("$DATA", json.dumps(list(unique.values()), separators=(",", ":")))
        content = content.replace("$WEAK", weakest["seed"]).replace("$MEDIAN", ordinary["seed"])
        (args.study / (name + ".html")).write_text(content)
    print(f"{len(pages)} surveys, median seed {ordinary['seed']}, weakest seed {weakest['seed']}")


if __name__ == "__main__":
    main()

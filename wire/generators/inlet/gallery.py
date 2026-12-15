"""Read the independent geography and decisions from an explicit --study."""
import base64
import csv
import math
import struct
import sys
import zlib
from pathlib import Path

WIDTH = 577
CELLS = WIDTH * WIDTH
INDEX = 96 + CELLS * 5
WATER = INDEX + ((CELLS + 31) // 32) * 6
# Heights are metres above mean sea level, held constant in every panel.
RELIEF = [
    (-4.5, (22, 52, 69)), (-2., (37, 94, 112)), (0., (80, 156, 161)),
    (0.01, (219, 199, 140)), (1.9, (188, 176, 121)), (5., (138, 160, 102)),
    (13., (91, 135, 88)), (22., (119, 137, 98)), (32., (177, 164, 123)),
    (48., (213, 206, 183)),
]


def rows(root, name):
    with (root / name).open(encoding="utf-8") as stream:
        yield from csv.DictReader(stream, delimiter="\t")


def chunk(name, data):
    return struct.pack(">I", len(data)) + name + data + struct.pack(">I", zlib.crc32(name + data))


def read_survey(root, seed):
    data = (root / f"{seed}.survey").read_bytes()
    assert struct.unpack_from("<Q", data)[0] == int(seed)
    assert len(data) == WATER + 32_768*6, "incompatible island survey"
    return data


def stations(data):
    """Decode the same sparse channel table as the runtime reader."""
    for block in range((CELLS + 31) // 32):
        mask, rank = struct.unpack_from("<IH", data, INDEX + block * 6)
        while mask:
            bit = mask & -mask
            i = block * 32 + bit.bit_length() - 1
            yield i, struct.unpack_from("<Hhh", data, WATER + rank * 6)
            rank += 1
            mask ^= bit

def terrain(root, seed):
    data = read_survey(root, seed)
    stages = {i: level for i, (level, _, _) in stations(data)}
    heights = [struct.unpack_from("<H", data, 96 + i * 5)[0] for i in range(CELLS)]
    pixels = bytearray()
    for row in range(WIDTH - 1, -1, -1):
        pixels.append(0)
        for col in range(WIDTH):
            i = row * WIDTH + col
            h = (heights[i] - 2250) * 0.002
            if h <= -4.5:
                pixels.extend(RELIEF[0][1])
                continue
            if h > 0 and heights[i] < stages.get(i, 0):
                pixels.extend((74, 171, 202))
                continue
            for (a, c), (b, d) in zip(RELIEF, RELIEF[1:]):
                if h <= b:
                    break
            t = min(1, (h - a) / (b - a))
            x = (heights[i+int(col+1<WIDTH)] - heights[i-int(col>0)]) / 2000
            z = (heights[i+WIDTH*int(row+1<WIDTH)] - heights[i-WIDTH*int(row>0)]) / 2000
            light = (0.75 + 0.52 * x - 0.41 * z) / math.sqrt(1 + x*x + z*z)
            shade = max(0.45, min(1.4, 0.31 + 0.92 * light))
            if h <= 0:
                shade = 0.7 + shade * 0.3
            cover = (data[96 + i * 5 + 4] >> 2) / 63 if h > 0 else 0.
            pixels.extend(max(0, min(255, int((u + t * (v - u)) * shade - k * cover)))
                          for u, v, k in zip(c, d, (40, 19, 7)))
    png = b"\x89PNG\r\n\x1a\n"
    png += chunk(b"IHDR", struct.pack(">IIBBBBB", WIDTH, WIDTH, 8, 2, 0, 0, 0))
    png += chunk(b"IDAT", zlib.compress(pixels)) + chunk(b"IEND", b"")
    return "data:image/png;base64," + base64.b64encode(png).decode()


def pixel(x, z):
    return WIDTH/2 + x / 2, WIDTH/2 - z / 2


def overlay(site):
    if site.get("status") != "ok":
        return '<text x="14" y="425" class="fail">No feasible site</text>'

    def at(key):
        return pixel(*map(float, site[key].split(",")))

    def mark(key, colour, radius):
        x, y = at(key)
        return f'<circle cx="{x}" cy="{y}" r="{radius}" fill="{colour}" stroke="#162d39"/>'

    # The survey boundary is a limit of the fine solver, never a filled lot.
    x, y = at("origin")
    a, b = at("landing")
    dx, dy = at("datum")
    angle = float(site["bearing"])
    return (
        f'<g fill="none" stroke="#ffe6ad" stroke-width="1.2" transform="translate({x} {y}) rotate({angle})">'
        '<rect x="-28" y="-24" width="56" height="48" stroke-dasharray="3,2"/></g>'
        f'<g fill="none" stroke="#c8eecf" stroke-width="1.3" transform="translate({dx} {dy}) rotate({angle})">'
        '<rect x="-14" y="-28" width="28" height="47" stroke-dasharray="2,2"/></g>'
        f'<g transform="translate({a} {b}) rotate({angle})">'
        '<path d="M0 0V7.25" stroke="#ffe6ad" stroke-width="2.2"/>'
        '<path d="M0 8V24" stroke="#e8f6f4" stroke-width="1.5" stroke-dasharray="2,1.5"/></g>'
        + mark("beacon", "#ffefe3", 3.5) + mark("landing", "#ffb142", 3.8)
        + mark("wheel", "#ed7563", 3.4) + mark("bridge", "#6fe1eb", 2.6)
        + mark("exit", "#f9dd97", 2.6) + mark("market", "#eed0ef", 2.6)
        + mark("well", "#81a1fa", 2.6)
    )


def panel(root, seed, survey, sites, prospects):
    image = terrain(root, seed)
    sea = f'<rect width="{WIDTH}" height="{WIDTH}" fill="#163445" rx="7"/>'
    ruler = (f'<path d="M17 {WIDTH-26}v5h50v-5" stroke="#c8e2df" fill="none"/>'
             f'<text x="17" y="{WIDTH-32}">100 m</text>'
             f'<path d="M{WIDTH-26} 30v20m-4-15 4-6 4 6" stroke="#c8e2df" fill="none"/>'
             f'<text x="{WIDTH-31}" y="21">N</text>')
    land = f'<image width="{WIDTH}" height="{WIDTH}" href="{image}"/>'
    natural = (f'<svg viewBox="0 0 {WIDTH} {WIDTH}" aria-label="Unbuilt island {seed}">'
               f'{sea}{land}{ruler}</svg>')
    dots = "".join(f'<circle cx="{x:.1f}" cy="{y:.1f}" r="2"><title>'
                   f'Rank {port["rank"]} · River {port["catchment"]} · '
                   f'{float(port["depth_m"]):.1f} m depth · {float(port["fetch_m"]):.0f} m fetch'
                   '</title></circle>' for x, y, port in prospects)
    layers = f'<g class="offers" fill="#ffe986" stroke="#543e27" stroke-width=".85" opacity=".82">{dots}</g>'
    captions = ""
    for key in ("normal", "closed", "low_flow"):
        site = sites[seed].get(key, {})
        layers += f'<g data-mode="{key}">{overlay(site)}</g>'
        note = "No feasible site"
        if site.get("status") == "ok":
            note = (f'Rank {site["rank"]}/{site["prospects"]} · {float(site["depth_m"]):.1f} m depth · '
                    f'{float(site["fetch_m"]):.0f} m fetch · {float(site["power_kw"]):.1f} kW · '
                    f'{int(site["bays"]):,} linked bays · {float(site["gap_m"]):.0f} m gap')
            if key != "normal":
                original = sites[seed]["normal"]
                def moved(key):
                    def point(item):
                        return tuple(map(float, item[key].split(",")))
                    return math.dist(point(original), point(site))
                note += (f' · Landing moved {moved("landing"):.0f} m, '
                         f'mill {moved("wheel"):.0f} m and market {moved("market"):.0f} m')
        captions += f'<span data-mode="{key}">{note}</span>'
    selected = (f'<svg viewBox="0 0 {WIDTH} {WIDTH}" aria-label="Coastal survey on island {seed}">'
                f'{sea}{land}{layers}{ruler}</svg>')
    # The best offer in each candidate watershed, retaining the original
    # whole-coast rank. Repeated headings at one quay are not extra ports.
    best = {}
    for _, _, port in prospects:
        best.setdefault(port["catchment"], port)
    table = "".join(f'<tr><td>{p["rank"]}</td><td>{p["catchment"]}</td>'
                    f'<td>{float(p["east_m"]):.0f}, {float(p["north_m"]):.0f}</td>'
                    f'<td>{float(p["bearing"]):.0f}°</td><td>{float(p["depth_m"]):.1f}</td>'
                    f'<td>{float(p["fetch_m"]):.0f}</td><td>{float(p["dry_fraction"]):.0%}</td></tr>'
                    for p in best.values())
    details = ('<details><summary>Best initial offer in each watershed</summary>'
               '<div><table><thead><tr><th>Rank</th><th>River</th><th>E, N (m)</th>'
               '<th>Heading</th><th>Depth (m)</th><th>Fetch (m)</th><th>Dry land</th></tr>'
               f'</thead><tbody>{table}</tbody></table></div></details>')
    area = int(survey["area_m2"]) / 10000
    return (f'<article><header><b>Island {seed}</b> <small>{area:.1f} ha · '
            f'{survey["streams"]} streams · {survey["watersheds"]} candidate watersheds</small></header>'
            f'<div class="pair">{natural}{selected}</div><footer>{captions}</footer>{details}</article>')


def main():
    root = Path(sys.argv[1])
    surveys = {row["seed"]: row for row in rows(root, "survey.tsv")}
    sites = {seed: {} for seed in surveys}
    for site in rows(root, "sites.tsv"):
        sites[site["seed"]][site["cause"]] = site
    landings = {s: {} for s in sites}
    for port in rows(root, "coast.tsv"):
        q = pixel(float(port["east_m"]), float(port["north_m"]))
        key = (round(q[0]/4), round(q[1]/4), port["catchment"])
        landings[port["seed"]].setdefault(key, (*q, port))
    order = sys.argv[2:] or list(surveys)
    cards = "".join(panel(root, s, surveys[s], sites, landings[s].values()) for s in order)
    template = Path(__file__).with_name("gallery.html").read_text()
    (root / "index.html").write_text(template.replace("<!-- panels -->", cards), encoding="utf-8")


if __name__ == "__main__":
    main()

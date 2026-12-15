"""Render the natural geographic frame and the land budget. Run manually."""
import argparse
import json
import math
from pathlib import Path
import struct
import zlib

# Cells are metres in the geographic frame. Each panel uses the same scale.
PALETTE = [(0, 0, 0), (226, 177, 88), (217, 126, 70), (180, 79, 62),
           (146, 62, 75), (93, 59, 86)]
SEA = (30, 67, 80)
WIDTH, HEIGHT, STRIDE = 59, 37, 8
ROW = 48 + 2 * WIDTH * HEIGHT


def png(path, lines):
    def chunk(key, data):
        return (struct.pack(">I", len(data)) + key + data
                + struct.pack(">I", zlib.crc32(key + data)))
    body = b"".join(b"\0" + x for x in lines)
    header = struct.pack(">IIBBBBB", len(lines[0]) // 3, len(lines), 8, 2, 0, 0, 0)
    path.write_bytes(b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", header)
                     + chunk(b"IDAT", zlib.compress(body)) + chunk(b"IEND", b""))


def bank(path, magic, stride):
    data = path.read_bytes()
    if data[:8] != magic or len(data) < 40 or (len(data) - 40) % stride:
        raise ValueError(f"invalid {path}")
    result = {}
    for pos in range(8, len(data) - 32, stride):
        key, = struct.unpack_from("<Q", data, pos)
        if key in result:
            raise ValueError(f"duplicate world {key}")
        result[key] = memoryview(data)[pos:pos + stride]
    return result


def render(land, reserve, output, key, side, scale):
    # Read the geographic origin and basis embedded in the very same survey
    # used to select the harbor. Leaving it in the boat frame would rotate
    # every harbor toward the viewer and obscure the difference in bearings.
    tx, tz, lx, lz = struct.unpack_from("<4f", land, 8)
    ox, oz, nx, nz = struct.unpack_from("<4f", land, 80)
    gx, gz, _, px, pz = struct.unpack_from("<5f", reserve, 8)
    tags = reserve[48:48 + WIDTH * HEIGHT]
    cells = side * side
    index = 96 + 5 * cells
    channels = index + ((cells + 31) // 32) * 6
    mid = side // 2
    relief = [h[0] - 2250 for h in struct.iter_unpack("<H3x", land[96:index])]
    rivers = set()
    for i in range((cells + 31) // 32):
        bits, rank = struct.unpack_from("<IH", land, index + i * 6)
        while bits:
            bit = bits & -bits
            j = i * 32 + bit.bit_length() - 1
            stage, = struct.unpack_from("<H", land, channels + rank * 6)
            if stage != 65535 and stage - 2250 > relief[j] > 0:
                rivers.add(j)
            bits ^= bit
            rank += 1
    all_land = set()
    natural, allocation = [], []
    # Keep all dry pixels. Failing here makes an accidental crop conspicuous.
    half = scale // 2
    for j, h in enumerate(relief):
        if h <= 0:
            continue
        x, z = 2 * (j % side - mid), 2 * (j // side - mid)
        u, v = ox + nz * x - nx * z, oz + nx * x + nz * z
        if max(abs(u), abs(v)) >= scale - 2:
            raise ValueError(f"world {key} exceeds panel. Increase --extent for the entire batch.")
    for b in range(half, -half - 1, -1):
        plain = bytearray()
        budget = bytearray()
        for a in range(-half, half + 1):
            dx, dz = 2 * a - ox, 2 * b - oz
            x, z = nz * dx + nx * dz, nz * dz - nx * dx
            ix, iz = mid + round(x / 2), mid + round(z / 2)
            j = iz * side + ix
            h = relief[j] if 0 < ix < side - 1 and 0 < iz < side - 1 else -2250
            if h <= 0:
                tide = max(0, 30 + h // 75)
                color = (SEA[0] + tide, SEA[1] + 2 * tide, SEA[2] + tide)
                plain.extend(color)
                budget.extend(color)
                continue
            all_land.add((b + half) * (scale + 1) + a + half)
            shade = min(1.25, max(0.63, 1.0 + (relief[j+side] - relief[j-side]
                                                + relief[j-1] - relief[j+1]) / 4800))
            if j in rivers:
                tint = (95, 162, 185)
            elif h < 420:
                tint = (210, 194, 139)
            else:
                mix = min(1., h / 22000)
                tint = (107 + 86 * mix, 139 + 47 * mix, 102 + 51 * mix)
            color = [min(255, round(shade * v)) for v in tint]
            plain.extend(color)
            column, row = int((x + 236) // STRIDE), int((z + 174) // STRIDE)
            if 0 <= column < WIDTH and 0 <= row < HEIGHT:
                ring = tags[row * WIDTH + column]
                if ring:
                    color = [min(255, round(shade * v)) for v in PALETTE[ring]]
            town = max(abs(x-tx)-56, abs(z-tz)-48)
            if -3.5 < town <= 0:
                color = (255, 243, 205)
            if (x-lx)**2 + (z-lz)**2 <= 36:
                color = (255, 251, 222)
            if (x-gx)**2 + (z-gz)**2 < 36 or max(abs(x-px), abs(z-pz)) < 5:
                color = (21, 31, 40)
            budget.extend(color)
        natural.append(plain)
        allocation.append(budget)
    png(output / f"{key}-natural.png", natural)
    png(output / f"{key}-reserve.png", allocation)
    return all_land


def main():
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument("destination", type=Path)
    p.add_argument("--banks", type=Path, default=Path("content/current"))
    p.add_argument("--extent", type=int, default=480,
                   help="round even radius of entire geographic frame in metres")
    p.add_argument("seeds", type=int, nargs="*")
    args = p.parse_intermixed_args()
    if args.extent <= 0 or args.extent % 2:
        p.error("use a positive even extent")
    out = args.destination
    out.mkdir(parents=True, exist_ok=True)
    side = 577
    length = 96 + side**2 * 5 + ((side**2 + 31) // 32) * 6 + 32768 * 6
    coast = bank(args.banks / "inlet.pack", b"MILLi002", length)
    budget = bank(args.banks / "reserve.pack", b"MILLr102", ROW)
    if coast.keys() != budget.keys():
        raise ValueError("world IDs differ between natural and reservation banks")
    shapes, stats = {}, {}
    for seed in args.seeds or sorted(coast):
        shapes[seed] = render(coast[seed], budget[seed], out, seed, side, args.extent)
        zones = bytes(budget[seed][48:48 + WIDTH * HEIGHT])
        stats[str(seed)] = {"land_m2": 4 * len(shapes[seed]),
                            "reserve_m2": 64 * (len(zones) - zones.count(0)),
                            "bands_m2": [64 * zones.count(i) for i in range(1, 6)]}
    (out / "areas.json").write_text(json.dumps(stats, indent=2) + "\n")
    overlaps = []
    for a in shapes:
        for b in shapes:
            if a < b:
                common = len(shapes[a] & shapes[b])
                overlap = common / (len(shapes[a]) + len(shapes[b]) - common)
                overlaps.append((overlap, a, b))
    overlaps.sort(reverse=True)
    (out / "pairs.tsv").write_text("world_1\tworld_2\tgeographic_overlap\n" + "".join(
        f"{a}\t{b}\t{score:.6f}\n" for score, a, b in overlaps))
    if overlaps:
        score, a, b = overlaps[0]
        print(f"Closest north-up pair {a}/{b} at {100*score:.1f}% intersection over union")


if __name__ == "__main__":
    main()

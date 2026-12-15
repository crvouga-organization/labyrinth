"""Make a self-contained survey of the installed island works. No game or server required."""
import argparse
import base64
import math
from pathlib import Path
import struct
import sys
import zlib

ROOT = Path(__file__).resolve().parents[3]
sys.path[:0] = [str(ROOT / "tools"), str(ROOT / "wire/generators")]
import content
from inlet import gallery as inlet
from reserve import gallery as reserve

W, H, STEP = reserve.WIDTH, reserve.HEIGHT, reserve.STRIDE
BAYS, WEST, SOUTH = W * H, -236, -174
TOWN_LOTS = 35 + 38 * 29
TOWN = TOWN_LOTS + 384 * 8 + 225 * 193 * 5
SEA = -6.18  # wire::harbor::SEA


def survey_ids(folder):
    data = (folder / "worlds.pack").read_bytes()
    ids = [k for k, in struct.iter_unpack("<Q", data[8:-32])]
    if data[:8] != b"MILLW001" or not 1 <= len(ids) <= 256 or ids != sorted(set(ids)):
        raise ValueError("Expected a strictly increasing MILLW001 world catalogue")
    return ids


def page(folder, name, magic, stride, slot, seed, prefix=0):
    # Seek one page at a time. The two large terrain banks stay on disk.
    with (folder / (name + ".pack")).open("rb") as src:
        if src.read(8) != magic:
            raise ValueError(f"Expected {magic.decode()} for {name}")
        src.seek(8 + prefix + slot * stride)
        data = src.read(stride)
    if len(data) != stride or struct.unpack_from("<Q", data)[0] != seed:
        raise ValueError(f"{name} world mismatch at slot {slot}, expected {seed}")
    return data


def bay(x, z):
    col, row = int((x - WEST) // STEP), int((z - SOUTH) // STEP)
    if not (0 <= col < W and 0 <= row < H):
        raise ValueError(f"No bay at {x}, {z}")
    return row * W + col


def point(i):
    return WEST + (i % W) * STEP, SOUTH + (i // W) * STEP


def sides(door):
    x, z, dx, dz, _ = door
    if (abs(dx), abs(dz)) not in ((1, 0), (0, 1)):
        raise ValueError(f"Expected an axial door at {x}, {z}")
    return tuple(bay(x + k*dx, z + k*dz) for k in (-STEP/2, STEP/2))


def districts(cells, doors, record):
    """Read actual occupancy and measure the two sides of the pressure cut."""
    zones = record[48:48 + BAYS]
    upper = record[48 + BAYS:]
    gate, lock, spur, *leaves = doors
    entry = bay(gate[0] + gate[2]*4, gate[1] + gate[3]*4)
    graph = {}
    for i, v in enumerate(cells):
        if not v:
            continue
        if v & 0xf0 != 0x10 or not 1 <= zones[i] <= 5:
            raise ValueError(f"Invalid active bay {i}")
        x, z = point(i)
        graph[i] = []
        for bit, (dx, dz) in enumerate(((STEP, 0), (0, STEP), (-STEP, 0), (0, -STEP))):
            if v & 1 << bit:
                j = bay(x+dx, z+dz)
                if not cells[j] & 1 << ((bit + 2) % 4):
                    raise ValueError(f"Nonreciprocal edge at bay {i}")
                graph[i].append(j)
    a, b = sides(lock)
    if entry not in graph or b not in graph.get(a, []):
        raise ValueError("Missing intake or pressure crossing")
    loops = sum(map(len, graph.values())) // 2 + 1 - len(graph)
    graph[a].remove(b)
    graph[b].remove(a)

    def flood(start):
        pending, seen = [start], {start}
        while pending:
            for nxt in graph[pending.pop()]:
                if nxt not in seen:
                    seen.add(nxt)
                    pending.append(nxt)
        return seen

    low, high = flood(entry), flood(b)
    if low & high or low | high != graph.keys() or high != {i for i in graph if upper[i]}:
        raise ValueError("Pressure districts disagree with the reservation")
    u, v = sides(spur)
    if u not in low or v not in high:
        raise ValueError("The second shutter does not join the two districts")
    for door in leaves:
        i, j = sides(door)
        if i not in graph or j not in graph or (i in high) != (j in high) or j in graph[i]:
            raise ValueError("Push door outside a closed seam in its district")
    return low, high, loops


def works(folder, ids):
    raw = (folder / "valley.pack").read_bytes()
    if raw[:8] != b"MILLv008":
        raise ValueError("Expected MILLv008 masonry")
    reserves = reserve.bank(folder / "reserve.pack", b"MILLr102", reserve.ROW)
    if list(reserves) != ids:
        raise ValueError("Reservation world order differs from the registry")
    offset = 8
    for seed in ids:
        record = reserves[seed]
        count, *words = struct.unpack_from("<30h", raw, offset)
        if not 1 <= count <= 3200:
            raise ValueError(f"Invalid wall count on {seed}")
        values = [i / 100 for i in words]
        x, z, base, side = values[5:9]
        if abs(side) != 1:
            raise ValueError(f"Invalid pressure plate direction on {seed}")
        doors = [values[:5], [x, z, 0, 1, base], *[values[i:i+5] for i in range(9, 29, 5)]]
        tx, tz, sill, lx, lz, head, flank, dx, dz, _ = struct.unpack_from("<10f", record, 8)
        if any(abs(a-b) > .006 for a, b in zip(values, (tx, tz, dx, dz, sill, lx, lz, head, flank))):
            raise ValueError(f"World {seed} has different doors in valley and reserve")
        offset += 60
        cells = raw[offset:offset+BAYS]
        low, high, loops = districts(cells, doors, record)
        offset += BAYS
        walls = list(struct.iter_unpack("<5h", raw[offset:offset+count*10]))
        if len(walls) != count or any(a >= c or b >= d for a, b, c, d, _ in walls):
            raise ValueError(f"Invalid collision footprint on {seed}")
        offset += count*10
        yield seed, (doors, side, low, high, loops, walls, record[48:48+BAYS])
    if offset + 32 != len(raw):
        raise ValueError("Valley record count disagrees with the registry")


def tracks(folder, ids):
    """Only present where a downstream tracks bake accompanies this exact valley."""
    raw = (folder / "tracks.pack").read_bytes()
    if raw[:8] != b"MILLr010":
        raise ValueError("Expected MILLr010 roads")
    offset = 8
    result = {}
    for seed in ids:
        n = raw[offset]
        offset += 1
        if not 1 <= n <= 3:
            raise ValueError(f"Invalid road count on {seed}")
        result[seed] = []
        for _ in range(n):
            size, = struct.unpack_from("<H", raw, offset)
            offset += 2
            line = list(struct.iter_unpack("<ff2x", raw[offset:offset+10*size]))
            if not 2 <= size <= 512 or len(line) != size:
                raise ValueError(f"Invalid track on {seed}")
            result[seed].append(line)
            offset += 10*size
        # Skip the spatial index using its terminal offset.
        w, h = struct.unpack_from("<4xBB", raw, offset)
        offset += 6 + w*h*2
        edges, = struct.unpack_from("<H", raw, offset)
        offset += 2 + edges*2
    if offset + 32 != len(raw):
        raise ValueError("Track record count disagrees with the registry")
    return result



def relief(coast, basin, habitat):
    # Use the graded basin, not pre-construction ground. The inland water
    # surface and its excavated bank share the same two-metre grid.
    n = inlet.WIDTH
    h = [y-SEA for y, in struct.iter_unpack("<f2x", basin[8:])]
    wet = {i for i, (stage, _, _) in inlet.stations(coast)
           if stage != 65535 and 0 < h[i] < (stage-2250)*.002}
    x, z, level, radius = struct.unpack_from("<4f", habitat, 8)
    for k, (mm,) in enumerate(struct.iter_unpack("<h1x", habitat[-3*45*45:])):
        dx, dz = k % 45 - 22, k // 45 - 22
        i = (n//2 + int(z/2) + dz)*n + n//2 + int(x/2) + dx
        h[i] += mm / 1000
        if 2*math.hypot(dx, dz) < radius*1.3 and h[i] < level-SEA:
            wet.add(i)

    # One decimetre palette for all panels. Sample once per altitude,
    # then shade the actual slopes without contour steps from colour bands.
    palette = []
    for level in range(1 + math.ceil(max(h)*10)):
        for (a, ca), (b, cb) in zip(inlet.RELIEF, inlet.RELIEF[1:]):
            if level <= b*10:
                break
        blend = min(1, (level/10-a) / (b-a))
        palette.append(tuple(u + blend*(v-u) for u,v in zip(ca, cb)))
    pixels = bytearray()
    for row in range(n-1, -1, -1):
        pixels.append(0)
        for col in range(n):
            i = row*n + col
            if h[i] <= 0:
                pixels.extend((24, 53, 66) if h[i] < -1 else (50, 102, 116))
            elif i in wet:
                pixels.extend((81, 164, 177))
            else:
                # A common slope light and palette preserve elevations across IDs.
                shade = max(.57, min(1.27, .88 + (h[i+1]-h[i-1]+h[i-n]-h[i+n])*.085))
                colour = palette[round(10*h[i])]
                pixels.extend(min(255, int(v*shade)) for v in colour)
    image = b"\x89PNG\r\n\x1a\n"
    image += inlet.chunk(b"IHDR", struct.pack(">2I5B", n, n, 8, 2, 0, 0, 0))
    image += inlet.chunk(b"IDAT", zlib.compress(pixels)) + inlet.chunk(b"IEND", b"")
    return base64.b64encode(image).decode()


def line(path):
    return " ".join(f"{x:.2f},{-z:.2f}" for x, z in path)


def cells(indices):
    # Join consecutive samples on the same row to keep large comparisons small.
    runs = []
    for i in sorted(indices):
        if runs and runs[-1][1]+1 == i and i % W:
            runs[-1][1] = i
        else:
            runs.append([i, i])
    return "".join(f"M{x} {-z}h{(j-i+1)*STEP}v-{STEP}H{x}Z"
                   for i, j in runs for x, z in [point(i)])


def icon(point, letter, scale=1):
    x, z = point[:2]
    return (f'<g transform="translate({x} {-z}) scale({scale})"><circle r="5.2" class="{letter}"/>'
            f'<text y="2.25">{letter}</text></g>')


def panel(seed, plan, coast, ground, town, habitat, roads):
    doors, side, low, high, loops, walls, bands = plan
    gate, lock, spur, *leaves = doors
    card = f"plate-{seed}"
    terrain = relief(coast, ground, habitat)
    tag = f'<image x="-577" y="-577" width="1154" height="1154" href="data:image/png;base64,{terrain}"/>'
    allotment = "".join(
        f'<path fill="rgb{col}" d="{cells(i for i,v in enumerate(bands) if v == band)}"/>'
        for band, col in enumerate(reserve.PALETTE[1:], 1))
    occup = (f'<path class="lower" d="{cells(low)}"/><path class="upper" d="{cells(high)}"/>'
             '<path class="yard" d="M-28 38H28V-8H16V-56H-16V-8H-28Z"/>')
    blocks = "".join(f"M{a} {-b}H{c}V{-d}H{a}Z" for a,b,c,d,_ in walls)
    mx, mz = lock[:2]
    pan = f'<path class="pan" d="M{mx} {-mz}h{side*6}v11m-1.7 -7.7h3.4v3.4h-3.4Z"/>'
    signs = "".join(icon(door, key) for door, key in zip(doors, "GPS"))
    for x, z, dx, dz, _ in leaves:
        angle = math.degrees(math.atan2(-dz, dx))
        signs += (f'<path class="push" transform="translate({x} {-z}) rotate({angle})" '
                  'd="M5 0L-3 -3L-2 0L-3 3Z"/>')
    n, points = struct.unpack_from("<BH", town, 32)
    lots = "".join(f"M{x-rx:.1f} {-z-rz:.1f}h{rx*2:.1f}v{rz*2:.1f}h{-rx*2:.1f}Z"
                   for x,z,rx,rz in struct.iter_unpack("<4f13x", town[35:35+n*29]))
    street = list(struct.iter_unpack("<ff", town[TOWN_LOTS:TOWN_LOTS+points*8]))
    landing = struct.unpack_from("<ff", coast, 16)
    if not 1 <= n <= 38 or not 2 <= points <= 384 or street[0] != landing:
        raise ValueError(f"Incompatible landing and town on {seed}")
    farm_x, farm_z = struct.unpack_from("<ff", habitat, 40)
    ways = "".join(f'<polyline points="{line(route)}"/>' for route in [street, *roads])
    distance = sum(math.dist(a,b) for route in [street, *roads[:1]] for a,b in zip(route, route[1:]))
    note = f"{distance:,.0f} m of town lane and approach road" if roads else "Town lane only · no matching tracks supplied"
    return f"""
<article>
<header><h2>World {seed}</h2><span>{note}</span></header>
<div class="charts">
<svg viewBox="-577 -577 1154 1154" aria-label="Landing, settlement and approach to the gate">
<defs><g id="{card}">
{tag}
<rect class="farm" x="{farm_x-34}" y="{-farm_z-20}" width="68" height="40"/>
<path class="lots" d="{lots}"/>
<g class="roads">{ways}</g>
<g class="plan">{occup}</g>
<g class="bands">{allotment}</g>
</g></defs>
<use href="#{card}"/>
<rect x="-248" y="-138" width="496" height="328" fill="none" stroke="#fff9dc" stroke-width="2" stroke-dasharray="9 8"/>
<g class="pins">{icon(landing,"L",4)}{icon(gate,"G",4)}</g>
<path class="scale" d="M-536 515v10h100v-10"/><text class="measure" x="-486" y="499">100 m</text>
</svg>
<svg viewBox="-248 -138 496 328" aria-label="Active corridors, masonry and movable mechanisms">
<use href="#{card}"/>
<path class="stone" transform="scale(.01)" d="{blocks}"/>
<g class="pins">{pan}{signs}</g>
<path class="scale" d="M-234 174v3h40v-3"/><text class="measure" x="-214" y="170">40 m</text>
</svg>
</div>
<footer><span><b>{len(low):,}</b> entry bays</span><span><b>+{len(high):,}</b> beyond the lock</span>
<span><b>{loops:,}</b> loops</span><span><b>{len(walls):,}</b> wall blocks</span>
<span><b>{(len(low)+len(high))*STEP**2 / 10000:.2f} ha</b> built grid</span></footer>
</article>"""



def survey(folder, seeds, all_worlds=False):
    specs = content.recipes()
    content.check(specs["worlds"], folder, current=False)
    ids = survey_ids(folder)
    selected = ids if all_worlds else seeds or ids[:2]
    for seed in selected:
        if seed not in ids:
            raise ValueError(f"World {seed} is unavailable in this bank. Installed IDs: {ids}")
    if len(selected) != len(set(selected)):
        raise ValueError("Choose distinct world IDs")
    for name in specs["valley"]["requires"]:
        content.check(specs[name], folder, current=False)
    info = content.check(specs["valley"], folder)
    plans = dict(works(folder, ids))
    try:
        content.check(specs["tracks"], folder)
        roads = tracks(folder, ids)
    except (OSError, ValueError, KeyError, IndexError, struct.error) as exc:
        print(f"Approach roads omitted. {exc}", file=sys.stderr)
        roads = {}

    cards = []
    for seed in selected:
        slot = ids.index(seed)
        coast = page(folder, "inlet", b"MILLi002", inlet.WATER + 32768*6, slot, seed)
        ground = page(folder, "basin", b"MILLb004", 8 + inlet.CELLS*6, slot, seed)
        town = page(folder, "town", b"MILLt002", TOWN, slot, seed)
        habitat = page(folder, "haven", b"MILLn003", 48 + 2*129**2 + 3*45**2, slot, seed, 8)
        cards.append(panel(seed, plans[seed], coast, ground, town, habitat, roads.get(seed, [])))
    template = Path(__file__).with_name("gallery.html").read_text(encoding="utf-8")
    palette = "".join(f'<span><i style="background:rgb{c}"></i>Band {i}</span>'
                      for i,c in enumerate(reserve.PALETTE[1:], 1))
    return (template.replace("__REVISION__", info["sha256"][:12])
            .replace("<!-- palette -->", palette).replace("<!-- cards -->", "".join(cards)))


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("seeds", nargs="*", type=int, help="Exact installed IDs in comparison order")
    parser.add_argument("--all", action="store_true", help="Include the whole installed catalogue")
    parser.add_argument("--bank", type=Path, default=content.BUNDLED)
    args = parser.parse_args()
    if args.all and args.seeds:
        parser.error("Choose --all or an ordered list of exact IDs")
    try:
        html = survey(args.bank, args.seeds, args.all)
    except (OSError, ValueError, KeyError, IndexError, struct.error) as exc:
        parser.error(f"{exc}. Run python3 tools/content.py check valley --out {args.bank}")
    output = ROOT / ".local/valley/gallery.html"
    content.write(output, html.encode())
    print(output)

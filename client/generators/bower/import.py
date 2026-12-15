#!/usr/bin/env python3
"""Reduce the pinned CC0 glTF inputs to editable, metre-scale bower forms."""
import argparse
import hashlib
import json
import math
import struct
import tempfile
import urllib.request
import zipfile
from pathlib import Path

HERE = Path(__file__).resolve().parent
SOURCES = json.loads((HERE / "sources.json").read_bytes())


def checked(root, family, name, fetch):
    url, expected = SOURCES[family]["files"][name]
    path = root / name
    if not path.exists() and fetch:
        path.parent.mkdir(parents=True, exist_ok=True)
        with tempfile.TemporaryDirectory(dir=root) as tmp:
            partial = Path(tmp) / name
            with urllib.request.urlopen(url, timeout=60) as src, partial.open("wb") as dest:
                while chunk := src.read(1 << 18):
                    dest.write(chunk)
            verify(partial, expected)
            partial.replace(path)
    verify(path, expected)
    return path


def verify(path, expected):
    with path.open("rb") as f:
        digest = hashlib.file_digest(f, "sha256").hexdigest()
    if digest != expected:
        raise ValueError(f"{path}: expected SHA-256 {expected}, got {digest}")


def gltf(info, buffer, node):
    """Read only the pinned, indexed, static triangle primitives in mesh space.

    The ferns' node translations arrange separate specimens on a sheet.
    Their individual local pivots are the roots. No scene transforms survive.
    """
    doc = json.loads(info)
    obj, = (n for n in doc["nodes"] if n["name"] == node)
    if {"matrix", "rotation", "scale", "skin", "children"} & obj.keys():
        raise ValueError(f"unexpected transform on {node}")
    if len(doc["buffers"]) != 1 or len(buffer) != doc["buffers"][0]["byteLength"]:
        raise ValueError("unexpected glTF buffer")

    def read(key):
        a = doc["accessors"][key]
        view = doc["bufferViews"][a["bufferView"]]
        code = {5123: "H", 5125: "I", 5126: "f"}[a["componentType"]]
        fmt = struct.Struct("<" + {"SCALAR": "", "VEC2": "2", "VEC3": "3"}[a["type"]] + code)
        offset = view.get("byteOffset", 0) + a.get("byteOffset", 0)
        if view.get("byteStride", fmt.size) != fmt.size or "sparse" in a:
            raise ValueError("unsupported layout")
        return list(fmt.iter_unpack(buffer[offset:offset + fmt.size * a["count"]]))

    result = {}
    for p in doc["meshes"][obj["mesh"]]["primitives"]:
        if p.get("mode", 4) != 4:
            raise ValueError("expected triangles")
        attr = p["attributes"]
        pts = read(attr["POSITION"])
        uv = read(attr["TEXCOORD_0"])
        ids = [i for (i,) in read(p["indices"])]
        faces = list(zip(*[iter(ids)] * 3, strict=True))
        material = doc["materials"][p["material"]]["name"]
        result[material] = pts, uv, faces
    return result


def add(a, b):
    return tuple(x + y for x, y in zip(a, b))


def sub(a, b):
    return tuple(x - y for x, y in zip(a, b))


def dot(a, b):
    return sum(x * y for x, y in zip(a, b))


def mul(a, f):
    return tuple(x * f for x in a)


def lerp(a, b, f):
    return add(a, mul(sub(b, a), f))


def cross(a, b):
    x, y, z = a
    u, v, w = b
    return y*w - z*v, z*u - x*w, x*v - y*u


def unit(a):
    n = math.hypot(*a)
    return mul(a, 1/n) if n > 1e-9 else (0, 1, 0)


def mean(points):
    return tuple(sum(v) / len(v) for v in zip(*points))


def clamp(t):
    return min(1., max(0., t))


class Shape:
    """Sub-millimetre positions, signed normals, part, wash and edge accent."""

    def __init__(self):
        self.verts = {}
        self.faces = []

    def vertex(self, p, normal, part, wash, edge=0.):
        v = struct.pack("<3h3b3B", *(round(x * 2048) for x in p),
                        *(round(x * 127) for x in unit(normal)), part,
                        round(255 * clamp(wash)), round(255 * clamp(edge)))
        return self.verts.setdefault(v, len(self.verts))

    def face(self, *order):
        for i in range(1, len(order) - 1):
            self.faces.append((order[0], order[i], order[i+1]))

    def pack(self):
        return (struct.pack("<HH", len(self.verts), len(self.faces))
                + b"".join(self.verts)
                + b"".join(struct.pack("<3H", *face) for face in self.faces))


def tree_point(p):
    # Let the high tips stream east, keeping the root on its original axis.
    x, y, z = p
    h = max(0., y / 18.75)
    width = .38 + .065 * clamp(y / 4.5)
    return -width*x + .38*h*h, .56*y, -width*z + .13*h*h


def join_forks(points, faces):
    """Each source bough has an open collar resting on a larger bough.
    Stitch its boundary to the nearest parent vertex before decimation.
    A collapsed collar can then move with its parent, never away from it.
    """
    from collections import defaultdict
    edges = defaultdict(list)
    for f in faces.values():
        for a, b in zip(f, f[1:] + f[:1]):
            edges[min(a, b), max(a, b)].append((a, b))
    neighbours = [set() for _ in points]
    for a, b in edges:
        neighbours[a].add(b)
        neighbours[b].add(a)
    unseen = set(range(len(points)))
    limbs = []
    while unseen:
        stack = [min(unseen)]
        component = set()
        while stack:
            a = stack.pop()
            if a in unseen:
                unseen.remove(a)
                component.add(a)
                stack.extend(neighbours[a])
        collar = [ends[0] for (a, _), ends in edges.items()
                  if len(ends) == 1 and a in component]
        center = mean(points[a] for a, _ in collar)
        limbs.append((center, component, collar))
    trunk = set()
    for center, limb, collar in sorted(limbs, key=lambda x: x[0][1]):
        if trunk:
            base = min(trunk, key=lambda i: (math.dist(center, points[i]), i))
            for a, b in collar:
                faces[len(faces)] = b, a, base
        trunk.update(limb)


def timber(source, shapes):
    """Weld UV seams. Collapse along edges with a small accumulated plane error."""
    import heapq
    raw, _, triangles = source
    welded = {}
    ids = [welded.setdefault(p, len(welded)) for p in raw]
    points = [tree_point(p) for p in welded]
    faces = {k: tuple(ids[i] for i in f) for k, f in enumerate(triangles)}
    join_forks(points, faces)
    incident = [set() for _ in points]
    q = [(0.,) * 10 for _ in points]
    versions = [0] * len(points)
    heap = []

    def normal(f):
        a, b, c = (points[i] for i in f)
        return cross(sub(b, a), sub(c, a))

    for idx, face in faces.items():
        n = unit(normal(face))
        plane = (*n, -dot(n, points[face[0]]))
        outer = tuple(x*y for i, x in enumerate(plane) for y in plane[i:])
        for i in face:
            q[i] = add(q[i], outer)
            incident[i].add(idx)

    def edge(a, b):
        a, b = sorted((a, b))
        i, j, k, l, m, n, o, p, r, s = add(q[a], q[b])

        def error(pt):
            x, y, z = pt
            return (i*x*x + m*y*y + p*z*z + s
                    + 2*(x*(j*y + k*z + l) + y*(n*z + o) + z*r))

        u, v = points[a], points[b]
        # The open ground ring is a contact constraint, even at far detail.
        if min(u[1], v[1]) < 0. <= max(u[1], v[1]):
            to = min(u, v, key=lambda p: p[1])
        else:
            to = min((u, v, lerp(u, v, .5)), key=error)
        score = error(to) + .001 * math.dist(u, v)**2
        heapq.heappush(heap, (score, a, b, versions[a], versions[b], to))

    for a, b in sorted({(min(a, b), max(a, b)) for f in faces.values()
                        for a, b in zip(f, f[1:] + f[:1]) if a != b}):
        edge(a, b)

    for model, limit in zip(shapes, (2040, 412)):
        while len(faces) > limit:
            _, a, b, va, vb, to = heapq.heappop(heap)
            if va != versions[a] or vb != versions[b] or not incident[a] & incident[b]:
                continue
            ring = incident[a] | incident[b]
            remain = ring - (incident[a] & incident[b])
            old = {i: normal(faces[i]) for i in remain}
            u, v = points[a], points[b]
            points[a] = points[b] = to
            if any(dot(normal(faces[i]), n) <= 0. for i, n in old.items()):
                points[a], points[b] = u, v
                continue
            for i in ring - remain:
                for t in faces.pop(i):
                    incident[t].discard(i)
            for i in incident[b]:
                faces[i] = tuple(a if t == b else t for t in faces[i])
            incident[b].clear()
            incident[a] = remain
            versions[a] += 1
            versions[b] += 1
            q[a] = add(q[a], q[b])
            for t in sorted({j for i in remain for j in faces[i]} - {a}):
                edge(a, t)

        normals = [(0, 0, 0)] * len(points)
        for f in faces.values():
            n = unit(normal(f))
            for i in f:
                normals[i] = add(normals[i], n)
        for f in faces.values():
            verts = []
            for i in f:
                x, y, z = points[i]
                n = unit(normals[i])
                # Long warm grain crossed by a short cool bloom at the damp foot.
                streak = .12*math.sin(28*x + 19*z + 1.8*y) + .08*math.sin(47*z - 31*x)
                wash = .54 + .17*n[1] + streak + .07*math.cos(y*3 + x*12)
                moss = clamp(1. - y*.88) * clamp(.55 + n[1] + streak)
                verts.append(model.vertex(points[i], n, 0, wash, moss))
            model.face(*verts)


def crowns(source, shapes, tree):
    """Turn intersecting alpha cards into bent, tapering leaf sprays."""
    pts, _, faces = source
    if any(len({i // 4 for i in f}) != 1 for f in faces):
        raise ValueError("expected isolated leaf quads")
    if tree:
        pts = [tree_point(p) for p in pts]
    else:
        pts = [shrub_point(p) for p in pts]
    cards = [pts[i:i+4] for i in range(0, len(pts), 4)]
    centers = list(map(mean, cards))
    # Farthest-first thinning keeps outlying tufts in both levels and
    # replaces multiple almost coincident planes before losing a branch.
    remaining = [math.inf] * len(cards)
    extent = 1.15 if tree else .46
    for j in range(488 if tree else 154):
        i = max(range(len(cards)), key=remaining.__getitem__)
        c = centers[i]
        neighbours = []
        for k, q in enumerate(centers):
            distance = math.dist(c, q)
            remaining[k] = min(remaining[k], distance)
            if distance < extent:
                neighbours.append(q)
        a, b, d, e = cards[i]
        u = mul(sub(add(b, d), add(a, e)), .25)
        w = mul(sub(add(d, e), add(a, b)), .25)
        normal = unit(cross(u, w))
        # The shade on each spray belongs to a clump. Its outermost leaves
        # catch the sky, those buried under other leaves stay cool.
        out = unit(sub(c, mean(neighbours)))
        if dot(normal, out) < 0:
            normal = mul(normal, -1)
        n = unit(add(add(mul(out, .62), mul(normal, .27)), (0, .57, 0)))
        shade = sum(1 for p in neighbours if p[1] > c[1] + .05 * extent)
        wash = .51 + .23*n[1] - .0065*min(shade, 42) + .08*math.sin(c[0]*9 + c[2]*11)
        part = 2 if len(neighbours) < (62 if tree else 77) else 1

        def blade(model, base, tip, side, rise, tone):
            mid = add(lerp(base, tip, .43), mul(normal, rise))
            rim = (base, sub(mid, side), tip, add(mid, side))
            ids = [model.vertex(p, add(n, mul(unit(sub(p, c)), .36)), part,
                                wash + lift + tone, edge) for p, lift, edge in
                   zip(rim, (-.13, -.05, .11, .03), (0., .32, .92, .51))]
            model.face(*ids)

        # Three unequal, ridged shoots break the outline of a single
        # billboard. At a distance one larger stroke carries their colour.
        length = math.hypot(*u)
        near, far = shapes
        blade(near, sub(c, u), add(c, u), mul(w, .81), .21*length, 0.)
        for s in (-1, 1):
            foot = add(c, mul(u, -.68 if s < 0 else -.51))
            tip = add(add(c, mul(w, s*1.02)), mul(u, .21 if s < 0 else .49))
            side = mul(sub(u, mul(w, s*.77)), .31)
            blade(near, foot, tip, side, -.16*length, s*.047)
        if j < (240 if tree else 116):
            ratio = 1. if tree else .87
            blade(far, sub(c, mul(u, 1.24*ratio)), add(c, mul(u, 1.31*ratio)),
                  mul(w, 1.26*ratio), .22*length, 0.)


def shrub_point(p):
    x, y, z = p
    return .82*x + .095*y*y, 1.12*y, .82*z


def blooms(source, shapes):
    """Keep the whole asymmetric bell of each flower, with a saffron boss."""
    from collections import Counter, defaultdict
    pts, _, faces = source["Flowers"]
    leaves = source["Leaves_NormalTree"][0]
    nodes = [shrub_point(mean(leaves[i:i+4])) for i in range(0, len(leaves), 4)]
    use = Counter(pts[i] for f in faces for i in f)
    rings = defaultdict(list)
    for face in faces:
        heart, a, b = sorted((pts[i] for i in face), key=use.get, reverse=True)
        rings[heart].append((a, b))
    if len(rings) != 36 or any(len(pairs) != 13 for pairs in rings.values()):
        raise ValueError("unexpected corolla topology")
    near, far = shapes
    for heart, pairs in rings.items():
        hub = shrub_point(heart)
        shoot = min(nodes, key=lambda p: math.dist(p, hub))
        # Set the flower in the shortened spray. Transport the entire cup.
        shift = mul(sub(shoot, hub), .34)
        c = add(hub, shift)
        rim = [add(shrub_point(p), shift) for p in dict.fromkeys(p for pair in pairs for p in pair)]
        median = mean(rim)
        n = unit(sub(median, c))
        u = unit(cross(n, (0, 0, 1)))
        w = cross(n, u)
        radius = max(math.dist(p, median) for p in rim)
        # The source used an alpha sheet for greenery. Carry the blossoms
        # physically through the cutouts with a stem and paired bracts.
        root = c[0]*.13, -.025, c[2]*.13
        dirn = unit(sub(c, root))
        side = unit(cross(dirn, (1, 0, 0)))
        for axis in (side, cross(dirn, side)):
            near.face(*(near.vertex(add(root, mul(axis, .014*s)), dirn, 7, .18) for s in (-1,1)),
                      *(near.vertex(add(c, mul(axis, .008*s)), dirn, 7, .68) for s in (1,-1)))
        far.face(*(far.vertex(add(root, mul(side, .019*s)), dirn, 7, .18) for s in (-1,1)),
                 far.vertex(c, dirn, 7, .68))
        for s in (-1, 1):
            base = sub(c, mul(dirn, .13))
            tip = add(sub(c, mul(dirn, .045)), mul(side, s*.095))
            axis = mul(cross(side, dirn), .045)
            mid = lerp(base, tip, .44)
            near.face(*(near.vertex(p, add(n, (0, .66, 0)), 5, t)
                        for p, t in zip((base, add(mid, axis), tip, sub(mid, axis)),
                                        (.14, .38, .69, .30))))
        foot = near.vertex(c, n, 3, .01)
        for pair in pairs:
            petal = []
            for pt in pair:
                p = add(shrub_point(pt), shift)
                r = math.dist(p, median) / radius
                petal.append(near.vertex(lerp(c, p, .80), add(n, mul(sub(p, median), 3)),
                                         3, .42 + .49*r, r))
            near.face(foot, *petal)
        # Golden pollen catches the light inside the cup, below its lip.
        for shape, size, steps in [(near, .21, 5), (far, .62, 4)]:
            center = lerp(c, median, .58 if shape is near else .8)
            disk = []
            for step in range(steps):
                t = step*math.tau/steps
                radial = add(mul(u, math.cos(t)), mul(w, math.sin(t)))
                disk.append(shape.vertex(add(center, mul(radial, radius*size)), n,
                                         4 if shape is near else 3, .71))
            shape.face(*disk)


def fronds(source, shapes):
    """Recover each bent frond along its texture axis. Cut geometric pinnae
    from transverse sections so the serrations need no second atlas."""
    pts, uv, faces = source
    links = [set() for _ in pts]
    for face in faces:
        for i in face:
            links[i].update(face)
    seen = set()
    for first in range(len(pts)):
        if first in seen:
            continue
        stack = [first]
        group = set()
        while stack:
            i = stack.pop()
            if i not in group:
                group.add(i)
                stack.extend(links[i])
        seen.update(group)
        edges = sorted((a, b) for a in group for b in links[a] if uv[a][1] < uv[b][1])
        low, high = (f(uv[i][1] for i in group) for f in (min, max))

        def section(t):
            v = high - t*(high - low)
            line = []
            for a, b in edges:
                if uv[a][1] <= v < uv[b][1]:
                    f = (v - uv[a][1]) / (uv[b][1] - uv[a][1])
                    line.append((lerp(uv[a], uv[b], f)[0], lerp(pts[a], pts[b], f)))
            left, right = min(line)[1], max(line)[1]
            x, y, z = lerp(left, right, .5)
            center = x*1.45, y*1.52 + .05*t, z*1.45
            # The side vector is reduced at the foot and tip of each blade.
            width = .68 * min(1., t*5, (1-t)*5)
            return center, mul(sub(right, left), width)

        for far, model in enumerate(shapes):
            root = (0., -.025, 0.)
            steps = 5 if far else 10
            previous = None
            for k in range(steps + 1):
                t = .048 + .932 * k / steps
                c, side = section(t)
                c = lerp(root, c, clamp(k * .75))
                normal = unit(cross(sub(section(min(.998, t+.05))[0], c), side))
                if normal[1] < 0:
                    normal = mul(normal, -1)
                n = unit(add(normal, (0, .65, 0)))
                wash = .16 + .24*n[1] + .46*t + .06*math.cos(first)
                width = mul(side, .62 if far else .078)
                pair = [model.vertex(add(c, mul(width, s)), n, 5 if far else 6, wash)
                        for s in (-1, 1)]
                if previous:
                    # A narrow final section can meet at one quantized tip.
                    model.face(*previous, *dict.fromkeys(reversed(pair)))
                if not far and 0 < k < steps:
                    ahead, _ = section(t+.085)
                    advance = sub(ahead, c)
                    for s in (-1, 1):
                        # Bent-forward leaflets meet at the rachis. The two
                        # asymmetric halves catch light along the midrib.
                        wing = mul(side, s)
                        tip = add(add(c, wing), mul(advance, .94 if s < 0 else 1.22))
                        rear = add(lerp(c, tip, .48), mul(advance, -.57))
                        fore = add(lerp(c, tip, .52), mul(advance, .50))
                        a = model.vertex(c, n, 5, wash-.20)
                        b = model.vertex(rear, n, 5, wash-.09, .1)
                        d = model.vertex(tip, add(n, mul(unit(wing), .44)), 5, wash+.07, .81)
                        e = model.vertex(fore, n, 5, wash, .37)
                        model.face(a, b, d, e)
                previous = pair


def build(root, fetch):
    with zipfile.ZipFile(checked(root, "quaternius", "Standard.zip", fetch)) as archive:
        def member(name):
            data = archive.read(name)
            if hashlib.sha256(data).hexdigest() != SOURCES["quaternius"]["members"][name]:
                raise ValueError(f"unexpected archive member {name}")
            return data

        def load(name):
            stem = f"glTF/{name}"
            return gltf(member(stem+".gltf"), member(stem+".bin"), name)

        member("License_Standard.txt")
        tree = load("TwistedTree_2")
        bush = load("Bush_Common_Flowers")
    fern = gltf(*(checked(root, "fern_02", f, fetch).read_bytes()
                  for f in ("fern_02_1k.gltf", "fern_02.bin")), "fern_02_b")
    oak, shrub, brake = [(Shape(), Shape()) for _ in range(3)]
    timber(tree["Bark_TwistedTree"], oak)
    crowns(tree["Leaves_TwistedTree"], oak, True)
    crowns(bush["Leaves_NormalTree"], shrub, False)
    blooms(bush, shrub)
    fronds(fern["fern_02"], brake)
    return b"STEM0001" + b"".join(m.pack() for pair in [oak, shrub, brake] for m in pair)


def main():
    ap = argparse.ArgumentParser(description=__doc__)
    ap.add_argument("--sources", type=Path, default=Path(".local/bower"))
    ap.add_argument("--fetch", action="store_true", help="fetch missing pinned sources")
    ap.add_argument("--out", type=Path, default=HERE / "shapes.bin")
    ap.add_argument("--check", action="store_true", help="compare without replacing the output")
    args = ap.parse_args()
    data = build(args.sources, args.fetch)
    print(f"{len(data)} bytes  {hashlib.sha256(data).hexdigest()}  {args.out}")
    if args.check:
        if args.out.read_bytes() != data:
            raise SystemExit("bower geometry differs from the imported inputs")
    else:
        args.out.write_bytes(data)


if __name__ == "__main__":
    main()

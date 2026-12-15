"""Offline only. Read the pinned Poly Haven 1K glTF exports in mesh-local metres."""
import argparse
import hashlib
import json
import struct
from pathlib import Path
from typing import NamedTuple

import fast_simplification
import numpy as np
from PIL import Image
from scipy.sparse import csr_matrix
from scipy.sparse.csgraph import connected_components
from scipy.spatial import cKDTree


HERE = Path(__file__).resolve().parent
ROOT = Path.home() / ".cache/labyrinth-art/sources/polyhaven"
UNITS = 16384
VERTEX = np.dtype([("p", "<i2", 3), ("n", "i1", 3), ("samples", "u1", 5)])


class Form(NamedTuple):
    kind: str
    source: str
    number: int  # one-based mesh number in the source contact sheet
    yaw: int
    tilt: int
    rise: float
    embed: float  # fraction of full height
    near: int
    far: int


MOSS = "rock_moss_set_01"
KINDS = ("Crag", "Ledge", "Talus")
FORMS = [
    Form("Crag", "boulder_01", 1, 96, 10, 1.30, .23, 2360, 376),
    Form("Crag", MOSS, 4, -10, -4, 1.07, .32, 1540, 258),
    Form("Ledge", MOSS, 5, -87, 6, 1.08, .31, 1270, 206),
    Form("Ledge", MOSS, 1, 97, 4, 1.06, .34, 1230, 196),
    Form("Talus", MOSS, 6, -68, 2, 1.06, .33, 980, 162),
]


def scans(root, name):
    folder = root / name
    pin = json.loads((HERE / "sources" / f"{name}.json").read_bytes())
    if pin != json.loads((folder / "source.json").read_bytes()) or pin["license"] != "CC0-1.0":
        raise ValueError(f"{name} source receipt or license changed")
    for path, (_, expected) in pin["files"].items():
        if hashlib.sha256((folder / path).read_bytes()).hexdigest() != expected:
            raise ValueError(f"{name}/{path} SHA-256 mismatch")

    model = f"{name}_1k.gltf"
    scene = json.loads((folder / model).read_bytes())
    referenced = {entry["uri"] for entry in scene["buffers"] + scene["images"]}
    if pin["files"].keys() != referenced | {model}:
        raise ValueError(f"{name} glTF dependencies do not match the SHA-256 pins")
    buffer, = scene["buffers"]
    data = (folder / buffer["uri"]).read_bytes()
    material, = scene["materials"]
    tex = material["pbrMetallicRoughness"]["baseColorTexture"]["index"]
    uri = scene["images"][scene["textures"][tex]["source"]]["uri"]
    texture = np.asarray(Image.open(folder / uri).convert("RGB"))

    def read(index):
        a = scene["accessors"][index]
        view = scene["bufferViews"][a["bufferView"]]
        dtype = {5126: "<f4", 5123: "<u2", 5125: "<u4"}[a["componentType"]]
        width = {"SCALAR": 1, "VEC2": 2, "VEC3": 3}[a["type"]]
        offset = view.get("byteOffset", 0) + a.get("byteOffset", 0)
        return np.frombuffer(data, dtype, a["count"] * width, offset).reshape(-1, width)

    # The six moss rocks have display translations. Each is an independent model.
    for node in scene["nodes"]:
        if node.keys() - {"mesh", "name", "translation"}:
            raise ValueError("Expected mesh-local nodes with translation only")
        prim, = scene["meshes"][node["mesh"]]["primitives"]
        attrs = prim["attributes"]
        xyz = read(attrs["POSITION"]).astype(float)
        normals = read(attrs["NORMAL"]).astype(float)
        faces = read(prim["indices"]).reshape(-1, 3).astype(np.int32)
        uv = read(attrs["TEXCOORD_0"]).astype(float)
        yield xyz, faces, normals, uv, texture


def sample(texture, uv):
    """Bilinear sample of the repeat-wrapped, top-left-origin diffuse map."""
    h, w, _ = texture.shape
    xy = uv * (w, h) - 0.5
    i = np.floor(xy).astype(int)
    x, y = i.T
    u, v = (xy - i).T[..., None]
    a = texture[y % h, x % w] * (1 - u) + texture[y % h, (x + 1) % w] * u
    b = texture[(y + 1) % h, x % w] * (1 - u) + texture[(y + 1) % h, (x + 1) % w] * u
    return a * (1 - v) + b * v


def unit(x):
    return x / np.linalg.norm(x, axis=-1, keepdims=True)


def orient(form, mesh):
    xyz, faces, normals, uv, texture = mesh
    yaw, tilt = np.radians([form.yaw, form.tilt])
    s, c = np.sin(yaw), np.cos(yaw)
    a, b = np.sin(tilt), np.cos(tilt)
    turn = np.array([[c, 0, s], [0, 1, 0], [-s, 0, c]]) @ [[1, 0, 0], [0, b, -a], [0, a, b]]
    stretch = [1, form.rise, 1]
    xyz = xyz @ turn * stretch
    xyz -= xyz.min(axis=0) + np.ptp(xyz, axis=0) * [0.5, 0, 0.5]
    xyz *= 2 / np.ptp(xyz[:, 0])
    normals = unit(normals @ turn / stretch)
    return xyz, faces, normals, sample(texture, uv)


def smoothstep(a, b, value):
    t = np.clip((value - a) / (b - a), 0, 1)
    return t * t * (3 - 2 * t)


def measure(scan, target, bury):
    """Transfer the diffuse wash across UV seams. Estimate local relief at the scan scale."""
    xyz, _, normals, rgb = scan
    distance, index = cKDTree(xyz).query(target, k=96)
    # A broad ring measures how far the surface stands above its neighbours.
    # A narrower footprint preserves lichen flecks and dark seams without a texture.
    w = np.exp((distance[:, :1] ** 2 - distance[:, :24] ** 2) / .023 ** 2)
    w /= w.sum(axis=1, keepdims=True)
    neighborhood = index[:, :24]
    wash = np.sum(rgb[neighborhood] * w[..., None], axis=1)
    n = unit(np.sum(normals[neighborhood] * w[..., None], axis=1))
    surface = np.sum(xyz[neighborhood] * w[..., None], axis=1)
    offset = surface - xyz[index].mean(axis=1)
    relief = np.clip((offset * n).sum(axis=1) / distance[:, -1] * 4.6, -1, 1)
    up = np.maximum(n[:, 1], 0)
    foot = 1 - smoothstep(bury - .06, bury + .22, target[:, 1])

    # Normalize each scan against its own diffuse range. The lab-paint
    # workshop maps these five measurements to the island palette.
    luma = np.array([.213, .715, .072])
    low, mid, high = np.percentile(rgb @ luma, [5, 50, 95])
    grain = np.clip((wash @ luma - mid) / (high - low), -1, 1)
    red, green, blue = wash.T
    green_cast = smoothstep(.065, .24, (2 * green - red - blue) / (green + 15))
    return np.column_stack((.5 + .5 * grain, green_cast, up, .5 + .5 * relief, foot)), n


def split_creases(points, triangles):
    """Smooth across small changes in slope, split normals at broken edges."""
    i, j, k = points[triangles].transpose(1, 0, 2)
    normal = unit(np.cross(j - i, k - i))
    corner = triangles.ravel()
    step = np.arange(len(corner)).reshape(-1, 3)[:, [1, 2, 0]].ravel()
    a, b = np.lexsort((corner[step], corner)), np.lexsort((corner, corner[step]))
    if (not np.array_equal(corner[a], corner[step[b]])
            or np.any((np.diff(corner[a]) == 0) & (np.diff(corner[step[a]]) == 0))):
        raise ValueError("Unpaired or non-manifold edge")
    same = (normal[a // 3] * normal[b // 3]).sum(axis=1) > .44
    a, b = a[same], step[b[same]]
    adjacent = csr_matrix((np.ones(len(a)), (a, b)), shape=(len(corner),) * 2)
    count, labels = connected_components(adjacent, directed=False)
    original = np.empty(count, int)
    original[labels] = corner
    edge = unit(points[corner[step]] - points[corner])
    angle = np.arccos(np.clip(-(edge * edge[step[step]]).sum(axis=1), -1, 1))
    n = np.zeros((count, 3))
    np.add.at(n, labels, np.repeat(normal, 3, axis=0) * angle[:, None])
    return original, labels.reshape(-1, 3), unit(n)


def level(scan, p, f, bury):
    xyz = scan[0]
    # Pin both levels to the same six support planes after simplification.
    p = xyz.min(axis=0) + (p - p.min(axis=0)) * np.ptp(xyz, axis=0) / np.ptp(p, axis=0)
    p = np.rint(p * UNITS) / UNITS
    samples, source_normal = measure(scan, p, bury)
    original, faces, normals = split_creases(p, f)
    # Retain broad scanned folds without smoothing across a hard break.
    source = source_normal[original]
    align = smoothstep(.48, .92, (source * normals).sum(axis=1))
    normals = unit(normals + source * (.65 * align[:, None]))
    # A fan of many gentle turns can still fold back on its first face.
    # Give a corner its own normal when averaging would point into the stone.
    a, b, c = p[f].transpose(1, 0, 2)
    flat = unit(np.cross(b - a, c - a))
    crease = (normals[faces] * flat[:, None, :]).sum(axis=2) < .12
    original = np.concatenate((original, f[crease]))
    faces[crease] = np.arange(crease.sum()) + len(normals)
    normals = np.vstack((normals, flat[np.nonzero(crease)[0]]))
    if (not all(np.isfinite(v).all() for v in (p, samples, normals))
            or np.max(np.abs(p[:, [0, 2]])) > 1 or not 0 < p[:, 1].max() < 2):
        raise ValueError("Invalid mesh or footprint")
    vertices = np.empty(len(original), VERTEX)
    vertices["p"] = np.rint(p[original] * [UNITS, UNITS, -UNITS])
    vertices["n"] = np.rint(normals * [127, 127, -127])
    vertices["samples"] = np.rint(samples[original] * 255)
    return (struct.pack("<HH", len(vertices), len(faces)) + vertices.tobytes()
            + faces.astype("<u2").tobytes())


def bank(root):
    sources = {name: list(scans(root, name)) for name in sorted({f.source for f in FORMS})}
    data = bytearray([len(FORMS)])
    for form in FORMS:
        scan = orient(form, sources[form.source][form.number - 1])
        height = scan[0][:, 1].max()
        bury = round(height * form.embed * UNITS)
        data.extend(struct.pack("<BH", KINDS.index(form.kind), bury))
        # Weld duplicate UV and normal splits before quadric edge collapses.
        points, index = np.unique(scan[0].round(6), axis=0, return_inverse=True)
        faces = index[scan[1]].astype(np.int32)
        for budget in (form.near, form.far):
            points, faces = fast_simplification.simplify(points, faces, target_count=budget, agg=4.2)
            data.extend(level(scan, points, faces, bury / UNITS))
    return data


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--root", type=Path, default=ROOT)
    parser.add_argument("--out", type=Path, default=HERE / "scans.bin")
    parser.add_argument("--check", action="store_true")
    args = parser.parse_args()
    payload = bank(args.root)
    if args.check:
        if payload != args.out.read_bytes():
            raise SystemExit("Re-import differs from the checked-in mesh bank")
    else:
        args.out.write_bytes(payload)
    print(len(payload), hashlib.sha256(payload).hexdigest())

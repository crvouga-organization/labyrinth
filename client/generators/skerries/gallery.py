"""CPU orthographic study of the shapes and paint, without live bedrock detail or lighting."""
import argparse
import struct
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw, ImageFont

from import_scans import HERE, KINDS, ROOT, UNITS, VERTEX, sample, scans


def render(mesh, yaw, pitch, size, zoom, center, floor=-np.inf, mask=False):
    xyz, faces, normals, colors = mesh
    x = colors / 255
    paint = x * x * (.62 + .38 * x)
    w, h = size
    y, p = np.radians((yaw, pitch))
    s, c = np.sin(y), np.cos(y)
    up = [-s * np.sin(p), np.cos(p), -c * np.sin(p)]
    eye = [s * np.cos(p), np.sin(p), c * np.cos(p)]
    pos = ((xyz - center) @ np.array([[c, 0, -s], up, eye]).T) * zoom + (w / 2, h / 2, 0)
    depth = np.full(w * h, -np.inf)
    pixels = np.full((w * h, 3), (199, 210, 209), np.uint8)
    sun = np.array([-0.61, 0.72, 0.33])
    for start in range(0, len(faces), 4096):
        tri = faces[start:start + 4096]
        screen = pos[tri, :2]
        a, b, d = screen.transpose(1, 2, 0)
        u, v = b - a, d - a
        det = u[0] * v[1] - u[1] * v[0]
        lo = np.maximum(np.ceil(screen.min(axis=1)).astype(int), 0)
        hi = np.minimum(np.floor(screen.max(axis=1)).astype(int), (w - 1, h - 1))
        width, height = np.maximum(hi - lo + 1, 0).T
        count = width * height * (det > 1e-10)
        face = np.repeat(np.arange(len(tri)), count)
        k = np.arange(len(face)) - (count.cumsum() - count)[face]
        x = lo[face, 0] + k % width[face]
        row = lo[face, 1] + k // width[face]
        dx, dy = np.array([x, row]) - a[:, face]
        t = (dx * v[1, face] - dy * v[0, face]) / det[face]
        r = (dy * u[0, face] - dx * u[1, face]) / det[face]
        inside = (t >= 0) & (r >= 0) & (t + r <= 1)
        indices = tri[face[inside]]
        bary = np.column_stack((1 - t - r, t, r))[inside]
        pixel = (x + row * w)[inside]
        z = (pos[indices, 2] * bary).sum(axis=1)
        above = (xyz[indices, 1] * bary).sum(axis=1) >= floor
        np.maximum.at(depth, pixel[above], z[above])
        if mask:
            continue
        visible = above & (depth[pixel] == z)
        indices, bary = indices[visible], bary[visible, :, None]
        n = (normals[indices] * bary).sum(axis=1)
        n /= np.maximum(np.linalg.norm(n, axis=1, keepdims=True), 1e-9)
        rgb = (paint[indices] * bary).sum(axis=1)
        light = (0.35 + 0.14 * n[:, 1:2]) * np.array([0.82, 0.96, 1.08])
        light += np.maximum(n @ sun, 0)[:, None] * (1.08, 0.98, 0.83)
        linear = rgb * light
        srgb = np.where(linear < .0031308, 12.92 * linear, 1.055 * linear ** (1 / 2.4) - .055)
        pixels[pixel[visible]] = np.clip(srgb * 255, 0, 255)
    if mask:
        return np.isfinite(depth)
    return Image.fromarray(pixels.reshape(h, w, 3)[::-1])


def sources(root):
    for path in sorted((HERE / "sources").glob("*.json")):
        for i, (xyz, faces, n, uv, texture) in enumerate(scans(root, path.stem)):
            mesh = (xyz, faces, n, sample(texture, uv))
            center = (xyz.min(axis=0) + xyz.max(axis=0)) / 2
            span = np.ptp(xyz, axis=0)
            scale = min(320 / np.hypot(span[0], span[2]), 204 / span.max())
            title = f"{path.stem}  {i + 1}     {len(faces):,} triangles"
            yield title, [render(mesh, yaw, pitch, (352, 242), scale, center)
                          for yaw, pitch in [(0, 12), (90, 12), (180, 12), (-90, 12), (0, 75)]]


def meshes(path):
    data = path.read_bytes()
    if not data.startswith(b"MILLS001"):
        raise ValueError("Use a baked skerries.pack")
    data = data[8:-32]
    offset = 1
    for number in range(data[0]):
        kind, bury = struct.unpack_from("<BH", data, offset)
        offset += 3
        levels = []
        for _ in range(2):
            count, triangles = struct.unpack_from("<HH", data, offset)
            vertices = np.frombuffer(data, VERTEX, count, offset + 4)
            offset += 4 + VERTEX.itemsize * count
            faces = np.frombuffer(data, "<u2", 3 * triangles, offset).reshape(-1, 3)
            offset += 6 * triangles
            xyz = vertices["p"] * [1., 1., -1.] / UNITS
            n = vertices["n"] * [1., 1., -1.] / 127
            levels.append((xyz, faces, n, vertices["samples"][:, :3].astype(float)))
        yield number, KINDS[kind], bury / UNITS, levels
    assert offset == len(data)


def comparison(path):
    for number, kind, bury, (near, far) in meshes(path):
        height = near[0][:, 1].max()
        title = (f"{number + 1}    {kind}     {len(near[1])} / {len(far[1])} triangles     "
                 f"Front, oblique and rear       Near / far       {height - bury:.2f} m exposed")
        center = (0, (height + bury) / 2, 0)
        scale = min(154, 204 / (height - bury))
        yield title, [render(mesh, yaw, 14, (372, 286), scale, center, bury)
                      for yaw in [0, -60, 175] for mesh in (near, far)]


def survey(path):
    overlaps = []
    for number, kind, bury, levels in meshes(path):
        center = (0, (levels[0][0][:, 1].max() + bury) / 2, 0)
        for pitch in (5, 24):
            for yaw in range(0, 360, 30):
                a, b = [render(level, yaw, pitch, (184, 160), 56, center, bury, mask=True)
                        for level in levels]
                score = np.count_nonzero(a & b) / np.count_nonzero(a | b)
                overlaps.append((score, number + 1, kind, yaw, pitch))
    worst, number, kind, yaw, pitch = min(overlaps)
    median = np.median([row[0] for row in overlaps])
    print(f"{len(overlaps)} near/far silhouettes: median overlap {median:.3%}, "
          f"worst {worst:.3%} for {number} {kind} at yaw {yaw}, elevation {pitch}")
    if worst < .90:
        raise ValueError("Silhouette drift between detail levels")


def sheet(rows, output):
    rows = list(rows)
    w, h = rows[0][1][0].size
    image = Image.new("RGB", (w * len(rows[0][1]), (h + 32) * len(rows)), "#182d37")
    draw = ImageDraw.Draw(image)
    for i, (title, views) in enumerate(rows):
        y = i * (h + 32)
        draw.text((10, y + 6), title, font=ImageFont.load_default(16), fill="#fff4d0")
        for j, view in enumerate(views):
            image.paste(view, (w * j, y + 32))
    output.parent.mkdir(exist_ok=True, parents=True)
    image.save(output)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--root", type=Path, default=ROOT)
    parser.add_argument("--input", type=Path, default=Path(".local/skerries-pack/skerries.pack"))
    parser.add_argument("--sources", action="store_true")
    parser.add_argument("--survey", action="store_true")
    parser.add_argument("--out", type=Path, default=Path(".local/review/skerries.png"))
    args = parser.parse_args()
    if args.survey:
        survey(args.input)
    sheet(sources(args.root) if args.sources else comparison(args.input), args.out)

"""Import the CC0 MakeHuman HM08 facial planes into the offline workshop.

Pass the local OBJ downloaded from SOURCE. No network, editor or third-party
module is needed. The ordinary content bake reads only the compact relief.
"""

from hashlib import sha256
from math import ceil, floor
from pathlib import Path
import struct
import sys

SOURCE = "https://raw.githubusercontent.com/makehumancommunity/makehuman/master/makehuman/data/3dobjs/base.obj"
SHA256 = "8e761e6624b8f54536409135d1636da63b32486a90d4897f84e121d144f6fb4c"
WIDTH, HEIGHT = 65, 137


def raster(depth, a, b, c):
    # Orthographic projection, right half of the face. Ignore the back of
    # the head and the inside of the mouth. The closest visible plane wins.
    xs, ys, zs = zip(a, b, c)
    if max(zs) < 0.85 or max(xs) < 0 or max(ys) < 0 or min(ys) >= HEIGHT:
        return
    dx, dy = b[0] - a[0], b[1] - a[1]
    ex, ey = c[0] - a[0], c[1] - a[1]
    area = dx * ey - dy * ex
    if abs(area) < 1e-8:
        return
    for y in range(max(0, ceil(min(ys))), min(HEIGHT, floor(max(ys)) + 1)):
        for x in range(max(0, ceil(min(xs))), min(WIDTH, floor(max(xs)) + 1)):
            u = ((x - a[0]) * ey - (y - a[1]) * ex) / area
            v = ((y - a[1]) * dx - (x - a[0]) * dy) / area
            if u >= -1e-7 and v >= -1e-7 and u + v <= 1.0000001:
                z = a[2] * (1 - u - v) + b[2] * u + c[2] * v
                # Keep the cavity behind each eyelid out of the projection.
                floor_z = 1.28 if 11 <= x <= 39 and 82 <= y <= 99 else 0.85
                if z >= floor_z:
                    depth[y][x] = max(depth[y][x], round(z * 10_000))


def relief(raw):
    if sha256(raw).hexdigest() != SHA256:
        raise ValueError(f"Unexpected mesh or rights notice. Get the pinned HM08 base from {SOURCE}")
    depth = [[0] * WIDTH for _ in range(HEIGHT)]
    vertices = []
    for line in raw.decode("utf-8").splitlines():
        if line.startswith("v "):
            x, y, z = map(float, line.split()[1:])
            # The original coordinates are decimetres. Sample at 1.25 mm.
            vertices.append((80 * x, 80 * (y - 6.125), z))
        elif line.startswith("g ") and line != "g body":
            break
        elif line.startswith("f "):
            face = [vertices[int(v.split("/")[0]) - 1] for v in line.split()[1:]]
            for b, c in zip(face[1:], face[2:]):
                raster(depth, face[0], b, c)
    # Bridge open lids vertically. Never bake eye holes, lashes or the
    # source expression into the surface under the articulated lids.
    for x in range(WIDTH):
        known = [y for y in range(HEIGHT) if depth[y][x]]
        for lo, hi in zip(known, known[1:]):
            for y in range(lo + 1, hi):
                t = (y - lo) / (hi - lo)
                depth[y][x] = round(depth[lo][x] * (1 - t) + depth[hi][x] * t)
    return b"".join(struct.pack(f"<{WIDTH}H", *row) for row in depth)


if __name__ == "__main__":
    if len(sys.argv) != 2:
        raise SystemExit(f"Download {SOURCE} and run python3 {__file__} path/to/base.obj")
    Path(__file__).with_name("hm08-face.u16").write_bytes(relief(Path(sys.argv[1]).read_bytes()))

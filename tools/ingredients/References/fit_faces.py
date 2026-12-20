"""Measure a neutral head for Labyrinth's fitted transverse sections.

MakeHuman 1.2.0, base.obj. Copyright 2020 Data Collection AB, Joel Palmius
and Jonas Hauquier. The asset header and MakeHuman's bundled asset licence
dedicate this mesh to the public domain under CC0 1.0 Universal. Modification
and redistribution are unrestricted, including commercial use. No software
or third-party assets from MakeHuman are included.

https://raw.githubusercontent.com/makehumancommunity/makehuman/v1.2.0/makehuman/data/3dobjs/base.obj
https://github.com/makehumancommunity/makehuman/blob/v1.2.0/LICENSE.md
https://creativecommons.org/publicdomain/zero/1.0/

Save the referenced OBJ outside the project. From the project root run
    python3 -B tools/ingredients/References/fit_faces.py /path/to/base.obj
Compare stdout with Stations and Sections in Assets/Labyrinth/Motion/Faces.cs.
This is a reference study. It runs independently of the player and workshop.
Only the fitted depths are used. The section positions, cranium, moving eyes,
ears, jaw articulation, hair, pigment and identity adjustments are original.
"""

from hashlib import sha256
from pathlib import Path
import sys


SHA256 = "8e761e6624b8f54536409135d1636da63b32486a90d4897f84e121d144f6fb4c"
STATIONS = (0, 3.2, 6.1, 9.7, 13.6, 18.3, 23, 27.2, 32.4, 37.3, 41, 43)

# Fit the existing neck, jaw hinge, hairline and hat clearances. Each row
# gives height, half-width, rear depth, temple depth and measurement height.
# Heights and depths are in thousandths of standing height.
RINGS = (
    (-60, 10, 28, 33, -62), (-57, 17, 10, 23, -59), (-52, 22, -3, 12, -55),
    (-46, 27, -14, 6, -50), (-41, 31, -18, 2, -45), (-37, 33, -22, 0, -41),
    (-32, 35, -25, -2, -36), (-28, 37, -28, -3, -31), (-24, 38, -34, -4, -26),
    (-22, 39, -39, -4, -23.5), (-20, 39, -43, -3, -21), (-18, 40, -47, -3, -18.5),
    (-15, 40.7, -50, -2, -15), (-12, 41.4, -52, -2, -12), (-7, 42.3, -54, -1, -7),
    (-3, 42.8, -55, 0, -3), (0, 43, -56, 0, 0), (4, 43, -57, 1, 4),
    (8, 43, -58, 1, 8), (11, 43, -59, 1, 11), (15, 43, -59, 1, 15),
    (20, 43.5, -59, 2, 21), (26, 43, -58, 2, 28), (35, 43, -56, 1, 38),
    (44, 39, -52, -1, 49), (53, 32, -45, -2, 61), (60, 24, -36, -3, 69),
    (65, 13, -22, -5, 74.8),
)


def measure(path):
    raw = path.read_bytes()
    if sha256(raw).hexdigest() != SHA256:
        raise SystemExit("Expected the unmodified MakeHuman 1.2.0 base.obj")
    groups = {}
    vertices = [None]  # Positive OBJ indices start at one.
    for line in raw.decode().splitlines():
        if line.startswith("g "):
            group = groups.setdefault(line[2:].strip(), [])
        elif line.startswith("v "):
            vertices.append(tuple(float(v) for v in line.split()[1:]))
        elif line.startswith("f "):
            group.append([int(p.split("/")[0]) for p in line.split()[1:]])

    def points(name):
        return [vertices[i] for i in sorted({i for face in groups[name] for i in face})]

    heights = [y for x, y, z in points("body")]
    scale = 1000 / (max(heights) - min(heights))
    eyes = points("joint-l-eye")
    axis = sum(y for x, y, z in eyes) / len(eyes)
    cornea = max(z for x, y, z in points("helper-l-eye"))

    def local(index):
        x, y, z = vertices[index]
        return x * scale, 4 + (y - axis) * scale, 48.4 + (z - cornea) * scale

    faces = [[local(i) for i in face] for face in groups["body"]]
    return [f for f in faces if any(x >= 0 and y > -80 for x, y, z in f)]


def section(faces, height):
    lines = []
    for face in faces:
        hits = []
        for i, (x, y, z) in enumerate(face):
            a, b, c = face[i - 1]
            if (y > height) != (b > height):
                t = (height - y) / (b - y)
                hits.append((x + t * (a - x), z + t * (c - z)))
        lines.extend(zip(hits[::2], hits[1::2]))

    def depth(u):
        return max(z + (c - z) * (u - x) / (a - x)
                   for (x, z), (a, c) in lines if (x > u) != (a > u))

    return depth


def values(row):
    def literal(v):
        return str(round(v)) if round(v) == v else f"{v:.1f}f"
    return "{ " + ", ".join(literal(v) for v in row) + " }"


def fit(faces):
    print("        static readonly float[] Stations = " + values(STATIONS) + ";")
    print("        static readonly float[,] Sections = {")
    for y, width, rear, side, source_y in RINGS:
        depth = section(faces, source_y)
        face = []
        for column in STATIONS[:-3]:
            x = column * width / STATIONS[-1]
            z = depth(x)
            # The aperture is filled by our separate articulated lids.
            if 9 < x < 28 and z < 40 and abs(y - 4) < 3:
                z = (section(faces, 7.7)(x) + section(faces, 0.3)(x)) / 2
            face.append(round(z, 1))
        # Complete the lateral arc to the prescribed temple without capturing
        # the ear or the separate neck contour in the chin sections.
        cheek = face[-1]
        face.extend(round(side + (cheek - side) * t, 1) for t in (0.79, 0.47, 0))
        print("            " + values([y, width, rear] + face) + ",")
    print("        };")


if __name__ == "__main__":
    if len(sys.argv) != 2:
        raise SystemExit("Provide the path to the unmodified base.obj")
    fit(measure(Path(sys.argv[1])))

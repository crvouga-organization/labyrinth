"""Extract just the exterior joinery used by the offline house compiler.

Quaternius, Medieval Village MegaKit Standard, CC0 1.0. No engine export,
material libraries, textures or build-time downloads. See ../README.md.
"""
import argparse
import hashlib
from pathlib import Path
import shutil
import struct
import urllib.request
import zipfile

HERE = Path(__file__).resolve().parent
ARCHIVE = HERE.parents[3] / ".local/houses/megakit.zip"
URL = "https://opengameart.org/sites/default/files/medieval_village_megakitstandard.zip"
SHA256 = "58c3e1b9713ee85749ade230c36e1195af5d96951435532b4411e993b46387bd"
SOURCES = {
    "License_Standard.txt": "ec6fd5004514cb0515a7dc1065f474644d31698861597b32e1745945ffec71de",
    "OBJ/Window_Roof_Wide.obj": "53406efd81882b774279f2d100f36b4059904e49ffe42f078ac686779404862b",
    "OBJ/Window_Wide_Flat1.obj": "be0b8443717cdc2ba5f7792ae28b0d75fbef52bd04b4f13433f5f4a975844a9e",
    "OBJ/WindowShutters_Wide_Flat_Open.obj": "0746ed78004af705fb25d86b90a833d140260791833974e1ff6ac70254160517",
    "OBJ/Roof_Support2.obj": "1b43ea58d07ecbcd641c84190f7dc5412cf93d70989ab763ed7963d2c9184115",
    "OBJ/Roof_Modular_RoundTiles.obj": "68da0c763430c93778da7c0f5f196ede3eb0f8fd0bea03d8547a1fbd800a5a8e",
}


def verify(path):
    with path.open("rb") as file:
        if hashlib.file_digest(file, "sha256").hexdigest() != SHA256:
            raise ValueError(f"unexpected Standard archive at {path}")


def obj(data):
    # The pinned Blender Wavefront exports use metres and positive v/vt/vn
    # indices. Keep the artist's face order and snap once to signed mm.
    points, faces = [], []
    for line in data.decode("utf-8").splitlines():
        if line.startswith("v "):
            points.append(tuple(round(float(x) * 1000) for x in line.split()[1:]))
        elif line.startswith("usemtl "):
            material = line.split()[1]
        elif line.startswith("f "):
            ids = [int(i.split("/")[0]) for i in line.split()[1:]]
            faces.append((material, min(ids), [points[i - 1] for i in ids]))
    return points, faces


def quad(group, points):
    return struct.pack("<B12h", group, *(v for point in points for v in point))


def extract(data):
    # Keep all five irregular boards and both open-ended knee braces.
    _, faces = obj(data["OBJ/Window_Roof_Wide.obj"])
    yield "awning.bin", b"".join(
        quad(int(mat == "MI_WoodTrim_Wear"), pts) for mat, _, pts in faces
    )
    # The house already cuts its own reveals and fits its own sill. Retain
    # exterior glazing bars and individually set lights behind them.
    _, faces = obj(data["OBJ/Window_Wide_Flat1.obj"])
    sash = bytearray()
    for mat, first, pts in faces:
        if first > 92:
            continue  # outer casing
        bar = 9 <= first <= 32 or 57 <= first <= 72
        if min(p[2] for p in pts) > 0 or bar and max(p[2] for p in pts) > 0:
            sash += quad(int(mat == "MI_WindowGlass"), pts)
    yield "sash.bin", sash
    # Keep the thickness of the folded leaves at grazing angles. Only the
    # backs of the slats at the wall and the beds of the battens are hidden.
    _, faces = obj(data["OBJ/WindowShutters_Wide_Flat_Open.obj"])
    leaves = bytearray()
    for _, first, pts in faces:
        board = (first - 1) // 8 % 5
        a, b, c, _ = pts
        u, v = ([p[i] - a[i] for i in range(3)] for p in (b, c))
        nx, ny, nz = (u[i - 2] * v[i - 1] - u[i - 1] * v[i - 2] for i in range(3))
        if -nz <= max(abs(nx), abs(ny)):
            leaves += quad(board, pts)
    yield "shutters.bin", leaves

    # Measured outline samples, in order along the exposed edge. At game
    # scale the hidden core, underside of the tile and intermediate loops
    # can be omitted. Keep the shoulder and the sweep of the carved knee.
    pts, _ = obj(data["OBJ/Roof_Support2.obj"])
    yield "knee.bin", b"".join(
        struct.pack("<2h", pts[i - 1][2], pts[i - 1][1]) for i in (14, 34, 36, 49, 50)
    )
    pts, _ = obj(data["OBJ/Roof_Modular_RoundTiles.obj"])
    yield "ridge.bin", b"".join(
        struct.pack("<2h", *pts[i - 1][:2]) for i in (3, 7, 11, 15, 1)
    )


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("archive", nargs="?", type=Path, default=ARCHIVE)
    parser.add_argument("--download", action="store_true", help="cache the Standard ZIP if missing")
    parser.add_argument("--check", action="store_true", help="compare without rewriting any parts")
    args = parser.parse_args()
    path = args.archive
    if args.download and not path.exists():
        path.parent.mkdir(parents=True, exist_ok=True)
        tmp = path.with_suffix(".part")
        with urllib.request.urlopen(URL, timeout=120) as src, tmp.open("wb") as dest:
            shutil.copyfileobj(src, dest)
        verify(tmp)
        tmp.replace(path)
    verify(path)
    with zipfile.ZipFile(path) as archive:
        data = {name: archive.read(name) for name in SOURCES}
    for name, digest in SOURCES.items():
        if hashlib.sha256(data[name]).hexdigest() != digest:
            raise ValueError(f"unexpected source {name}")
    for name, part in extract(data):
        target = HERE / name
        if args.check:
            if target.read_bytes() != part:
                raise ValueError(f"stale derivative {name}")
        else:
            target.write_bytes(part)
        print(hashlib.sha256(part).hexdigest(), name, len(part))


if __name__ == "__main__":
    main()

"""Check imported hangings without installing the authoring stack or executing pack code."""
from hashlib import sha256
import json
import math
from pathlib import Path
import re
import struct
import sys

ROOT = Path(__file__).resolve().parents[1] / "client/assets/packs"


def require(ok, reason):
    if not ok:
        raise ValueError(reason)


def check_bake(folder, sources, blob):
    """Verify the exact export inputs and result, without running the recipe."""
    command = f".local/blender/bin/python client/assets/packs/{folder.parent.name}/{folder.name}/bake.py"
    try:
        receipt = json.loads((folder / "bake.json").read_bytes())
    except (OSError, ValueError) as error:
        raise ValueError(f"missing or malformed bake.json. Run {command}") from error
    require(isinstance(receipt, dict) and set(receipt) == {*sources, "model.glb"},
            f"bake.json differs from the declared sources. Check asset.json and run {command}")
    for name in receipt:
        raw = blob if name == "model.glb" else (folder / name).read_bytes()
        require(receipt[name] == sha256(raw).hexdigest(),
                f"{name} changed since the last bake. Run {command}")


def check(folder, anchors=None):
    data = json.loads((folder / "asset.json").read_bytes())
    name = f"{folder.parent.name}.{folder.name}"
    require(data["id"] == name and re.fullmatch(r"[a-z][a-z0-9_]*\.[a-z][a-z0-9_]*", name),
            f"expected unique lowercase id {name}")
    require(data["author"].strip() and data["rights"].strip() and data["sources"],
            "document author, permission and sources")
    for source in data["sources"]:
        path = (folder / source).resolve()
        require(path.is_relative_to(folder.resolve()) and path.is_file(), f"missing local source {source}")
    require(data["unit"] == "m" and data["pivot"] == "top_center", "use metres, origin at the top centre")
    require(data["motion"] in ("wind", "still"), "motion binding must be wind or still")
    require(data["collision"] == "none", "hanging art cannot own a collider")
    require(1 <= len(data["placements"]) <= 8, "expected 1 to 8 anchors")
    blob = (folder / "model.glb").read_bytes()
    require(len(blob) <= 1_048_576, "GLB exceeds 1 MiB")
    magic, version, length, json_length, kind = struct.unpack_from("<4sIII4s", blob)
    require((magic, version, length, kind) == (b"glTF", 2, len(blob), b"JSON"), "expected binary glTF 2")
    end = 20 + json_length
    gltf = json.loads(blob[20:end])
    size, kind = struct.unpack_from("<I4s", blob, end)
    buf = memoryview(blob)[end + 8:]
    require(size == len(buf) and kind == b"BIN\0" and len(gltf["buffers"]) == 1 and
            "uri" not in gltf["buffers"][0], "embed all data in the GLB")
    require(len(gltf["meshes"]) == len(gltf["materials"]) == len(gltf["nodes"]) == 1
            and gltf["nodes"][0]["mesh"] == 0
            and not set(gltf["nodes"][0]).intersection(("translation","scale","rotation","matrix")),
            "apply transforms, export one mesh and one material")
    require(not gltf.get("animations") and not gltf.get("skins"), "unbound animation, use the wind binding")
    primitive, = gltf["meshes"][0]["primitives"]
    require(primitive.get("mode", 4) == 4 and primitive["material"] == 0
            and {"NORMAL","POSITION","TEXCOORD_0"} <= primitive["attributes"].keys(),
            "export indexed triangles with normals, UVs and a bound material")
    attrs = gltf["accessors"]
    indices = attrs[primitive["indices"]]["count"]
    require(0 < indices <= 4096 * 3 and indices % 3 == 0, "exceeds 4096 triangles or invalid indices")
    pos = attrs[primitive["attributes"]["POSITION"]]
    low, high = pos["min"], pos["max"]
    require(abs(high[1]) < .01 and abs(low[0] + high[0]) < .02,
            "origin must be top centre, with Y up")
    dims = [b - a for a, b in zip(low, high)]
    require(len(data["size_m"]) == 3 and all(
        0 < declared <= 3 and abs(measured - declared) <= .035
        for measured, declared in zip(dims, data["size_m"])), f"size_m disagrees with measured {dims}")
    if anchors is None:
        anchors = {}
    for index, anchor in enumerate(data["placements"]):
        x,y,z = anchor
        require(all(map(math.isfinite, anchor)) and y + low[1] >= 2.15,
                "allow 2.15 m clearance under the cloth in the village")
        require(abs(x) < 3.5 and -2 <= z <= 7, "hanging must be in the village lane")
        label = f"{name} placements[{index}]"
        prev = anchors.setdefault(tuple(anchor), label)
        require(label == prev, f"{label} conflicts at {anchor} with {prev}")
    mat = gltf["materials"][0]
    require(mat["name"] == data["material"] and mat.get("doubleSided"), "expected named two-sided cloth")
    texture = mat["pbrMetallicRoughness"]["baseColorTexture"]["index"]
    image = gltf["images"][gltf["textures"][texture]["source"]]
    view = gltf["bufferViews"][image["bufferView"]]
    offset = view.get("byteOffset", 0)
    require(buf[offset:offset + 8] == b"\x89PNG\r\n\x1a\n" and offset + view["byteLength"] <= size,
            "embed the base colour PNG")
    width,height = struct.unpack_from(">II", buf, offset+16)
    require(0 < max(width, height) <= 1024, "texture exceeds 1024 px")
    check_bake(folder, data["sources"], blob)
    return dict(id=name, triangles=indices // 3, instances=len(data["placements"]),
                bytes=len(blob), texture=[width, height])


def main():
    results = []
    anchors = {}
    for manifest in sorted(ROOT.rglob("asset.json")):
        try:
            require(len(manifest.relative_to(ROOT).parts) == 3, "use namespace/name/asset.json")
            results.append(check(manifest.parent, anchors))
        except (KeyError, TypeError, AttributeError, IndexError, ValueError, OSError, struct.error) as error:
            print(f"{manifest}: {error}. Correct or rebake this pack, then run python3 tools/art.py",
                  file=sys.stderr)
            return 1
    if not results:
        print("Missing visual packs under client/assets/packs", file=sys.stderr)
        return 1
    print(json.dumps(results))
    return 0


if __name__ == "__main__":
    sys.exit(main())

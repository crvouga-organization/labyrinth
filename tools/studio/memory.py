#!/usr/bin/env python3
"""memory.py SCENE [WIDTHxHEIGHT [SAMPLES [MAP [SCAN [SKY]]]]]: what an exported scene holds on the graphics card, in MB.

"medium" for the size stands for all that SceneQuality gives that level.

SCENE is the folder shoot.sh leaves under .local/studio/out/NAME/scene. One
camera's own pieces count once, as in play. The frame's targets are worked out
from their formats, not read from a driver, and a driver may pad them.
"""
import collections, json, sys

s = json.load(open(sys.argv[1] + "/scene.json"))
if sys.argv[2:] == ["medium"]: sys.argv[2:] = ["2240x1260", "2", "2048", "512", "1024"]
w, h = map(int, (sys.argv[2] if len(sys.argv) > 2 else "2560x1664").split("x"))
samples, side, scan, sky = (int(sys.argv[i]) if len(sys.argv) > i else d for i, d in ((3, 2), (4, 2048), (5, 1024), (6, 2048)))
BITS = {"rgba8": 32, "srgb8": 32, "bc7": 8, "bc7srgb": 8, "bc5": 8, "bc4": 4, "r8": 8, "r16f": 16, "rg8": 16, "rg16f": 32, "rgba16f": 64, "rgba16h": 64, "rgba32f": 128}
STRIDES = {"corner": 32, "point": 12, **{k: v["stride"] for k, v in s.get("layouts", {}).items()}}


def table(name, rows, least=.05):
    print(f"{name:<38}{sum(rows.values()) / 1e6:8.1f}")
    small = 0
    for k, v in sorted(rows.items(), key=lambda r: -r[1]):
        if v < least * 1e6: small += v
        else: print(f"  {k:<36}{v / 1e6:8.1f}")
    if small: print(f"  {'less than ' + str(least) + ' each':<36}{small / 1e6:8.1f}")
    return sum(rows.values())


# The viewer opens these. The game keeps them in blocks of a byte a texel.
BLOCKS = {"_LabPage", "_LabVein", "_ScanColour", "_ScanSlope"}
textures = collections.Counter()
for t in s["textures"]:
    if t.get("cam", 0): continue
    if t["name"] in ("_LabSkin", "_LabGrain"): t["w"], t["h"] = min(scan, t["w"]), min(scan, t["h"])
    whole = t["w"] * t["h"] * t["layers"] * (8 if t["name"] in BLOCKS else BITS[t["format"]]) / 8
    chain = t["generate"] or t["mips"] > 1
    textures[f"{t['name']} {'bc7' if t['name'] in BLOCKS else t['format']} {t['w']}x{t['h']}" + (f"x{t['layers']}" if t["layers"] > 1 else "")] += whole * (1 if not chain else 8 / 7 if t["kind"] == "3d" else 4 / 3)
meshes = collections.Counter()
for m in s["meshes"]:
    if m.get("cam", 0): continue
    corners = m["vb"] / STRIDES.get(m.get("layout", "corner"), 32)
    far = "far levels" if m.get("at", [0])[0] > 0 else None
    meshes[far or m["name"].split(" ")[0]] += m["vb"] + m["count"] * (4 if corners > 65535 else 2)
# As Presentation.cs sets the pipeline up: 8 bits a channel, no depth texture.
frame, texel = {}, w * h
if samples > 1: frame[f"colour and depth, {samples} samples"] = texel * samples * 8
frame["colour, resolved" if samples > 1 else "colour and depth"] = texel * (4 if samples > 1 else 8)
frame["canvas and the copy the page shows"] = texel * 4 * 2
frame[f"sky, {sky}x{sky * 3 // 8}, 8 bytes, twice"] = sky * sky * 3 // 8 * 8 * 2 * 4 / 3
frame[f"shadow map {side}, 2 bytes"] = side * side * 2
total = table("textures", textures) + table("meshes", meshes) + table(f"frame at {w}x{h}, {samples} samples", frame)
print(f"{'all':<38}{total / 1e6:8.1f}")

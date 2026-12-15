"""Check the resolved deployment graph as well as manifest edges, including optional paths."""
import json
import pathlib
import subprocess
import sys

ROOT = pathlib.Path(__file__).resolve().parents[1]
EDGES = {
    "wire": "serde blake3",
    "domain": "wire serde serde_json",
    # The checkpoint stores exact Rapier contact bytes and references
    # immutable rock geometry in the matching compiled release.
    "physics": "wire rapier3d serde bincode",
    "sim": "domain wire physics serde bincode blake3 scenario",
    "server": "sim wire net getrandom serde bincode scenario cartography",
    "cartography": "lab-paint wire serde bincode blake3",
    "net": "wire tungstenite serde bincode rustls blake3 flate2",
    "scenario": "wire",
    "tools": "wire net scenario domain sim server serde serde_json bincode",
    "lab-paint": "wire glam serde bincode blake3",
    "client": "lab-paint wire net scenario bevy cpal serde serde_json bincode",
    "houses": "wire bincode blake3",
}
def edge(owner, dep, kind):
    allowed = EDGES[owner].split()
    if dep not in allowed or (owner in ("sim","server") and dep == "scenario" and kind != "dev"):
        raise ValueError(f"forbidden dependency {owner} -> {dep} ({kind})")

def headless(path):
    name = path[-1]
    # Only the explicit seed compiler needs CPU vertex types and bank codecs.
    # Continue walking every dependency below it to reject rendering/audio.
    if name == "lab-paint" and path[-2:] == ["cartography", "lab-paint"]:
        return
    if name.startswith(("bevy", "wgpu", "winit", "cpal", "rodio", "kira", "alsa", "image", "naga")) or name in ("client", "houses", "lab-paint"):
        raise ValueError(f"render/audio in headless graph {' -> '.join(path)}")

def check():
    meta = json.loads(subprocess.check_output(["cargo", "metadata", "--locked", "--format-version", "1"], cwd=ROOT))
    packages = {p["id"]: p for p in meta["packages"]}
    for member in meta["workspace_members"]:
        pkg = packages[member]
        for dep in pkg["dependencies"]:
            edge(pkg["name"], dep["name"], dep["kind"])
    graph = {n["id"]: n["deps"] for n in meta["resolve"]["nodes"]}
    visited = set()
    def visit(node, path):
        if node in visited:
            return
        visited.add(node)
        path = path + [packages[node]["name"]]
        headless(path)
        for d in graph[node]:
            if any(k["kind"] != "dev" for k in d["dep_kinds"]):
                visit(d["pkg"], path)
    for member in meta["workspace_members"]:
        if packages[member]["name"] in ("server", "tools"):
            visit(member, [])
    for negative in (lambda: edge("server", "scenario", None), lambda: edge("sim", "scenario", None), lambda: edge("client","houses","build"), lambda: edge("domain", "physics", None), lambda: headless(["server","wrapper","wgpu-core"])):
        try:
            negative()
        except ValueError:
            continue
        raise RuntimeError("negative control passed unexpectedly")
    print(json.dumps({"headless_packages": len(visited), "negative_controls": 5}))

if __name__ == "__main__":
    if "--forbidden" in sys.argv:
        edge("client", "sim", None)
    check()

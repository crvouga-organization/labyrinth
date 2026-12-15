import json
from pathlib import Path
import shutil
import tempfile
import unittest

import art


class Hanging(unittest.TestCase):
    def test_stale_bake(self):
        with tempfile.TemporaryDirectory() as work:
            pack = Path(work) / "brook/flight"
            shutil.copytree(art.ROOT / "brook/flight", pack)
            for name in ["cloth.svg", "bake.py", "model.glb"]:
                with self.subTest(name=name):
                    path = pack / name
                    raw = path.read_bytes()
                    # A valid GLB from a different export still passes structural checks.
                    changed = raw.replace(b"Fly", b"Sky", 1) if name == "model.glb" else raw + b"\n"
                    self.assertNotEqual(changed, raw)
                    path.write_bytes(changed)
                    with self.assertRaisesRegex(ValueError, rf"{name} changed.*brook/flight/bake.py"):
                        art.check(pack)
                    path.write_bytes(raw)
            receipt = pack / "bake.json"
            receipt.unlink()
            with self.assertRaisesRegex(ValueError, "bake.json.*brook/flight/bake.py"):
                art.check(pack)

    def test_two_contributors_cannot_fill_one_socket(self):
        anchors = {}
        source = art.ROOT / "brook/flight"
        art.check(source, anchors)
        with tempfile.TemporaryDirectory() as work:
            other = Path(work) / "uphill/poppy"
            shutil.copytree(source, other)
            meta = other / "asset.json"
            meta.write_text(meta.read_text().replace("brook.flight", "uphill.poppy"))
            with self.assertRaisesRegex(ValueError, r"uphill.poppy.*brook.flight"):
                art.check(other, anchors)

    def test_flight(self):
        folder = art.ROOT / "brook/flight"
        self.assertEqual(art.check(folder)["triangles"], 1408)
        with tempfile.TemporaryDirectory() as work:
            copy = Path(work) / "brook/flight"
            shutil.copytree(folder, copy)
            meta = copy / "asset.json"
            base = json.loads(meta.read_text())
            for key, value in {
                "unit":"cm", "pivot":"floor", "motion":"unbound", "collision":"blocker",
                "material":"Missing", "rights":"", "sources":["lost.svg"], "size_m":[1,1,1],
                "placements":[[0,1,5]], "id":"other.item",
            }.items():
                with self.subTest(key=key):
                    meta.write_text(json.dumps({**base, key:value}))
                    with self.assertRaises(ValueError):
                        art.check(copy)
            meta.write_text(json.dumps(base))
            mesh = copy / "model.glb"
            raw = mesh.read_bytes()
            for bad, reason in [(raw.replace(b"PNG", b"BAD"), "embed the base colour PNG"),
                                (raw + bytes(1024**2), "GLB exceeds 1 MiB")]:
                mesh.write_bytes(bad)
                with self.assertRaisesRegex(ValueError, reason):
                    art.check(copy)


if __name__ == "__main__":
    unittest.main()

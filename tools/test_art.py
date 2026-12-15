import json
from pathlib import Path
import shutil
import tempfile
import unittest

import art


class Hanging(unittest.TestCase):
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
            for bad in [raw.replace(b"PNG", b"BAD"), raw + bytes(1024**2)]:
                mesh.write_bytes(bad)
                with self.assertRaises(ValueError):
                    art.check(copy)


if __name__ == "__main__":
    unittest.main()

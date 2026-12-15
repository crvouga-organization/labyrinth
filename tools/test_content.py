"""Cheap release and cache integrity checks. Never call a generator in this suite."""
import copy
import json
from pathlib import Path
import shutil
import tempfile
import unittest
from unittest.mock import patch
import zipfile

import content


class Catalogue(unittest.TestCase):
    def test_list_matches_the_build_order(self):
        specs = content.recipes()
        with patch("sys.argv", ["content.py", "list"]), patch("builtins.print") as output:
            content.main()
        names = json.loads(output.call_args.args[0])
        self.assertEqual(names, list(specs))
        for name, spec in specs.items():
            for parent in spec.get("requires", []):
                self.assertLess(names.index(parent), names.index(name))


class Content(unittest.TestCase):
    def setUp(self):
        tmp = tempfile.TemporaryDirectory()
        self.addCleanup(tmp.cleanup)
        self.root = Path(tmp.name)
        self.current = self.root / "banks"
        shutil.copytree(content.BUNDLED, self.current)
        self.specs = content.recipes()
        self.houses = self.specs["houses"]

    def test_wrong_bytes_size_and_inputs(self):
        payload = self.current / "houses.pack"
        raw = payload.read_bytes()
        payload.write_bytes(raw[:-1] + bytes([raw[-1] ^ 1]))
        with self.assertRaises(ValueError):
            content.check(self.houses, self.current)
        payload.write_bytes(raw)
        changed = copy.deepcopy(self.houses)
        changed["version"] += 1
        with self.assertRaises(ValueError):
            content.check(changed, self.current)
        with self.assertRaises(ValueError):
            content.receipt(dict(self.houses, limit=100), "input", raw)

    def test_cache_is_local_to_the_compiler_graph(self):
        root = {"name": "workshop", "version": "1", "dependencies": ["codec 2"]}
        rows = [root, {"name": "codec", "version": "1"}, {"name": "codec", "version": "2"}]
        meta = {"workspace": {"package": {}, "resolver": "2", "dependencies": {}}}
        def key():
            return content.encode(content.dependencies("workshop", {"package": rows}, meta))
        original = key()
        rows[1]["checksum"] = "other version"
        rows.append({"name": "renderer", "version": "8"})
        self.assertEqual(original, key())
        rows[2]["checksum"] = "active version"
        self.assertNotEqual(original, key())

    def test_topology_tracks_real_dependencies_and_rejects_cycles(self):
        specs = {"paths": {"requires": ["town", "rain"]},
                 "town": {"requires": ["rain"]}, "rain": {}}
        self.assertEqual(list(content.ordered(specs)), ["rain", "town", "paths"])
        specs["rain"]["requires"] = ["paths"]
        with self.assertRaisesRegex(ValueError, "cycle"):
            content.ordered(specs)
        del specs["rain"]
        with self.assertRaisesRegex(ValueError, "town requires missing content domain rain"):
            content.ordered(specs)

    def test_only_a_change_to_consumed_bytes_invalidates_a_downstream_pack(self):
        spec = dict(self.houses, requires=["basin"])
        first = content.key(spec, self.current)
        (self.current / "basin.json").write_text("updated compiler provenance")
        self.assertEqual(first, content.key(spec, self.current))
        (self.current / "basin.pack").write_bytes(b"different river")
        self.assertNotEqual(first, content.key(spec, self.current))

    def test_cache_is_verified_and_never_runs_on_a_hit(self):
        receipt = content.check(self.houses, self.current)
        cache = self.root / "cache"
        payload = (self.current / "houses.pack").read_bytes()
        obj = cache / "objects" / receipt["sha256"]
        content.write(obj, payload)
        content.write(cache / "inputs" / receipt["inputs"], receipt["sha256"].encode())
        with patch.object(content.subprocess, "run", side_effect=RuntimeError("cache miss")) as run:
            content.bake(self.houses, self.root / "stage", cache)
            run.assert_not_called()
            obj.write_bytes(payload[:-1])
            with self.assertRaisesRegex(RuntimeError, "cache miss"):
                content.bake(self.houses, self.current, cache)

    def test_release_fresh_checkout_version_and_mixed_objects(self):
        for dest in ["runner-a", "runner-b"]:
            content.bundle(self.specs, self.current, None, self.root / dest)
        name = next((self.root / "runner-a").glob("*.zip")).name
        path = self.root / "runner-a" / name
        self.assertEqual(path.read_bytes(), (self.root / "runner-b" / name).read_bytes())
        with zipfile.ZipFile(path) as archive:
            archive.extractall(self.root / "installed")
        content.verify_release(self.specs, self.root / "installed")
        index = self.root / "installed" / "release.json"
        data = json.loads(index.read_text())
        del data["packs"]["houses"]
        index.write_text(json.dumps(data))
        with self.assertRaises(ValueError):
            content.verify_release(self.specs, self.root / "installed")
        with self.assertRaises(ValueError):
            content.bundle(self.specs, self.current, "../escape", self.root)


if __name__ == "__main__":
    unittest.main()

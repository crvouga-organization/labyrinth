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
            content.bundle(self.specs, self.current, "brook-1", self.root / dest)
        name = "labyrinth-brook-1.zip"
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

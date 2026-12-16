"""Check build input coverage and package bytes independently of Unity receipts."""

import hashlib
import os
from pathlib import Path
import tempfile
import unittest
from unittest.mock import patch

from .build import Checkout, content_digest, content_files, git
from .package import file_digest, package_digest


class BuildInputTests(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.root = Path(temp.name).resolve()

    def test_uncommitted_bake_and_builder_inputs_block_launch(self):
        with patch.dict(os.environ, {"HOME": str(self.root)}):
            git(self.root, "init", "--quiet", "--template=")
            git(self.root, "-c", "user.name=Test", "-c", "user.email=test@example.invalid",
                "-c", "commit.gpgsign=false", "commit", "--quiet", "--allow-empty", "-m", "Test")
            for directory in ("Assets", "Packages", "ProjectSettings", "tools/ingredients", "migration/catalogue", "migration/headless"):
                changed = self.root / directory / "input.txt"
                changed.parent.mkdir(parents=True)
                changed.write_text("uncommitted")
                with self.subTest(directory=directory), self.assertRaisesRegex(ValueError, "build inputs"):
                    Checkout.inspect(self.root)
                changed.unlink()

    def test_both_index_digests_required_in_recipe(self):
        trees = {name: "1" * 40 for name in ("Assets", "Packages", "ProjectSettings")}
        recipe = {"format": 1, "trees": trees, "islands.index": "2" * 64, "reusable": "3" * 64}
        before = content_digest(recipe, trees)
        for field in ("islands.index", "reusable"):
            self.assertNotEqual(before, content_digest({**recipe, field: "4" * 64}, trees))
            for invalid in (None, 42, "", "unavailable", "a" * 63, "A" * 64, "z" * 64):
                with self.subTest(field=field, invalid=invalid), self.assertRaisesRegex(ValueError, field):
                    content_digest({**recipe, field: invalid}, trees)
            with self.assertRaisesRegex(ValueError, field):
                content_digest({key: value for key, value in recipe.items() if key != field}, trees)

    def make_streaming_assets(self):
        # Exercise hashing on arbitrary bytes, without building a catalogue or a player.
        streaming = self.root / "StreamingAssets"
        islands = streaming / "Labyrinth/islands.index"
        ingredients = streaming / "Ingredients/ingredients.index"
        for index in (islands, ingredients):
            index.parent.mkdir(parents=True)
            index.write_bytes(index.name.encode("ascii"))
        for number in range(11):
            data = bytes([number])
            name = hashlib.sha256(data).hexdigest() + ".ingredient"
            (ingredients.parent / name).write_bytes(data)
        recipe = {"islands.index": file_digest(islands), "reusable": file_digest(ingredients)}
        return recipe, islands, ingredients, next(ingredients.parent.glob("*.ingredient"))

    def test_validate_indexes_and_payloads_in_one_hash_pass(self):
        recipe, islands, ingredients, payload = self.make_streaming_assets()
        original = package_digest(self.root)
        with patch(f"{file_digest.__module__}.file_digest", wraps=file_digest) as digest:
            expected = content_files(self.root, recipe)
            self.assertEqual(original, package_digest(self.root, expected_files=expected))
            self.assertEqual(digest.call_count, 13)
        for path in (islands, ingredients, payload):
            with self.subTest(file=path.name):
                data = path.read_bytes()
                path.write_bytes(data + b"changed")
                with self.assertRaisesRegex(ValueError, "digest mismatch"):
                    package_digest(self.root, expected_files=content_files(self.root, recipe))
                path.unlink()
                with self.assertRaises(ValueError):
                    package_digest(self.root, expected_files=content_files(self.root, recipe))
                path.write_bytes(data)

    def test_reject_unexpected_or_linked_ingredient_files(self):
        recipe, _, ingredients, payload = self.make_streaming_assets()
        extra = ingredients.parent / ("0" * 64 + ".ingredient")
        extra.write_bytes(b"unexpected")
        with self.assertRaisesRegex(ValueError, "eleven"):
            content_files(self.root, recipe)
        extra.unlink()
        renamed = payload.rename(ingredients.parent / "other.ingredient")
        with self.assertRaisesRegex(ValueError, "name"):
            content_files(self.root, recipe)
        renamed.rename(self.root / "actual")
        payload.symlink_to("../../actual")
        with self.assertRaisesRegex(ValueError, "regular file"):
            package_digest(self.root, expected_files=content_files(self.root, recipe))


if __name__ == "__main__":
    unittest.main()

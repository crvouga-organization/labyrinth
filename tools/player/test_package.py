import os
from pathlib import Path
import shutil
import tempfile
import unittest

from .package import package_digest


class PackageDigestTests(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.root = Path(temp.name) / "Player"
        self.root.mkdir()
        self.player = self.root / "Labyrinth"
        self.player.write_bytes(b"executable")
        self.player.chmod(0o755)
        self.data = self.root / "Data" / "islands.index"
        self.data.parent.mkdir()
        self.data.write_bytes(b"islands")

    def test_relocatable_and_independent_of_timestamps(self):
        before = package_digest(self.root)
        copy = shutil.copytree(self.root, self.root.with_name("Second"))
        os.utime(copy / "Labyrinth", (1, 1))
        self.assertEqual(before, package_digest(copy))

    def test_every_file_its_name_and_executable_bit_matter(self):
        first = package_digest(self.root)
        self.data.write_bytes(b"Islands")
        changed = package_digest(self.root)
        self.data.rename(self.data.with_name("index"))
        renamed = package_digest(self.root)
        self.player.chmod(0o644)
        self.assertEqual(len({first, changed, renamed, package_digest(self.root)}), 4)

    def test_framework_links_must_be_relative_and_resolve_inside(self):
        link = self.root / "Current"
        link.symlink_to("Data")
        before = package_digest(self.root)
        link.unlink()
        link.symlink_to("Labyrinth")
        self.assertNotEqual(before, package_digest(self.root))
        outside = self.root.parent / "payload"
        outside.write_bytes(b"other")
        for target in ("../payload", self.data, "missing"):
            link.unlink()
            link.symlink_to(target)
            with self.subTest(target=target), self.assertRaises((ValueError, OSError)):
                package_digest(self.root)

    def test_reject_empty_tree_linked_root_and_special_files(self):
        alias = self.root.with_name("Alias")
        alias.symlink_to(self.root)
        with self.assertRaises(ValueError):
            package_digest(alias)
        self.data.unlink()
        self.player.unlink()
        with self.assertRaises(ValueError):
            package_digest(self.root)
        os.mkfifo(self.player)
        with self.assertRaises(ValueError):
            package_digest(self.root)


if __name__ == "__main__":
    unittest.main()

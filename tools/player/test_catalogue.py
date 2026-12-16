"""Tiny page contents for packaging tests. Only the LABIDX02 page table is decoded here."""

from hashlib import sha256
from pathlib import Path
import struct
import tempfile
import unittest

from .build import catalogue_files
from .package import file_digest, package_digest


def make_catalogue(folder):
    folder.mkdir(parents=True, exist_ok=True)
    seeds = (*range(37), 2**64 - 1)
    data = bytearray(struct.pack("<8sQI32si", b"LABIDX02", 0, 1, bytes(32), len(seeds)))
    for seed in seeds:
        page = struct.pack("<Q", seed)
        (folder / f"{seed}.island").write_bytes(page)
        data.extend(struct.pack("<Qi32s", seed, len(page), sha256(page).digest()))
    data.extend(b"inert settlement records")
    data.extend(sha256(data).digest())
    (folder / "islands.index").write_bytes(data)
    return sha256(data).hexdigest()


class CatalogueTests(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.folder = Path(temp.name).resolve()
        self.index = self.folder / "islands.index"
        self.digest = make_catalogue(self.folder)

    def test_every_page_is_required_including_unsigned_maximum(self):
        expected = catalogue_files(self.folder, self.digest)
        self.assertEqual(len(expected), 39)
        self.assertEqual(package_digest(self.folder), package_digest(self.folder, expected_files=expected))
        last = self.folder / "18446744073709551615.island"
        last.write_bytes((self.folder / "0.island").read_bytes())
        with self.assertRaisesRegex(ValueError, "digest mismatch"):
            package_digest(self.folder, expected_files=catalogue_files(self.folder, self.digest))
        last.unlink()
        with self.assertRaisesRegex(ValueError, "island page"):
            catalogue_files(self.folder, self.digest)

    def test_reject_malformed_tables_even_with_new_outer_hash(self):
        body = self.index.read_bytes()[:-32]
        for reason, offset, value in [
                ("format", 0, b"LABIDX01"), ("unknown first", 8, struct.pack("<Q", 9876)),
                ("revision", 16, bytes(4)), ("single page", 52, struct.pack("<i", 1)),
                ("excessive count", 52, struct.pack("<i", 129)), ("duplicate", 100, bytes(8)),
                ("negative size", 64, struct.pack("<i", -1)), ("large page", 64, struct.pack("<i", 13 << 20))]:
            damaged = body[:offset] + value + body[offset + len(value):]
            self.index.write_bytes(damaged + sha256(damaged).digest())
            with self.subTest(reason=reason), self.assertRaises(ValueError):
                catalogue_files(self.folder, file_digest(self.index))
        for data in (b"", body + bytes(32), body[:120] + sha256(body[:120]).digest(), bytes((2 << 20) + 1)):
            self.index.write_bytes(data)
            with self.assertRaises(ValueError):
                catalogue_files(self.folder, file_digest(self.index))

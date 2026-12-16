"""Private server handoff using only the room stager's inert package fixture."""

from contextlib import redirect_stdout
from dataclasses import replace
import io
import json
from pathlib import Path
import tarfile
import tempfile
import unittest
from unittest.mock import patch

import bundle
import receive
import test_server_image
from player.build import receipt_path
from player.package import file_digest, package_digest


class Recovery(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        fixture = test_server_image.ServerImage()
        with patch.object(receive.server_image, "HERE", Path(temp.name).resolve()):
            fixture.setUp()
        self.addCleanup(fixture.doCleanups)
        # Exercise both legitimate relative links and the executable mode.
        (fixture.server / "runtime").symlink_to("UnityPlayer.so")
        fixture.record["packageSha256"] = package_digest(fixture.server)
        builds = fixture.root / "Builds"
        builds.mkdir()
        self.packaged = fixture.server.rename(builds / "Server")
        pointer = receipt_path(fixture.root, "server")
        pointer.parent.mkdir(parents=True)
        pointer.write_text(json.dumps(fixture.record))
        self.sha = fixture.source.revision
        with patch("player.build.git", return_value=self.sha), redirect_stdout(io.StringIO()):
            self.archive, self.receipt = bundle.package(fixture.source, "server", self.sha, fixture.root)
        self.artifact = fixture.root / "validation"
        self.source = replace(fixture.source, root=fixture.root / "clean")
        self.source.root.mkdir()
        self.server = self.source.root / "Builds/Server"
        self.record = receipt_path(self.source.root, "server")

    def restore(self):
        receive.restore(self.source, self.artifact, self.sha, self.archive, self.receipt)

    def test_successful_handoff_is_stagable_and_cannot_replace_a_build(self):
        self.restore()
        self.assertEqual(file_digest(self.record), self.receipt)
        self.assertEqual((self.server / "runtime").readlink(), Path("UnityPlayer.so"))
        self.assertTrue((self.server / "LabyrinthServer").stat().st_mode & 0o100)
        context, job = receive.server_image.stage(self.source, self.server, self.record, self.source.root / "stage")
        self.assertEqual(package_digest(context / "Server"), job["packageSha256"])
        with self.assertRaises(ValueError):
            self.restore()

    def test_each_digest_and_clean_revision_must_match_before_extraction(self):
        for source, sha, archive, receipt in [
            (self.source, "e" * 40, self.archive, self.receipt),
            (replace(self.source, dirty=True), self.sha, self.archive, self.receipt),
            (replace(self.source, packages="f" * 64), self.sha, self.archive, self.receipt),
            (self.source, self.sha, "", self.receipt),
            (self.source, self.sha, self.archive, "0" * 64),
        ]:
            with patch.object(receive, "extract") as extract, self.assertRaises(ValueError):
                receive.restore(source, self.artifact, sha, archive, receipt)
            extract.assert_not_called()
        self.assertFalse(self.server.exists())
        self.assertFalse(self.record.exists())

    def test_valid_transfer_hashes_cannot_authorize_another_package(self):
        record = self.artifact / "receipt.json"
        job = json.loads(record.read_bytes())
        for changed in (dict(release=True), dict(archiveSha256="0" * 64), dict(burstLibraries=[]),
                        dict(packageSha256="0" * 64), dict(unexpected="field")):
            record.write_text(json.dumps(dict(job, **changed)))
            self.receipt = file_digest(record)
            with self.subTest(change=changed), self.assertRaises(ValueError):
                self.restore()
            self.assertFalse(self.server.exists())
            self.assertFalse(self.record.exists())

    def test_rehashed_handoff_cannot_install_a_server_with_invalid_native_metadata(self):
        metadata = self.packaged / "LabyrinthServer_Data/il2cpp_data/Metadata/global-metadata.dat"
        metadata.write_bytes(b"invalid")
        archive = self.artifact / "player.tar.gz"
        record = self.artifact / "receipt.json"
        with tarfile.open(archive, "w:gz") as stream:
            stream.add(self.packaged, arcname="Server", filter=bundle.clean_member)
        job = dict(json.loads(record.read_bytes()), archiveSha256=file_digest(archive),
                   packageSha256=package_digest(self.packaged))
        record.write_text(json.dumps(job, sort_keys=True) + "\n")
        # The real builder pins stop replacement before extraction. Even a
        # separately pinned malformed product must fail its runtime checks.
        with patch.object(receive, "extract") as extract, self.assertRaisesRegex(ValueError, "handoff digest"):
            self.restore()
        extract.assert_not_called()
        with self.assertRaisesRegex(ValueError, "IL2CPP metadata"):
            receive.restore(self.source, self.artifact, self.sha, file_digest(archive), file_digest(record))
        self.assertFalse(self.server.exists())
        self.assertFalse(self.record.exists())

    def test_unsafe_entries_cannot_write_outside_the_server(self):
        for name, kind, link in [
            ("Server/../other", tarfile.REGTYPE, ""),
            ("Linux/player", tarfile.REGTYPE, ""),
            ("Server/file", tarfile.LNKTYPE, "Server/other"),
            ("Server/device", tarfile.FIFOTYPE, ""),
            ("Server/out", tarfile.SYMTYPE, "../other"),
            ("Server/out", tarfile.SYMTYPE, "/tmp"),
            ("Server/editor.log", tarfile.REGTYPE, ""),
        ]:
            archive = self.artifact / "bad.tar.gz"
            with tarfile.open(archive, "w:gz") as stream:
                root = tarfile.TarInfo("Server")
                root.type = tarfile.DIRTYPE
                stream.addfile(root)
                member = tarfile.TarInfo(name)
                member.type, member.linkname = kind, link
                stream.addfile(member)
            with tempfile.TemporaryDirectory(dir=self.source.root) as tmp:
                with self.subTest(name=name, link=link), self.assertRaises(ValueError):
                    receive.extract(archive, Path(tmp))
                self.assertFalse((Path(tmp) / "other").exists())

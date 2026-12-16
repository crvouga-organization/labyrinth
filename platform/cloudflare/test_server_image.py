"""Only generated headers, package trees and receipts. No native code runs."""

import copy
from hashlib import sha256
import json
from pathlib import Path
import tempfile
import unittest

import server_image as image


class ServerImage(unittest.TestCase):
    def setUp(self):
        scratch = image.HERE / "target"
        scratch.mkdir(mode=0o700, exist_ok=True)
        work = tempfile.TemporaryDirectory(dir=scratch)
        self.addCleanup(work.cleanup)
        self.root = Path(work.name)
        self.target = self.root / "contexts"
        self.server = self.root / "Server"
        self.receipt = self.root / "server.json"
        self.source = image.Source("a" * 40, dict.fromkeys(image.TREES, "b" * 40), "c" * 64, "6000.7.0f1")
        self.data = self.server / "LabyrinthServer_Data"
        self.collection = self.data / "StreamingAssets/Labyrinth"
        self.collection.mkdir(parents=True)
        (self.collection / "islands.index").write_bytes(b"fixture index")
        for seed in ("0", "18446744073709551615"):
            (self.collection / (seed + ".island")).write_bytes(seed.encode())
        self.managed = self.data / "Managed"
        self.managed.mkdir()
        self.names = ["Labyrinth.Simulation", "Labyrinth.Session"]
        for name in self.names:
            (self.managed / (name + ".dll")).write_bytes(name.encode())
        header = b"\x7fELF\x02\x01" + bytes(12) + b"\x3e\x00" + b"synthetic"
        self.product = self.server / "LabyrinthServer"
        self.product.write_bytes(header)
        self.product.chmod(0o755)
        (self.server / "UnityPlayer.so").write_bytes(header)
        self.library = self.data / "Plugins/x86_64/lib_burst_generated.so"
        self.library.parent.mkdir(parents=True)
        self.library.write_bytes(header)
        inputs = {"format": 1, "trees": self.source.trees, "reusable": "validation-only:missing",
                  "islands.index": image.file_digest(self.collection / "islands.index")}
        identity = {"id": 0, "revision": self.source.revision, "protocol": 14, "generator": 2, "schema": 1,
                    "content": sha256(json.dumps(inputs, sort_keys=True, separators=(",", ":")).encode()).hexdigest()}
        build = dict(platform="StandaloneLinux64", subtarget="Server", editor=self.source.editor, backend="Mono2x",
                     output="Builds/Server/LabyrinthServer", release=False, hz=30, protocol=14, generator=2, schema=1,
                     assemblies=self.names, size=100, unityBuildId="d" * 32)
        self.record = dict(job="server", release=False, build=build, identity=identity, contentInputs=inputs,
                           revision=self.source.revision, packagesSha256=self.source.packages, image="sha256:" + "e" * 64,
                           executableSha256=image.file_digest(self.product), packageSha256=image.package_digest(self.server))
        self.receipt.write_text(json.dumps(self.record))

    def stage(self):
        return image.stage(self.source, self.server, self.receipt, self.target)[0]

    def test_complete_private_context_and_immutable_retry(self):
        first = self.stage()
        self.assertEqual({"Server", "Dockerfile", ".dockerignore"}, {p.name for p in first.iterdir()})
        self.assertEqual((first / ".dockerignore").read_text().splitlines(), ["*", "!Server/", "!Server/**"])
        docker = (first / "Dockerfile").read_text()
        self.assertRegex(docker, r"^FROM --platform=linux/amd64 ubuntu:\d+\.\d+@sha256:[0-9a-f]{64}\n")
        self.assertIn("COPY Server/ ./", docker)
        self.assertIn("USER 65534:65534\nEXPOSE 8080", docker)
        self.assertEqual(json.loads(docker.split("ENTRYPOINT ")[1]), [
            "/opt/labyrinth/LabyrinthServer", "-batchmode", "-nographics", "-noaudio", "-logFile", "-"])
        self.assertNotIn("LABYRINTH_SEED", docker)
        self.assertEqual(image.package_digest(first / "Server"), self.record["packageSha256"])
        self.assertEqual(self.stage(), first)
        self.library.write_bytes(b"changed native library")
        with self.assertRaisesRegex(ValueError, "digest"):
            self.stage()
        self.assertEqual(image.package_digest(first / "Server"), self.record["packageSha256"])
        self.assertEqual([first], list(self.target.iterdir()))

    def test_package_and_context_must_both_be_intact(self):
        first = self.stage()
        (first / "Server/UnityPlayer.so").unlink()
        with self.assertRaisesRegex(ValueError, "digest"):
            self.stage()
        (first / "Dockerfile").write_text("different recipe")
        with self.assertRaisesRegex(ValueError, "context"):
            self.stage()

    def test_no_staging_for_a_different_receipt(self):
        for group, field, value in [
                (None, "job", "linux"), (None, "revision", "1" * 40), (None, "packagesSha256", "0" * 64),
                ("identity", "id", 1), ("identity", "content", "1" * 64), ("identity", "revision", "d" * 40),
                ("identity", "protocol", 13), ("identity", "schema", True), ("identity", "generator", 3),
                ("contentInputs", "trees", {}), ("build", "subtarget", "Player"), ("build", "backend", "IL2CPP"),
                ("build", "release", True), ("build", "protocol", 15), ("build", "schema", 2),
                ("build", "generator", 1), ("build", "hz", 60), ("build", "assemblies", ["Labyrinth.Session"]),
                ("build", "assemblies", self.names + ["Labyrinth.Rendering"])]:
            with self.subTest(group=group, field=field):
                changed = copy.deepcopy(self.record)
                (changed[group] if group else changed)[field] = value
                self.receipt.write_text(json.dumps(changed))
                with self.assertRaises(ValueError):
                    self.stage()
                self.assertFalse(self.target.exists())

    def test_reject_incomplete_or_wrong_product_even_with_updated_package_digest(self):
        for path, change in [(self.product, None), (self.server / "UnityPlayer.so", b"wrong platform"),
                             (self.managed / "Labyrinth.Session.dll", None),
                             (self.managed / "Labyrinth.Player.dll", b"presentation"),
                             (self.collection / "islands.index", b"different catalogue"),
                             (self.collection / "0.island", None)]:
            with self.subTest(name=path.name):
                original = path.read_bytes() if path.exists() else None
                if change is None:
                    path.unlink()
                else:
                    path.write_bytes(change)
                self.record["packageSha256"] = image.package_digest(self.server)
                self.receipt.write_text(json.dumps(self.record))
                with self.assertRaises(ValueError):
                    self.stage()
                self.assertEqual([], list(self.target.iterdir()))
                if original is None:
                    path.unlink()
                else:
                    path.write_bytes(original)
                self.product.chmod(0o755)

    def test_missing_receipt_and_outside_link_fail_before_publication(self):
        self.receipt.unlink()
        with self.assertRaisesRegex(ValueError, "receipt"):
            self.stage()
        self.receipt.write_text(json.dumps(self.record))
        (self.server / "outside").symlink_to(self.receipt)
        with self.assertRaisesRegex(ValueError, "link"):
            self.stage()
        self.assertEqual([], list(self.target.iterdir()))

"""A content release is visible only after both compilers agree on the inputs."""

import argparse
import contextlib
import io
import json
from pathlib import Path
from types import SimpleNamespace
import tempfile
import unittest
from unittest import mock

import streaming


class StreamingTests(unittest.TestCase):
    def setUp(self):
        temporary = tempfile.TemporaryDirectory()
        self.addCleanup(temporary.cleanup)
        self.root = Path(temporary.name)
        self.target = self.root / "trip"
        self.checkout = SimpleNamespace(root=self.root, revision="a" * 40, trees={})
        inspect = mock.patch.object(streaming.Checkout, "inspect", return_value=self.checkout)
        self.inspect = inspect.start()
        self.addCleanup(inspect.stop)
        self.caches = []

        def assemble(checkout, project, cache=None):
            self.caches.append(cache)
            directory = project / "Assets" / "StreamingAssets"
            directory.mkdir(parents=True)
            (directory / "payload").write_bytes(b"voyage")
            return {"revision": checkout.revision, "content": "f" * 64}

        stage = mock.patch.object(streaming, "assemble", side_effect=assemble)
        self.stage = stage.start()
        self.addCleanup(stage.stop)

    def test_fresh_directory_contains_only_receipt_and_verified_assets(self):
        with contextlib.redirect_stdout(io.StringIO()):
            record = streaming.publish(self.target, "voyage-1.4", True)
        self.assertEqual(record["version"], "voyage-1.4")
        self.assertEqual(json.loads((self.target / "receipt.json").read_text()), record)
        self.assertEqual((self.target / "StreamingAssets/payload").read_bytes(), b"voyage")
        self.assertEqual(set(p.name for p in self.target.iterdir()), {"StreamingAssets", "receipt.json"})
        self.assertIsNone(self.caches[0])
        self.assertEqual(self.caches[1].name, "independent-cache")
        self.assertFalse(self.caches[1].exists())
        with self.assertRaisesRegex(streaming.Blocked, "new output"):
            streaming.publish(self.target, "substitute", False)
        self.assertEqual(json.loads((self.target / "receipt.json").read_text()), record)

    def test_changed_second_result_or_checkout_leaves_no_publication(self):
        self.stage.side_effect = [{"content": "a"}, {"content": "b"}]
        with self.assertRaisesRegex(streaming.Blocked, "different bytes"):
            streaming.publish(self.target, "test", True)
        self.assertEqual(list(self.root.iterdir()), [])
        self.stage.side_effect = [{"content": "a"}]
        self.inspect.side_effect = [self.checkout, SimpleNamespace(revision="b" * 40)]
        with self.assertRaisesRegex(streaming.Blocked, "Checkout changed"):
            streaming.publish(self.target, "test", False)
        self.assertEqual(list(self.root.iterdir()), [])

    def test_competing_publisher_keeps_its_directory(self):
        def occupy(checkout, project, cache=None):
            (project / "Assets").mkdir(parents=True)
            self.target.mkdir()
            (self.target / "winner").write_text("kept")
            return {"content": "f" * 64}

        self.stage.side_effect = occupy
        with self.assertRaisesRegex(streaming.Blocked, "another job"):
            streaming.publish(self.target, "test", False)
        self.assertEqual((self.target / "winner").read_text(), "kept")
        self.assertEqual(list(self.root.iterdir()), [self.target])

    def test_names_and_dangling_destinations(self):
        self.target.symlink_to(self.root / "absent")
        with self.assertRaisesRegex(streaming.Blocked, "new output"):
            streaming.publish(self.target, "test", False)
        self.stage.assert_not_called()
        for name in ("", ".", "-switch", "a/b", "x" * 81, "x\n"):
            with self.subTest(name=name), self.assertRaises(argparse.ArgumentTypeError):
                streaming.version(name)

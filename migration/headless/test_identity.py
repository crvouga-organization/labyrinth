"""Exercise the same source recipe and resource checks as the build runner."""

import hashlib
import json
import os
from pathlib import Path
import tempfile
import unittest
from unittest import mock

import doctor
import identity
import run
from policy import Blocked


REVISION = "d" * 40
TREES = dict(zip(identity.TREES, ("a" * 40, "b" * 40, "c" * 40)))
PROTECTED = {
    "GITHUB_WORKFLOW_REF": identity.DEPLOY, "GITHUB_SHA": REVISION,
    "GITHUB_REF": "refs/heads/main", "GITHUB_REF_PROTECTED": "true",
    "GITHUB_EVENT_NAME": "push", "GITHUB_RUN_ID": "501", "GITHUB_RUN_ATTEMPT": "1",
    "BUILD": "501001", "LABYRINTH_PREVIOUS_RELEASE_ID": "500999",
}


class IdentityTests(unittest.TestCase):
    def test_reordering_does_not_change_content_but_each_input_does(self):
        catalogue, reusable = "1" * 64, "2" * 64
        recipe, expected = identity.source_content(TREES, catalogue, reusable, True)
        reverse = dict(reversed(list(TREES.items())))
        self.assertEqual((recipe, expected), identity.source_content(reverse, catalogue, reusable, False))
        for folder in identity.TREES:
            changed = dict(TREES, **{folder: "e" * 40})
            self.assertNotEqual(expected, identity.source_content(changed, catalogue, reusable, True)[1])
        self.assertNotEqual(expected, identity.source_content(TREES, "3" * 64, reusable, True)[1])
        self.assertNotEqual(expected, identity.source_content(TREES, catalogue, "3" * 64, True)[1])
        for islands, bank in ((None, reusable), (catalogue, None), (None, None)):
            recipe, actual = identity.source_content(TREES, islands, bank, False)
            self.assertIn(identity.MISSING, recipe.values())
            self.assertNotEqual(expected, actual)
            with self.assertRaises(Blocked):
                identity.source_content(TREES, islands, bank, True)

    def test_protected_sequence_and_validation_identity(self):
        content = "f" * 64
        with mock.patch.dict(os.environ, PROTECTED, clear=True):
            self.assertEqual(0, identity.inputs(REVISION, content, False)["id"])
            self.assertEqual(501001, identity.inputs(REVISION, content, True)["id"])
            for field, value in (("GITHUB_WORKFLOW_REF", "other"), ("GITHUB_REF_PROTECTED", "false"),
                                 ("GITHUB_SHA", "e" * 40), ("GITHUB_EVENT_NAME", "pull_request"),
                                 ("BUILD", ""), ("BUILD", "0"), ("BUILD", "501002"),
                                 ("LABYRINTH_PREVIOUS_RELEASE_ID", "501001"), ("GITHUB_RUN_ATTEMPT", "1000")):
                with (self.subTest(field=field, value=value), mock.patch.dict(os.environ, {field: value}),
                      self.assertRaises(Blocked)):
                    identity.inputs(REVISION, content, True)
        with (mock.patch.dict(os.environ, {}, clear=True), mock.patch.object(doctor, "preflight") as check,
              self.assertRaises(Blocked)):
            run.perform("server", release=True)
        check.assert_not_called()

    def test_one_resource_contract_for_both_players_and_server(self):
        expected = identity.inputs(REVISION, "e" * 64, False)
        actual = {**expected, "protocol": 14, "generator": 2, "schema": 1}
        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp)
            asset = root / "Assets/Generated/Resources/Labyrinth/Build.json"
            asset.parent.mkdir(parents=True)
            asset.write_text(json.dumps(actual))
            receipt = root / "identity.json"
            receipt.write_bytes(asset.read_bytes())
            self.assertEqual(actual, identity.verify(root, root, expected))
            for key, value in (("revision", "f" * 40), ("content", "1" * 64), ("id", 1), ("id", False),
                               ("protocol", 13), ("generator", 1), ("schema", 2), ("other", 3)):
                blob = json.dumps(dict(actual, **{key: value}))
                receipt.write_text(blob)
                asset.write_text(blob)
                with self.subTest(key=key), self.assertRaises(Blocked):
                    identity.verify(root, root, expected)
            receipt.write_text(json.dumps(actual))
            with self.assertRaisesRegex(Blocked, "differ"):
                identity.verify(root, root, expected)

    def test_staging_verifies_index_and_product_preserves_pages(self):
        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp)
            project = root / "Project"
            (project / "Assets").mkdir(parents=True)
            self.assertEqual({}, identity.stage_catalogue(root, project))
            pin = root / identity.CATALOGUE / "islands.sha256"
            pin.parent.mkdir(parents=True)
            pin.write_text(hashlib.sha256(b"index").hexdigest() + "\n")

            def stage(args, **kwargs):
                self.assertEqual(args[-2], "stage")
                target = Path(args[-1]) / "Labyrinth"
                target.mkdir()
                for file in ("0.island", "1.island", "islands.index"):
                    (target / file).write_bytes(b"index")

            with mock.patch.object(identity.subprocess, "run", side_effect=stage):
                files = identity.stage_catalogue(root, project)
                self.assertEqual(pin.read_text().strip(), files["islands.index"])
                wrong = root / "Wrong"
                (wrong / "Assets").mkdir(parents=True)
                pin.write_text("f" * 64)
                with self.assertRaisesRegex(Blocked, "differs"):
                    identity.stage_catalogue(root, wrong)
            packed = root / "Server/LabyrinthServer_Data"
            packed.mkdir(parents=True)
            (project / "Assets/StreamingAssets").rename(packed / "StreamingAssets")
            run.check_catalogue(root, "server", files)
            (packed / "StreamingAssets/Labyrinth/1.island").write_bytes(b"changed")
            with self.assertRaisesRegex(Blocked, "differs"):
                run.check_catalogue(root, "server", files)

    def test_private_import_detects_source_or_lock_drift(self):
        with tempfile.TemporaryDirectory() as tmp, mock.patch.object(doctor, "PROJECT", Path(tmp) / "source"):
            project = Path(tmp) / "private"
            for folder in identity.TREES:
                (doctor.PROJECT / folder).mkdir(parents=True)
            (doctor.PROJECT / "Packages/packages-lock.json").write_text("{}")
            (doctor.PROJECT / "Assets/boot.cs").write_text("source")
            run.stage_project(project)
            (project / "Assets/Generated/boot.unity").write_text("scene")
            expected = run.imported_sources(doctor.PROJECT)
            self.assertEqual(expected, run.imported_sources(project))
            (project / "Packages/packages-lock.json").write_text("changed")
            self.assertNotEqual(expected, run.imported_sources(project))
            self.assertEqual("{}", (doctor.PROJECT / "Packages/packages-lock.json").read_text())

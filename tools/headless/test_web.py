"""Offline WebGL output, private build and packaging checks."""

import gzip
import json
from pathlib import Path
import sys
import unittest
from unittest.mock import patch

import doctor
import identity
import image
import policy
import run
from player.build import FAMILIES
from player.package import file_digest, package_digest
from player.test_catalogue import make_catalogue

sys.path.insert(0, str(doctor.ROOT / "platform/cloudflare"))
import test_web_player


class WebBuild(unittest.TestCase):
    def setUp(self):
        self.web = test_web_player.BrowserPlayer()
        self.web.setUp()
        self.addCleanup(self.web.doCleanups)
        self.root = self.web.root
        self.builds = self.root / "Builds"
        self.stage = self.root / "stage"
        self.stage.mkdir()

    def test_every_step_expects_the_same_art_families(self):
        self.assertEqual(FAMILIES, len(identity.FAMILIES))

    def test_web_uses_its_own_supported_module_backend_and_job(self):
        self.assertEqual("webgl", policy.module("web", release=True).name)
        target, args = run.arguments("web", release=True)
        self.assertEqual(target, "web")
        self.assertEqual(args[args.index("-buildTarget") + 1], "WebGL")
        self.assertNotIn("-standaloneBuildSubtarget", args)
        self.assertNotIn("-labNative", args)
        self.assertIn("-labRelease", args)
        self.assertIn("Labyrinth.Editor.Build.Web", args)
        self.assertNotIn("-labRelease", run.arguments("web")[1])
        report = self.root / "build.json"
        expected = self.web.job["build"]
        report.write_text(json.dumps(expected))
        self.assertEqual(expected, run.verify_report(report, "web", True))
        for key, value in (("backend", "Mono2x"), ("output", "Builds"), ("release", False),
                           ("subtarget", "Server"), ("platform", "StandaloneLinux64")):
            report.write_text(json.dumps(dict(expected, **{key: value})))
            with self.subTest(key=key), self.assertRaises(policy.Blocked):
                run.verify_report(report, "web", True)

    def test_web_image_rechecks_installed_module_before_execution(self):
        self.assertIn("web-module.json", image.recipe("web"))
        self.assertNotIn("web-module.json", image.recipe("server"))
        editor = self.root / "Editor/Unity"
        module = editor.parent / "Data/PlaybackEngines/WebGLSupport"
        pins = {}
        for name in run.WEB_MODULE:
            path = module / name
            path.parent.mkdir(parents=True, exist_ok=True)
            path.write_bytes(b"fixture")
            pins[name] = file_digest(path)
        (self.root / "web-module.json").write_text(json.dumps(pins))
        record = policy.editor_receipt("web", "a" * 64, {"headlessEditor": "b" * 64, "webgl": "c" * 64})
        with patch.object(policy, "EDITOR", editor), patch.object(image, "RECEIPT", self.root / "editor.json"), \
                patch.object(image, "digest", return_value="a" * 64):
            image.check_receipt(record, "web")
            for name in pins:
                path = module / name
                path.write_bytes(b"other")
                with self.subTest(name=name), self.assertRaisesRegex(policy.Blocked, "module has changed"):
                    image.check_receipt(record, "web")
                path.write_bytes(b"fixture")

    def test_gzip_trailers_wasm_and_full_build_inventory(self):
        self.assertEqual(file_digest(self.web.wasm), run.verify_build(self.builds, "web"))
        for blob in self.web.build.glob("*.gz"):
            before = blob.read_bytes()
            for damaged in (before[:-1], before + before, before + b"\0"):
                blob.write_bytes(damaged)
                with self.subTest(file=blob.name, size=len(damaged)), self.assertRaises(policy.Blocked):
                    run.verify_build(self.builds, "web")
            blob.write_bytes(before)
        (self.web.build / "extra.js").touch()
        with self.assertRaises(policy.Blocked):
            run.verify_build(self.builds, "web")
        (self.web.build / "extra.js").unlink()
        self.web.wasm.write_bytes(gzip.compress(b"not wasm"))
        with self.assertRaises(policy.Blocked):
            run.verify_build(self.builds, "web")

    def test_guests_drop_pages_only_after_verifying_the_complete_index(self):
        stream = self.web.package / "StreamingAssets"
        islands = stream / "Labyrinth"
        index = make_catalogue(islands)
        full = identity.catalogue_files(islands)
        art = identity.ingredient_files(stream / "Ingredients")
        last = islands / "18446744073709551615.island"
        original = last.read_bytes()
        last.write_bytes(b"bad data")
        for expected in (full, identity.catalogue_files(islands)):
            with self.assertRaises(ValueError):
                run.check_catalogue(self.builds, "web", expected, art)
            self.assertEqual(len(list(islands.glob("*.island"))), 38)
        last.write_bytes(original)
        with self.assertRaises(ValueError):
            run.check_catalogue(self.builds, "web", full, {})
        run.check_catalogue(self.builds, "web", full, art)
        self.assertEqual(identity.catalogue_files(islands), {"islands.index": index})
        self.assertEqual(identity.ingredient_files(stream / "Ingredients"), art)

    def test_install_preserves_siblings_and_excludes_only_the_server_debug_directory(self):
        output = self.stage / "Project/Builds"
        server = output / "Server"
        server.mkdir(parents=True)
        (server / "LabyrinthServer").write_bytes(b"fixture")
        (server / "lib_burst_generated.so").touch()
        self.web.package.rename(output / "Web")
        existing = self.builds / "Linux"
        existing.mkdir()
        backup = server / "LabyrinthServer_BackUpThisFolder_ButDontShipItWithYourGame"
        with patch.object(doctor, "PROJECT", self.root):
            backup.symlink_to(existing)
            with self.assertRaises(policy.Blocked):
                run.install_build(self.stage, "server", {})
            backup.unlink()
            backup.mkdir()
            (backup / "debug_burst_generated.so").touch()
            receipt = {}
            run.install_build(self.stage, "server", receipt)
            self.assertEqual(receipt["burstLibraries"], ["lib_burst_generated.so"])
            self.assertFalse((self.builds / "Server" / backup.name).exists())
            self.assertTrue((self.stage / "server-debug/debug_burst_generated.so").is_file())
            server_hash = package_digest(self.builds / "Server")
            web = {}
            run.install_build(self.stage, "web", web)
            self.assertTrue(existing.is_dir())
            self.assertEqual(package_digest(self.builds / "Server"), server_hash)
            self.assertEqual(package_digest(self.builds / "Web"), web["packageSha256"])
            self.assertEqual(web["burstLibraries"], [])

"""Build an inert Web folder and receipts. No Editor, installers or Worker account."""

import os
import gzip
from hashlib import sha256
import json
from pathlib import Path
import shutil
import struct
import tempfile
import unittest
from unittest.mock import patch

import web_player as web
from player.build import NATIVE_EDITOR, WEB_MODULE


class BrowserPlayer(unittest.TestCase):
    def setUp(self):
        temporary = tempfile.TemporaryDirectory()
        self.addCleanup(temporary.cleanup)
        self.root = Path(temporary.name)
        self.package = self.root / "Builds/Web"
        self.build = self.package / "Build"
        self.build.mkdir(parents=True)
        self.loader = self.build / "Labyrinth.loader.js"
        self.loader.write_text("/* inert loader */")
        self.wasm = self.build / "Labyrinth.wasm.gz"
        self.wasm.write_bytes(gzip.compress(b"\x00asm\x01\x00\x00\x00"))
        (self.build / "Labyrinth.framework.js.gz").write_bytes(gzip.compress(b"/* inert */"))
        self.data = self.build / "Labyrinth.data.gz"
        self.data.write_bytes(gzip.compress(b"UnityWebData1.0\0"))
        assets = self.package / "StreamingAssets"
        chart = assets / "Labyrinth/islands.index"
        chart.parent.mkdir(parents=True)
        chart.write_bytes(b"islands")
        parts = assets / "Ingredients"
        parts.mkdir()
        index = bytearray(b"LABART01\x0e")
        for i in range(13): # one for each family in tools/headless/identity.py
            content = f"ingredient {i}".encode()
            digest = sha256(content).digest()
            self.family = parts / (digest.hex() + ".ingredient")
            self.family.write_bytes(content)
            index.extend(struct.pack("<B2s32s32si", 2, f"{i:02d}".encode(), bytes(32), digest, len(content)))
        self.index = parts / "ingredients.index"
        self.index.write_bytes(index)
        trees = dict.fromkeys(("Assets", "Packages", "ProjectSettings"), "b" * 40)
        self.source = web.Checkout(self.root, "a" * 40, "6000.7.0f1", trees, "c" * 64, False)
        inputs = {"trees": trees, "format": 1, "islands.index": web.file_digest(chart), "reusable": web.file_digest(self.index)}
        identity = dict(web.CONTRACT, id=101, revision=self.source.revision, content=web.content_digest(inputs, trees))
        report = dict(web.CONTRACT, output="Builds/Web", platform="WebGL", subtarget="Player", backend="IL2CPP",
                      editor=self.source.editor, release=True, hz=30, unityBuildId="a" * 32, size=100,
                      assemblies=["Labyrinth.Session", "Labyrinth.Simulation", "Labyrinth.Player"])
        self.job = dict(job="web", release=True, revision=self.source.revision, packagesSha256=self.source.packages,
                        identity=identity, build=report, contentInputs=inputs, image="sha256:" + "e" * 64,
                        packageSha256=web.package_digest(self.package), executableSha256=web.file_digest(self.wasm))
        self.output = self.root / "private/public"

    def test_verified_release_round_trip_and_private_ticket_boundary(self):
        web.check_receipt(self.source, self.job, False)
        web.stage(self.package, self.job, self.output, False)
        page = (self.output / "play/index.html").read_text()
        self.assertIn('id="unity-canvas"', page)
        self.assertIn(self.job["packageSha256"], page)
        self.assertIn('data-integrity="sha256-', page)
        self.assertNotIn('id="rooms"', page)
        self.assertNotIn("127.0.0.1", (self.output / "_headers").read_text())
        door = (self.output / "index.html").read_text()
        self.assertIn("url=/play/", door)
        self.assertNotIn('id="play"', door)
        self.assertNotIn('id="roomName"', door)
        self.assertFalse(any(self.output.rglob("*.island")))
        destination = self.root / "public"
        (destination / "desktop").mkdir(parents=True)
        channel = destination / "desktop/current.json"
        channel.write_text("retired desktop channel")
        web.publish(self.output, destination)
        # The browser-only site drops the retired desktop channel pointer.
        self.assertFalse((destination / "desktop").exists())
        web.stage(self.package, self.job, self.output, False)
        web.verify_public(destination, self.output)
        part = next((destination / "play/parts").iterdir())
        part.write_bytes(b"modified")
        with self.assertRaises(ValueError):
            web.verify_public(destination, self.output)

    def test_isolate_only_exports_verified_browser_assets_and_preserves_the_live_tree(self):
        receipt = self.root / ".local/headless/web.json"
        receipt.parent.mkdir(parents=True)
        receipt.write_text(json.dumps(self.job))
        public, target = self.root / "public", self.root / "target/browser-public"
        with patch.object(web, "ROOT", self.root), patch.object(web, "PUBLIC", public), \
                patch.object(web, "HERE", self.root), patch.object(web.Checkout, "inspect", return_value=self.source):
            public.mkdir()
            for name in web.FILES:
                shutil.copyfile(web.WEB / name, public / name)
            self.assertIsNone(web.prepare(verify=True))
            with self.assertRaises(ValueError):
                web.prepare(isolate=True)
            self.assertFalse(target.exists())
            web.prepare()
            staged = web.package_digest(public)
            result = web.prepare(isolate=True)
            self.assertEqual(result["public"], "target/browser-public")
            self.assertEqual(result["identity"], self.job["identity"])
            self.assertEqual({p.name for p in target.iterdir()}, {"_headers", "play"})
            self.assertEqual(web.package_digest(target / "play"), web.package_digest(public / "play"))
            self.assertEqual((target / "_headers").read_bytes(), (public / "_headers").read_bytes())
            rooms = target / "play/rooms"
            self.assertEqual({p.name for p in rooms.iterdir()}, set(web.FILES) - {"_headers"})
            door = (rooms / "index.html").read_text()
            self.assertIn("url=/play/", door)
            self.assertNotIn('id="play"', door)
            self.assertNotIn('id="roomName"', door)
            self.assertEqual((rooms / "invites.js").read_bytes(), (web.WEB / "invites.js").read_bytes())
            self.assertEqual(staged, web.package_digest(public))
            good = web.package_digest(target)
            for item in ("_headers", "play/rooms/invites.js", "play/index.html", "lobby.js"):
                path = public / item
                original = path.read_bytes()
                path.write_bytes(original + b"unexpected")
                with self.subTest(path=item), self.assertRaises(ValueError):
                    web.prepare(isolate=True)
                self.assertEqual(web.package_digest(target), good)
                path.write_bytes(original)
            (target / "desktop").mkdir()
            (target / "desktop/current.json").write_text("stale export")
            web.prepare(isolate=True)
            self.assertEqual(web.package_digest(target), good)
            self.assertEqual(web.package_digest(public), staged)
            for options in (dict(validation=True), dict(verify=True), dict(port="8787")):
                with self.assertRaises(ValueError):
                    web.prepare(isolate=True, **options)
            receipt.write_text(json.dumps(dict(self.job, release=False)))
            with self.assertRaises(ValueError):
                web.prepare(isolate=True)
            self.assertEqual(web.package_digest(target), good)

    def test_only_one_intact_member_per_resource_even_with_matching_digests(self):
        for path in self.build.glob("*.gz"):
            original = path.read_bytes()
            crc = bytearray(original)
            crc[-8] ^= 1
            for damaged in (original[:-8], crc, original + original, original + b"\0"):
                path.write_bytes(damaged)
                job = dict(self.job, packageSha256=web.package_digest(self.package),
                           executableSha256=web.file_digest(self.wasm))
                with self.subTest(file=path.name, size=len(damaged)), self.assertRaises(ValueError):
                    web.stage(self.package, job, self.output, False)
                self.assertFalse(self.output.exists())
            path.write_bytes(original)
        web.stage(self.package, self.job, self.output, False)

    def test_inflated_limit_counts_across_output_blocks(self):
        limit = 2 << 20
        with patch("player.build.WEB_INFLATED_LIMIT", limit):
            for size in (limit + 1, limit):
                self.data.write_bytes(gzip.compress(bytes(size)))
                job = dict(self.job, packageSha256=web.package_digest(self.package))
                if size == limit:
                    web.stage(self.package, job, self.output, False)
                else:
                    with self.assertRaisesRegex(ValueError, "Inflated"):
                        web.stage(self.package, job, self.output, False)
                    self.assertFalse(self.output.exists())

    def test_big_resources_are_verified_and_never_exceed_static_asset_limit(self):
        with gzip.open(self.data, "wb", compresslevel=0) as output:
            for i in range(26):
                output.write(bytes([i]) * (1 << 20))
        self.job["packageSha256"] = web.package_digest(self.package)
        web.stage(self.package, self.job, self.output, False)
        play = self.output / "play"
        recipe = json.loads(next(play.rglob("*.data.gz.parts.json")).read_text())
        self.assertGreater(recipe["length"], 25 << 20)
        self.assertEqual(len(recipe["chunks"]), 4)
        actual = sha256()
        for name in recipe["chunks"]:
            part = (play / "parts" / (name + ".bin")).read_bytes()
            self.assertLessEqual(len(part), web.CHUNK)
            self.assertEqual(sha256(part).hexdigest(), name)
            actual.update(part)
        self.assertEqual(actual.hexdigest(), web.file_digest(self.data))

    def test_local_validation_requires_the_web_module_and_cannot_be_published(self):
        job = dict(self.job, nativeEditor=NATIVE_EDITOR, webModule=WEB_MODULE, release=False,
                   identity=dict(self.job["identity"], id=0), build=dict(self.job["build"], release=False))
        del job["image"]
        with patch.dict(os.environ, {}, clear=True), patch("player.build.native_host", return_value="linux"):
            web.check_receipt(self.source, job, True)
            for changes in ({"webModule": {}}, {"webModule": dict(WEB_MODULE, extra="changed")},
                            {"image": self.job["image"]}, {"nativeEditor": {}}):
                with self.assertRaises(ValueError):
                    web.check_receipt(self.source, dict(job, **changes), True)
            with self.assertRaises(ValueError):
                web.check_receipt(self.source, job, False)
            with patch.dict(os.environ, {"GITHUB_ACTIONS": "true"}), self.assertRaises(ValueError):
                web.check_receipt(self.source, job, True)
        with patch.object(web, "ROOT", self.root), patch.object(web, "PUBLIC", self.root / "public"), \
                patch.object(web, "VALIDATION", self.output), patch.object(web, "HERE", self.root), \
                patch.object(web.Checkout, "inspect", return_value=self.source), \
                patch.dict(os.environ, {}, clear=True), patch("player.build.native_host", return_value="linux"):
            path = self.root / ".local/headless/web.json"
            path.parent.mkdir(parents=True)
            path.write_text(json.dumps(job))
            result = web.prepare(True)
            self.assertEqual(result["identity"], job["identity"])
            self.assertTrue((self.output / "play/index.html").exists())
            self.assertNotIn('id="rooms"', (self.output / "play/index.html").read_text())
            self.assertEqual({p.name for p in (self.output / "play/rooms").iterdir()}, set(web.FILES) - {"_headers"})
            rooms_page = (self.output / "play/rooms/index.html").read_text()
            self.assertIn("url=/play/", rooms_page)
            self.assertNotIn('id="play"', rooms_page)
            self.assertNotIn('id="roomName"', rooms_page)
            baseline = (self.output / "_headers").read_bytes()
            self.assertIn(b"ws://127.0.0.1:8787 ws://localhost:8787", baseline)
            for port in ("8788", "8789", "8790", "8791"):
                staged = web.prepare(True, port=port)
                self.assertEqual(staged["public"], f"target/web-validation-{port}/public")
                headers = (self.root / staged["public"] / "_headers").read_text()
                self.assertIn(f"ws://127.0.0.1:{port} ws://localhost:{port}", headers)
                self.assertNotIn(":8787", headers)
            self.assertEqual((self.output / "_headers").read_bytes(), baseline)
            self.assertFalse(web.PUBLIC.exists())

    def test_validation_port_rejected_outside_local_staging(self):
        with patch.object(web.Checkout, "inspect") as checkout:
            for validation, port in ((False, "8790"), (True, "8792"), (True, "8789;"), (True, 8789)):
                with self.assertRaises(ValueError):
                    web.prepare(validation, port=port)
            checkout.assert_not_called()

    def test_lobby_only_does_not_allow_unverified_browser_links_or_files(self):
        self.output.mkdir(parents=True)
        for name in web.FILES:
            shutil.copyfile(web.WEB / name, self.output / name)
        web.verify_public(self.output)
        index = self.output / "index.html"
        index.write_text(index.read_text().replace("url=/play/", "url=/elsewhere/"))
        with self.assertRaises(ValueError):
            web.verify_public(self.output)
        shutil.copyfile(web.WEB / "index.html", index)
        (self.output / "play").mkdir()
        with self.assertRaises(ValueError):
            web.verify_public(self.output)

    def test_wrong_release_or_receipt_is_rejected(self):
        invalid = [dict(self.job, release=False), dict(self.job, job="server"), dict(self.job, revision="d" * 40),
                   dict(self.job, identity=dict(self.job["identity"], id=0)), dict(self.job, nativeEditor={}),
                   dict(self.job, build=dict(self.job["build"], output="Builds/Linux")),
                   dict(self.job, identity=dict(self.job["identity"], protocol=0))]
        for candidate in invalid:
            with self.assertRaises(ValueError):
                web.check_receipt(self.source, candidate, False)
        with self.assertRaises(ValueError):
            web.check_receipt(self.source, self.job, True)

    def test_changes_to_resources_are_rejected_even_with_rehashed_package(self):
        for path in (self.family, self.index, self.wasm):
            before = path.read_bytes()
            path.write_bytes(gzip.compress(b"\0asm\x01\0\0\0changed"))
            job = dict(self.job, packageSha256=web.package_digest(self.package))
            with self.subTest(path=path.name), self.assertRaises((OSError, ValueError)):
                web.stage(self.package, job, self.output, False)
            shutil.rmtree(self.output.parent, ignore_errors=True)
            path.write_bytes(before)
        self.family.unlink()
        with self.assertRaises((OSError, ValueError)):
            web.stage(self.package, self.job, self.output, False)

    def test_source_tampering_and_unsafe_names_do_not_replace_the_existing_lobby(self):
        self.loader.write_text("different loader")
        with self.assertRaises(ValueError):
            web.stage(self.package, self.job, self.output, False)
        self.loader.rename(self.build / "wrong.name.loader.js")
        with self.assertRaises(ValueError):
            web.stage(self.package, self.job, self.output, False)
        self.loader.symlink_to(self.data.name)
        with self.assertRaises(ValueError):
            web.stage(self.package, self.job, self.output, False)

"""Offline delivery fixtures. No account, compiled client, signing service or GPU."""
import argparse
from contextlib import nullcontext, redirect_stdout
import io
import json
import os
from pathlib import Path
import plistlib
import subprocess
import tempfile
import unittest
from unittest.mock import patch
import zipfile

import desktop
import desktop_bench
import desktop_macos
import desktop_retention

REVISION = "d" * 40


class Package(unittest.TestCase):
    def setUp(self):
        self.enterContext(redirect_stdout(io.StringIO()))
        self.root = Path(self.enterContext(tempfile.TemporaryDirectory()))
        self.out = self.root / "out"
        self.cloud = self.root / "cloud"
        self.enterContext(patch.multiple(desktop, ROOT=self.root, OUT=self.out, CLOUD=self.cloud))
        self.enterContext(patch.object(desktop, "smoke"))
        self.launcher = self.root / "launcher"
        for name in ("launcher", "target/release/server", "target/release/client", "target/release/server.exe",
                     "target/release/client.exe", "content/current/tree.pack", "client/assets/test.wgsl",
                     "client/assets/packs/brook/cloth/model.glb", "client/assets/packs/brook/cloth/asset.json",
                     "client/assets/packs/brook/cloth/bake.py", "client/assets/packs/brook/cloth/private.ticket"):
            path = self.root / name
            path.parent.mkdir(parents=True, exist_ok=True)
            path.write_bytes(name.encode())
        (self.root / "wire/src").mkdir(parents=True)
        (self.root / "wire/src/lib.rs").write_text("pub const VERSION: u32 = 7;\n")
        (self.cloud / "public").mkdir(parents=True)

    def test_payload_paths_and_repeatable_source_fingerprint(self):
        for target in ("linux-x64", "linux-arm64", "windows-x64"):
            desktop.package(555, REVISION, target, self.launcher)
            stem = f"555-{target}"
            manifest = self.out / f"manifest-{stem}.json"
            before = manifest.read_bytes()
            info = json.loads(before)
            self.assertEqual(info["protocol"], 7)
            archive = self.out / f"game-{stem}.zip"
            package = info["platforms"][target]
            self.assertEqual(desktop.measure(archive), package["archive"])
            with zipfile.ZipFile(archive) as game:
                suffix = ".exe" if target.startswith("windows") else ""
                expected = {"bin/" + name + suffix for name in ("server", "client", "launcher")}
                expected.update({"client/assets/test.wgsl", "client/assets/packs/brook/cloth/asset.json",
                                 "client/assets/packs/brook/cloth/model.glb"})
                self.assertEqual(set(game.namelist()), expected)
                self.assertEqual(set(package["files"]), expected)
                self.assertEqual(game.getinfo("bin/launcher" + suffix).external_attr >> 16, 0o100755)
            os.utime(self.launcher, (1, 1))
            desktop.package(555, REVISION, target, self.launcher)
            self.assertEqual(manifest.read_bytes(), before)
        (self.root / "content/current/tree.pack").write_bytes(b"new tree")
        updated = desktop.identity(555, REVISION)["content"]
        self.assertNotEqual(updated, info["content"])
        pack = self.root / "domain/packs/brook/apple/pack.json"
        pack.parent.mkdir(parents=True)
        pack.write_bytes(b"{}")
        self.assertNotEqual(desktop.identity(555, REVISION)["content"], updated)

    def test_exact_manifest_string_and_starter_verification(self):
        desktop.package(555, REVISION, "linux-x64", self.launcher)
        manifest = self.out / "manifest-555-linux-x64.json"
        manifest.write_bytes(manifest.read_bytes() + b"\n")
        signed = []

        def invoke(args, **kwargs):
            self.assertTrue(kwargs["check"])
            if args[0] != "cosign":
                self.assertEqual(args[0].read_bytes(), self.launcher.read_bytes())
                self.assertEqual(args[1], "--verify-channel")
                self.assertEqual(args[3].name, "game-555-linux-x64.zip")
                envelope = json.loads(args[2].read_bytes())
                self.assertEqual(envelope["manifest"].encode(), manifest.read_bytes())
                self.assertEqual(envelope["bundle"]["fixture"], manifest.name)
            elif args[1] == "sign-blob":
                signed.append(args[-1].name)
                args[args.index("--bundle") + 1].write_bytes(desktop.encode({"fixture": args[-1].name}))
            else:
                self.assertIn(desktop.WORKFLOW, args)
                self.assertIn(desktop.ISSUER, args)

        with patch.object(desktop.subprocess, "run", side_effect=invoke):
            desktop.sign(555, "linux-x64")
        self.assertEqual(signed, ["Labyrinth-linux-x64.zip", "manifest-555-linux-x64.json"])

    def test_authority_requires_both_delivery_contracts_and_exact_archive(self):
        desktop.package(555, REVISION, "linux-x64", self.launcher)
        linux = json.loads((self.out / "manifest-555-linux-x64.json").read_bytes())
        mac = {**linux, "platforms": {"macos-arm64": {}}}
        pointer = self.cloud / "public/desktop/current.json"
        for key, wrong in [("id", 444), ("content", "1" * 64), ("protocol", 6), ("revision", "c" * 40)]:
            with patch.object(desktop, "authenticated", side_effect=[{**mac, key: wrong}, linux]):
                with self.assertRaisesRegex(ValueError, "disagrees"):
                    desktop.worker(555, REVISION)
                self.assertFalse(pointer.exists())
        with patch.object(desktop, "authenticated", side_effect=[mac, linux, mac, linux]):
            desktop.worker(555, REVISION)
            self.assertEqual(json.loads(pointer.read_bytes()), {"id": 555})
            self.assertEqual((self.cloud / "target/release/server").read_bytes(), b"target/release/server")
            (self.out / "game-555-linux-x64.zip").write_bytes(b"damaged")
            with self.assertRaisesRegex(ValueError, "authentication"):
                desktop.worker(555, REVISION)

    def test_apple_document_registration_and_private_errors(self):
        info = plistlib.loads((desktop_macos.TEMPLATES / "Info.plist").read_bytes())
        self.assertEqual(info["CFBundleURLTypes"][0]["CFBundleURLSchemes"], ["labyrinth"])
        self.assertEqual(info["CFBundleDocumentTypes"][0]["LSItemContentTypes"],
                         [info["UTExportedTypeDeclarations"][0]["UTTypeIdentifier"]])
        with patch.object(desktop_macos.subprocess, "run", return_value=subprocess.CompletedProcess(
                [], 1, b"private-output", b"private-detail")):
            with self.assertRaises(RuntimeError) as error:
                desktop_macos.private_command("security", "import", "private-path")
            self.assertNotIn("private", str(error.exception))

    def test_retention_never_selects_live_future_unknown_or_user_owned_assets(self):
        assets = [{"name": f"game-{i}-linux-x64.zip", "id": i, "uploader": {"login": "github-actions[bot]"}}
                  for i in range(1, 37)]
        other = [{**assets[0], "id": 999, "name": name} for name in [
            "channel-1-linux-x64.zip", "game-1-linux-unreleased.zip", "Labyrinth-linux-x64.zip", "notes.txt",
            "game-1-macos-arm64.zip", "channel-1-windows-x64.json"]]
        other.append({**assets[0], "id": 998, "uploader": {"login": "a-user"}})
        self.assertEqual(list(desktop_retention.expired([other, assets], 34)), [1, 2, 3])


class Measurements(unittest.TestCase):
    def test_window_below_60_fails_even_when_the_whole_run_looks_fast(self):
        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp)
            binaries = root / "bin"
            binaries.mkdir()
            suffix = ".exe" if os.name == "nt" else ""
            for program in ("client", "server"):
                (binaries / (program + suffix)).write_bytes(b"fixture")
            args = argparse.Namespace(game=root, seconds=60, require_60=True, retina=True, solo=False, onscreen=False)
            room = lambda *_: nullcontext((binaries / "client", "127.0.0.1:1", {}))

            def run(*_, **kw):
                self.assertEqual(kw["env"]["LAB_RETINA"], "1")
                kw["stdout"].write(b"lab_frame start_s=0 end_s=5 fps=55\n"
                                  b"lab_frame_total n=4000 end_s=58 players=4 width=2560 height=1440 resized=0 "
                                  b"offscreen=1 fps=69 p50=14 p95=17 p99=19 gpu_p95=NaN missed=300\n")
                return subprocess.CompletedProcess([], 0)

            with patch.object(desktop_bench.subprocess, "run", side_effect=run), \
                    patch.object(desktop_bench, "hardware", return_value={}), patch.dict(os.environ, {}, clear=True):
                with redirect_stdout(io.StringIO()), self.assertRaisesRegex(SystemExit, "fell below"):
                    desktop_bench.benchmark(args, root, room)
            report = json.loads(next((root / ".local/review").glob("*.json")).read_bytes())
            self.assertEqual(report["lowest_window_fps"], 55)
            self.assertIsNone(report["total"]["gpu_p95"])


if __name__ == "__main__":
    unittest.main()

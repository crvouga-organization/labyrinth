"""Inert player headers, synthetic build records and mocked Apple diagnostics only."""

import argparse
import contextlib
from hashlib import sha256
import io
import json
import os
from pathlib import Path
import plistlib
import random
import shutil
import tempfile
import unittest
from unittest.mock import patch
from zipfile import ZipFile

import artifacts
import bundle
import macos
from player.test_catalogue import make_catalogue


def write(path, data, executable=False):
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_bytes(data)
    path.chmod(0o755 if executable else 0o644)
    return sha256(data).hexdigest()


def record(path, data):
    return write(path, json.dumps(data, sort_keys=True).encode())


class ProductFixture(unittest.TestCase):
    def setUp(self):
        tmp = tempfile.TemporaryDirectory()
        self.addCleanup(tmp.cleanup)
        self.root = Path(tmp.name).resolve()
        self.checkout = bundle.Checkout(self.root, "a" * 40, "6000.7.0f1",
                                        {name: "b" * 40 for name in ("Assets", "Packages", "ProjectSettings")},
                                        "c" * 64, False)
        self.output = self.root / "stage"

    def fixture(self, mac=True):
        product = self.root / "input" / ("Labyrinth.app" if mac else "Labyrinth")
        data = product / "Contents/Resources/Data" if mac else product.with_name("Labyrinth_Data")
        exe = product / "Contents/MacOS/Labyrinth" if mac else product
        code = (macos.ARM64 if mac else b"\x7fELF\x02\x01".ljust(18, b"\0") + b"\x3e\0").ljust(32, b"\0")
        player = write(exe, code, True)
        if mac:
            write(product / "Contents/Info.plist", plistlib.dumps({
                "CFBundleIdentifier": macos.BUNDLE, "CFBundleType": "Game", "CFBundlePackageType": "APPL",
                "CFBundleIconName": "Unity", "CFBundleExecutable": "Labyrinth", "CFBundleVersion": "3"}))
            write(product / "Contents/Frameworks/libcoreclr.dylib", code)
            write(product / "Contents/PlugIns/Example.bundle/Contents/MacOS/Example", code, True)
        else:
            write(product.with_name("UnityPlayer.so"), code)
            write(product.with_name("GameAssembly.so"), code)
        streaming = data / "StreamingAssets"
        ingredients = streaming / "Ingredients"
        recipe = {"format": 1, "trees": self.checkout.trees,
                  "islands.index": make_catalogue(streaming / "Labyrinth"),
                  "reusable": write(ingredients / "ingredients.index", b"ingredients")}
        for i in range(11):
            payload = bytes([i])
            write(ingredients / (sha256(payload).hexdigest() + ".ingredient"), payload)
        revision = self.checkout.revision
        contract = {"protocol": 14, "schema": 1, "generator": 2}
        identity = {**contract, "id": 0, "revision": revision,
                    "content": sha256(json.dumps(recipe, sort_keys=True, separators=(",", ":")).encode()).hexdigest()}
        self.job = {"job": "mac" if mac else "linux", "release": False, "revision": revision,
                    "packagesSha256": self.checkout.packages, "image": "sha256:" + "1" * 64,
                    "identity": identity, "packageSha256": bundle.package_digest(product.parent),
                    "contentInputs": recipe, "executableSha256": player,
                    "build": {**contract, "subtarget": "Player", "release": False, "hz": 30, "size": 42,
                              "editor": self.checkout.editor, "unityBuildId": "3" * 32,
                              "platform": "StandaloneOSX" if mac else "StandaloneLinux64",
                              "output": "Builds/Mac/Labyrinth.app" if mac else "Builds/Linux/Labyrinth",
                              "backend": "CoreCLR" if mac else "IL2CPP",
                              "assemblies": ["Labyrinth.Player", "Labyrinth.Session", "Labyrinth.Simulation"]}}
        self.args = argparse.Namespace(product=product, parts=self.root / "parts", signed_app=None,
                                       receipt=self.root / "player.json", parts_receipt=self.root / "desktop.json")
        helpers, resources = ("Helpers/", "Resources/") if mac else ("", "")
        parts = self.args.parts
        write(parts / (helpers + "Labyrinth.Bootstrap"), code, True)
        verifier = write(parts / (helpers + "cosign"), code + b"test", True)
        trust = record(parts / (resources + "trusted_root.json"), {"tlogs": [{}], "certificateAuthorities": [{}]})
        if mac:
            write(parts / "MacOS/Launcher", code, True)
            write(parts / "Helpers/libhost.dylib", code)
            icons = b"".join(tag + b"\0\0\0\tX" for tag in (b"ic08", b"ic09", b"ic10"))
            write(parts / "Resources/Labyrinth.icns", b"icns" + (8 + len(icons)).to_bytes(4, "big") + icons)
        else:
            write(parts / "libhost.so", code)
            write(parts / "Labyrinth.png", bytes.fromhex("89504e470d0a1a0a0000000d494844520000040000000400"))
        self.companion = {
            "format": 1, "platform": "macos-arm64" if mac else "linux-x64", "revision": revision,
            "runtime": "osx-arm64" if mac else "linux-x64", "selfContained": True,
            "minimumOs": "13.0" if mac else "5.15", "cosignVersion": "v3.1.6",
            "playerReceiptSha256": record(self.args.receipt, self.job),
            "iconSourceSha256": bundle.file_digest(bundle.HERE / "Icon.svg"),
            "LabyrinthAppleTeam": "TEST000001" if mac else None,
            "LabyrinthCosignSha256": verifier, "LabyrinthSigstoreRootSha256": trust,
            "files": {name: bundle.file_digest(parts / name) for name in artifacts.files(parts)}}
        record(self.args.parts_receipt, self.companion)

    def stage(self):
        a = self.args
        return bundle.stage(self.checkout, a.product, a.receipt, a.parts, a.parts_receipt, self.output)


class Desktop(ProductFixture):
    def test_mac_registration_and_complete_format_2(self):
        self.fixture()
        identity, platform, minimum, _ = self.stage()
        app = self.output / "Labyrinth.app"
        info = macos.info(app)
        self.assertEqual(info["CFBundleExecutable"], "Launcher")
        self.assertEqual(info["CFBundleIconFile"], "Labyrinth.icns")
        self.assertNotIn("CFBundleIconName", info)
        self.assertEqual(info["CFBundleVersion"], "3")
        self.assertEqual(info["CFBundleURLTypes"][0]["CFBundleURLSchemes"], ["labyrinth"])
        ticket = info["UTExportedTypeDeclarations"][0]
        self.assertEqual(ticket["UTTypeTagSpecification"]["public.filename-extension"], ["labyrinth"])
        self.assertEqual(info["CFBundleDocumentTypes"][0]["LSItemContentTypes"], [ticket["UTTypeIdentifier"]])
        self.assertEqual(bundle.package_digest(self.args.product.parent), self.job["packageSha256"])
        write(app / "Contents/Resources/Chunk + test", random.Random(7).randbytes(artifacts.CHUNK + 64))
        path = self.root / "sample.zip"
        message = artifacts.archive(self.output, path, identity, platform, minimum)
        self.assertEqual(artifacts.archive(self.output, self.root / "again.zip", identity, platform, minimum), message)
        manifest = json.loads(message)
        self.assertEqual((manifest["format"], manifest["id"]), (2, 0))
        package = manifest["platforms"]["macos-arm64"]
        data = path.read_bytes()
        self.assertEqual(package["archive"], {"bytes": len(data), "sha256": sha256(data).hexdigest()})
        self.assertEqual(package["chunks"], [sha256(data[:1 << 20]).hexdigest(), sha256(data[1 << 20:]).hexdigest()])
        with ZipFile(path) as zipfile:
            self.assertEqual(zipfile.namelist(), sorted(package["files"]))
            for item in zipfile.infolist():
                entry = package["files"][item.filename]
                self.assertEqual(item.external_attr >> 16, 0o100755 if entry["executable"] else 0o100644)
                self.assertEqual(entry["file"], {"bytes": item.file_size, "sha256": sha256(zipfile.read(item)).hexdigest()})
        for name in ["MacOS/Launcher", "MacOS/Labyrinth", "Helpers/Labyrinth.Bootstrap", "Helpers/cosign"]:
            self.assertTrue(package["files"]["Labyrinth.app/Contents/" + name]["executable"])

    def test_linux_shares_receipt_checks_and_archive(self):
        self.fixture(False)
        identity, platform, minimum, _ = self.stage()
        message = artifacts.archive(self.output, self.root / "sample.zip", identity, platform, minimum)
        files = json.loads(message)["platforms"]["linux-x64"]["files"]
        self.assertTrue({"Labyrinth", "Labyrinth.Bootstrap", "libhost.so", "cosign", "trusted_root.json",
                         "Labyrinth.png", "UnityPlayer.so", "GameAssembly.so"} <= files.keys())
        self.assertNotIn("Launcher", files)

    def test_dry_run_from_explicit_paths_is_ephemeral(self):
        self.fixture()
        original = set(self.root.iterdir())
        args = ["--dry-run"]
        for name in ["product", "receipt", "parts", "parts_receipt"]:
            args.extend(["--" + name.replace("_", "-"), str(getattr(self.args, name))])
        output = io.StringIO()
        with patch.object(bundle.Checkout, "inspect", return_value=self.checkout), \
                patch("subprocess.run", side_effect=AssertionError("No external commands")), \
                patch("tempfile.tempdir", str(self.root)), contextlib.redirect_stdout(output):
            bundle.main(args)
        summary = json.loads(output.getvalue())
        self.assertFalse(summary["release"])
        self.assertTrue(summary["dryRun"] and summary["codeObjects"] >= 6)
        self.assertNotIn(str(self.root), output.getvalue())
        self.assertEqual(set(self.root.iterdir()), original)

    def test_release_refuses_before_artifacts_or_native_tools(self):
        with patch("subprocess.run", side_effect=AssertionError("No external commands")), \
                contextlib.redirect_stderr(io.StringIO()), self.assertRaises(SystemExit) as error:
            bundle.main(["--release"])
        self.assertEqual(error.exception.code, 1)

    def test_missing_malformed_duplicate_oversized_and_linked_receipts(self):
        self.fixture()
        for path in (self.args.receipt, self.args.parts_receipt):
            good = path.read_bytes()
            path.unlink()
            with self.assertRaises(OSError):
                self.stage()
            for raw in (b"[]", b"{", b'{"job":1,"job":2}', b'{"id":NaN}', b"x" * (2 << 20)):
                path.write_bytes(raw)
                with self.subTest(raw=raw[:20]), self.assertRaises(ValueError):
                    self.stage()
            path.unlink()
            path.symlink_to(self.args.product)
            with self.assertRaises(ValueError):
                self.stage()
            path.unlink()
            path.write_bytes(good)
        self.assertFalse(self.output.exists())

    def test_unverified_claims_cannot_replace_artifacts(self):
        self.fixture()
        for mutation in [{"runtime": "osx-x64"}, {"minimumOs": "12.0"}, {"selfContained": False},
                         {"LabyrinthAppleTeam": "-"}, {"LabyrinthCosignSha256": "f" * 64},
                         {"LabyrinthSigstoreRootSha256": "f" * 64}, {"playerReceiptSha256": "f" * 64},
                         {"cosignVersion": "latest"}, {"revision": "d" * 40}]:
            record(self.args.parts_receipt, {**self.companion, **mutation})
            with self.subTest(mutation=mutation), self.assertRaises(ValueError):
                bundle.run(self.args, self.checkout)
        record(self.args.parts_receipt, self.companion)
        for name in self.companion["files"]:
            path = self.args.parts / name
            data, mode = path.read_bytes(), path.stat().st_mode
            path.unlink()
            with self.subTest(missing=name), self.assertRaises(ValueError):
                bundle.run(self.args, self.checkout)
            write(path, data + b"x", mode & 0o111)
            with self.subTest(changed=name), self.assertRaises(ValueError):
                bundle.run(self.args, self.checkout)
            path.write_bytes(data)

    def test_no_loose_source_in_the_player(self):
        self.fixture()
        for suffix in ("shader", "HLSL", "glsl", "metal", "cginc", "cs", "asmdef", "compute"):
            path = self.args.product / "Contents/Resources/Data" / ("colour." + suffix)
            write(path, b"source")
            with self.subTest(suffix=suffix), self.assertRaisesRegex(ValueError, "non-player"):
                self.stage()
            path.unlink()

    def test_wrong_job_backend_and_content(self):
        self.fixture()
        for mutation in [{"release": True}, {"job": "linux"}, {"packagesSha256": "f" * 64},
                         {"identity": {**self.job["identity"], "content": "f" * 64}},
                         {"build": {**self.job["build"], "backend": "IL2CPP"}},
                         {"packageSha256": "f" * 64}, {"executableSha256": "f" * 64}]:
            digest = record(self.args.receipt, {**self.job, **mutation})
            record(self.args.parts_receipt, {**self.companion, "playerReceiptSha256": digest})
            with self.subTest(mutation=mutation), self.assertRaises(ValueError):
                bundle.run(self.args, self.checkout)

    def test_nonregular_names_and_limits(self):
        directory = self.root / "data"
        write(directory / "Asset", b"valid")
        invalid = [".metadata", "a.", " leading", "trailing ", "a:b", "a\\b", "é"]
        if not (directory / "asset").exists():
            invalid.append("asset")
        for name in invalid:
            write(directory / name, b"extra")
            with self.subTest(name=name), self.assertRaises(ValueError):
                artifacts.files(directory)
            (directory / name).unlink()
        bad = directory / "Bad"
        for create in (lambda: os.mkfifo(bad), lambda: bad.touch(), lambda: bad.symlink_to("Asset"),
                       lambda: os.link(directory / "Asset", bad)):
            create()
            with self.assertRaises(ValueError):
                artifacts.files(directory)
            bad.unlink()
        for key in ["MAX_EXPANDED", "MAX_FILES", "MAX_ARCHIVE", "MAX_PROOF"]:
            with patch.object(artifacts, key, 0), self.subTest(limit=key), self.assertRaises(ValueError):
                artifacts.archive(directory, self.root / (key + ".zip"),
                                  {"id": 0, "generator": 1}, "linux-x64", "5.15")
        for build, generator in [(2**63, 1), (-1, 2), (0, 2**31), (1, True)]:
            with self.assertRaisesRegex(ValueError, "range"):
                artifacts.archive(directory, self.root / "bad.zip",
                                  {"id": build, "generator": generator}, "linux-x64", "5.15")

    def test_native_architecture_and_bundle_identity(self):
        self.fixture()
        for name in ["MacOS/Launcher", "Helpers/Labyrinth.Bootstrap", "Helpers/cosign", "Helpers/libhost.dylib"]:
            path = self.args.parts / name
            data = path.read_bytes()
            path.write_bytes(b"\xcf\xfa\xed\xfe\x07\x00\x00\x01" + data[8:])
            self.companion["files"][name] = bundle.file_digest(path)
            self.companion["LabyrinthCosignSha256"] = self.companion["files"]["Helpers/cosign"]
            record(self.args.parts_receipt, self.companion)
            with self.subTest(name=name), self.assertRaisesRegex(ValueError, "arm64"):
                bundle.run(self.args, self.checkout)
            path.write_bytes(data)
            self.companion["files"][name] = bundle.file_digest(path)
        app = self.args.product
        data = macos.info(app)
        for change in [{"CFBundleIdentifier": "foreign"}, {"CFBundleExecutable": "../foreign"}]:
            (app / "Contents/Info.plist").write_bytes(plistlib.dumps({**data, **change}))
            with self.subTest(change=change), self.assertRaisesRegex(ValueError, "Mac bundle|Unity executable"):
                bundle.run(self.args, self.checkout)

    def test_apple_preflight_rejects_unbound_or_changed_seals(self):
        self.fixture()
        self.stage()
        source = self.output / "Labyrinth.app"
        app = shutil.copytree(source, self.root / "Labyrinth.app")
        with patch.object(macos, "verify", side_effect=AssertionError("No Apple commands")):
            with self.assertRaisesRegex(ValueError, "digest"):
                bundle.sealed_product(app, source, self.companion)
            for name in ["Contents/Helpers/cosign", "Contents/Resources/trusted_root.json",
                         "Contents/Resources/Labyrinth.icns"]:
                path = app / name
                data = path.read_bytes()
                path.write_bytes(data + b"changed")
                self.companion["signedAppSha256"] = bundle.package_digest(app)
                with self.subTest(name=name), self.assertRaisesRegex(ValueError, "resources"):
                    bundle.sealed_product(app, source, self.companion)
                path.write_bytes(data)

    @patch("macos.platform.system", return_value="Darwin")
    @patch("macos.platform.machine", return_value="arm64")
    def test_inside_out_native_checks_and_strict_failures(self, *_):
        self.fixture()
        self.stage()
        app = self.output / "Labyrinth.app"
        evidence = b"flags=0x10000(runtime)\nTimestamp=synthetic\nsource=Notarized Developer ID\n"
        def reply(*command):
            if "--xml" in command:
                return (bundle.HERE / "CoreCLR.entitlements").read_bytes()
            return evidence

        with patch.object(macos, "check", side_effect=reply) as check:
            macos.verify(app, "TEST000001", "13.0")
            commands = [call.args for call in check.call_args_list]
        verified = [command for command in commands if "--verify" in command]
        self.assertTrue(all("--strict" in command and "TEST000001" in command[-2] for command in verified))
        self.assertEqual([item[-1] for item in verified], macos.signing_order(app))
        self.assertEqual(verified[-1][-1], app)
        self.assertEqual(commands[-2][1:3], ("stapler", "validate"))
        self.assertEqual(commands[-1][0], "/usr/sbin/spctl")
        for bad in [b"flags=0x2(adhoc)\n", b"Timestamp=synthetic\n", b"flags=0x10000(runtime)\n"]:
            with patch.object(macos, "check", return_value=bad), self.assertRaises(ValueError):
                macos.verify(app, "TEST000001", "13.0")
        for key, bad in [("--xml", plistlib.dumps({"com.apple.security.get-task-allow": True})),
                         ("--assess", b"source=Developer ID\n")]:
            def altered(*command):
                return bad if key in command else reply(*command)

            with self.subTest(key=key), patch.object(macos, "check", side_effect=altered), self.assertRaises(ValueError):
                macos.verify(app, "TEST000001", "13.0")
        for failure in range(len(commands)):
            results = [reply(*command) for command in commands[:failure]] + [ValueError()]
            with patch.object(macos, "check", side_effect=results), \
                    self.subTest(failure=failure), self.assertRaises(ValueError):
                macos.verify(app, "TEST000001", "13.0")

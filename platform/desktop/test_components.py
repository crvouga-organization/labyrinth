"""Inert Linux build inputs. No SDK, FFmpeg or publisher runs here."""

from contextlib import redirect_stderr, redirect_stdout
from dataclasses import replace
import io
import json
import os
import subprocess
from unittest.mock import patch
from zipfile import ZipFile

import bundle
import channel
import components
import release
from test_bundle import ProductFixture, record, write


class Components(ProductFixture):
    def setUp(self):
        super().setUp()
        self.fixture(False)
        self.source = self.root / "Bootstrap"
        write(self.source / "Bootstrap.csproj", b"project")
        write(self.source / "Program.cs", b"program")
        write(self.source / "Ignored.cs", b"untracked")
        self.enterContext(patch.object(components, "git", return_value="Bootstrap.csproj\nProgram.cs"))
        self.enterContext(patch.object(release, "desktop", return_value="linux"))
        self.inspect = self.enterContext(patch.object(bundle.Checkout, "inspect", return_value=self.checkout))
        self.tool = self.enterContext(patch("subprocess.run", side_effect=self.command))

        self.trust = self.root / "authenticated"
        self.sdk = self.root / "sdk"
        write(self.sdk / "dotnet", b"inert", True)
        self.enterContext(patch.dict(os.environ, {
            "GITHUB_SHA": self.checkout.revision, "GITHUB_WORKFLOW_REF": release.identity.DEPLOY,
            "GITHUB_REF": "refs/heads/main", "GITHUB_REF_PROTECTED": "true", "GITHUB_EVENT_NAME": "push",
            "GITHUB_RUN_ID": "40", "GITHUB_RUN_ATTEMPT": "1", "BUILD": "40001",
            "LABYRINTH_PREVIOUS_RELEASE_ID": "40000", "DOTNET_ROOT": str(self.sdk),
            "DOTNET_STARTUP_HOOKS": "untrusted", "LD_PRELOAD": "untrusted", "PRIVATE_VALUE": "private",
        }, clear=True))
        for name, key in components.TRUST.items():
            os.environ[key] = write(self.trust / name, (self.args.parts / name).read_bytes()
                                    if name != "notices.txt" else b"Inert notices\n", name == "cosign")

        record(self.root / "platform/cloudflare/room-contract.json", {"protocol": 14, "generator": 2, "schema": 1})
        index = self.job["contentInputs"]["islands.index"]
        write(self.root / "tools/catalogue/islands.sha256", (index + "\n").encode())
        data = self.args.product.parent / "Labyrinth_Data"
        for page in (data / "StreamingAssets/Labyrinth").glob("*.island"):
            write(self.root / f"content/islands/{index}/{page.name}.br", b"compressed")
        self.elf = self.args.product.read_bytes()
        write(data / "Plugins/lib_burst_generated.so", self.elf)
        self.job["build"]["release"] = True
        self.job["identity"]["id"] = 40001
        self.job.update(release=True, burstLibraries=["lib_burst_generated.so"],
                        packageSha256=bundle.package_digest(self.args.product.parent))
        os.environ["LABYRINTH_PLAYER_RECEIPT_SHA256"] = record(self.args.receipt, self.job)
        self.arguments = ["--product", str(self.args.product), "--receipt", str(self.args.receipt),
                          "--trust", str(self.trust), "--minimum-os", "5.15", "--output", str(self.output)]
        self.publish = components.REQUIRED | {"libclrgc.so", "createdump"}

    def command(self, argv, *, cwd, env, stdin, stdout, stderr, timeout, check):
        self.assertEqual((stdin, stdout, stderr), (subprocess.DEVNULL,) * 3)
        self.assertTrue(check and 0 < timeout <= 180)
        self.assertFalse({"PRIVATE_VALUE", "LD_PRELOAD", "DOTNET_STARTUP_HOOKS", "GITHUB_SHA"} & env.keys())
        if argv[0] == self.sdk / "dotnet":
            self.assertEqual(argv[1:9], ["publish", "Bootstrap.csproj", "-c", "Release", "-r", "linux-x64",
                                         "--self-contained", "true"])
            self.assertIn("-p:PublishSingleFile=true", argv)
            self.assertIn("-p:LabyrinthCosignSha256=" + os.environ["LABYRINTH_COSIGN_SHA256"], argv)
            self.assertIn("-p:LabyrinthSigstoreRootSha256=" + os.environ["LABYRINTH_SIGSTORE_ROOT_SHA256"], argv)
            self.assertIn("<clear/>", (cwd / "NuGet.Config").read_text())
            self.assertFalse((cwd / "Ignored.cs").exists())
            output = argv[argv.index("--output") + 1]
            for name in self.publish:
                write(output / name, self.elf, name == components.SUPERVISOR)
        else:
            self.assertEqual(argv[:2], ["/bin/sh", bundle.HERE / "icon.sh"])
            write(argv[2] / "Labyrinth.png", (self.args.parts / "Labyrinth.png").read_bytes())

    def refused(self):
        before = set(self.root.iterdir())
        out, err = io.StringIO(), io.StringIO()
        with redirect_stdout(out), redirect_stderr(err), self.assertRaises(SystemExit) as raised:
            components.main(self.arguments)
        self.assertEqual(raised.exception.code, 1)
        self.assertEqual(out.getvalue(), "")
        self.assertNotIn(str(self.root), err.getvalue())
        self.assertEqual(before, set(self.root.iterdir()))

    def test_component_receipt_is_consumable_and_notices_enter_the_signed_inventory(self):
        out = io.StringIO()
        with redirect_stdout(out):
            components.main(self.arguments)
        summary = json.loads(out.getvalue())
        self.assertEqual(self.tool.call_count, 2)
        self.assertEqual({p.name for p in self.output.iterdir()}, {"parts", "desktop.json"})
        parts, receipt = self.output / "parts", self.output / "desktop.json"
        self.assertEqual(summary["identity"], self.job["identity"])
        self.assertEqual(summary["desktopReceiptSha256"], bundle.file_digest(receipt))
        os.environ["LABYRINTH_DESKTOP_RECEIPT_SHA256"] = summary["desktopReceiptSha256"]
        expected = (self.publish - {"createdump"}) | components.TRUST.keys() | {"Labyrinth.png"}
        job = bundle.record(receipt)
        self.assertEqual(set(job), {"format", "revision", "runtime", "platform", "minimumOs", "selfContained",
                                    "cosignVersion", "LabyrinthCosignSha256", "LabyrinthSigstoreRootSha256",
                                    "noticesSha256", "playerReceiptSha256", "iconSourceSha256", "files"})
        self.assertNotIn(os.environ["PRIVATE_VALUE"].encode(), receipt.read_bytes())
        self.assertEqual(job["files"], {n: bundle.file_digest(parts / n) for n in expected})
        self.assertEqual(job["noticesSha256"], os.environ["LABYRINTH_NOTICES_SHA256"])
        self.assertEqual(job["cosignVersion"], "v3.1.6")
        destination = self.root / "unsigned"
        with redirect_stdout(io.StringIO()):
            channel.main(["prepare", *self.arguments[:4], "--parts", str(parts), "--parts-receipt", str(receipt),
                          "--output", str(destination)])
        plan = bundle.record(destination / "manifest.json")["platforms"]["linux-x64"]["files"]
        self.assertFalse(plan["notices.txt"]["executable"])
        self.assertEqual(plan["notices.txt"]["file"]["sha256"], os.environ["LABYRINTH_NOTICES_SHA256"])
        with ZipFile(destination / "game-40001-linux-x64.zip") as archive:
            self.assertEqual(archive.read("notices.txt"), (self.trust / "notices.txt").read_bytes())
        self.refused()
        self.assertEqual(self.tool.call_count, 2)
        write(parts / "debug.log", b"unlisted build output")
        with self.assertRaisesRegex(ValueError, "Unexpected component receipt files"):
            components.component_record(parts, self.checkout.revision, "5.15", self.args.receipt)

    def test_each_protected_pin_and_release_approval_precede_tool_execution(self):
        for key in (*components.TRUST.values(), "LABYRINTH_PLAYER_RECEIPT_SHA256", "GITHUB_WORKFLOW_REF",
                    "GITHUB_REF_PROTECTED", "LABYRINTH_PREVIOUS_RELEASE_ID"):
            with self.subTest(key=key), patch.dict(os.environ, {key: "0" * 64}):
                self.refused()
        with patch.object(self.inspect, "return_value", replace(self.checkout, dirty=True)):
            self.refused()
        self.arguments[1] = str(self.root / "Labyrinth.app")
        self.refused()
        self.arguments[1] = str(self.args.product)
        self.job["identity"]["id"] = 0
        with patch.dict(os.environ, {"LABYRINTH_PLAYER_RECEIPT_SHA256": record(self.args.receipt, self.job)}):
            self.refused()
        self.tool.assert_not_called()

    def test_reject_modified_player_even_with_matching_receipt_pin(self):
        self.args.product.write_bytes(self.elf + b"changed")
        self.refused()
        self.tool.assert_not_called()

    def test_credentials_links_and_executable_notices_do_not_enter_a_build(self):
        extra = self.trust / "unapproved"
        write(extra, b"extra")
        self.refused()
        extra.unlink()
        notice = self.trust / "notices.txt"
        notice.chmod(0o755)
        self.refused()
        notice.rename(self.root / "source")
        notice.symlink_to(self.root / "source")
        self.refused()
        self.tool.assert_not_called()

    def test_pinned_but_unusable_trust_data_is_refused(self):
        for name, contents in (("trusted_root.json", b'{"tlogs": []}'), ("notices.txt", b"\x00data")):
            with self.subTest(name=name):
                path = self.trust / name
                previous = path.read_bytes()
                with patch.dict(os.environ, {components.TRUST[name]: write(path, contents)}):
                    self.refused()
                path.write_bytes(previous)
        self.tool.assert_not_called()

    def test_publish_failure_or_unexpected_sidecars_leave_no_receipt(self):
        for names in (components.REQUIRED - {"libcoreclr.so"}, components.REQUIRED | {"libother.so"},
                      components.REQUIRED | {"log.txt"}, components.REQUIRED | {"private/part.dll"}):
            self.publish = names
            self.refused()
        self.tool.side_effect = subprocess.TimeoutExpired("inert", 180)
        self.refused()

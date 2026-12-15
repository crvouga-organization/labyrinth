"""Offline checks for the installer, runner, and refusal paths."""

import contextlib
import io
import json
from pathlib import Path
import tarfile
import tempfile
import unittest
from unittest import mock

import doctor
import image
import policy
import run
from policy import Blocked


def metadata(archive):
    return {"url": policy.DOWNLOAD + archive.path, "integrity": "md5-" + archive.checksum,
            "downloadSize": {"value": archive.size, "unit": "BYTE"},
            "installedSize": {"value": archive.unpacked, "unit": "BYTE"}}


class InstallerTests(unittest.TestCase):
    def test_no_graphical_fallback(self):
        for target in policy.TARGETS:
            policy.negative_control(target)
            module = policy.module(target)
            package = metadata(policy.HEADLESS)
            host = {"platform": "LINUX", "architecture": "X86_64",
                    "url": package["url"].replace("LinuxEditorHeadlessInstaller", "LinuxEditorInstaller"),
                    "headlessEditor": package,
                    "modules": [dict(metadata(module), id=module.name, noHeadlessEditorSupport=False)]}
            api = {"results": [{"version": policy.VERSION, "shortRevision": policy.REVISION,
                                "stream": "LTS", "downloads": [host]}]}
            policy.check_release(api, target)
            with self.assertRaises(Blocked):
                policy.check_release(api, "ios")
            host["modules"][0]["noHeadlessEditorSupport"] = True
            with self.assertRaises(Blocked):
                policy.check_release(api, target)
            host["modules"][0]["noHeadlessEditorSupport"] = False
            for key, value in (("url", host["url"]), ("integrity", "wrong"), ("downloadSize", {})):
                with mock.patch.dict(package, {key: value}), self.assertRaises(Blocked):
                    policy.check_release(api, target)
            del host["headlessEditor"]
            with self.assertRaises(Blocked):
                policy.check_release(api, target)

    def test_no_hidden_gui_or_activation(self):
        for text in ("Unity%20Hub.app", "xvfb-run -a Unity -batchmode -nographics", "weston --headless",
                     "XWayland", "game-ci/unity-builder@4", "unityci/editor:6000", "Unity -serial X",
                     "unity terms accept 6000.7.0f1 --yes", "UnityHub.AppImage", "/usr/bin/xdotool",
                     "https://example/LinuxEditorInstaller/Unity-6000.7.0f1.tar.xz"):
            with self.subTest(text=text), self.assertRaises(Blocked):
                policy.check_surface([text])
        policy.check_surface(["Unity -batchmode", "LinuxEditorHeadlessInstaller", "linux-server"])

    def test_control_fails_if_policy_were_disabled(self):
        with mock.patch.object(policy, "check_installer"), mock.patch.object(image, "urlopen") as fetch:
            with self.assertRaises(Blocked):
                image.release("server")
            fetch.assert_not_called()

    def test_signed_base_must_have_expected_leaf_on_every_signature(self):
        leaf = {"issuedTo": "CN=Unity,O=Unity Technologies SF,SERIALNUMBER=3183233,C=US",
                "issuedBy": "CN=DigiCert Trusted G4 Code Signing RSA4096 SHA384 2021 CA1,O=DigiCert Inc"}
        signatures = [{"certificates": [leaf], "signedArtifact": {"digest": policy.BASE.split("@")[1]}}]
        policy.check_signatures({"Signatures": signatures})
        for key, value in (("issuedTo", "O=Unity Technologies SF,SERIALNUMBER=31832330"),
                           ("issuedBy", "CN=Another Issuer"), ("issuedTo", "O=Other,SERIALNUMBER=3183233")):
            extra = dict(signatures[0], certificates=[dict(leaf, **{key: value})])
            with self.assertRaises(Blocked):
                policy.check_signatures({"Signatures": signatures + [extra]})
        with self.assertRaises(Blocked):
            policy.check_signatures({"Signatures": [dict(signatures[0], signedArtifact={"digest": "other"})]})
        for value in (None, {}, {"Signatures": []}, {"Signatures": [{"certificates": []}]}):
            with self.assertRaises(Blocked):
                policy.check_signatures(value)

    def test_cache_requires_every_archive_and_rejects_changed_bytes(self):
        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp)
            expected = [policy.Archive("a", "test-a", 3, 6, "kAFQmDzST7DWlj99KOF/cg=="),
                        policy.Archive("b", "test-b", 1, 2, "DMF1ucDxtqgxw5niaXcmYQ==")]
            (root / "a").write_bytes(b"abc")
            with self.assertRaises(Blocked):
                policy.check_cache(root, expected)
            (root / "b").write_bytes(b"a")
            receipts = policy.check_cache(root, expected)
            self.assertEqual("ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad",
                             receipts["a"]["sha256"])
            (root / "a").write_bytes(b"abd")
            with self.assertRaises(Blocked):
                policy.check_cache(root, expected)
            (root / "a").write_bytes(b"abc")
            (root / "c").write_bytes(b"a")
            with self.assertRaises(Blocked):
                policy.check_cache(root, expected)

    def test_receipt_cannot_relabel_an_editor_or_swap_its_binary(self):
        items = (policy.HEADLESS, policy.module("server"))
        record = {"base": policy.BASE, "version": policy.VERSION, "revision": policy.REVISION,
                  "target": "server", "install": policy.install_command("server"),
                  "archives": {a.name: dict(metadata(a), size=a.size, sha256="a"*64) for a in items},
                  "editor_sha256": "1" * 64}
        with mock.patch.object(image, "digest", return_value="1"*64):
            image.check_receipt(record, "server")
            with self.assertRaises(Blocked):
                image.check_receipt(record, "mac")
        with mock.patch.object(image, "digest", return_value="2"*64), self.assertRaises(Blocked):
            image.check_receipt(record, "server")

    def test_cli_install_is_compared_to_the_executable_in_the_archive(self):
        with tempfile.TemporaryDirectory() as tmp:
            binary = Path(tmp) / "Unity"
            binary.write_bytes(b"headless")
            binary.chmod(0o755)
            archive = Path(tmp) / "installer"
            with tarfile.open(archive, mode="w:xz") as tar:
                tar.add(binary, arcname="./Editor/Unity")
            size = archive.stat().st_size
            self.assertEqual(image.digest(binary), image.check_binary(Path(tmp), size, binary))
            binary.write_bytes(b"ordinary")
            with self.assertRaises(Blocked):
                image.check_binary(Path(tmp), size, binary)


class RunnerTests(unittest.TestCase):
    def test_plan_never_fetches_or_runs_software(self):
        with mock.patch.object(image, "urlopen") as fetch, mock.patch.object(run.subprocess, "run") as invoke:
            for job in (*run.PRODUCTS, *run.TESTS):
                output = io.StringIO()
                with contextlib.redirect_stdout(output):
                    run.perform(job, plan=True)
                self.assertIn(policy.BASE, output.getvalue())
                self.assertIn("--headless", output.getvalue())
                self.assertNotIn("--accept-eula", output.getvalue())
            invoke.assert_not_called()
            fetch.assert_not_called()

    def test_mac_release_is_blocked_before_build_or_network(self):
        with mock.patch.object(doctor, "preflight") as check, mock.patch.object(run, "build_image") as build:
            with self.assertRaisesRegex(Blocked, "CoreCLR"):
                run.perform("mac", release=True)
            check.assert_not_called()
            build.assert_not_called()

    def test_ineligible_runner_gets_no_configuration_or_image(self):
        with (mock.patch.object(doctor, "actions", return_value=False),
              mock.patch.object(doctor, "host_checks", return_value=[]),
              mock.patch.object(doctor, "license_health") as health,
              mock.patch.object(run, "build_image") as build,
              contextlib.redirect_stdout(io.StringIO())):
            with self.assertRaises(Blocked):
                run.perform("server")
            health.assert_not_called()
            build.assert_not_called()

    def test_private_license_config_never_printed(self):
        secret = "private-value"
        with tempfile.TemporaryDirectory() as tmp:
            path = Path(tmp) / "config"
            path.write_text(json.dumps({"licensingServiceBaseUrl": f"http://x:{secret}@server", "toolset": secret}))
            with mock.patch.object(doctor, "build_opener") as opener, self.assertRaises(Blocked) as reason:
                doctor.license_health(path)
            self.assertNotIn(secret, str(reason.exception))
            opener.assert_not_called()
            path.write_text(json.dumps({"licensingServiceBaseUrl": "https://licensing.invalid", "toolset": secret}))
            with mock.patch.object(doctor, "build_opener") as opener:
                response = opener.return_value.open.return_value.__enter__.return_value
                response.status = 200
                response.read.return_value = b'{"serverStatus": "Healthy"}'
                doctor.license_health(path)
                opener.return_value.open.assert_called_once_with("https://licensing.invalid/v1/status", timeout=8)
                response.read.return_value = b'{"serverStatus": "Unhealthy"}'
                with self.assertRaises(Blocked):
                    doctor.license_health(path)

    def test_server_and_packaged_player_are_distinct(self):
        _, server = run.arguments("server", release=True)
        self.assertEqual("Server", server[server.index("-standaloneBuildSubtarget")+1])
        self.assertIn("Labyrinth.Editor.Build.Server", server)
        self.assertIn("-labRelease", server)
        _, play = run.arguments("play")
        self.assertIn("StandaloneLinux64", play)
        self.assertNotIn("-quit", play)
        argv = run.docker_args("sha256:"+"1"*64, Path("/output"), play)
        self.assertIn("--shm-size=8g", argv)
        self.assertIn("--pull=never", argv)
        self.assertIn("dst=/usr/share/unity3d/config/services-config.json,readonly", " ".join(argv))
        with self.assertRaises(Blocked):
            run.docker_args("unityci/editor:latest", Path("/out"), play)

    def test_xml_must_contain_real_successful_required_tests(self):
        with tempfile.TemporaryDirectory() as tmp:
            xml = Path(tmp) / "result.xml"
            for job, (_, _, case) in run.TESTS.items():
                valid = (f'<test-run result="Passed" total="1" passed="1" skipped="0">'
                         f'<test-case fullname="{case}" result="Passed"/></test-run>')
                xml.write_text(valid)
                self.assertEqual(1, run.verify_tests(xml, job))
                for bad in ("", "<test-run/>", valid.replace("Passed", "Skipped"),
                            valid.replace(case, "Different.Test"), valid.replace('skipped="0"', 'skipped="1"'),
                            valid.replace('total="1"', 'total="0"')):
                    xml.write_text(bad)
                    with self.assertRaises(Blocked):
                        run.verify_tests(xml, job)

    def test_missing_or_incomplete_server_is_never_a_build(self):
        with tempfile.TemporaryDirectory() as tmp:
            builds = Path(tmp)
            product = builds / run.PRODUCTS["server"]
            with self.assertRaises(Blocked):
                run.verify_build(builds, "server")
            product.parent.mkdir()
            (product.parent / "UnityPlayer.so").touch()
            (product.parent / "LabyrinthServer_Data").mkdir()
            product.write_bytes(b"missing architecture")
            product.chmod(0o755)
            with self.assertRaises(Blocked):
                run.verify_build(builds, "server")

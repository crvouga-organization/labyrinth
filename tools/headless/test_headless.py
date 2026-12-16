"""Offline checks for the installer, runner, and refusal paths."""

import contextlib
import io
import json
from pathlib import Path
import plistlib
import tarfile
import tempfile
import unittest
from unittest import mock

import doctor
import identity
import image
import packages
import policy
import run
from policy import Blocked
from player.test_server_payload import SERVER_ASSEMBLIES, make_server_payload


def metadata(archive):
    return {"url": policy.DOWNLOAD + archive.path, "integrity": "md5-" + archive.checksum,
            "downloadSize": {"value": archive.size, "unit": "BYTE"},
            "installedSize": {"value": archive.unpacked, "unit": "BYTE"}}


class InstallerTests(unittest.TestCase):
    def test_core_dependency_regression_is_rejected_before_network(self):
        lock = doctor.project_lock(doctor.PROJECT)
        for key, item in (("version", "1.20.2"), ("source", "registry"), ("url", "https://invalid.invalid"),
                          ("dependencies", {"com.unity.modules.uielements": "2.0.0"})):
            with (self.subTest(key=key), mock.patch.dict(lock["com.unity.inputsystem"], {key: item}),
                  mock.patch.object(packages, "urlopen") as fetch, self.assertRaises(Blocked)):
                packages.compare_public_metadata(lock)
            fetch.assert_not_called()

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
                     "unity terms accept 6000.7.0f1 --yes", "UnityHub.AppImage", "UnityHubSetup.exe", "/usr/bin/xdotool",
                     "https://example/LinuxEditorInstaller/Unity-6000.7.0f1.tar.xz"):
            with self.subTest(text=text), self.assertRaises(Blocked):
                policy.check_surface([text])
        policy.check_surface(["LinuxEditorHeadlessInstaller", "linux-server"])
        command = [str(policy.EDITOR), "-batchmode", "-nographics"]
        policy.check_editor_process(command)
        for unsafe in (["Unity", *command[1:]], ["unityhub", *command], command[:-1],
                       [*command, "unity", "terms", "accept"]):
            with self.subTest(unsafe=unsafe), self.assertRaises(Blocked):
                policy.check_editor_process(unsafe)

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
                  "archives": {a.name: dict(url=policy.DOWNLOAD + a.path, size=a.size, sha256="a"*64)
                               for a in items},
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
        path = mock.Mock(spec=Path)
        path.read_text.return_value = json.dumps({"licensingServiceBaseUrl": f"http://x:{secret}@server", "toolset": secret})
        with mock.patch.object(doctor, "build_opener") as opener, self.assertRaises(Blocked) as reason:
            doctor.license_health(path)
        self.assertNotIn(secret, str(reason.exception))
        opener.assert_not_called()
        path.read_text.return_value = json.dumps({"licensingServiceBaseUrl": "https://licensing.invalid", "toolset": secret})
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
        _, prepare = run.arguments("play", prepare=True)
        self.assertIn("Labyrinth.Editor.Build.PreparePlay", prepare)
        self.assertNotIn("-runTests", prepare)
        self.assertIn("-quit", prepare)
        argv = run.docker_args("sha256:"+"1"*64, Path("/output"), play)
        self.assertIn("--shm-size=8g", argv)
        self.assertIn("--pull=never", argv)
        self.assertIn("dst=/usr/share/unity3d/config/services-config.json,readonly", " ".join(argv))
        self.assertIn("src=/Project,dst=/workspace/project", " ".join(argv))
        self.assertIn("dst=/workspace/project/Library", " ".join(argv))
        self.assertNotIn(f"src={doctor.PROJECT},", " ".join(argv))
        self.assertIn("dst=/run/labyrinth-build.json,readonly", " ".join(argv))
        with self.assertRaises(Blocked):
            run.docker_args("unityci/editor:latest", Path("/out"), play)

    def test_xml_must_contain_real_successful_required_tests(self):
        with tempfile.TemporaryDirectory() as tmp:
            xml = Path(tmp) / "result.xml"
            for job, (_, _, cases) in run.TESTS.items():
                count = len(cases)
                rows = ''.join(f'<test-case fullname="{case}" result="Passed"/>' for case in cases)
                valid = (f'<test-run result="Passed" total="{count}" passed="{count}" skipped="0">'
                         f'{rows}</test-run>')
                xml.write_text(valid)
                self.assertEqual(count, run.verify_tests(xml, job))
                for bad in ("", "<test-run/>", valid.replace("Passed", "Skipped"),
                            *(valid.replace(case, "Different.Test") for case in cases),
                            valid.replace('skipped="0"', 'skipped="1"'),
                            valid.replace(f'total="{count}"', 'total="0"')):
                    xml.write_text(bad)
                    with self.assertRaises(Blocked):
                        run.verify_tests(xml, job)

    def test_edit_mode_requires_the_full_journey_even_when_the_smoke_test_passes(self):
        with tempfile.TemporaryDirectory() as tmp:
            xml = Path(tmp) / "results.xml"
            xml.write_text('<test-run result="Passed" total="1" passed="1">'
                           '<test-case fullname="Labyrinth.Tests.AuthorityTests.AdmitOnlyFreshInput" '
                           'result="Passed"/></test-run>')
            with self.assertRaises(Blocked):
                run.verify_tests(xml, "edit")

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
            with self.assertRaisesRegex(ValueError, "GameAssembly"):
                run.verify_build(builds, "server")
            data = make_server_payload(product.parent)
            with self.assertRaisesRegex(Blocked, "ELF"):
                run.verify_build(builds, "server")
            product.write_bytes(b"\x7fELF\x02\x01" + bytes(12) + b"\x3e\x00" + bytes(12))
            self.assertEqual(image.digest(product), run.verify_build(builds, "server"))
            table = data / "ScriptingAssemblies.json"
            rows = json.loads(table.read_bytes())
            rows["names"].append("Labyrinth.Rendering.dll")
            rows["types"].append(2)
            table.write_text(json.dumps(rows))
            with self.assertRaisesRegex(ValueError, "server assemblies"):
                run.verify_build(builds, "server")

    def test_mac_validation_requires_arm64_and_coreclr(self):
        with tempfile.TemporaryDirectory() as tmp:
            builds = Path(tmp)
            contents = builds / run.PRODUCTS["mac"] / "Contents"
            binary = contents / "MacOS/Labyrinth"
            binary.parent.mkdir(parents=True)
            (contents / "Info.plist").write_bytes(plistlib.dumps({
                "CFBundleExecutable": "Labyrinth", "CFBundleIdentifier": "dev.chrisvouga.labyrinth"
            }))
            binary.write_bytes(bytes.fromhex("cffaedfe07000001"))
            binary.chmod(0o755)
            with self.assertRaisesRegex(Blocked, "CoreCLR"):
                run.verify_build(builds, "mac")
            (contents / "libcoreclr.dylib").touch()
            with self.assertRaisesRegex(Blocked, "arm64"):
                run.verify_build(builds, "mac")
            binary.write_bytes(bytes.fromhex("cffaedfe0c000001"))
            self.assertEqual(image.digest(binary), run.verify_build(builds, "mac"))

    def test_report_matches_the_requested_subtarget_and_backend(self):
        with tempfile.TemporaryDirectory() as tmp:
            path = Path(tmp) / "build.json"
            report = {"platform": "StandaloneLinux64", "subtarget": "Server", "editor": policy.VERSION,
                      "output": "Builds/Server/LabyrinthServer", "release": True, "backend": "IL2CPP",
                      "hz": 30, "protocol": 14, "generator": 2, "schema": 1,
                      "unityBuildId": "1" * 32, "size": 100,
                      "assemblies": list(SERVER_ASSEMBLIES)}
            path.write_text(json.dumps(report))
            self.assertEqual(report, run.verify_report(path, "server", True))
            for key, value in (("backend", "Mono2x"), ("editor", "wrong"), ("subtarget", "Player"),
                               ("assemblies", list(SERVER_ASSEMBLIES[:-1])),
                               ("assemblies", list(SERVER_ASSEMBLIES) + ["Labyrinth.Contracts"]),
                               ("release", False), ("size", 0), ("assemblies", []), ("hz", 60)):
                path.write_text(json.dumps(dict(report, **{key: value})))
                with self.subTest(key=key), self.assertRaises(Blocked):
                    run.verify_report(path, "server", True)

    def test_local_output_survives_failed_replacement(self):
        with tempfile.TemporaryDirectory() as tmp, mock.patch.object(doctor, "PROJECT", Path(tmp) / "project"):
            old = doctor.PROJECT / "Builds" / run.PRODUCTS["server"]
            old.parent.mkdir(parents=True)
            old.write_text("previous")
            stage = Path(tmp) / "stage"
            stage.mkdir()
            with self.assertRaises((OSError, ValueError)):
                run.install_build(stage, "server", {})
            self.assertEqual("previous", old.read_text())
            fresh = stage / "Project/Builds" / run.PRODUCTS["server"]
            fresh.parent.mkdir(parents=True)
            fresh.write_text("fresh")
            receipt = {"revision": "a" * 40, "job": "server"}
            pointer = Path(tmp) / "server.json"
            pointer.mkdir()
            with self.assertRaises(OSError):
                run.install_build(stage, "server", receipt)
            self.assertEqual("previous", old.read_text())
            self.assertEqual("fresh", fresh.read_text())
            pointer.rmdir()
            run.install_build(stage, "server", receipt)
            self.assertEqual("fresh", old.read_text())
            self.assertEqual("previous", (stage / "previous" / old.name).read_text())
            self.assertEqual(pointer.read_bytes(), (stage / "job.json").read_bytes())
            self.assertEqual(json.loads(pointer.read_bytes())["packageSha256"], run.package_digest(old.parent))
            (old.parent / "catalogue").write_text("unexpected")
            self.assertNotEqual(receipt["packageSha256"], run.package_digest(old.parent))

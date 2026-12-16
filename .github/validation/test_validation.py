"""Offline checks for the exact hosted admission script and private package."""

from contextlib import redirect_stdout
import io
import json
import os
from pathlib import Path
import tarfile
import tempfile
import textwrap
from types import SimpleNamespace
import unittest
from unittest.mock import patch

import bundle
from player.build import content_digest


REPO = "crvouga-organization/labyrinth"
SHA = "ab" * 20
REF = "refs/heads/review/test"
WORKFLOWS = Path(__file__).resolve().parents[1] / "workflows"
WORKFLOW = (WORKFLOWS / "unity-validation.yml").read_text()
GATE = textwrap.dedent(WORKFLOW.split("python3 -I - <<'PY'\n", 1)[1].split("\n          PY", 1)[0])


class Admission(unittest.TestCase):
    def run_gate(self, *, env=None, repo=None, target="edit", draft=True, head=None, reviewers=True):
        with tempfile.TemporaryDirectory() as temp:
            event = Path(temp) / "event.json"
            event.write_text(json.dumps({
                "repository": {"full_name": REPO, "private": True, "fork": False, **(repo or {})},
                "inputs": {"validation": target},
            }))
            output = Path(temp) / "output"
            config = {
                "GITHUB_EVENT_PATH": str(event), "GITHUB_OUTPUT": str(output), "READ_TOKEN": "offline",
                "GITHUB_EVENT_NAME": "workflow_dispatch", "GITHUB_RUN_ATTEMPT": "1",
                "GITHUB_REPOSITORY": REPO, "GITHUB_REF": REF, "GITHUB_SHA": SHA,
                "GITHUB_WORKFLOW_SHA": SHA, "GITHUB_WORKFLOW_REF": f"{REPO}/.github/workflows/verify.yml@{REF}",
                "APPROVED_SHA": SHA, "APPROVED_REF": REF, "APPROVED_GROUP": "Approved Group", **(env or {}),
            }
            pull = {"state": "open", "draft": draft, "base": {"ref": "main"}, "head": {
                "repo": {"full_name": REPO}, "ref": "review/test", "sha": SHA, **(head or {}),
            }}
            rules = [{"type": "required_reviewers", "reviewers": [{"type": "Team"}]}] if reviewers else []

            def response(request, timeout):
                self.assertEqual(request.get_method(), "GET")
                self.assertEqual(timeout, 15)
                path = request.full_url.removeprefix(f"https://api.github.com/repos/{REPO}/")
                if path.startswith("pulls?"):
                    self.assertIn("review%2Ftest", path)
                    return io.BytesIO(json.dumps([pull]).encode())
                self.assertEqual(path, "environments/unity-validation")
                return io.BytesIO(json.dumps({"protection_rules": rules}).encode())

            with patch.dict(os.environ, config, clear=True), patch("urllib.request.urlopen", response):
                exec(compile(GATE, "unity-validation.yml", "exec"), {})
            return output.read_text()

    def test_only_one_checked_target(self):
        for target in ("edit", "play", "server", "linux", "mac"):
            self.assertEqual(self.run_gate(target=target), f"group=Approved Group\ntarget={target}\n")
            self.assertIn(f"{target}) ./lab {'test' if target in ('edit', 'play') else 'build'} {target} ;;", WORKFLOW)
        for target in ("expedition", "release", "mac --release", "server\ngroup=Default"):
            with self.assertRaises(SystemExit):
                self.run_gate(target=target)

    def test_no_implicit_trust(self):
        for key, value in [
            ("APPROVED_GROUP", ""), ("APPROVED_GROUP", "default"), ("APPROVED_GROUP", "A\ntarget=mac"),
            ("APPROVED_SHA", ""), ("APPROVED_SHA", SHA[:12]), ("APPROVED_SHA", SHA.upper()),
            ("GITHUB_WORKFLOW_SHA", "f" * 40), ("GITHUB_WORKFLOW_REF", "another/file.yml"),
            ("APPROVED_REF", ""), ("GITHUB_REF", "refs/heads/main"), ("GITHUB_REF", "refs/tags/test"),
            ("GITHUB_REPOSITORY", "someone/fork"), ("GITHUB_RUN_ATTEMPT", "2"),
            ("GITHUB_EVENT_NAME", "schedule"), ("GITHUB_EVENT_NAME", "pull_request"),
        ]:
            with self.subTest(key=key), self.assertRaises(SystemExit):
                self.run_gate(env={key: value})
        for changes in ({"repo": {"private": False}}, {"repo": {"fork": True}}, {"reviewers": False},
                        {"draft": False}, {"head": {"sha": "e" * 40}}, {"head": {"repo": {"full_name": "a/fork"}}}):
            with self.subTest(changes=changes), self.assertRaises(SystemExit):
                self.run_gate(**changes)

    def test_workflow_scope(self):
        caller = (WORKFLOWS / "verify.yml").read_text()
        self.assertIn("if: github.event_name == 'workflow_dispatch' && inputs.validation != 'expedition'", caller)
        self.assertIn("uses: ./.github/workflows/unity-validation.yml", caller)
        self.assertIn("workflow_call:", WORKFLOW)
        self.assertIn("needs: authorize", WORKFLOW)
        self.assertIn("deployment: false", WORKFLOW)
        self.assertIn("group: ${{ needs.authorize.outputs.group }}", WORKFLOW)
        self.assertIn("success() && github.event.repository.private", WORKFLOW)
        self.assertIn("platform/cloudflare", WORKFLOW)
        probe = WORKFLOW.index("run: python3 -IB tools/player/server_check.py")
        self.assertLess(WORKFLOW.index("server) ./lab build server"), probe)
        self.assertLess(probe, WORKFLOW.index("run: python3 -IB .github/validation/bundle.py"))
        self.assertEqual("if: env.TARGET == 'server'", WORKFLOW[:probe].splitlines()[-2].strip())
        for text in ("secrets:", "secrets.", "pull_request_target", ": write", "--release", "workflow_dispatch:"):
            self.assertNotIn(text, WORKFLOW)

    def test_room_recovery_only_uses_the_reviewed_run(self):
        build, recovery = WORKFLOW.split("\n  recovery:\n")
        for name in ("archive_sha256", "receipt_sha256"):
            self.assertIn(f"steps.bundle.outputs.{name}", build)
            self.assertIn(f"needs.validate.outputs.{name}", recovery)
        for text in ("needs: [authorize, validate]", "success() && github.event.repository.private",
                     "needs.authorize.outputs.target == 'server'", "runs-on: ubuntu-24.04",
                     "ref: ${{ github.sha }}", "persist-credentials: false",
                     "name: validation-server-${{ github.sha }}-${{ github.run_id }}",
                     "digest-mismatch: error", "npm --prefix platform/cloudflare ci --ignore-scripts",
                     "npm --prefix platform/cloudflare run check", "python3 -IB tools/lobby.py"):
            self.assertIn(text, recovery)
        for text in ("self-hosted", "github-token:", "run-id:", "upload-artifact", "docker ", "deploy"):
            self.assertNotIn(text, recovery)
        self.assertLess(recovery.index("validation/receive.py"), recovery.index("validation/loopback.sh"))
        script = Path(__file__).with_name("loopback.sh").read_text()
        for text in ("unshare --net", "ip link set dev lo up", "setpriv --reuid", "--clear-groups",
                     "--no-new-privs", "--bounding-set=-all", "env -i", "npm --prefix platform/cloudflare test",
                     "GITHUB_ACTIONS=true", "${GITHUB_ACTIONS+1}"):
            self.assertIn(text, script)

    def test_failed_build_can_keep_only_verified_evidence(self):
        action = (Path(__file__).parent / "evidence/action.yml").read_text()
        verify, retain = action.split("- name: Retain the job record")
        self.assertIn("if: always()", verify)
        self.assertIn("steps.verified.outcome == 'success'", retain)


class Package(unittest.TestCase):
    def test_server_libraries_come_from_the_same_package(self):
        with tempfile.TemporaryDirectory() as tmp:
            folder = Path(tmp)
            name = "lib_burst_generated.so"
            source = {"job": "server", "burstLibraries": [name]}
            with self.assertRaises(ValueError):
                bundle.burst_libraries(folder, source)
            (folder / name).write_bytes(b"\x7fELF\x02\x01" + bytes(12) + b"\x3e\0")
            self.assertEqual([name], bundle.burst_libraries(folder, source))
            for bad in ([], ["other.so"], ["../" + name], [name, name], [None], name,
                        ["lib_burst_generated.dylib"], ["lib_burst_generated.log"]):
                with self.assertRaises(ValueError):
                    bundle.burst_libraries(folder, dict(source, burstLibraries=bad))

    def test_native_burst_must_be_regular_and_match_the_target(self):
        with tempfile.TemporaryDirectory() as tmp:
            folder = Path(tmp).resolve()
            elf = b"\x7fELF\x02\x01" + bytes(12) + b"\x3e\0"
            arm = bytes.fromhex("cffaedfe0c000001")
            for job, suffix, correct, wrong in (("mac", ".bundle", arm, elf), ("mac", ".dylib", arm, elf),
                                                 ("linux", ".so", elf, arm), ("server", ".so", elf, arm)):
                with self.subTest(job=job, suffix=suffix):
                    leaf = folder / ("lib_burst_generated" + suffix)
                    source = {"job": job, "burstLibraries": [leaf.name]}
                    leaf.write_bytes(wrong)
                    with self.assertRaisesRegex(ValueError, "native"):
                        bundle.burst_libraries(folder, source)
                    leaf.write_bytes(correct)
                    self.assertEqual(bundle.burst_libraries(folder, source), [leaf.name])
                    leaf.replace(folder / "runtime")
                    leaf.symlink_to("runtime")
                    with self.assertRaisesRegex(ValueError, "regular"):
                        bundle.burst_libraries(folder, source)
                    leaf.unlink()

    def test_archive_has_no_runner_identity_or_logs(self):
        with tempfile.TemporaryDirectory() as temp:
            folder = Path(temp)
            (folder / "player").write_bytes(b"fixture")
            (folder / "player").chmod(0o755)
            data = io.BytesIO()
            with tarfile.open(fileobj=data, mode="w") as archive:
                archive.add(folder, arcname="Linux", filter=bundle.clean_member)
            data.seek(0)
            with tarfile.open(fileobj=data) as archive:
                member = archive.getmember("Linux/player")
                self.assertEqual((member.mode, member.uid, member.gid, member.uname, member.gname),
                                 (0o755, 0, 0, "", ""))
        for name in ("Linux/editor.log", "Mac/.local/fixture", "Server/services-config.json", "../outside"):
            with self.assertRaises(ValueError):
                bundle.clean_member(tarfile.TarInfo(name))

    def sample(self):
        checkout = SimpleNamespace(revision=SHA, packages="e" * 64, trees={}, editor="6000.7.0f1")
        recipe = {"format": 1, "trees": {}, "islands.index": "1" * 64, "reusable": "2" * 64}
        identity = dict(id=0, revision=SHA, content=content_digest(recipe, {}), protocol=14, generator=2, schema=1)
        source = dict(job="linux", burstLibraries=[], release=False, revision=SHA, image="sha256:" + "b" * 64,
                      packagesSha256=checkout.packages, executableSha256="3" * 64, packageSha256="4" * 64,
                      identity=identity, contentInputs=recipe, diagnostic="private",
                      build=dict(editor=checkout.editor, output="Builds/Linux/Labyrinth", platform="StandaloneLinux64",
                                 backend="IL2CPP", subtarget="Player", release=False, hz=30, unityBuildId="a" * 32,
                                 size=1, protocol=14, generator=2, schema=1, folder="private",
                                 assemblies=["Labyrinth.Player", "Labyrinth.Session", "Labyrinth.Simulation"]))
        return checkout, source

    def test_receipt_has_only_player_fields(self):
        checkout, source = self.sample()
        sanitized = bundle.receipt(checkout, "linux", source)
        self.assertNotIn("private", json.dumps(sanitized))
        self.assertEqual(sanitized["leaseReturn"], "unverified")
        for changes in ({"release": True}, {"identity": {**source["identity"], "id": 1}}, {"revision": "e" * 40}):
            with self.assertRaises(ValueError):
                bundle.receipt(checkout, "linux", {**source, **changes})

    def test_frozen_package_round_trip(self):
        checkout, source = self.sample()
        with tempfile.TemporaryDirectory() as temp:
            checkout.root = root = Path(temp).resolve()
            pointer = bundle.receipt_path(root, "linux")
            pointer.parent.mkdir(parents=True)

            def staged(_, target, destination):
                self.assertEqual(target, "linux")
                player = destination / "Linux"
                player.mkdir()
                data = player / "data"
                data.write_bytes(b"offline package fixture")
                (player / "link").symlink_to(data.name)
                native = player / "lib_burst_generated.so"
                native.write_bytes(b"\x7fELF\x02\x01" + bytes(12) + b"\x3e\0")
                source["burstLibraries"] = [native.name]
                source["packageSha256"] = bundle.package_digest(player)
                pointer.write_text(json.dumps(source))
                return SimpleNamespace(digest=source["packageSha256"], receipt_sha256=bundle.file_digest(pointer))

            with patch.object(bundle.Build, "stage", side_effect=staged), redirect_stdout(io.StringIO()):
                bundle.package(checkout, "linux", SHA, root)
            artifact = root / "validation"
            self.assertEqual({p.name for p in artifact.iterdir()}, {"receipt.json", "player.tar.gz"})
            receipt = json.loads((artifact / "receipt.json").read_text())
            archive = artifact / "player.tar.gz"
            self.assertEqual(receipt["burstLibraries"], ["lib_burst_generated.so"])
            self.assertEqual(receipt["archiveSha256"], bundle.file_digest(archive))
            with tarfile.open(archive) as packed:
                packed.extractall(root / "reopened", filter="data")
            self.assertEqual(receipt["packageSha256"], bundle.package_digest(root / "reopened/Linux"))

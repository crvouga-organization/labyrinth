"""Inert release fixtures. No native executable, signing key or network access."""

from base64 import b64encode
import contextlib
from copy import deepcopy
from dataclasses import replace
from hashlib import sha256
import io
import json
import os
import random
import shutil
import subprocess
from unittest.mock import patch
from zipfile import ZipFile

import artifacts
import bundle
import channel
import macos
import release
from test_bundle import ProductFixture, record, write


BUILD = 9007199254741001  # Keep the exact integer across the JSON boundary.
CONTRACT = {"protocol": 14, "generator": 2, "schema": 1}


def evidence(blob):
    # Only the shape and digest are meaningful. Production must still call
    # the independent native verifier for both signatures.
    return {"mediaType": "application/vnd.dev.sigstore.bundle.v0.3+json",
            "messageSignature": {"messageDigest": {"algorithm": "SHA2_256",
                                 "digest": b64encode(sha256(blob).digest()).decode()}, "signature": "inert"},
            "verificationMaterial": {"certificate": {"rawBytes": "inert"}, "tlogEntries": [
                {"inclusionProof": {"rootHash": "inert", "checkpoint": {"envelope": "fixture é"}}}]}}


def encode(value):
    return json.dumps(value, indent=1, ensure_ascii=False).encode("utf-8") + b"\n"


class ChannelTests(ProductFixture):
    def setUp(self):
        super().setUp()
        self.fixture(False)
        notice = write(self.args.parts / "notices.txt", b"redistribution notices")
        self.companion["noticesSha256"] = self.companion["files"]["notices.txt"] = notice
        self.start = self.root / "unsigned"
        self.final = self.root / "verified"
        self.manifest = self.start / "manifest.json"
        self.manifest_bundle = self.root / "manifest.sigstore.json"
        self.archive_bundle = self.root / "archive.sigstore.json"
        self.archive = f"game-{BUILD}-linux-x64.zip"
        self.proof = f"channel-{BUILD}-linux-x64.json"
        self.data = self.args.product.parent / "Labyrinth_Data"
        record(self.root / "platform/cloudflare/room-contract.json", CONTRACT)
        digest = self.job["contentInputs"]["islands.index"]
        write(self.root / "tools/catalogue/islands.sha256", (digest + "\n").encode())
        for seed in (0, 2**64 - 1):
            write(self.root / f"content/islands/{digest}/{seed}.island.br", b"inert")
            write(self.data / f"StreamingAssets/Labyrinth/{seed}.island", b"island")
        (self.data / "Unused").mkdir()
        self.job["build"]["release"] = True
        self.job["identity"]["id"] = BUILD
        self.job.update(release=True, burstLibraries=[], packageSha256=bundle.package_digest(self.args.product.parent))
        env = {"GITHUB_WORKFLOW_REF": release.identity.DEPLOY, "GITHUB_SHA": self.checkout.revision,
               "GITHUB_REF": "refs/heads/main", "GITHUB_REF_PROTECTED": "true", "GITHUB_EVENT_NAME": "push",
               "GITHUB_RUN_ID": str(BUILD // 1000), "GITHUB_RUN_ATTEMPT": "1", "BUILD": str(BUILD),
               "LABYRINTH_PREVIOUS_RELEASE_ID": str(BUILD - 1), "DOTNET_STARTUP_HOOKS": "untrusted",
               "LD_PRELOAD": "untrusted", "PATH": "untrusted", "PRIVATE_FIXTURE": "do not forward"}
        self.enterContext(patch.dict(os.environ, env, clear=True))
        self.enterContext(patch.object(release, "desktop", return_value="linux"))
        self.inspect = self.enterContext(patch.object(bundle.Checkout, "inspect", return_value=self.checkout))
        self.native = self.enterContext(patch("subprocess.run", side_effect=AssertionError("Unexpected process")))
        self.issue()

    def issue(self, job=None, parts=None):
        player = record(self.args.receipt, job or self.job)
        companion = dict(parts or self.companion, playerReceiptSha256=player)
        os.environ["LABYRINTH_PLAYER_RECEIPT_SHA256"] = player
        os.environ["LABYRINTH_DESKTOP_RECEIPT_SHA256"] = record(self.args.parts_receipt, companion)

    def arguments(self, command):
        out = self.start if command == "prepare" else self.final
        args = [command, "--output", str(out)]
        for name in ("product", "receipt", "parts", "parts_receipt"):
            args.extend(["--" + name.replace("_", "-"), str(getattr(self.args, name))])
        if command == "finalize":
            args.extend(["--manifest-bundle", str(self.manifest_bundle), "--archive-bundle", str(self.archive_bundle)])
        return args

    def execute(self, command):
        out = io.StringIO()
        with contextlib.redirect_stdout(out):
            channel.main(self.arguments(command))
        self.assertNotIn(str(self.root), out.getvalue())
        return json.loads(out.getvalue())

    def refused(self, command="prepare"):
        before = set(self.root.iterdir())
        out, err = io.StringIO(), io.StringIO()
        with contextlib.redirect_stdout(out), contextlib.redirect_stderr(err), self.assertRaises(SystemExit) as failure:
            channel.main(self.arguments(command))
        self.assertEqual(failure.exception.code, 1)
        self.assertEqual(out.getvalue(), "")
        self.assertNotIn(str(self.root), err.getvalue())
        self.assertNotIn("do not forward", err.getvalue())
        self.assertEqual(set(self.root.iterdir()), before)

    def prepare(self):
        summary = self.execute("prepare")
        self.native.assert_not_called()
        self.assertFalse(summary["verified"])
        self.assertEqual({p.name for p in self.start.iterdir()}, {"manifest.json", self.archive})
        write(self.manifest_bundle, encode(evidence(self.manifest.read_bytes())))
        write(self.archive_bundle, encode(evidence((self.start / self.archive).read_bytes())))
        return summary

    def test_reproduce_signed_bytes_and_require_the_exact_read_only_verifier(self):
        write(self.data / "resources.assets", random.Random(12).randbytes(artifacts.CHUNK + 64))
        write(self.data / "Plugins/x86_64/lib_burst_generated.so", self.args.product.read_bytes())
        self.job.update(burstLibraries=["lib_burst_generated.so"], packageSha256=bundle.package_digest(self.args.product.parent))
        self.issue()
        summary = self.prepare()
        raw, game = self.manifest.read_bytes(), (self.start / self.archive).read_bytes()
        manifest = json.loads(raw)
        package = manifest.pop("platforms")
        self.assertEqual(manifest, dict(self.job["identity"], format=2))
        self.assertEqual(list(package), ["linux-x64"])
        package = package["linux-x64"]
        self.assertEqual(set(package), {"minimumOs", "archive", "files", "chunks"})
        self.assertEqual(package["minimumOs"], "5.15")
        self.assertEqual(package["archive"], {"bytes": len(game), "sha256": sha256(game).hexdigest()})
        self.assertEqual(package["chunks"], [sha256(piece).hexdigest() for piece in
                         (game[:artifacts.CHUNK], game[artifacts.CHUNK:])])
        with ZipFile(self.start / self.archive) as zip_file:
            self.assertEqual(zip_file.namelist(), sorted(package["files"]))
            self.assertEqual(set(zip_file.namelist()), artifacts.files(self.args.product.parent).keys() |
                             self.companion["files"].keys())
            for item in zip_file.infolist():
                entry = package["files"][item.filename]
                self.assertEqual(item.external_attr >> 16, 0o100755 if entry["executable"] else 0o100644)
                self.assertEqual(entry["file"], {"bytes": item.file_size, "sha256": sha256(zip_file.read(item)).hexdigest()})

        def verifier(command, **options):
            executable, flag, proof, archive = command
            self.assertEqual(flag, "--verify-channel")
            self.assertEqual(executable.name, "Labyrinth.Bootstrap")
            self.assertNotEqual(executable.parent, self.args.parts)
            self.assertEqual({p: bundle.file_digest(executable.parent / p) for p in artifacts.files(executable.parent)},
                             self.companion["files"])
            self.assertFalse(any(options["cwd"].iterdir()))
            self.assertEqual(options["stdin"], subprocess.DEVNULL)
            self.assertEqual(options["stderr"], subprocess.DEVNULL)
            self.assertFalse(options.get("shell"))
            self.assertFalse(options["env"].keys() & os.environ.keys())
            self.assertEqual(archive.read_bytes(), game)
            body = proof.read_bytes()
            self.assertEqual(set(json.loads(body)), {"manifest", "bundle", "archiveBundle"})
            self.assertEqual(json.loads(body)["manifest"].encode(), raw)
            for path in (self.manifest_bundle, self.archive_bundle):
                self.assertIn(path.read_bytes(), body)
            self.assertFalse(self.final.exists())
            return subprocess.CompletedProcess(command, 0, json.dumps(self.job["identity"]).encode())

        # The input directory can be replaced after verification. Only the
        # privately checked copy is eligible to run or supply ZIP entries.
        def replace_inputs(*args):
            self.args.parts.rename(self.root / "old-parts")
            write(self.args.parts / "Labyrinth.Bootstrap", b"unchecked", True)
            return envelope(*args)

        envelope = channel.envelope
        self.native.side_effect = verifier
        os.utime(self.args.product, (1000, 1000))
        with patch.object(channel, "envelope", side_effect=replace_inputs):
            final = self.execute("finalize")
        self.native.assert_called_once()
        self.assertEqual({p.name for p in self.final.iterdir()}, {self.archive, self.proof})
        self.assertEqual((self.final / self.archive).read_bytes(), game)
        self.assertEqual(final, dict(summary, verified=True, proofSha256=bundle.file_digest(self.final / self.proof)))
        self.assertFalse(self.native.call_args.args[0][0].exists())

    def test_protected_revision_and_sequence_before_opening_a_product(self):
        for change in ({"GITHUB_WORKFLOW_REF": "other"}, {"GITHUB_REF_PROTECTED": "false"},
                       {"GITHUB_EVENT_NAME": "pull_request"}, {"GITHUB_REF": "refs/heads/other"},
                       {"BUILD": "0"}, {"BUILD": str(BUILD + 1)}, {"LABYRINTH_PREVIOUS_RELEASE_ID": str(BUILD)},
                       {"BUILD": str(10**19 + 1), "GITHUB_RUN_ID": str(10**16)},
                       {"LABYRINTH_PLAYER_RECEIPT_SHA256": ""}, {"LABYRINTH_DESKTOP_RECEIPT_SHA256": ""}):
            with self.subTest(change=change), patch.dict(os.environ, change):
                self.refused()
        self.inspect.assert_not_called()
        with patch.dict(os.environ, {"GITHUB_SHA": "0" * 40}):
            self.refused()
        self.inspect.return_value = replace(self.checkout, dirty=True)
        self.refused()
        self.inspect.side_effect = [self.checkout, replace(self.checkout, revision="e" * 40)]
        self.refused()
        self.native.assert_not_called()

    def test_experimental_mac_target_and_alternate_tools_cannot_be_enabled(self):
        with patch.object(self.args, "product", self.root / "Labyrinth.app"):
            for command in ("prepare", "finalize"):
                err = io.StringIO()
                args = self.arguments(command) + ["--signed-app", str(self.root / "sealed/Labyrinth.app")]
                with patch.object(release, "desktop", return_value="mac"), contextlib.redirect_stderr(err), \
                        self.assertRaises(SystemExit) as fail:
                    channel.main(args)
                self.assertEqual(fail.exception.code, 1)
                self.assertIn("experimental CoreCLR", err.getvalue())
        self.inspect.assert_not_called()
        for flag in ("--verifier", "--skip-verification", "--archive-bundle", "--release", "--manifest"):
            with self.subTest(flag=flag), contextlib.redirect_stderr(io.StringIO()), self.assertRaises(SystemExit) as fail:
                channel.main(self.arguments("prepare") + [flag, "unchecked"])
            self.assertEqual(fail.exception.code, 2)
        with contextlib.redirect_stderr(io.StringIO()), self.assertRaises(SystemExit) as fail:
            channel.main(self.arguments("finalize")[:-2])
        self.assertEqual(fail.exception.code, 2)
        self.native.assert_not_called()

    def test_release_requires_approved_non_executable_redistribution_notices(self):
        notice = self.args.parts / "notices.txt"
        self.issue(parts=dict(self.companion, noticesSha256="0" * 64))
        self.refused()
        self.issue()
        notice.chmod(0o755)
        self.refused()
        notice.unlink()
        missing = deepcopy(self.companion)
        del missing["files"]["notices.txt"], missing["noticesSha256"]
        self.issue(parts=missing)
        self.refused()
        self.native.assert_not_called()

    def test_release_receipt_cannot_be_relabelled_or_mixed(self):
        for group, key, value in (
            (None, "job", "server"), (None, "revision", "e" * 40), (None, "release", False),
            (None, "release", 1), (None, "image", "docker:tag"), (None, "packagesSha256", "e" * 64),
            (None, "packageSha256", "e" * 64), (None, "executableSha256", "e" * 64),
            (None, "burstLibraries", ["lib_burst_generated.so"]),
            ("identity", "id", 0), ("identity", "id", BUILD - 1), ("identity", "schema", True),
            ("identity", "revision", "d" * 40), ("identity", "content", "0" * 64),
            ("identity", "credential", "do not forward"), ("identity", "generator", 2.0),
            ("contentInputs", "reusable", "validation-only:missing"), ("contentInputs", "trees", {}),
            ("build", "release", False), ("build", "backend", "Mono2x"), ("build", "schema", True),
            ("build", "assemblies", ["Labyrinth.Session", "Labyrinth.Simulation"]),
            ("build", "assemblies", self.job["build"]["assemblies"] + ["Labyrinth.Tests"]),
            ("build", "output", "../Labyrinth"), ("build", "platform", "StandaloneOSX"),
            ("build", "size", True), ("build", "unityBuildId", "unverified"), ("build", "hz", 30.0)):
            with self.subTest(group=group, key=key, value=value):
                job = deepcopy(self.job)
                (job[group] if group else job)[key] = value
                self.issue(job)
                self.refused()
        job = deepcopy(self.job)
        job["identity"]["protocol"] = job["build"]["protocol"] = 15
        self.issue(job)
        self.refused()
        self.native.assert_not_called()

    def test_independent_receipt_pins_bind_exact_raw_inputs_and_the_verifier(self):
        for path in (self.args.receipt, self.args.parts_receipt):
            original = path.read_bytes()
            path.write_bytes(original + b"\n")
            self.refused()
            path.write_bytes(original)
        # Forging a complete, internally consistent inventory next to a
        # changed supervisor must not supply the independent digest.
        parts = deepcopy(self.companion)
        program = self.args.parts / "Labyrinth.Bootstrap"
        parts["files"][program.name] = write(program, program.read_bytes() + b"altered", True)
        record(self.args.parts_receipt, dict(parts, playerReceiptSha256=bundle.file_digest(self.args.receipt)))
        self.refused()
        self.issue()
        self.refused()
        self.native.assert_not_called()

    def test_private_state_and_unlisted_files_fail_even_with_a_matching_tree_digest(self):
        for name in ("state.json", "profiles/room.save", "seats/return.ticket", "profile.labyrinth",
                     "review.json", "credential.key", "Player.log", "unexpected.bin", "Plugins/tool",
                     "StreamingAssets/Ingredients/debug.meta", "StreamingAssets/Labyrinth/7.island",
                     "StreamingAssets/Logs/shipping.json", "StreamingAssets/Secrets/ticket.json"):
            with self.subTest(name=name):
                path = self.data / name
                write(path, b"do not forward")
                self.issue(dict(self.job, packageSha256=bundle.package_digest(self.args.product.parent)))
                self.refused()
                path.unlink()
        for name in ("GameAssembly.so", "Labyrinth_Data/StreamingAssets/Labyrinth/0.island"):
            path = self.args.product.parent / name
            old = path.read_bytes()
            path.unlink()
            self.issue(dict(self.job, packageSha256=bundle.package_digest(self.args.product.parent)))
            self.refused()
            write(path, old)
        self.native.assert_not_called()

    def test_output_is_new_private_canonical_and_separate(self):
        self.start.mkdir()
        sentinel = self.start / "keep"
        sentinel.write_bytes(b"old")
        self.refused()
        self.assertEqual(sentinel.read_bytes(), b"old")
        shutil.rmtree(self.start)
        self.start.symlink_to(self.root / "absent")
        self.refused()
        self.start.unlink()
        self.root.chmod(0o750)
        self.refused()
        self.root.chmod(0o700)
        self.args.parts.chmod(0o700)
        with patch.object(self, "start", self.args.parts / "package"):
            self.refused()
        linked = self.root / "linked"
        linked.symlink_to(self.root, target_is_directory=True)
        with patch.object(self, "start", linked / "package"):
            self.refused()
        self.assertFalse((self.root / "package").exists())
        self.native.assert_not_called()

    def test_archive_consumes_only_the_files_that_cleared_preflight(self):
        archive = artifacts.archive
        for change in ("entry", "mode", "replace", "link"):
            def alter(root, *args, **kwargs):
                path = root / "Labyrinth.Bootstrap"
                if change == "entry":
                    write(root / "Labyrinth_Data/level1", b"unreviewed")
                elif change == "mode":
                    path.chmod(0o644)
                elif change == "replace":
                    path.rename(root.parent / "old")
                    write(path, self.args.product.read_bytes(), True)
                else:
                    path.unlink()
                    path.symlink_to(self.args.product)
                return archive(root, *args, **kwargs)

            with self.subTest(change=change), patch.object(artifacts, "archive", side_effect=alter):
                self.refused()
        self.native.assert_not_called()

    def test_archive_rechecks_the_copied_bytes_before_signing(self):
        assemble = bundle.assemble

        def alter(*args):
            entries = assemble(*args)
            # Change a byte after the player tree check but before the final
            # file stats are taken. Name, mode, size and header still agree.
            path = args[-1] / "UnityPlayer.so"
            path.write_bytes(path.read_bytes()[:-1] + b"!")
            return entries

        with patch.object(bundle, "assemble", side_effect=alter):
            self.refused()
        self.native.assert_not_called()

    def test_swapped_digests_duplicate_json_truncated_and_missing_log_proofs(self):
        self.prepare()
        original = self.manifest_bundle.read_bytes()
        bad = json.loads(original)
        bad["verificationMaterial"]["tlogEntries"].append({"inclusionProof": {"rootHash": "missing checkpoint"}})
        for body in (self.archive_bundle.read_bytes(), b"{}", b"[]", b"null", b"\xff", original[:-3],
                     original.replace(b'"signature":', b'"signature":"duplicate","signature":'),
                     original.replace(b"SHA2_256", b"SHA2_512"), original.replace(b"v0.3", b"v0.2"),
                     encode(bad), encode(dict(json.loads(original), dsseEnvelope={})),
                     b" " * (artifacts.MAX_PROOF + 1), original.ljust(artifacts.MAX_PROOF, b" ")):
            with self.subTest(body=body[:20]):
                self.manifest_bundle.write_bytes(body)
                self.refused("finalize")
        self.manifest_bundle.write_bytes(original)
        self.archive_bundle.write_bytes(original)
        self.refused("finalize")
        self.manifest_bundle.unlink()
        self.manifest_bundle.symlink_to(self.archive_bundle)
        self.refused("finalize")
        self.native.assert_not_called()

    def test_signature_rejection_timeout_and_wrong_verifier_reply_leave_no_channel(self):
        self.prepare()
        expected = self.job["identity"]
        good = encode(expected)
        cases = [(1, good), (0, b""), (0, b"do not forward"), (0, good.ljust(1025)),
                 (0, encode(dict(expected, revision="0" * 40))), (0, encode(dict(expected, schema=True))),
                 (0, encode(dict(expected, extra=True))), (0, good.replace(b'"id":', b'"id":7,"id":'))]
        self.native.side_effect = None
        for status, body in cases:
            with self.subTest(status=status, body=body[:20]):
                self.native.return_value = subprocess.CompletedProcess([], status, body)
                self.refused("finalize")
        self.native.side_effect = subprocess.TimeoutExpired("do not forward", 1)
        self.refused("finalize")
        self.assertEqual(self.native.call_count, len(cases) + 1)

    def test_stale_signatures_and_post_verification_changes_are_never_published(self):
        self.prepare()
        self.issue(parts=dict(self.companion, minimumOs="5.16"))
        self.refused("finalize")
        self.native.assert_not_called()
        self.issue()
        for which in ("proof", "archive", "extra"):
            def changed(command, **_):
                _, _, proof, archive = command
                path = {"proof": proof, "archive": archive, "extra": archive.parent / "room.save"}[which]
                path.write_bytes(b"changed" if which == "extra" else b"!" + path.read_bytes()[1:])
                return subprocess.CompletedProcess(command, 0, encode(self.job["identity"]))

            self.native.side_effect = changed
            with self.subTest(which=which):
                self.refused("finalize")
        self.assertEqual(self.native.call_count, 3)


class AppleTests(ProductFixture):
    def test_sealed_copy_requires_an_independent_team_and_apple_preflight(self):
        self.fixture()
        self.stage()
        original = self.output / "Labyrinth.app"
        app = shutil.copytree(original, self.root / "Labyrinth.app")
        write(app / "Contents/_CodeSignature/CodeResources", b"sealed")
        self.companion["signedAppSha256"] = bundle.package_digest(app)
        with patch.dict(os.environ, {"LABYRINTH_APPLE_TEAM": "OTHER00001"}), patch.object(macos, "verify") as verify:
            with self.assertRaises(ValueError):
                release.sealed_copy(app, self.output, self.companion, self.root / "wrong")
            verify.assert_not_called()
            os.environ["LABYRINTH_APPLE_TEAM"] = self.companion["LabyrinthAppleTeam"]
            protected = self.root / "protected"
            release.sealed_copy(app, self.output, self.companion, protected)
            verify.assert_called_once_with(protected / app.name, self.companion["LabyrinthAppleTeam"], "13.0")
            verify.side_effect = ValueError("Apple checks refused")
            with self.assertRaisesRegex(ValueError, "Apple checks refused"):
                release.sealed_copy(app, self.output, self.companion, self.root / "unsigned")

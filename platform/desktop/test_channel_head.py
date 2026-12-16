"""Channel selection, exact signed bytes and the trust boundary. No network or real signer."""

import base64
import hashlib
import json
from pathlib import Path
import subprocess
import tempfile
import unittest
from unittest.mock import patch

import channel_head as head


BUILD = 2**53 + 1


class ChannelHead(unittest.TestCase):
    def setUp(self):
        folder = self.enterContext(tempfile.TemporaryDirectory())
        root = Path(folder).resolve()
        self.proofs = root / "channel"
        self.proofs.mkdir()
        self.binary = root / "cosign"
        self.binary.write_bytes(b"fixture")
        self.enterContext(patch.object(head, "COSIGN", hashlib.sha256(b"fixture").hexdigest()))
        self.http = self.enterContext(patch.object(subprocess, "check_output",
                                                   return_value=b'{"id":9007199254740993}200'))
        self.run = self.enterContext(patch.object(subprocess, "run"))
        self.messages = {}
        for target in head.PLATFORMS:
            path = self.proofs / f"channel-{BUILD}-{target}.json"
            data = dict(id=BUILD, revision="d"*40, content="e"*64, protocol=14, format=2,
                        platforms={target: {"archive": {"bytes": 100}}})
            self.messages[path] = json.dumps(data, indent=2) + "\n"
            path.write_text(json.dumps(dict(manifest=self.messages[path], bundle={"target": target})))

    def verify(self, floor=""):
        return head.observe(self.proofs, self.binary, floor)

    def test_exact_identity_and_bytes(self):
        verified = {}

        def record(command, **options):
            self.assertEqual(command[:2], [self.binary, "verify-blob"])
            self.assertEqual(command[5:], [
                "--certificate-identity",
                "https://github.com/crvouga-organization/labyrinth/.github/workflows/deploy.yml@refs/heads/main",
                "--certificate-oidc-issuer", "https://token.actions.githubusercontent.com",
                "--certificate-github-workflow-sha", "d"*40])
            self.assertTrue(options["check"])
            self.assertEqual(set(options["env"]), {"HOME", "PATH", "GOMAXPROCS"})
            target = json.loads(command[4].read_bytes())["target"]
            verified[self.proofs / f"channel-{BUILD}-{target}.json"] = command[2].read_bytes()

        self.run.side_effect = record
        for floor in ("", str(BUILD), str(BUILD - 1)):
            verified.clear()
            self.assertEqual(self.verify(floor), BUILD)
            self.assertEqual(verified, {k: v.encode() for k, v in self.messages.items()})
        self.assertEqual(self.http.call_count, 6)

    def test_browser_stages_the_exact_verified_pointer_without_replacing_one(self):
        root = self.proofs.parent
        public = root / "public"
        public.mkdir()
        self.enterContext(patch.object(head, "PUBLIC", public))
        raw = b'{ "id" : 9007199254740993 }\r\n'
        self.http.return_value = raw + b"200"
        output = root / "outputs"
        build = str(head.observe(self.proofs, self.binary, "", browser_output=output))
        fields = dict(line.split("=", 1) for line in output.read_text().splitlines())
        encoded, digest = fields["pointer"], fields["pointer_sha256"]
        self.assertEqual(base64.b64decode(encoded, validate=True), raw)
        self.assertEqual(hashlib.sha256(raw).hexdigest(), digest)
        path = public / "desktop/current.json"
        for args in ((str(BUILD + 1), digest, encoded), (build, "0" * 64, encoded),
                     (build, digest, encoded + "!"), (build, digest, "A" * 1369)):
            with self.assertRaises(ValueError):
                head.browser(*args)
            self.assertFalse(path.parent.exists())
        head.browser(build, digest, encoded)
        self.assertEqual(path.read_bytes(), raw)
        head.browser(build, digest)
        with self.assertRaises(FileExistsError):
            head.browser(build, digest, encoded)
        path.write_bytes(raw.strip())
        with self.assertRaises(ValueError):
            head.browser(build, digest)
        path.unlink()
        with self.assertRaises(FileNotFoundError):
            head.browser(build, digest)
        self.assertEqual(self.http.call_count, 2)

    def test_no_pointer_handoff_after_a_failed_proof_or_byte_drift(self):
        output = self.proofs.parent / "outputs"
        self.http.side_effect = [self.http.return_value, b'{"id":9007199254740993}\n200']
        with self.assertRaisesRegex(ValueError, "moved"):
            head.observe(self.proofs, self.binary, "", browser_output=output)
        self.assertFalse(output.exists())
        self.http.side_effect = None
        self.run.side_effect = subprocess.CalledProcessError(1, ["cosign"])
        with self.assertRaises(subprocess.CalledProcessError):
            head.observe(self.proofs, self.binary, "", browser_output=output)
        self.assertFalse(output.exists())

    def test_rejects_unavailable_or_ambiguous_pointer(self):
        for result in (b'{"id":1}302', b'{"id":1,"id":2}200', b'{"id":true}200',
                       b'{"id":1.0}200', b'{"id":0}200', b'{"id":9223372036854775808}200',
                       b'{"id":1,"url":"unexpected"}200', b'{"id":1}'+b' '*1024+b'200'):
            with self.subTest(result=result[:48]), self.assertRaises(ValueError):
                self.http.return_value = result
                head.current()
        self.run.assert_not_called()

    def test_never_downgrades_or_races_a_new_pointer(self):
        for floor in (str(BUILD + 1), "01", "-1", "1\n", " "):
            with self.subTest(floor=floor), self.assertRaises(ValueError):
                self.verify(floor)
        self.run.assert_not_called()
        self.http.side_effect = [self.http.return_value, b'{"id":9007199254740994}200']
        with self.assertRaisesRegex(ValueError, "moved"):
            self.verify()

    def test_requires_complete_matching_manifests(self):
        path = list(self.messages)[-1]
        record = json.loads(path.read_bytes())
        path.unlink()
        with self.assertRaisesRegex(ValueError, "Incomplete"):
            self.verify()
        for change in (dict(id=BUILD-1), dict(platforms={"linux-x64": {"archive": {}}}),
                       dict(content="0"*64), dict(protocol=13), dict(protocol=True), dict(format=3),
                       dict(revision="f"*40), dict(revision="x"*40)):
            with self.subTest(change=change), self.assertRaises(ValueError):
                changed = dict(json.loads(self.messages[path]), **change)
                path.write_text(json.dumps(dict(record, manifest=json.dumps(changed))))
                self.verify()
        path.write_text(json.dumps(dict(record, manifest='{"id":2,' + self.messages[path][1:])))
        with self.assertRaisesRegex(ValueError, "Duplicate"):
            self.verify()

    def test_no_fallback_after_bad_tool_or_signature(self):
        self.binary.write_bytes(b"changed")
        with self.assertRaisesRegex(ValueError, "Cosign"):
            self.verify()
        self.run.assert_not_called()
        self.binary.write_bytes(b"fixture")
        self.run.side_effect = subprocess.CalledProcessError(1, ["cosign"])
        with self.assertRaises(subprocess.CalledProcessError):
            self.verify()

"""A release fixture with independent, immutable deployment observations."""

from contextlib import redirect_stdout
from copy import deepcopy
from io import StringIO
import json
import re
import sys
import unittest
from unittest.mock import patch

import test_web_player
import web_review as review
from player.test_server_payload import SERVER_ASSEMBLIES

web = review.web


class AdditiveReview(unittest.TestCase):
    def setUp(self):
        self.fixture = fixture = test_web_player.BrowserPlayer()
        fixture.setUp()
        self.addCleanup(fixture.doCleanups)
        self.public = fixture.output
        self.browser = fixture.job
        identity = self.browser["identity"]
        identity["id"] = 9007199254740993
        report = dict(self.browser["build"], platform="StandaloneLinux64", backend="IL2CPP", subtarget="Server",
                      output="Builds/Server/LabyrinthServer", assemblies=list(SERVER_ASSEMBLIES))
        self.server = dict(self.browser, build=report, job="server", burstLibraries=[], packageSha256="3" * 64)
        web.stage(fixture.package, self.browser, self.public, False)
        self.pointer = self.public / "desktop/current.json"
        self.pointer.parent.mkdir()
        self.pointer.write_text(json.dumps({"id": identity["id"]}))
        image = "registry.cloudflare.com/" + "a" * 32 + "/room@sha256:" + "b" * 64
        files = {name: web.file_digest(web.WEB / name) for name in web.FILES}
        files["desktop/current.json"] = web.file_digest(self.pointer)
        self.before = dict(format=1, observedAt=100, host="labyrinth.chrisvouga.dev", trafficPercent=100,
                           version="10000000-0000-4000-a000-000000000001", identity=deepcopy(identity),
                           serverPackageSha256=self.server["packageSha256"], image=image, serviceSha256=review.service(image, False),
                           bindings=dict(ROOMS="4" * 64, TROPHIES="5" * 64, LABYRINTH_ROOM="6" * 64),
                           sources=review.sources(False), assets=files, downloads=self.downloads())

    def downloads(self):
        return sorted(re.findall(r'href="([^"]+\.zip)"', (self.public / "index.html").read_text()))

    def compare(self, before=None, fresh=None):
        before = self.before if before is None else before
        if fresh is None:
            fresh = dict(before, observedAt=102)
        return review.compare(self.fixture.source, self.server, self.browser, before, fresh, self.public, 103)

    def test_offline_review_is_deterministic_and_cannot_output_a_deployable_configuration(self):
        baseline = review.inventory(self.public)
        report = self.compare()
        self.assertEqual(report, self.compare())
        self.assertEqual(report["scope"], "offline-comparison")
        self.assertEqual(report["build"], 9007199254740993)
        self.assertEqual(report["assetsSha256"], review.fingerprint(baseline))
        self.assertEqual(report["serviceSha256"], review.service(self.before["image"], True))
        self.assertNotIn("registry.cloudflare.com", json.dumps(report))
        self.assertNotIn("LABYRINTH_ROOM", json.dumps(report))
        self.assertEqual(review.inventory(self.public), baseline)

    def test_matching_release_identity_cannot_substitute_a_different_server_backend(self):
        with patch.dict(self.server["build"], backend="Mono2x"), self.assertRaisesRegex(ValueError, "server receipt"):
            self.compare()

    def test_rejects_unstable_or_incompatible_service_and_missing_existing_assets(self):
        prior = self.before
        for change in (
                dict(version="unknown"), dict(trafficPercent=99), dict(host="other.invalid"), dict(format=True),
                dict(observedAt=102), dict(observedAt=-400), dict(bindings={}), dict(extra=True),
                dict(identity=dict(prior["identity"], id=9007199254740992)), dict(serverPackageSha256="f" * 64),
                dict(sources=dict(prior["sources"], **{"rooms.ts": "e" * 64})),
                dict(image=prior["image"] + ":latest"), dict(image=prior["image"][:-1] + "c"),
                dict(serviceSha256="c" * 64), dict(assets=dict(prior["assets"], unexpected="e" * 64)),
                dict(assets=dict(prior["assets"], _headers="f" * 64)), dict(downloads=prior["downloads"][:-1])):
            with self.subTest(field=next(iter(change))), self.assertRaises(ValueError):
                self.compare(dict(prior, **change))
        for key in ("ROOMS", "TROPHIES", "LABYRINTH_ROOM"):
            fresh = dict(prior, observedAt=102, bindings=dict(prior["bindings"], **{key: "0" * 64}))
            with self.subTest(binding=key), self.assertRaises(ValueError):
                self.compare(fresh=fresh)

    def test_stable_observations_must_match_the_lobby_before_the_browser_addition(self):
        for name in web.FILES:
            prior = deepcopy(self.before)
            # The installed index must match the lobby before staging adds the Play link.
            prior["assets"][name] = web.file_digest(self.public / name) if name == "index.html" else "a" * 64
            with self.subTest(asset=name), self.assertRaisesRegex(ValueError, "Existing public assets changed"):
                self.compare(prior)

    def test_changed_desktop_pointer_and_corrupt_browser_part_are_rejected(self):
        original = self.pointer.read_bytes()
        self.pointer.write_text('{"id":9007199254740992}')
        with self.assertRaises(ValueError):
            self.compare()
        prior = deepcopy(self.before)
        prior["assets"]["desktop/current.json"] = web.file_digest(self.pointer)
        with self.assertRaises(ValueError):
            self.compare(prior)
        self.pointer.write_bytes(original)
        next((self.public / "play/parts").iterdir()).write_bytes(b"corrupt")
        with self.assertRaises(ValueError):
            self.compare()

    def test_cli_requires_all_four_independent_pins_and_protected_receipts(self):
        root = self.fixture.root
        (root / ".local/headless").mkdir(parents=True)
        argv = ["web_review.py", str(root / "installed"), str(root / "rechecked")]
        for name, data in (("installed", self.before), ("rechecked", dict(self.before, observedAt=102)),
                           ("server", self.server), ("web", self.browser)):
            path = root / name if name in {"installed", "rechecked"} else web.receipt_path(root, name)
            path.write_text(json.dumps(data))
            argv.extend(["--" + name + "-sha256", web.file_digest(path)])
        with (patch.object(web, "ROOT", root), patch.object(web, "PUBLIC", self.public),
              patch.object(web.Checkout, "inspect", return_value=self.fixture.source), patch.object(review.time, "time", return_value=103),
              patch.object(sys, "argv", argv), redirect_stdout(StringIO()) as result):
            review.main()
            self.assertEqual(json.loads(result.getvalue()), self.compare())
            for i in (4, 6, 8, 10):
                original = argv[i]
                argv[i] = "f" * 64
                with self.assertRaises(ValueError):
                    review.main()
                argv[i] = original
        self.browser["release"] = False
        with self.assertRaises(ValueError):
            self.compare()

"""Bounded command and file fixtures. No player, listening socket or live room."""

import hashlib
import json
import os
from pathlib import Path
import subprocess
import sys
import tempfile
from types import SimpleNamespace
import unittest
from unittest.mock import patch

from . import launch, server_check
from . import build, test_import_build


# The child only reads its command and waits for the stop signal. All files
# that stand in for room output belong to the test, outside the checkout.
WAIT = """
import os, pathlib, sys, time
assert 'LABYRINTH_STORE' not in os.environ and 'DISPLAY' not in os.environ
stop = pathlib.Path(sys.argv[sys.argv.index('--stop-file') + 1])
limit = time.monotonic() + 3
while not stop.exists() and time.monotonic() < limit:
    time.sleep(.01)
sys.exit(0 if stop.exists() else 1)
"""


class ServerCheckTests(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.root = Path(temp.name).resolve()
        self.build = SimpleNamespace(executable="never-run", identity={"id": 0, "protocol": 14})
        self.chart = b"chart fixture"
        self.digest = hashlib.sha256(self.chart).hexdigest()
        self.room = self.root / "room"

    def checkpoint(self, generation):
        data = generation.to_bytes(8, "little") + b"opaque test bytes"
        (self.room / "data/room.save").write_bytes(data + hashlib.sha256(data).digest())

    def exercise(self, endpoint="127.0.0.1:31001", command=WAIT):
        def start(executable, args, directory, lock):
            self.assertEqual(executable, self.build.executable)
            self.assertEqual(args, launch.server_args(self.room, server_check.SEED))
            self.assertNotIn("--serve", args)
            self.checkpoint(1)
            (directory / "data/room.chart").write_bytes(self.chart)
            if endpoint is not None:
                (directory / "output/endpoint").write_text(endpoint)
            return launch.Child(sys.executable, ["-IB", "-c", command, *args], directory, lock)

        with launch.exclusive(self.root) as (_, lock), patch.object(server_check, "Child", start), \
                patch.dict(os.environ, {"LABYRINTH_STORE": "ignored", "DISPLAY": ":1"}):
            return server_check.exercise(self.build, self.root, lock, "unused-node")

    def test_host_build_and_commit_checks_precede_launch(self):
        checkout = SimpleNamespace(root=self.root, revision="a" * 40)
        with patch.object(server_check, "Child") as child, \
                patch.object(server_check, "native_host", return_value="windows") as host, \
                patch.object(server_check.Checkout, "inspect", return_value=checkout), \
                patch.dict(os.environ, {"GITHUB_ACTIONS": "true", "GITHUB_SHA": "b" * 40}):
            with self.assertRaisesRegex(ValueError, "Linux"):
                server_check.check(self.root)
            host.return_value = "linux"
            with self.assertRaisesRegex(ValueError, "workflow"):
                server_check.check(self.root)
            os.environ["GITHUB_SHA"] = checkout.revision
            with self.assertRaisesRegex(ValueError, "Missing local server"):
                server_check.check(self.root)
            (self.root / "Builds/Server").mkdir(parents=True)
            receipt = self.root / ".local/headless/server.json"
            receipt.parent.mkdir(parents=True)
            receipt.write_text(json.dumps({"job": "server", "revision": checkout.revision, "release": True}))
            with self.assertRaisesRegex(ValueError, "wrong target"):
                server_check.check(self.root)
            child.assert_not_called()

    def test_native_receipt_stops_before_launch_in_actions(self):
        fixtures = test_import_build.ImportBuild()
        self.addCleanup(fixtures.doCleanups)
        fixtures.setUp()
        fixtures.make("server")
        fixtures.install()
        job = dict(fixtures.job, nativeEditor=build.NATIVE_EDITOR)
        del job["image"]
        fixtures.pointer.write_text(json.dumps(job))
        contract = {key: job["identity"][key] for key in ("schema", "protocol", "generator")}
        with patch.dict(os.environ, {"CI": "true"}, clear=True), \
                patch.object(server_check, "native_host", return_value="linux"), \
                patch.object(build, "native_host", return_value="linux"), \
                patch.object(build, "git", return_value=fixtures.checkout.revision), \
                patch.object(server_check, "git", return_value=json.dumps(contract)), \
                patch.object(server_check.shutil, "which", return_value="unused-node"), \
                patch.object(server_check, "exercise", return_value={}) as exercise:
            with patch.dict(os.environ, {"GITHUB_ACTIONS": "true", "GITHUB_SHA": fixtures.checkout.revision}), \
                    self.assertRaisesRegex(ValueError, "pinned local"):
                server_check.check(fixtures.root)
            exercise.assert_not_called()
            result = server_check.check(fixtures.root)
            self.assertEqual(result["packageSha256"], job["packageSha256"])
            exercise.assert_called_once()

    def test_no_ready_file_times_out_and_stops(self):
        with patch.object(launch, "STARTUP_LIMIT", 0.05), patch.object(server_check, "guest") as guest:
            with self.assertRaisesRegex(ValueError, "Timed out waiting for endpoint"):
                self.exercise(endpoint=None)
            guest.assert_not_called()
        self.assertTrue((self.room / "output/stop").is_file())

    def test_only_ready_file_loopback_is_accepted(self):
        with patch("subprocess.run") as run, self.assertRaisesRegex(ValueError, "loopback"):
            self.exercise("0.0.0.0:8080")
        run.assert_not_called()
        self.assertTrue((self.room / "output/stop").is_file())

    def test_listener_timeout_still_stops_authority(self):
        with patch("subprocess.run", side_effect=subprocess.TimeoutExpired("guest", 35)):
            with self.assertRaisesRegex(ValueError, "handshake"):
                self.exercise()
        self.assertTrue((self.room / "output/stop").is_file())

    def test_guest_failure_never_counts_as_a_live_tick(self):
        with patch("subprocess.run", return_value=SimpleNamespace(stdout=self.digest, returncode=1)):
            with self.assertRaisesRegex(ValueError, "first command"):
                self.exercise()

    def test_forced_shutdown_is_not_a_clean_stop(self):
        with patch.object(server_check, "guest", return_value=self.digest), \
                patch.object(launch, "CLOSE_LIMIT", 0.05):
            with self.assertRaisesRegex(ValueError, "did not close cleanly"):
                self.exercise(command="import time; time.sleep(3)")
        self.assertTrue((self.room / "output/stop").is_file())

    def test_unchanged_checkpoint_is_rejected(self):
        with patch.object(server_check, "guest", return_value=self.digest):
            with self.assertRaisesRegex(ValueError, "admission and departure"):
                self.exercise()

    def test_wrong_chart_is_rejected_after_exit(self):
        def different_chart(*_):
            self.checkpoint(3)
            return "0" * 64

        with patch.object(server_check, "guest", different_chart):
            with self.assertRaisesRegex(ValueError, "charts differ"):
                self.exercise()

    def test_private_command_and_checkpoint_validation(self):
        def acknowledge(argv, **kwargs):
            self.assertEqual(argv[0], "unused-node")
            self.assertEqual(json.loads(kwargs["input"]), {
                "address": "ws://127.0.0.1:31001/room", "seed": server_check.SEED, "identity": self.build.identity})
            self.assertNotIn("LABYRINTH_STORE", kwargs["env"])
            self.assertLessEqual(kwargs["timeout"], 35)
            self.checkpoint(3)
            return SimpleNamespace(returncode=0, stdout=self.digest)

        with patch("subprocess.run", side_effect=acknowledge):
            result = self.exercise()
        self.assertEqual((result["generation"], result["ack"]), (3, 1))
        save = self.room / "data/room.save"
        save.write_bytes(save.read_bytes() + b"x")
        with self.assertRaisesRegex(ValueError, "Invalid room checkpoint"):
            server_check.generation(self.room)

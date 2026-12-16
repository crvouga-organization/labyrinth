"""Exercise command preparation without any Unity package, display or audio device."""

from contextlib import redirect_stderr
import io
import json
import os
from pathlib import Path
import sys
import tempfile
from types import SimpleNamespace
import unittest
from unittest.mock import patch

from .build import Build, desktop, read_json
from .command import parse
from .launch import (Child, check_display, exclusive, player_args, player_ready,
                    room_address, server_args)
from .play import Expedition


class LaunchTests(unittest.TestCase):
    def setUp(self):
        temporary = tempfile.TemporaryDirectory()
        self.addCleanup(temporary.cleanup)
        self.root = Path(temporary.name).resolve()

    def test_full_seed_range_flags_and_modes(self):
        for seed in ("0", "1", "32", "33", "18446744073709551615"):
            options = parse(["play", "--seed", seed, "--offscreen"])
            self.assertEqual(options.seed, seed)
            self.assertTrue(options.silent and options.offscreen)
        self.assertEqual(parse(["play", "--seed", "0007"]).seed, "7")
        self.assertEqual(parse(["review", "--crew", "4", "--clip", "2.5:7"]).clip, (2500000, 7000000))
        self.assertEqual(parse(["play", "--profile", "a_b-2"]).profile, "a_b-2")
        for args in (["play", "--seed", "18446744073709551616"], ["play", "--seed", "-1"],
                     ["play", "--seed", "٣"], ["play", "--seed", "7", "--profile", "a"],
                     ["play", "--profile", "../a"], ["play", "--data-root", "/tmp"],
                     ["play", "--offscreen", "--watch"], ["review", "--crew", "5"],
                     ["review", "--crew", "0"], ["review", "--warmup", "5", "--clip", "1:5"],
                     ["review", "--offscreen"], ["review", "--clip", "3600:1"],
                     ["review", "--clip", "0:0.01"], ["review", "--clip", "nan:1"]):
            with self.subTest(args=args), redirect_stderr(io.StringIO()), self.assertRaises(SystemExit):
                parse(args)

    def test_no_desktop_or_unsupported_host(self):
        with patch.dict(os.environ, {}, clear=True), patch("subprocess.run") as run:
            with self.assertRaisesRegex(ValueError, "local X11"):
                check_display("linux")
            run.assert_not_called()
        for system, machine in (("Linux", "aarch64"), ("Darwin", "x86_64"), ("Windows", "AMD64")):
            with patch("platform.system", return_value=system), patch("platform.machine", return_value=machine):
                with self.assertRaisesRegex(ValueError, "No native"):
                    desktop()

    def test_command_only_child_isolated_and_exclusive_until_graceful_close(self):
        # This child only observes its command. It never impersonates a player,
        # creates a readiness file or contacts a room.
        program = """
import json, os, pathlib, sys, time
print(json.dumps([sys.argv[1:], os.getcwd(), dict(os.environ)]), flush=True)
while not pathlib.Path('output/stop').exists(): time.sleep(.02)
"""
        with exclusive(self.root) as (work, lock):
            directory = work / "run with spaces"
            (directory / "output").mkdir(parents=True)
            args = player_args(directory, seed="18446744073709551615", offscreen=True, silent=True)
            with patch.dict(os.environ, {"LABYRINTH_UPDATE_CHANNEL": "invalid", "DISPLAY": "unused",
                                         "LABYRINTH_SERVER": "unused", "XDG_CONFIG_HOME": "/invalid"}):
                child = Child(sys.executable, ["-I", "-S", "-c", program, *args], directory, lock)
            self.addCleanup(child.stop)
        with self.assertRaisesRegex(ValueError, "already owns"), exclusive(self.root):
            self.fail("Overlapping launcher")
        child.stop()
        child.check_exit()
        argv, cwd, environment = json.loads((directory / "process.log").read_text())
        self.assertEqual(argv, args)
        self.assertEqual(cwd, str(directory))
        for flag in ("-batchmode", "-noaudio", "--offscreen", "--silent"):
            self.assertIn(flag, argv)
        self.assertNotIn("-nographics", argv)
        for flag, subpath in (("--data-root", "data"), ("--review-output", "output"), ("-logFile", "player.log")):
            self.assertEqual(argv[argv.index(flag) + 1], str(directory / subpath))
        for key in ("HOME", "TMPDIR", "XDG_DATA_HOME", "XDG_CACHE_HOME", "XDG_CONFIG_HOME"):
            self.assertTrue(Path(environment[key]).is_relative_to(directory))
        for key in ("DISPLAY", "LABYRINTH_UPDATE_CHANNEL", "LABYRINTH_SERVER"):
            self.assertNotIn(key, environment)
        with exclusive(self.root), self.assertRaises(ValueError):
            player_ready(directory / "output/player-ready.json", seed="7")

    def test_missing_or_stale_build_never_provisions_or_launches(self):
        checkout = SimpleNamespace(root=self.root, revision="current")
        with patch("subprocess.Popen", side_effect=AssertionError("unexpected launch")):
            with self.assertRaisesRegex(ValueError, "lab build linux"):
                Build.stage(checkout, "linux", self.root / "stage")
            (self.root / "Builds/Linux").mkdir(parents=True)
            path = self.root / ".local/headless/linux.json"
            path.parent.mkdir(parents=True)
            path.write_text('{"revision":"obsolete"}')
            with self.assertRaisesRegex(ValueError, "Stale local"):
                Build.stage(checkout, "linux", self.root / "stage")
            path.write_text('{"revision":"current","release":true}')
            with self.assertRaisesRegex(ValueError, "wrong target"):
                Build.stage(checkout, "linux", self.root / "stage")

    def test_reject_redirected_worktree_paths_and_ambiguous_json(self):
        outside = self.root / "other"
        outside.mkdir()
        (self.root / ".local").symlink_to(outside)
        with self.assertRaisesRegex(ValueError, "link"), exclusive(self.root):
            self.fail("Redirected launcher root")
        self.assertFalse(any(outside.iterdir()))
        path = self.root / "bad.json"
        for invalid in ('{"seed":1,"seed":7}', '{"width":NaN}', "[]"):
            path.write_text(invalid)
            with self.assertRaises(ValueError):
                read_json(path)

    def test_server_control_paths_and_local_only_room(self):
        endpoint = self.root / "endpoint"
        for backend in (True, False):
            argv = server_args(self.root, "0", desktop=backend)
            self.assertEqual("--serve" in argv, backend)
            for flag in ("-batchmode", "-nographics", "-noaudio", "--ready-output", "--stop-file"):
                self.assertIn(flag, argv)
            self.assertEqual(argv[argv.index("--listen") + 1], "127.0.0.1:0")
            self.assertEqual(argv[argv.index("--seed") + 1], "0")
            self.assertNotIn("--seed", server_args(self.root, None, desktop=backend))
            with self.assertRaises(ValueError):
                server_args(self.root, "", desktop=backend)
        for address in ("127.0.0.1:5123", "127.0.0.1:65535"):
            endpoint.write_text(address)
            args = player_args(self.root, join=room_address(endpoint))
            self.assertEqual(args[args.index("--join") + 1], f"ws://{address}/room")
            self.assertNotIn("--seed", args)
            self.assertNotIn("--profile", args)
        for bad in ("example.org:88", "127.0.0.1:0", "[::1]:55", "127.0.0.1:65536", "127.0.0.1:42\n"):
            endpoint.write_text(bad)
            with self.assertRaises(ValueError):
                room_address(endpoint)
            with self.assertRaises(ValueError):
                player_args(self.root, join=f"ws://{bad}/room")

    def test_continue_copy_failure_recovery_and_incompatible_profile(self):
        build = SimpleNamespace(compatibility={"schema": 1}, digest="test", identity={"revision": "test"})

        def prepare(expedition, number):
            path = self.root / "play" / f"{number:032x}"
            path.mkdir(parents=True)
            return path, expedition.prepare(build, path)

        first = Expedition.select(self.root, "7", None, False)
        session, selected = prepare(first, 1)
        self.assertEqual(selected, {"seed": "7"})
        # Opaque test bytes, never opened as a real player profile.
        progress = Path("data/profiles/private/room.save")
        (session / progress.parent).mkdir(parents=True)
        (session / progress).write_text("first")
        with self.assertRaisesRegex(ValueError, "missing"):
            first.commit(build, session, {"profile": "private"})
        self.assertFalse(first.index.exists())
        for name in ("room.chart", "return.ticket"):
            (session / progress.parent / name).write_text("fixture")
        (session / "data/desktop.settings").write_text("settings")
        (session / "data/photos").mkdir()
        first.commit(build, session, {"profile": "private"})
        second = Expedition.select(self.root, None, "private", False)
        more, selected = prepare(second, 2)
        self.assertEqual(selected, {"profile": "private"})
        self.assertIn("--profile", player_args(more, **selected))
        self.assertEqual((more / "data/desktop.settings").read_text(), "settings")
        self.assertFalse((more / "data/photos").exists())
        (more / progress).write_text("second")
        second.commit(build, more, {"profile": "private"})
        failed, _ = prepare(second, 3)
        (failed / progress).write_text("failed trial")
        self.assertEqual((more / progress).read_text(), "second")
        self.assertEqual((session / progress).read_text(), "first")
        (more / progress).write_text("damage")
        with self.assertRaisesRegex(ValueError, "incomplete"):
            prepare(Expedition.select(self.root, "7", None, False), 4)
        recovered = Expedition.select(self.root, "7", None, True)
        copied, selected = prepare(recovered, 5)
        self.assertEqual((copied / progress).read_text(), "first")
        self.assertEqual(selected, {"profile": "private"})
        build.compatibility = {"schema": 2}
        with self.assertRaisesRegex(ValueError, "cannot resume"):
            prepare(recovered, 6)
        self.assertFalse((self.root / "play" / f"{6:032x}" / "data").exists())


if __name__ == "__main__":
    unittest.main()

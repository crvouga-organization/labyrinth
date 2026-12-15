"""The watcher must recover without a second terminal or a manual restart."""
import os
from io import StringIO
from pathlib import Path
from tempfile import TemporaryDirectory
import unittest
from unittest.mock import patch

import play


class Watcher(unittest.TestCase):
    def test_world_watches_cartography_and_its_generator_sources_but_never_saves(self):
        with TemporaryDirectory() as tmp, patch.object(play, "ROOT", Path(tmp)):
            root = Path(tmp)
            for crate in ["cartography", "wire"]:
                (root / crate).mkdir()
                (root / crate / "Cargo.toml").touch()
            compiler = root / "cartography/src/lib.rs"
            generator = root / "wire/generators/inlet/compile.rs"
            chart = root / ".local/islands/7/island.pack"
            for path in [compiler, generator, chart]:
                path.parent.mkdir(parents=True)
                path.touch()
            self.assertNotIn(generator, play.sources())
            watched = play.sources(live=True, world=True)
            self.assertIn(compiler, watched)
            self.assertIn(generator, watched)
            self.assertNotIn(chart, watched)

    def test_corrected_content_retries_and_live_tuning_keeps_the_same_room(self):
        with TemporaryDirectory() as tmp, patch.object(play, "ROOT", Path(tmp)):
            root = Path(tmp) / "domain"
            root.mkdir()
            for path in [Path(tmp) / "Cargo.toml", root / "Cargo.toml"]:
                path.touch()
            pack = root / "pack.json"
            pack.write_text("{")
            invalid, live = play.sources(), play.sources(live=True)
            pack.write_text("{}")
            os.utime(pack, (1, 1))
            self.assertNotEqual(invalid, play.sources())
            self.assertEqual(live, play.sources(live=True))
            (root / "bake.json").touch()
            self.assertNotEqual(live, play.sources(live=True))
            pack.unlink()
            self.assertNotIn(pack, play.sources(live=True))

    @patch.object(play.sys, "platform", "linux")
    @patch.dict(os.environ, {"DISPLAY": ":71"}, clear=True)
    @patch.object(play.shutil, "which", return_value="xrandr")
    @patch.object(play.subprocess, "run")
    def test_explicit_display_never_falls_back_to_an_unrelated_session(self, run, _which):
        run.return_value.stdout = "Monitors: 0"
        with self.assertRaisesRegex(SystemExit, "GNOME Remote Desktop"):
            play.check_desktop()
        self.assertEqual(run.call_count, 1)
        self.assertEqual(run.call_args.args[0], ["xrandr", "--listactivemonitors"])
        run.return_value.stdout = "Monitors: 1"
        play.check_desktop()
        self.assertEqual(os.environ["DISPLAY"], ":71")


class Worlds(unittest.TestCase):
    def setUp(self):
        tmp = TemporaryDirectory()
        self.addCleanup(tmp.cleanup)
        self.root = Path(tmp.name)
        self.local = self.root / ".local"
        self.local.mkdir()
        self.surveys = []

    def test_one_exact_unsigned_id_before_any_build_or_display_check(self):
        self.assertEqual(play.target([]), ("7", False))
        self.assertEqual(play.target(["online"]), ("online", False))
        self.assertEqual(play.target(["007"]), ("7", False))
        self.assertEqual(play.target(["--world", "000"]), ("0", True))
        for args in [[], ["-1"], ["+1"], ["1.2"], ["١"], [str(1 << 64)],
                     ["3", "online"], ["2", "--world", "3"]]:
            with self.subTest(args=args), patch.object(play.sys, "stderr", StringIO()):
                with self.assertRaises(SystemExit):
                    play.target(["--world", *args])

    def launch(self, *args, reject=False, reject_reload=False):
        def call(command):
            self.assertNotIn("LAB_ISLAND", os.environ)
            if "--create-world" in command:
                self.assertNotIn("LAB_CONTENT", os.environ)
                seed = command[-2]
                directory = self.local / "islands" / seed
                self.assertEqual(command, ["cargo", "run", "--quiet", "--locked", "--release",
                                           "-p", "server", "--", "--create-world", seed, str(directory)])
                self.surveys.append(seed)
                if reject or (reject_reload and len(self.surveys) == 2):
                    return 1
                directory.mkdir(parents=True, exist_ok=True)
                chart = directory / "island.pack"
                if not chart.exists():
                    chart.write_bytes(seed.encode() + b"a" * 32)
            return 0

        with (patch.object(play, "ROOT", self.root), patch.object(play, "LOCAL", self.local),
              patch.object(play.sys, "argv", ["play.py", *args]),
              patch.dict(os.environ, LAB_ISLAND="other-install", LAB_CONTENT="other-packs",
                         LAB_FAST_DEV="1"),
              patch.object(play.os, "chdir"), patch.object(play, "check_desktop"),
              patch.object(play, "linux_dependencies"), patch.object(play.signal, "signal"),
              patch.object(play.time, "sleep"), patch.object(play.art, "main", return_value=0),
              patch.object(play.subprocess, "call", side_effect=call),
              patch.object(play.subprocess, "Popen") as spawn,
              patch.object(play.sys, "stdout", StringIO()), patch.object(play.sys, "stderr", StringIO())):
            spawn.return_value.poll.return_value = spawn.return_value.returncode = 0
            if reject_reload:
                def change_code(*args, **kwargs):
                    (self.root / "Cargo.lock").touch()
                    return spawn.return_value

                spawn.side_effect = change_code
                spawn.return_value.poll.side_effect = [None, 0, 0]
            return play.main(), spawn

    def test_failed_revalidation_keeps_the_existing_client_and_room(self):
        status, spawn = self.launch("--world", "0", reject_reload=True)
        self.assertEqual(status, 0)
        self.assertEqual(self.surveys, ["0", "0"])
        spawn.assert_called_once()
        spawn.return_value.wait.assert_not_called()
        spawn.return_value.terminate.assert_not_called()

    def test_full_width_world_reopens_only_its_own_chart_and_save(self):
        old = self.local / "7.save"
        old.write_bytes(b"bundled")
        top = str((1 << 64) - 1)
        for raw in [top, "007", top]:
            seed = str(int(raw))
            directory = self.local / "islands" / seed
            status, spawn = self.launch("--world", raw)
            self.assertEqual(status, 0)
            spawn.assert_called_once()
            self.assertEqual(spawn.call_args.args[0][-2:], ["play", seed])
            self.assertEqual(spawn.call_args.kwargs["env"]["LAB_ISLAND"], str(directory))
            self.assertNotIn("LAB_CONTENT", spawn.call_args.kwargs["env"])
            if len(self.surveys) == 1:
                (directory / "island.save").write_bytes(b"progress")
                (directory / "island-0.ticket").write_bytes(b"crew")
        self.assertEqual((directory / "island.save").read_bytes(), b"progress")
        self.assertEqual((directory / "island-0.ticket").read_bytes(), b"crew")
        status, spawn = self.launch()
        self.assertEqual(status, 0)
        self.assertEqual(spawn.call_args.args[0][-2:], ["play", "7"])
        self.assertNotIn("LAB_ISLAND", spawn.call_args.kwargs["env"])
        self.assertEqual(self.surveys, [top, "7", top])
        self.assertEqual(old.read_bytes(), b"bundled")

    def test_no_substitute_for_rejected_missing_or_replaced_chart(self):
        status, spawn = self.launch("--world", "8", reject=True)
        self.assertNotEqual(status, 0)
        spawn.assert_not_called()
        directory = self.local / "islands" / "8"
        directory.mkdir(parents=True, exist_ok=True)
        (directory / "island.save").write_bytes(b"progress")
        (directory / "chart.digest").write_bytes(b"a" * 32)
        status, spawn = self.launch("--world", "8")
        self.assertNotEqual(status, 0)
        spawn.assert_not_called()
        self.assertEqual(self.surveys, ["8"])
        (directory / "island.pack").write_bytes(b"different" + b"b" * 32)
        status, spawn = self.launch("--world", "8")
        self.assertNotEqual(status, 0)
        spawn.assert_not_called()
        self.assertEqual((directory / "island.save").read_bytes(), b"progress")
        self.assertEqual((directory / "chart.digest").read_bytes(), b"a" * 32)


if __name__ == "__main__":
    unittest.main()

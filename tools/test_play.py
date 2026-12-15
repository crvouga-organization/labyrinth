"""The watcher must recover without a second terminal or a manual restart."""
import os
from pathlib import Path
from tempfile import TemporaryDirectory
import unittest
from unittest.mock import patch

import play


class Watcher(unittest.TestCase):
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


if __name__ == "__main__":
    unittest.main()

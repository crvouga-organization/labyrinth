"""When a project is staged in memory, and what comes back. Ordinary temporary folders stand in for memory."""

import os
from pathlib import Path
import tempfile
from types import SimpleNamespace
import unittest
from unittest.mock import patch

import retention
import scratch


class ScratchTest(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.temp = Path(temp.name).resolve()
        self.shm = self.temp / "shm"
        self.shm.mkdir()
        self.stage = self.temp / "0123456789ab-abcdefgh/Source/.local/headless/server"
        (self.stage / "run").mkdir(parents=True)
        self.enterContext(patch.object(scratch, "SHM", self.shm))
        self.room = self.enterContext(patch.object(scratch, "headroom", return_value=100 * scratch.GIB))
        self.enterContext(patch.object(scratch.shutil, "disk_usage",
                                       return_value=SimpleNamespace(free=100 * scratch.GIB)))

    def home(self):
        home = scratch.Home(self.stage, False)
        self.addCleanup(home.drop)
        return home

    def fill(self, home):
        for name in ("Library/cache", "Temp/x", "Assets/StreamingAssets/page", "Assets/script.cs", "Logs/upm.log",
                     "Builds/Server/game"):
            (home.project / name).parent.mkdir(parents=True, exist_ok=True)
            (home.project / name).write_text(name)

    def test_little_memory_stays_on_disk(self):
        self.room.return_value = scratch.VALIDATION[1] - 1
        home = self.home()
        self.assertFalse(home.memory)
        self.assertEqual(home.project, self.stage / "Project")
        home.close(True)

    def test_products_move_to_disk_and_memory_is_freed(self):
        home = self.home()
        self.assertTrue(home.memory)
        self.fill(home)
        (home.path / "run/build.json").write_text("evidence")
        self.assertEqual((self.stage / "run/build.json").read_text(), "evidence")
        home.settle()
        self.assertEqual((self.stage / "Project/Builds/Server/game").read_text(), "Builds/Server/game")
        self.assertEqual(os.listdir(self.stage / "Project"), ["Builds"])
        self.assertEqual(list(scratch.base().iterdir()), [])
        home.close(False)

    def test_failure_brings_back_what_explains_it(self):
        home = self.home()
        self.fill(home)
        home.close(True)
        kept = {p.relative_to(self.stage / "Project").as_posix() for p in (self.stage / "Project").rglob("*") if p.is_file()}
        self.assertEqual(kept, {"Assets/script.cs", "Logs/upm.log"})
        self.assertEqual(list(scratch.base().iterdir()), [])

    def test_only_an_abandoned_project_is_swept(self):
        home = self.home()
        scratch.sweep()
        self.assertTrue(home.path.is_dir())
        os.close(home.handle)  # As if its run had been killed.
        home.handle = None
        scratch.sweep()
        self.assertFalse(home.path.exists())

    def test_another_owner_or_open_folder_is_refused(self):
        scratch.base().chmod(0o755)
        self.assertFalse(self.home().memory)
        # The folder itself is left for a person to look at.
        self.assertTrue((self.shm / f"labyrinth-{os.getuid()}").is_dir())


class HeadroomTest(unittest.TestCase):
    def test_smallest_limit_above_the_run_decides(self):
        with tempfile.TemporaryDirectory() as temp, patch.object(scratch, "CGROUPS", Path(temp)):
            tool = Path(temp) / "agents/tool"
            tool.mkdir(parents=True)
            for group, limit, high in ((tool.parent, 900, "max"), (tool, 500, "400")):
                (group / "memory.max").write_text(f"{limit}\n")
                (group / "memory.high").write_text(f"{high}\n")
                (group / "memory.current").write_text("200\n")
                (group / "memory.stat").write_text("active_file 30\ninactive_file 20\nshmem 90\n")
            self.assertEqual(scratch.headroom(tool), 250)
            (tool / "memory.high").write_text("max\n")
            self.assertEqual(scratch.headroom(tool), 350)


if __name__ == "__main__":
    unittest.main()

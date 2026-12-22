"""Which private copies are trimmed, kept and removed. Small Git fixtures only."""

import contextlib
import io
import os
from pathlib import Path
import shutil
import subprocess
import sys
import tempfile
import time
import unittest

import retention


class RetentionTest(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.root = Path(temp.name).resolve() / "checkout"
        self.root.mkdir()
        self.git(self.root, "init", "--quiet", "--template=")
        (self.root / "Assets").mkdir()
        (self.root / "Assets/script.cs").write_text("source")
        (self.root / ".gitignore").write_text("/.local/\n/Builds/\nnode_modules/\n")
        self.first = self.commit("fixture")
        self.git(self.root, "remote", "add", "origin", "https://github.com/example/labyrinth.git")
        self.git(self.root, "update-ref", "refs/remotes/origin/main", self.first)
        self.base = self.root / ".local/pairs"
        self.base.mkdir(parents=True)
        self.clock = 1_000_000

    def git(self, root, *args):
        return subprocess.run(["git", "-C", root, "-c", "user.name=Test", "-c", "user.email=test@example.invalid",
                               "-c", "commit.gpgsign=false", *args], check=True, stdout=subprocess.PIPE,
                              stderr=subprocess.DEVNULL, text=True).stdout.strip()

    def commit(self, message, root=None):
        self.git(root or self.root, "add", ".")
        self.git(root or self.root, "commit", "--quiet", "--allow-empty", "-m", message)
        return self.git(root or self.root, "rev-parse", "HEAD")

    def copy(self, name, marker=None):
        revision = self.git(self.root, "rev-parse", "HEAD")
        directory = self.base / f"{revision[:12]}-{name:_<8}"
        source = directory / "Source"
        directory.mkdir()
        self.git(self.root, "clone", "--local", "--quiet", "--no-checkout", self.root, source)
        self.git(source, "remote", "remove", "origin")
        self.git(source, "checkout", "--quiet", "--detach", revision)
        work = source / ".local/headless"
        for path in ("content/receipt.json", "dotnet/cache", "server.json", "server/editor.log", "server/job.json",
                     "server/Project/Library/cache", "server/Project/Assets/script.cs", "server/Project/Logs/upm.log",
                     "server/Project/Builds/Server/Game_BackUpThisFolder_ButDontShipItWithYourGame/debug",
                     "server/server-debug/symbols"):
            (work / path).parent.mkdir(parents=True, exist_ok=True)
            (work / path).write_text(path)
        (source / "Builds/Server").mkdir(parents=True)
        (source / "Builds/Server/game").write_text("product")
        if marker:
            (directory / marker).write_text("{}\n")
        self.age(directory)
        return directory

    def age(self, directory):
        self.clock += 1
        os.utime(directory, (self.clock, self.clock))

    def sweep(self):
        output = io.StringIO()
        with contextlib.redirect_stderr(output):
            retention.sweep(self.root, self.base)
        return output.getvalue()

    def fill(self):
        """Enough newer finished copies to push every earlier one past the limit."""
        for i in range(retention.KEEP["finished"]):
            self.copy(f"new{i}", "verified.json")

    def test_each_kind_keeps_only_what_a_later_step_reads(self):
        finished, pending, failed = [self.copy(*args) for args in (
            ("done", "verified.json"), ("waiting", "server-only.json"), ("broken",))]
        self.sweep()
        for directory in (finished, pending, failed):
            source = directory / "Source"
            work = source / ".local/headless"
            for name in ("server.json", "server/editor.log", "server/job.json"):
                self.assertTrue((work / name).is_file())
            self.assertTrue((source / "Builds/Server/game").is_file())
            self.assertTrue((source / "Assets/script.cs").is_file())
            for name in ("dotnet", "server/server-debug", "server/Project/Library"):
                self.assertFalse((work / name).exists())
            self.assertEqual((work / "content").exists(), directory != finished)
            self.assertEqual((work / "server/Project/Logs/upm.log").exists(), directory == failed)
            self.assertFalse(list(work.rglob("*BackUpThisFolder*")))

    def test_every_kind_is_bounded_and_the_newest_stay(self):
        made = {}
        for kind, marker in (("finished", "tests.json"), ("pending", "server-only.json"), ("failed", None)):
            made[kind] = [self.copy(kind[:4] + str(i), marker) for i in range(retention.KEEP[kind] + 2)]
        self.sweep()
        for kind, copies in made.items():
            self.assertEqual([p.exists() for p in copies], [False] * 2 + [True] * retention.KEEP[kind], kind)

    def test_a_recent_server_waiting_for_its_web_player_stays(self):
        old = self.copy("waiting", "server-only.json")
        for i in range(retention.KEEP["pending"]):
            self.clock = time.time() - 60
            self.copy(f"later{i}", "server-only.json")
        os.utime(old, (time.time() - 3600,) * 2)
        self.sweep()
        self.assertEqual(len(list(self.base.iterdir())), retention.KEEP["pending"] + 1)

    def test_a_copy_in_use_is_neither_removed_nor_trimmed(self):
        def open_file(directory):
            with (directory / "Source/.local/headless/server/editor.log").open() as stream:
                return subprocess.Popen(["sleep", "300"], stdin=stream)

        uses = dict(cwd=lambda d: subprocess.Popen(["sleep", "300"], cwd=d / "Source/Assets"), file=open_file,
                    argument=lambda d: subprocess.Popen([sys.executable, "-c", "import time; time.sleep(300)", d]))
        for name, use in uses.items():
            with self.subTest(use=name):
                directory = self.copy(name, "verified.json")
                process = use(directory)
                self.addCleanup(process.wait)
                self.addCleanup(process.kill)
                self.fill()
                self.assertIn(f"process {process.pid} uses it", self.sweep())
                self.assertTrue((directory / "Source/.local/headless/server/Project/Library/cache").exists())
                process.kill()
                process.wait()
                self.sweep()
                self.assertFalse(directory.exists())
                for copy in self.base.iterdir():
                    shutil.rmtree(copy)

    def test_a_copy_locked_by_its_own_run_is_left_alone(self):
        directory = self.copy("running")
        handle = retention.lock(directory)
        self.assertIsNone(retention.lock(directory))
        for i in range(retention.KEEP["failed"]):
            self.copy(f"later{i}")
        self.sweep()
        self.assertTrue((directory / "Source/.local/headless/dotnet/cache").exists())
        os.close(handle)
        self.sweep()
        self.assertFalse(directory.exists())

    def kept(self, change, reason):
        directory = self.copy("subject", "verified.json")
        change(directory / "Source")
        self.age(directory)
        self.fill()
        self.assertIn(reason, self.sweep())
        self.assertTrue((directory / "Source/Assets").is_dir())
        # Past the limit it still gives up everything a build makes again.
        self.assertFalse((directory / "Source/Builds").exists())
        self.assertTrue((directory / "Source/.local/headless/server/editor.log").exists())

    def test_modified_file(self):
        self.kept(lambda s: (s / "Assets/script.cs").write_text("edited"), "modified files")

    def test_changed_mode(self):
        self.kept(lambda s: (s / "Assets/script.cs").chmod(0o755), "modified files")

    def test_untracked_file(self):
        self.kept(lambda s: (s / "Assets/new.cs").touch(), "other files")

    def test_private_recording(self):
        self.kept(lambda s: (s / ".local/review").mkdir(), "other files")

    def test_file_beside_the_source(self):
        self.kept(lambda s: (s.parent / "notes.md").touch(), "other files")

    def test_nested_clone_in_an_ignored_folder(self):
        self.kept(lambda s: (s / "node_modules/x/.git").mkdir(parents=True), "another repository")

    def test_commit_made_in_the_copy(self):
        self.kept(lambda s: self.commit("local", s), "not on GitHub")

    def test_commit_left_behind_only_in_the_history(self):
        def change(source):
            self.commit("local", source)
            self.git(source, "checkout", "--quiet", "--detach", self.first)
        self.kept(change, "not on GitHub")

    def test_unpushed_revision(self):
        self.commit("unpushed")
        self.kept(lambda s: None, "not on GitHub")

    def test_other_remotes_do_not_count_as_github(self):
        self.git(self.root, "remote", "set-url", "origin", "/somewhere/labyrinth.git")
        self.kept(lambda s: None, "not on GitHub")

    def test_installed_dependencies_do_not_hold_a_copy(self):
        directory = self.copy("played", "verified.json")
        (directory / "Source/node_modules/package").mkdir(parents=True)
        self.age(directory)
        self.fill()
        self.sweep()
        self.assertFalse(directory.exists())

    def test_only_named_copies_of_this_checkout_are_considered(self):
        (self.base / "notes").mkdir()
        outside = self.root.parent / "outside"
        outside.mkdir()
        (self.base / (self.first[:12] + "-linked__")).symlink_to(outside)
        self.sweep()
        self.assertEqual(len(list(self.base.iterdir())), 2)

    def test_linked_objects_are_not_counted_as_held(self):
        directory = self.base / "size"
        directory.mkdir()
        (directory / "own").write_bytes(b"x" * 100_000)
        own = retention.held(directory)
        os.link(self.root / "Assets/script.cs", directory / "shared")
        self.assertEqual(retention.held(directory), own)
        self.assertGreaterEqual(own, 100_000)


if __name__ == "__main__":
    unittest.main()

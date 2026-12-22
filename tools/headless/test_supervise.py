"""Process cleanup with small shell and Python fixtures. No Unity process is started or signalled."""

import os
from pathlib import Path
import signal
import subprocess
import sys
import tempfile
import time
import unittest

HERE = Path(__file__).resolve().parent
# An unrelated Unity build may be running on this host. Replace only the
# search for other Editors, so each case decides whether one is present.
DRIVER = ("import sys; sys.path.insert(0, sys.argv[1]); import supervise; "
          "name = sys.argv[2]; supervise.editor = lambda args: bool(name) and name in args; "
          "supervise.GRACE = 0.5; supervise.SHM = supervise.Path(supervise.os.environ['HOME']); sys.exit(supervise.main(int(sys.argv[3]), sys.argv[4:]))")
# Leaves its session and parent, like an asset import worker.
WORKER = "setsid sleep 300 & echo $! >> {pids}; "
STUBBORN = "setsid bash -c 'trap \"\" TERM; while :; do sleep 0.1; done' & echo $! >> {pids}; "
SERVER = "setsid bash -c 'exec -a /fixture/Unity.Licensing.Client sleep 300' & echo $! >> {pids}; sleep 0.3; "


def alive(pid):
    try:
        return Path(f"/proc/{pid}/stat").read_text().rsplit(")", 1)[1].split()[0] not in "ZX"
    except OSError:
        return False


class SuperviseTest(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.home = Path(temp.name)
        self.pids = self.home / "pids"
        self.addCleanup(self.kill)

    def kill(self):
        for pid in self.started():
            if alive(pid):
                os.kill(pid, signal.SIGKILL)

    def started(self):
        return [int(p) for p in self.pids.read_text().split()] if self.pids.exists() else []

    def argv(self, script, parent, editor=""):
        return [sys.executable, "-IB", "-c", DRIVER, str(HERE), editor, str(parent),
                "bash", "-c", script.format(pids=self.pids)]

    def start(self, script, editor=""):
        return subprocess.Popen(self.argv(script, os.getpid(), editor), env=dict(os.environ, HOME=str(self.home)),
                                stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)

    def wait(self, condition):
        deadline = time.monotonic() + 15
        while not condition():
            self.assertLess(time.monotonic(), deadline, "Fixture did not settle")
            time.sleep(0.02)

    def test_success_and_failure_leave_no_descendants(self):
        for code in (0, 3):
            with self.subTest(code=code):
                self.pids.unlink(missing_ok=True)
                self.assertEqual(self.start(WORKER + STUBBORN + f"exit {code}").wait(20), code)
                self.assertEqual(len(self.started()), 2)
                self.assertFalse(any(map(alive, self.started())))

    def test_a_command_killed_by_a_signal_is_a_failure(self):
        self.assertEqual(self.start("kill -9 $$").wait(20), 137)

    def test_interruption_stops_the_command_and_its_workers(self):
        process = self.start(WORKER + "echo $$ >> {pids}; sleep 300")
        self.wait(lambda: len(self.started()) == 2)
        process.terminate()
        self.assertEqual(process.wait(20), 143)
        self.assertFalse(any(map(alive, self.started())))

    def test_a_killed_caller_still_leaves_nothing(self):
        script = WORKER + "echo $$ >> {pids}; sleep 300"
        caller = subprocess.Popen(
            [sys.executable, "-IB", "-c", "import os, subprocess, sys; a = sys.argv[1:]; a[6] = str(os.getpid()); "
             "subprocess.Popen(a).wait()", *self.argv(script, 0)],
            env=dict(os.environ, HOME=str(self.home)), stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
        self.wait(lambda: len(self.started()) == 2)
        caller.kill()
        caller.wait()
        self.wait(lambda: not any(map(alive, self.started())))

    def test_a_stopped_data_store_gives_back_its_shared_memory(self):
        mine, other = "a" * 32, "b" * 32
        for name in (mine, other):
            (self.home / ("udsMem" + name)).touch()
        script = ("setsid bash -c 'exec -a Unity.DataStore " + sys.executable +
                  " -c \"import time; time.sleep(300)\" --shared-postfix " + mine + "' & echo $! >> {pids}; sleep 0.5")
        self.assertEqual(self.start(script).wait(20), 0)
        self.assertFalse(any(map(alive, self.started())))
        self.assertEqual([p.name for p in self.home.glob("udsMem*")], ["udsMem" + other])

    def test_unrelated_processes_are_never_touched(self):
        other = subprocess.Popen(["sleep", "300"], start_new_session=True)
        self.addCleanup(other.wait)
        self.addCleanup(other.kill)
        self.assertEqual(self.start(WORKER).wait(20), 0)
        self.assertIsNone(other.poll())

    def test_shared_server_outlives_a_build_only_while_another_needs_it(self):
        record = self.home / ".local/share/labyrinth/unity-servers"
        marker = "labyrinth-fixture-editor"
        editor = subprocess.Popen(["bash", "-c", "sleep 300; :", marker], start_new_session=True)
        self.addCleanup(editor.wait)
        self.addCleanup(lambda: os.killpg(editor.pid, signal.SIGKILL))
        self.assertEqual(self.start(WORKER + SERVER, marker).wait(20), 0)
        worker, server = self.started()
        self.assertFalse(alive(worker))
        self.assertTrue(alive(server))
        self.assertIn(str(server), record.read_text())
        # The next build ends with no other Editor running.
        self.assertEqual(self.start("true").wait(20), 0)
        self.assertFalse(alive(server))
        self.assertEqual(record.read_text(), "")

    def test_a_recorded_number_reused_by_another_process_is_left_alone(self):
        record = self.home / ".local/share/labyrinth/unity-servers"
        record.parent.mkdir(parents=True)
        other = subprocess.Popen(["sleep", "300"])
        self.addCleanup(other.wait)
        self.addCleanup(other.kill)
        record.write_text(f"{other.pid} 1\n")
        self.assertEqual(self.start("true").wait(20), 0)
        self.assertIsNone(other.poll())


if __name__ == "__main__":
    unittest.main()

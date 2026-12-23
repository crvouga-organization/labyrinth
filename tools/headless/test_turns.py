"""Sharing one computer between worktrees, with small processes in a private home."""

import importlib.machinery
import importlib.util
import os
from pathlib import Path
import signal
import subprocess
import sys
import tempfile
import time
import unittest
from unittest.mock import patch

import turns
from turns import GIB, Job

SETUP = f"""
import sys, time, os, subprocess
from pathlib import Path
sys.path.insert(0, {str(Path(turns.__file__).parent)!r})
import turns
turns.capacity = lambda: (8, 64 * turns.GIB)
turns.available = turns.pressure = lambda: None
turns.SETTLE, turns.POLL, turns.CLOSE = 0, (0.02, 0.05), 5
"""
SLEEP = "import time; time.sleep(60)"


class Turns(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.temp = Path(temp.name).resolve()
        self.enterContext(patch.dict(os.environ, dict(HOME=str(self.temp), PATH=os.defpath), clear=True))

    def start(self, code, **options):
        process = subprocess.Popen([sys.executable, "-c", SETUP + code], cwd=self.temp, text=True,
                                   stdin=subprocess.DEVNULL, stderr=subprocess.PIPE, **options)
        self.addCleanup(process.stderr.close)
        self.addCleanup(process.wait)
        self.addCleanup(process.kill)
        return process

    def until(self, check):
        deadline = time.monotonic() + 20
        while not (value := check()):
            self.assertLess(time.monotonic(), deadline, "Nothing happened")
            time.sleep(0.02)
        return value

    def jobs(self):
        return list(turns.folder().glob("*.job"))

    def pid(self, name):
        path = self.temp / name
        return int(self.until(lambda: path.exists() and path.read_text()))

    def gone(self, pid):
        def check():
            state = subprocess.run(["ps", "-o", "state=", "-p", str(pid)], capture_output=True, text=True).stdout
            return not state.strip() or state.startswith("Z")
        self.until(check)

    def lost_job(self):
        """A runner that was killed outright. Its command goes on without it."""
        command = f"import os; open('left', 'w').write(str(os.getpid())); {SLEEP}"
        runner = self.start(f"turns.run('render', 'lost', [sys.executable, '-c', {command!r}])")
        left = self.pid("left")
        runner.kill()
        runner.wait()
        return left

    def test_jobs_of_many_worktrees_take_turns(self):
        code = """
with turns.hold('render', 'test'):
    with open('log', 'a', buffering=1) as log:
        log.write('start\\n'); time.sleep(0.05); log.write('end\\n')
"""
        for process in [self.start(code) for _ in range(6)]:
            self.assertEqual(process.wait(30), 0)
        self.assertEqual((self.temp / "log").read_text().split(), ["start", "end"] * 6)
        self.assertEqual(self.jobs(), [])

    def test_different_work_runs_side_by_side(self):
        code = """
with turns.hold({!r}, 'test'):
    Path({!r}).touch()
    while not Path({!r}).exists(): time.sleep(0.02)
"""
        pair = [self.start(code.format("render", "a", "b")), self.start(code.format("verify", "b", "a"))]
        self.assertEqual([process.wait(20) for process in pair], [0, 0])

    def test_a_lost_job_frees_its_turn_and_only_its_own_processes_stop(self):
        bystander = subprocess.Popen([sys.executable, "-c", SLEEP])
        self.addCleanup(bystander.wait)
        self.addCleanup(bystander.kill)
        left = self.lost_job()
        self.assertEqual(len(self.jobs()), 1)
        following = self.start("sys.exit(turns.run('render', 'next', [sys.executable, '-c', 'pass']))")
        self.assertEqual(following.wait(30), 0)
        self.assertIn("lost render job", following.stderr.read())
        self.gone(left)
        self.assertIsNone(bystander.poll())
        self.assertEqual(self.jobs(), [])

    def test_a_job_that_cannot_be_stopped_keeps_its_place(self):
        left = self.lost_job()
        self.addCleanup(os.kill, left, signal.SIGKILL)
        with patch.object(turns.supervise, "stop"), patch.object(turns, "say"):
            self.assertEqual([job.label for job in turns.survey(turns.folder())], ["lost"])

    def test_a_record_that_was_never_written_is_removed(self):
        (turns.folder() / "0.job").touch()
        self.assertEqual(turns.survey(turns.folder()), [])
        self.assertEqual(self.jobs(), [])

    def test_cancel_a_waiting_job(self):
        for number in (signal.SIGTERM, signal.SIGINT):
            with turns.hold("render", "first"), \
                    patch.object(turns, "obstacle", return_value=None):
                waiting = self.start("sys.exit(turns.run('render', 'second', ['never']))")
                self.until(lambda: len(self.jobs()) == 2)
                self.assertIn("Waiting", waiting.stderr.readline())
                waiting.send_signal(number)
                self.assertEqual(waiting.wait(20), 128 + number)
                self.assertEqual(len(self.jobs()), 1)

    def test_cancel_a_running_job_with_everything_it_started(self):
        # The command detaches a helper, then takes its time to save.
        command = f"""
import os, signal, subprocess, sys, time
def close(*_):
    time.sleep(0.2); open('saved', 'w').close(); sys.exit(0)
signal.signal(signal.SIGTERM, close)
helper = subprocess.Popen([sys.executable, '-c', {SLEEP!r}], start_new_session=True)
open('helper', 'w').write(str(helper.pid))
time.sleep(60)
"""
        runner = self.start(f"sys.exit(turns.run('browser', 'test', [sys.executable, '-c', {command!r}]))")
        helper = self.pid("helper")
        runner.terminate()
        self.assertEqual(runner.wait(30), 143)
        self.assertTrue((self.temp / "saved").exists())
        self.gone(helper)
        self.assertEqual(self.jobs(), [])

    @unittest.skipUnless(sys.platform == "linux", "Only Linux hands over orphans")
    def test_a_helper_cannot_escape_by_dropping_its_environment(self):
        command = f"""
import subprocess, sys
helper = subprocess.Popen([sys.executable, '-c', {SLEEP!r}], start_new_session=True, env={{}})
open('helper', 'w').write(str(helper.pid))
"""
        runner = self.start(f"sys.exit(turns.run('browser', 'test', [sys.executable, '-c', {command!r}]))")
        self.assertEqual(runner.wait(30), 0)
        self.gone(self.pid("helper"))

    def test_exit_status_and_limited_wait(self):
        def run(command, kind="verify", wait=None):
            process = self.start(f"sys.exit(turns.run({kind!r}, 'test', {command!r}, {wait}))")
            process.wait(20)
            return process.returncode
        self.assertEqual(run([sys.executable, "-c", "import sys; sys.exit(3)"]), 3)
        self.assertEqual(run([sys.executable, "-c", "import os; os.kill(os.getpid(), 9)"]), 137)
        self.assertEqual(run(["no-such-command"]), 127)
        with patch.object(turns, "obstacle", return_value=None), turns.hold("render", "first"):
            self.assertEqual(run(["never"], "render", 0.1), turns.BUSY)
        self.assertEqual(self.jobs(), [])

    def test_a_hosted_runner_or_a_nested_command_never_waits(self):
        self.assertFalse(turns.outside())
        with patch.dict(os.environ, {turns.TOKEN: "0" * 32}):
            self.assertFalse(turns.outside())  # That job is over.
        with patch.dict(os.environ, CI="true"), patch.object(turns, "folder") as folder:
            self.assertEqual(turns.run("render", "test", [sys.executable, "-c", "pass"]), 0)
            folder.assert_not_called()
        nested = "import os, sys, turns; sys.exit(not turns.outside() or turns.run('render', '', ['true']))"
        code = f"""
os.environ['PYTHONPATH'] = sys.path[0]
sys.exit(turns.run('render', 'test', [sys.executable, '-c', {nested!r}]))"""
        self.assertEqual(self.start(code).wait(20), 0)

    def test_one_worktree_makes_a_result_for_all(self):
        code = """
with turns.single('pair-1'):
    if not Path('made').exists():
        with open('count', 'a') as log: log.write('x')
        time.sleep(0.2); Path('made').touch()
"""
        for process in [self.start(code) for _ in range(5)]:
            self.assertEqual(process.wait(20), 0)
        self.assertEqual((self.temp / "count").read_text(), "x")
        self.assertEqual(list(turns.folder().glob("*.making")), [])
        # A killed maker holds nobody up.
        maker = self.start("with turns.single('pair-2'):\n    Path('began').touch(); time.sleep(60)")
        self.until((self.temp / "began").exists)
        maker.kill()
        maker.wait()
        with turns.single("pair-2"):
            pass


class Admission(unittest.TestCase):
    def setUp(self):
        self.enterContext(patch.object(turns, "capacity", return_value=(16, 54 * GIB)))
        self.free = self.enterContext(patch.object(turns, "available", return_value=60 * GIB))
        self.pressure = self.enterContext(patch.object(turns, "pressure", return_value=None))

    def job(self, kind, ticket, age=None):
        return Job(Path(str(ticket)), kind, "", 1, ticket, None if age is None else time.time() - age)

    def reason(self, kind, *others):
        return turns.obstacle(self.job(kind, 100), list(others))

    def test_room_and_limits(self):
        old = 1000
        self.assertIsNone(self.reason("unity"))
        self.assertIsNone(self.reason("unity", self.job("unity", 1, old)))
        self.assertIn("already running", self.reason("unity", self.job("unity", 1, old), self.job("unity", 2, old)))
        self.assertIsNone(self.reason("verify", self.job("unity", 1, old), self.job("unity", 2, old)))
        self.assertIn("fill", self.reason("browser", *(self.job("browser", i, old) for i in range(4))))
        with patch.object(turns, "capacity", return_value=(2, 4 * GIB)):
            self.assertIsNone(self.reason("unity"))  # A small computer still runs one job.
            self.assertIn("fill", self.reason("verify", self.job("verify", 1, old)))

    def test_earlier_jobs_keep_their_place(self):
        running = [self.job("browser", i, 1000) for i in range(3)]
        # One more browser fits, but the build that came first needs that room.
        self.assertIsNone(self.reason("browser", *running))
        self.assertIn("1 earlier", self.reason("browser", *running, self.job("unity", 50)))
        self.assertIsNone(self.reason("browser", *running, self.job("unity", 150)))
        self.assertIn("start first", self.reason("render", self.job("render", 50)))
        # A second recording waits for the first, not for room, so other work may pass it.
        self.assertIsNone(self.reason("unity", self.job("render", 1, 1000), self.job("unity", 2, 1000),
                                      self.job("render", 50), self.job("render", 51)))

    def test_back_off_until_the_last_job_shows_its_cost(self):
        self.assertIn("just started", self.reason("verify", self.job("unity", 1, 1)))
        self.free.return_value = 20 * GIB
        self.assertIn("memory is free", self.reason("unity", self.job("unity", 1, 60)))
        self.assertIsNone(self.reason("unity", self.job("unity", 1, 1000)))
        self.free.return_value = 5 * GIB
        self.assertIsNone(self.reason("unity"))
        self.free.return_value = GIB
        self.assertIn("memory is free", self.reason("unity"))
        self.free.return_value = None
        self.pressure.return_value = "io pressure is 90%"
        self.assertEqual(self.reason("verify"), "io pressure is 90%")


class Pressure(unittest.TestCase):
    def test_each_resource_on_linux(self):
        with tempfile.TemporaryDirectory() as folder:
            base = Path(folder)

            def path(name):
                return base if name == "/proc/pressure" else Path(name)

            def measure(**values):
                for name in ("cpu", "memory", "io"):
                    value = values.get(name, 0)
                    (base / name).write_text(f"some avg10={value:.2f} avg60=0.00 avg300=0.00 total=1\n"
                                             f"full avg10={value:.2f} avg60=0.00 avg300=0.00 total=1\n")
                return turns.pressure()

            with patch.object(turns, "Path", side_effect=path), patch.object(turns.sys, "platform", "linux"), \
                    patch.object(turns.os, "getloadavg", return_value=(999, 0, 0)):
                self.assertIsNone(measure(cpu=50, memory=4, io=20))
                self.assertIn("cpu pressure is 80%", measure(cpu=80))
                self.assertIn("memory", measure(memory=10))
                self.assertIn("io", measure(io=40))
                for name in ("cpu", "memory", "io"):
                    (base / name).unlink()
                self.assertIn("load is 999", turns.pressure())

    def test_a_quota_on_the_jobs_own_service_leaves_the_computer_to_the_others(self):
        with tempfile.TemporaryDirectory() as folder:
            root = Path(folder)
            slices, service = root / "app.slice", root / "app.slice/publisher.service"
            service.mkdir(parents=True)
            (slices / "cpu.max").write_text("max 100000\n")
            (service / "cpu.max").write_text("600000 100000\n")
            with patch.object(turns.scratch, "CGROUPS", root), \
                    patch.object(turns.scratch, "cgroup", return_value=service), \
                    patch.object(turns.os, "sched_getaffinity", return_value=range(32), create=True):
                self.assertEqual(turns.processors(), 32)
                (slices / "cpu.max").write_text("1200000 100000\n")  # Shared with the others.
                self.assertEqual(turns.processors(), 12)

    def test_this_computer_can_be_measured(self):
        cpus, memory = turns.capacity()
        self.assertGreater(cpus, 0)
        self.assertGreater(memory, 0)
        turns.available(), turns.pressure()


class Commands(unittest.TestCase):
    def test_only_expensive_commands_take_a_turn(self):
        loader = importlib.machinery.SourceFileLoader("lab_command", str(turns.ROOT / "lab"))
        lab = importlib.util.module_from_spec(importlib.util.spec_from_loader(loader.name, loader))
        previous = os.getcwd()
        self.addCleanup(os.chdir, previous)
        with patch.dict(os.environ), patch.object(sys, "dont_write_bytecode", True):
            loader.exec_module(lab)
        for line, kind in {"verify --portable": "verify", "verify": "verify", "verify --contracts": None,
                           "verify --help": None, "check world": None, "check journey --seed 7 --overnight": "verify",
                           "content out --rebuild": "verify", "review --seed 7 --crew 4": "render",
                           "play --seed 7": None, "play --offscreen": "render", "doctor --policy": None}.items():
            command, *args = line.split()
            self.assertEqual(lab.turn(command, args), kind, line)


if __name__ == "__main__":
    unittest.main()

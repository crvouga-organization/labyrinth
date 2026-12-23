"""Share one computer between every worktree that wants to do something expensive.

Each job, waiting or running, is one file that its process keeps locked. The
kernel drops the lock however that process ends, so a lock is never stale. The
next job to look removes the file and stops what the lost one left running. Only
a process that carries the job's own random token is ever stopped.

Jobs start in order when the computer has room for them and is not already
struggling. Light work never comes here.
"""

from __future__ import annotations

import argparse
from contextlib import contextmanager
import ctypes
from dataclasses import dataclass
import fcntl
import json
import os
from pathlib import Path
import random
import re
import signal
import subprocess
import sys
import time
import uuid

if __name__ == "__main__":
    sys.path.insert(0, str(Path(__file__).resolve().parent))
import scratch
import supervise

ROOT = Path(__file__).resolve().parents[2]
TOKEN = "LABYRINTH_TURN"
GIB = 1 << 30
# Processors and memory one job of a kind takes, and how many may run at once.
# Two recordings on one computer would each measure the other.
KINDS = {"unity": (4, 12 * GIB, 2), "render": (4, 6 * GIB, 1),
         "browser": (4, 4 * GIB, 8), "verify": (2, 4 * GIB, 8)}
SHARE = 0.85           # of the memory, so the desktop and other services keep some
SETTLE = 10            # seconds until a new job shows up in the pressure averages
YOUNG = 120            # seconds until a new job has claimed the memory it needs
POLL = (0.5, 10)       # back off between looks
CLOSE = 45             # a player may take 30 seconds to save and close
# Percent of the last ten seconds in which work was held up.
PRESSURE = {"cpu": ("some", 60), "memory": ("full", 5), "io": ("full", 25)}
BUSY = 75              # EX_TEMPFAIL, for a caller that chose how long to wait


class Busy(Exception):
    pass


class Stopped(BaseException):
    pass


def say(text):
    print(text, file=sys.stderr, flush=True)


def folder():
    path = Path.home() / ".local/share/labyrinth/turns"
    path.mkdir(mode=0o700, parents=True, exist_ok=True)
    return path


@contextmanager
def guard(base):
    with (base / "guard").open("a") as lock:
        fcntl.flock(lock, fcntl.LOCK_EX)
        yield


# What the computer can take


def groups():
    try:
        group = scratch.cgroup()
    except (OSError, StopIteration):
        return
    while group != scratch.CGROUPS and group != group.parent:
        yield group
        group = group.parent


def processors():
    count = len(os.sched_getaffinity(0)) if hasattr(os, "sched_getaffinity") else os.cpu_count() or 1
    # The first group is this job's own service or scope. Its quota slows this job
    # and leaves the rest of the computer to the others.
    for group in list(groups())[1:]:
        try:
            quota, period = (group / "cpu.max").read_text().split()
        except OSError:
            continue
        if quota != "max":
            count = min(count, max(1, int(quota) // int(period)))
    return count


def capacity():
    return processors(), int(os.sysconf("SC_PAGE_SIZE") * os.sysconf("SC_PHYS_PAGES") * SHARE)


def available():
    """Bytes a new job could use, or None where the system only grades its pressure."""
    try:
        return scratch.headroom(scratch.cgroup())
    except (OSError, StopIteration, KeyError, ValueError):
        pass
    try:
        return int(re.search(r"MemAvailable:\s+(\d+)", Path("/proc/meminfo").read_text())[1]) * 1024
    except (OSError, TypeError):
        return None


def pressure():
    """Why this is a bad moment to start anything, or None."""
    measured = False
    for name, (scope, limit) in PRESSURE.items():
        try:
            text = (Path("/proc/pressure") / name).read_text()
        except OSError:
            continue
        found = re.search(rf"^{scope} avg10=([0-9.]+)", text, re.M)
        if found:
            measured = True
            if float(found[1]) > limit:
                return f"{name} pressure is {float(found[1]):.0f}%"
    if sys.platform == "darwin":
        level = subprocess.run(["/usr/sbin/sysctl", "-n", "kern.memorystatus_vm_pressure_level"],
                               capture_output=True, text=True).stdout.strip()
        if level in ("2", "4"):
            return "memory is under pressure"
    if not measured and os.getloadavg()[0] > 1.5 * processors():
        return f"the load is {os.getloadavg()[0]:.0f}"
    return None


# Who is here


@dataclass
class Job:
    path: Path
    kind: str
    label: str
    pid: int
    ticket: int
    started: float | None = None

    def save(self, handle):
        body = json.dumps(dict(kind=self.kind, label=self.label, pid=self.pid, ticket=self.ticket,
                               started=self.started)).encode()
        os.ftruncate(handle, 0)
        os.pwrite(handle, body, 0)


def holders(token):
    """This user's processes that were started inside a turn, but not the shared build servers."""
    me, found = os.getpid(), set()
    needle = f"{TOKEN}={token}"
    if Path("/proc/self/environ").exists():
        for pid, (_, _, args) in supervise.processes().items():
            try:
                entry = Path(f"/proc/{pid}")
                if (pid != me and entry.stat().st_uid == os.getuid() and not supervise.shared(args) and
                        needle.encode() in (entry / "environ").read_bytes().split(b"\0")):
                    found.add(pid)
            except OSError:
                continue  # It ended, or it is not ours to read.
        return found
    # macOS hides the environment of its own tools, so those are left alone.
    listing = subprocess.run(["ps", "-xwwE", "-o", "pid=,state=,command="], capture_output=True, text=True,
                             errors="replace")
    for line in listing.stdout.splitlines():
        pid, state, text = (line.split(None, 2) + ["", ""])[:3]
        if (needle in text.split() and int(pid) != me and state[:1] != "Z"
                and not any(name in text for name in supervise.SHARED)):
            found.add(int(pid))
    return found


def descendants():
    """Adopted processes too, so one that dropped its environment cannot escape."""
    if not Path("/proc/self/stat").exists():
        return set()
    table, found = supervise.processes(), set()
    for pid in supervise.descendants(table, os.getpid()):
        try:
            if Path(f"/proc/{pid}").stat().st_uid == os.getuid() and not supervise.shared(table[pid][2]):
                found.add(pid)
        except OSError:
            continue
    return found


def survey(base):
    """Every live job in order. Called under the guard."""
    jobs = []
    for path in base.glob("*.job"):
        try:
            stream = path.open("rb")
        except FileNotFoundError:
            continue  # It has just finished.
        with stream:
            try:
                fcntl.flock(stream, fcntl.LOCK_EX | fcntl.LOCK_NB)
                lost = True
            except BlockingIOError:
                lost = False
            try:
                job = Job(path, **json.loads(stream.read()))
            except (ValueError, TypeError):
                if lost:
                    path.unlink(missing_ok=True)  # Killed before it could write its record.
                continue
            if lost:
                if job.started is not None and holders(path.stem):
                    say(f"Stopping what a lost {job.kind} job left running ({job.label})")
                    supervise.stop(lambda: holders(path.stem))
                    if holders(path.stem):
                        jobs.append(job)  # It still uses the computer.
                        continue
                path.unlink(missing_ok=True)
                continue
            jobs.append(job)
    return sorted(jobs, key=lambda job: job.ticket)


def obstacle(mine, jobs):
    """Why this job must wait, or None. Earlier jobs keep their place, so none can starve."""
    running = [job for job in jobs if job.started is not None]
    ahead = [job for job in jobs if job.started is None and job.ticket < mine.ticket]
    limit = KINDS[mine.kind][2]
    if sum(job.kind == mine.kind for job in running) >= limit:
        return f"{limit} {mine.kind} job{'s are' if limit > 1 else ' is'} already running"
    counts = {kind: sum(job.kind == kind for job in running) for kind in KINDS}
    kept = []
    for job in ahead:
        # One held back by its own kind takes over the room of the job it waits for.
        if counts[job.kind] < KINDS[job.kind][2]:
            counts[job.kind] += 1
            kept.append(job)
    if counts[mine.kind] >= limit:
        return f"{len(ahead)} earlier job{'s' if len(ahead) > 1 else ''} will start first"
    need, memory = KINDS[mine.kind][:2]
    cpus, total = capacity()
    if running or kept:
        others = running + kept
        if (need + sum(KINDS[job.kind][0] for job in others) > cpus or
                memory + sum(KINDS[job.kind][1] for job in others) > total):
            return f"{len(running)} running and {len(kept)} earlier jobs fill this computer"
    now = time.time()
    if running and now - max(job.started for job in running) < SETTLE:
        return "the last job has only just started"
    free = available()
    if free is not None:
        young = sum(KINDS[job.kind][1] for job in running if now - job.started < YOUNG)
        # Alone, a job may run on less. A Unity project then stays on disk.
        wanted = memory + young if running else min(memory, 4 * GIB, total // 4)
        if free < wanted:
            return f"{free / GIB:.1f} GiB of memory is free and it needs {wanted / GIB:.0f}"
    return pressure()


@contextmanager
def hold(kind, label, wait=None):
    """Wait for a turn, then keep it. Yields the token its processes must carry."""
    if outside():
        yield None
        return
    base, token = folder(), uuid.uuid4().hex
    path = base / f"{token}.job"
    handle = None
    try:
        with guard(base):
            handle = os.open(path, os.O_RDWR | os.O_CREAT | os.O_EXCL, 0o600)
            fcntl.flock(handle, fcntl.LOCK_EX)
            mine = Job(path, kind, label, os.getpid(), time.time_ns())
            mine.save(handle)
        began, pause, told, spoken = time.monotonic(), POLL[0], None, 0
        while True:
            with guard(base):
                jobs = [job for job in survey(base) if job.path != path]
                reason = obstacle(mine, jobs)
                if reason is None:
                    mine.started = time.time()
                    mine.save(handle)
                    break
            waited = time.monotonic() - began
            if wait is not None and waited >= wait:
                raise Busy(f"No turn within {wait:g} seconds, {reason}")
            if told is None or (reason != told and waited - spoken >= 15) or waited - spoken >= 120:
                say(f"Waiting to start this {kind} job, {reason}")
                told, spoken = reason, waited
            time.sleep(pause * random.uniform(0.7, 1.0))
            pause = min(pause * 1.5, POLL[1])
        if told:
            say(f"Starting this {kind} job after {time.monotonic() - began:.0f} seconds")
        yield token
    finally:
        if handle is not None:
            path.unlink(missing_ok=True)
            os.close(handle)


@contextmanager
def single(name):
    """Only one process makes a given result. The others wait here and then look for it."""
    path = folder() / f"{name}.making"
    while True:
        handle = os.open(path, os.O_RDWR | os.O_CREAT, 0o600)
        try:
            try:
                fcntl.flock(handle, fcntl.LOCK_EX | fcntl.LOCK_NB)
            except BlockingIOError:
                say("Another worktree is making the same thing. Waiting to share it.")
                fcntl.flock(handle, fcntl.LOCK_EX)
            # The previous holder removes the file, so make sure this is still the one others see.
            try:
                current = os.stat(path).st_ino == os.fstat(handle).st_ino
            except FileNotFoundError:
                current = False
            if current:
                try:
                    yield
                finally:
                    path.unlink(missing_ok=True)
                return
        finally:
            os.close(handle)


# Commands


def outside():
    """True when this process must not wait: on a hosted runner, inside a turn or on request."""
    if {"CI", "GITHUB_ACTIONS"} & os.environ.keys():
        return True
    token = os.environ.get(TOKEN, "")
    return token == "off" or bool(re.fullmatch("[0-9a-f]{32}", token) and (folder() / f"{token}.job").exists())


def adopt_orphans():
    if sys.platform == "linux":
        ctypes.CDLL(None).prctl(supervise.PR_SET_CHILD_SUBREAPER, 1, 0, 0, 0)


def collect(child, limit=None):
    """Wait for the command, collecting adopted processes on the way as init would."""
    deadline = None if limit is None else time.monotonic() + limit
    while child.returncode is None:
        pid, status = os.waitpid(-1, 0 if limit is None else os.WNOHANG)
        if pid == child.pid:
            child.returncode = os.waitstatus_to_exitcode(status)
        elif deadline is not None and pid == 0:
            if time.monotonic() > deadline:
                return
            time.sleep(0.05)


def run(kind, label, command, wait=None):
    """Run a command in its turn and return its exit status."""
    command = [str(part) for part in command]
    if outside():
        return subprocess.run(command, env={TOKEN: "off", **os.environ}).returncode

    def interrupt(number, _):
        raise Stopped(number)

    numbers = (signal.SIGTERM, signal.SIGINT, signal.SIGHUP)
    previous = {number: signal.signal(number, interrupt) for number in numbers}
    try:
        with hold(kind, label, wait) as token:
            adopt_orphans()
            child = None
            try:
                child = subprocess.Popen(command, env={**os.environ, TOKEN: token})
                collect(child)
                return 128 - child.returncode if child.returncode < 0 else child.returncode
            except Stopped as reason:
                for number in numbers:
                    signal.signal(number, signal.SIG_IGN)
                if child and child.returncode is None:
                    # A terminal already sent its interrupt to the command as well.
                    if reason.args[0] != signal.SIGINT or not sys.stdin.isatty():
                        child.terminate()
                    collect(child, CLOSE)
                raise
            finally:
                for number in numbers:
                    signal.signal(number, signal.SIG_IGN)
                supervise.stop(lambda: holders(token) | descendants())
    except Stopped as reason:
        return 128 + int(reason.args[0])
    except Busy as reason:
        say(str(reason))
        return BUSY
    except FileNotFoundError as error:
        say(f"Missing command {error.filename}")
        return 127
    finally:
        for number, action in previous.items():
            signal.signal(number, action)


def show():
    base = folder()
    with guard(base):
        jobs = survey(base)
    now = time.time()
    for job in jobs:
        state = "waiting" if job.started is None else "running"
        since = now - (job.started or job.ticket / 1e9)
        print(f"{state}  {job.kind:8} {since / 60:6.1f} min  process {job.pid}  {job.label}")
    cpus, memory = capacity()
    free = available()
    print(f"{len(jobs)} jobs. {cpus} processors and {memory / GIB:.0f} GiB to share" +
          (f", {free / GIB:.1f} GiB free" if free is not None else "") +
          f". {(pressure() or 'No pressure').capitalize()}.")


def main(argv):
    parser = argparse.ArgumentParser(prog="./lab turn", description=__doc__.split("\n")[0], allow_abbrev=False)
    parser.add_argument("kind", choices=KINDS, nargs="?", help="omit it to list the current jobs")
    parser.add_argument("--wait", type=float, metavar="SECONDS", help=f"give up with status {BUSY} after this long")
    parser.epilog = "Put the command to run after --"
    split = argv.index("--") if "--" in argv else len(argv)
    options, command = parser.parse_args(argv[:split]), argv[split + 1:]
    if options.kind is None and split == len(argv):
        show()
        return 0
    if options.kind is None or not command:
        parser.error("Give a kind, then -- and a command")
    return run(options.kind, f"{Path.cwd().name}, {Path(command[0]).name}", command, options.wait)


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))

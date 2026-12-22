"""Run one build command, then stop every process it started, however it ends.

Unity's import workers leave its process group and outlive the Editor. This
process adopts them (a Linux child subreaper), so they can be told apart from
another build's by descent instead of by name. If the caller dies, the kernel
signals this process and the cleanup still runs.

One licensing client and one C# compiler server answer every Editor of the same
user. While another build uses Unity they are recorded and left running. The
last supervised build stops them.
"""

import ctypes
import fcntl
import os
from pathlib import Path
import re
import signal
import subprocess
import sys
import time

PR_SET_PDEATHSIG, PR_SET_CHILD_SUBREAPER = 1, 36
SHARED = ("/Unity.Licensing.Client", "/VBCSCompiler.dll")
GRACE = 10
SHM = Path("/dev/shm")


class Stopped(BaseException):
    pass


def processes():
    """Parent, start time and arguments of every live process."""
    table = {}
    for entry in Path("/proc").iterdir():
        if entry.name.isdigit():
            try:
                stat = (entry / "stat").read_text().rsplit(")", 1)[1].split()
                args = (entry / "cmdline").read_bytes().decode(errors="replace").split("\0")
            except OSError:
                continue
            if stat[0] not in "ZX":
                table[int(entry.name)] = int(stat[1]), stat[19], args
    return table


def descendants(table, root):
    children = {}
    for pid, (parent, _, _) in table.items():
        children.setdefault(parent, []).append(pid)
    found, pending = set(), [root]
    while pending:
        for pid in children.get(pending.pop(), ()):
            found.add(pid)
            pending.append(pid)
    return found


def shared(args):
    return any(name in arg for name in SHARED for arg in args)


def editor(args):
    # Both the Editor and the CLI that is about to start one. A leftover import
    # worker of some earlier build does not keep the shared servers alive.
    return Path(args[0]).name.lower() == "unity" and "-adb2" not in args


def reap():
    try:
        while os.waitpid(-1, os.WNOHANG)[0]:
            pass
    except ChildProcessError:
        pass


def send(pid, number):
    try:
        os.kill(pid, number)
    except ProcessLookupError:
        pass


def stop(select):
    """Ask first, then kill. Repeat, since a stopping process may start another."""
    started = time.monotonic()
    asked = set()
    while left := select():
        late = time.monotonic() - started > GRACE
        for pid in left:
            if late:
                send(pid, signal.SIGKILL)
            elif pid not in asked:
                send(pid, signal.SIGTERM)
                asked.add(pid)
        time.sleep(0.05)
        reap()
        if time.monotonic() - started > 3 * GRACE:
            print(f"Could not stop {sorted(left)}", file=sys.stderr)
            return
    reap()


def data_store(args):
    """Unity.DataStore's shared memory. It is unlinked on a normal exit but not on a signal."""
    if Path(args[0]).name == "Unity.DataStore" and "--shared-postfix" in args[:-1]:
        name = args[args.index("--shared-postfix") + 1]
        if re.fullmatch("[0-9a-f]{32}", name):
            yield SHM / ("udsMem" + name)


def finish(lock):
    me = os.getpid()
    leaked = set()

    def own(keep):
        table = processes()
        found = {pid for pid in descendants(table, me) if not (keep and shared(table[pid][2]))}
        leaked.update(path for pid in found for path in data_store(table[pid][2]))
        return found

    stop(lambda: own(True))
    for path in leaked:
        path.unlink(missing_ok=True)
    table = processes()
    mine = descendants(table, me)
    try:
        fcntl.flock(lock, fcntl.LOCK_EX | fcntl.LOCK_NB)
        busy = any(editor(args) for _, _, args in table.values())
    except BlockingIOError:
        busy = True
    if busy:
        lock.writelines(f"{pid} {table[pid][1]}\n" for pid in mine)
        lock.flush()
        return
    lock.seek(0)
    recorded = {tuple(line.split()) for line in lock}

    def servers():
        now = processes()
        return own(False) | {pid for pid, (_, start, args) in now.items()
                             if (str(pid), start) in recorded and shared(args)}

    stop(servers)
    lock.truncate(0)


def main(parent, command):
    libc = ctypes.CDLL(None, use_errno=True)
    for option, value in ((PR_SET_CHILD_SUBREAPER, 1), (PR_SET_PDEATHSIG, signal.SIGTERM)):
        if libc.prctl(option, value, 0, 0, 0):
            raise OSError(ctypes.get_errno(), "prctl failed")

    def interrupt(number, _):
        raise Stopped(number)

    numbers = (signal.SIGTERM, signal.SIGINT, signal.SIGHUP)
    record = Path(os.environ["HOME"]) / ".local/share/labyrinth/unity-servers"
    record.parent.mkdir(parents=True, exist_ok=True)
    with record.open("a+") as lock:
        code = 1
        try:
            for number in numbers:
                signal.signal(number, interrupt)
            if os.getppid() != parent:
                raise Stopped(signal.SIGTERM)
            fcntl.flock(lock, fcntl.LOCK_SH)
            child = subprocess.Popen(command)
            # Collect adopted processes at once, as init would. Some Unity
            # helpers wait for a process ID to disappear.
            while True:
                pid, status = os.waitpid(-1, 0)
                if pid == child.pid:
                    code = child.returncode = os.waitstatus_to_exitcode(status)
                    break
        except Stopped as reason:
            code = 128 + int(reason.args[0])
        finally:
            for number in numbers:
                signal.signal(number, signal.SIG_IGN)
            finish(lock)
    return 128 - code if code < 0 else code


if __name__ == "__main__":
    sys.exit(main(int(sys.argv[1]), sys.argv[2:]))

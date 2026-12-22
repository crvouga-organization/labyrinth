"""Decide what a private build copy may keep, and when the whole copy may go.

Every function acts only on copies below the calling checkout. Trimming drops
files a new build makes again. Removing a copy also needs proof that nobody uses
it and that it holds no work of its own.
"""

from contextlib import contextmanager
import fcntl
import hashlib
import os
from pathlib import Path
import re
import shutil
import subprocess
import sys
import time

COPY = re.compile("[0-9a-f]{12}-[a-z0-9_]{8}")
MARKERS = {"server-only.json", "verified.json", "tests.json", "usage.json"}
KEEP = {"finished": 3, "pending": 2, "failed": 2}
PENDING_AGE = 24 * 3600
JOBS = ("server", "web", "edit", "play")


def say(text):
    print(text, file=sys.stderr, flush=True)


def written():
    """Bytes this process and its finished children sent to storage."""
    values = dict(line.split(": ") for line in Path("/proc/self/io").read_text().splitlines())
    return int(values["write_bytes"]) - int(values["cancelled_write_bytes"])


class Usage:
    """Charge every byte to the stage that was running, also when it fails."""

    def __init__(self):
        self.stages, self.stage, self.last = {}, None, written()

    def begin(self, stage):
        now = written()
        if self.stage:
            self.stages[self.stage] = now - self.last
        self.stage, self.last = stage, now


def held(directory):
    """Bytes that would be free without this copy. Git objects are links to the caller's."""
    files = {}
    for folder, names, leaves in os.walk(directory):
        for name in names + leaves:
            info = os.lstat(os.path.join(folder, name))
            entry = files.setdefault(info.st_ino, [info.st_blocks * 512, 1 if name in names else info.st_nlink, 0])
            entry[2] += 1
    return sum(size for size, links, seen in files.values() if seen >= links)


def lock(directory, wait=False):
    """Hold a copy for as long as the descriptor is open. None if somebody else has it."""
    handle = os.open(directory, os.O_RDONLY | os.O_DIRECTORY | os.O_NOFOLLOW)
    try:
        fcntl.flock(handle, fcntl.LOCK_EX | (0 if wait else fcntl.LOCK_NB))
    except BlockingIOError:
        os.close(handle)
        return None
    return handle


@contextmanager
def guard(base):
    """Creating a copy and choosing which ones to remove never overlap."""
    handle = lock(base, wait=True)
    try:
        yield
    finally:
        os.close(handle)


def state(directory):
    if any((directory / name).is_file() for name in ("verified.json", "tests.json")):
        return "finished"
    work = directory / "Source/.local/headless"
    if (directory / "server-only.json").is_file() and not os.path.lexists(work / "web"):
        return "pending"
    return "failed"


def discard(path):
    if path.is_dir() and not path.is_symlink():
        shutil.rmtree(path)


def trim(directory, bare=False):
    """Drop what a new build makes again. Logs, receipts, results and sources always stay.

    A finished copy keeps its products. A server waiting for its Web player also
    keeps the content bake. A failed one keeps the staged project without its
    import cache. `bare` also drops products, for copies past the limit.
    """
    work = directory / "Source/.local/headless"
    if not work.is_dir() or work.resolve() != work:
        return
    kind = state(directory)
    discard(work / "dotnet")
    if bare or kind == "finished":
        discard(work / "content")
    if bare:
        discard(directory / "Source/Builds")
    for job in JOBS:
        project = work / job / "Project"
        discard(work / job / "server-debug")
        if bare or kind != "failed":
            discard(project)
            continue
        for name in ("Library", "Temp"):
            discard(project / name)
        for debug in project.glob("Builds/*/*_BackUpThisFolder_*"):
            discard(debug)


def users():
    """Every path another process has open, mapped, as its directory or in its arguments."""
    ancestors, pid = set(), os.getpid()
    while pid:
        ancestors.add(pid)
        pid = int(Path(f"/proc/{pid}/stat").read_text().rsplit(")", 1)[1].split()[1])
    found = []
    for entry in Path("/proc").iterdir():
        if not entry.name.isdigit() or int(entry.name) == os.getpid():
            continue
        paths = []
        for link in ("cwd", "root", "exe", "fd"):
            try:
                links = (entry / "fd").iterdir() if link == "fd" else [entry / link]
                for item in links:
                    try:
                        paths.append(os.readlink(item))
                    except FileNotFoundError:
                        pass
            except OSError:
                pass  # Another user's process, or it ended.
        # The wrappers around this run may name a copy in their arguments.
        for name in ("maps", *(() if int(entry.name) in ancestors else ("cmdline",))):
            try:
                paths.append((entry / name).read_bytes().decode(errors="replace"))
            except OSError:
                pass
        found.append((int(entry.name), "\n".join(paths)))
    return found


def user_of(directory, found):
    return next((pid for pid, text in found if str(directory) in text), None)


def git(root, *args, data=None):
    env = dict(HOME=os.environ.get("HOME", "/"), PATH=os.environ["PATH"], GIT_CONFIG_GLOBAL=os.devnull,
               GIT_CONFIG_NOSYSTEM="1", GIT_NO_LAZY_FETCH="1", GIT_TERMINAL_PROMPT="0")
    return subprocess.run(["git", "--no-optional-locks", "-C", root, *args], env=env, input=data,
                          stdin=subprocess.DEVNULL if data is None else None,
                          stdout=subprocess.PIPE, stderr=subprocess.DEVNULL, timeout=60)


def commits(repository):
    """Every commit the copy's HEAD, branches, tags, stash and their histories name."""
    found = set()
    paths = [repository / "HEAD", repository / "packed-refs"]
    for folder in ("refs", "logs"):
        paths += (p for p in (repository / folder).rglob("*") if p.is_file())
    for path in paths:
        if path.is_file():
            for line in path.read_text(errors="replace").splitlines():
                found.update(re.findall(r"\b[0-9a-f]{40}\b", line.split("\t")[0]))
    return found - {"0" * 40}


def unpublished(root, wanted):
    """Judge by this checkout's record of its GitHub remotes. No network, no Git inside the copy."""
    remotes = [line.split("\t") for line in git(root, "remote", "-v").stdout.decode().splitlines()]
    names = {name for name, url in remotes if re.match(r"(?:https://|ssh://git@|git@)github\.com[/:]", url)}
    if not names or not wanted:
        return True
    result = git(root, "rev-list", "--max-count=1", *sorted(wanted), "--not",
                 *(f"--remotes={name}" for name in sorted(names)))
    return result.returncode != 0 or bool(result.stdout)


def work_in(root, directory):
    """The reason a copy holds something a new build would not make again, or None."""
    extra = {p.name for p in directory.iterdir()} - MARKERS - {"Source"}
    if any(not name.endswith(".tmp") for name in extra):
        return "it holds other files"
    source = directory / "Source"
    if not os.path.lexists(source):
        return None
    head = source / ".git/HEAD"
    if source.is_symlink() or not head.is_file() or not re.fullmatch("[0-9a-f]{40}\n", head.read_text()):
        return "its commit is unknown"
    revision = head.read_text().strip()
    if os.path.lexists(source / ".git/worktrees"):
        return "it holds another worktree"
    if unpublished(root, commits(source / ".git")):
        return "it has a commit that is not on GitHub"
    listing = git(root, "ls-tree", "-rz", "--full-tree", revision)
    if listing.returncode:
        return "its commit is unknown"
    tracked, folders = {}, {source}
    for item in listing.stdout.decode().rstrip("\0").split("\0"):
        entry, name = item.split("\t", 1)
        tracked[source / name] = entry.split()
        folders.update((source / name).parents)
    other, pending = [], [source]
    while pending:
        for path in pending.pop().iterdir():
            if path in tracked:
                mode, _, oid = tracked[path]
                if path.is_symlink() or not path.is_file():
                    return "it has modified files"
                body = path.read_bytes()
                digest = hashlib.sha1(b"blob %d\0" % len(body) + body, usedforsecurity=False).hexdigest()
                if digest != oid or bool(path.stat().st_mode & 0o111) != (mode == "100755"):
                    return "it has modified files"
            elif path.is_dir() and not path.is_symlink() and path in folders:
                pending.append(path)
            elif path != source / ".git":
                other.append(path)
    # A clone made inside the copy, or a recording saved there, is not a build product.
    private = source / ".local"
    if private.is_symlink() or (private.is_dir() and
                                {p.name for p in private.iterdir()} - {"headless", "dotnet", "ingredients"}):
        return "it holds other files"
    names = {p.relative_to(source).as_posix() + ("/" if p.is_dir() and not p.is_symlink() else "") for p in other}
    if names:
        ignored = git(root, "check-ignore", "--no-index", "--stdin", "-z", data="\0".join(names).encode())
        if names - set(ignored.stdout.decode().split("\0")):
            return "it holds other files"
    for path in other:
        if any(".git" in folders + files for _, folders, files in os.walk(path)):
            return "it holds another repository"
    return None


def sweep(root, base):
    """Bound the copies of one checkout. The newest of each kind stay, trimmed."""
    if not base.is_dir() or base.resolve() != base:
        return
    with guard(base):
        copies = [p for p in base.iterdir() if COPY.fullmatch(p.name) and p.is_dir() and not p.is_symlink()]
        copies.sort(key=lambda p: p.stat().st_mtime, reverse=True)
        found, seen = users(), dict.fromkeys(KEEP, 0)
        for directory in copies:
            name = directory.relative_to(root)
            handle = lock(directory)
            if handle is None:
                continue  # Its own run is still going.
            try:
                kind = state(directory)
                seen[kind] += 1
                pid = user_of(directory, found)
                if pid is not None:
                    say(f"Left {name} alone, process {pid} uses it")
                elif seen[kind] <= KEEP[kind] or (
                        kind == "pending" and time.time() - directory.stat().st_mtime < PENDING_AGE):
                    trim(directory)
                elif reason := work_in(root, directory):
                    trim(directory, bare=True)
                    say(f"Kept the source and logs in {name}, {reason}")
                else:
                    shutil.rmtree(directory)
                    say(f"Removed {name}")
            except (OSError, ValueError, subprocess.SubprocessError) as error:
                say(f"Left {name}, {type(error).__name__} while cleaning")
            finally:
                os.close(handle)

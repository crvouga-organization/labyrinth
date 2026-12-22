"""Stage a disposable Unity project in memory when this run can afford it.

Most bytes of a build are import caches and compiler output that nobody reads
again. In memory they never reach the disk. The project is still a fresh,
private copy. Its evidence is written to the run's own directory, and its
products are copied there before they are verified.
"""

import os
from pathlib import Path
import shutil
import stat

import retention

SHM, CGROUPS = Path("/dev/shm"), Path("/sys/fs/cgroup")
GIB = 1 << 30
# The staged project at its largest, and with the Editor and compilers beside it.
# A release also holds the server's debug symbols.
VALIDATION, RELEASE = (8 * GIB, 12 * GIB), (14 * GIB, 20 * GIB)


def cgroup():
    path = next(line[3:] for line in Path("/proc/self/cgroup").read_text().splitlines() if line.startswith("0::"))
    return CGROUPS / path.strip("/")


def headroom(group):
    """Bytes this run can still use under the host's memory and every limit above it."""
    info = dict(line.split(":") for line in Path("/proc/meminfo").read_text().splitlines())
    room = int(info["MemAvailable"].split()[0]) * 1024
    while group != CGROUPS:
        if (group / "memory.max").is_file():
            limits = [(group / name).read_text().strip() for name in ("memory.max", "memory.high")]
            usage = dict(line.split() for line in (group / "memory.stat").read_text().splitlines())
            cached = int(usage["active_file"]) + int(usage["inactive_file"])
            used = int((group / "memory.current").read_text()) - cached
            room = min([room, *(int(limit) - used for limit in limits if limit != "max")])
        group = group.parent
    return room


def base():
    path = SHM / f"labyrinth-{os.getuid()}"
    path.mkdir(mode=0o700, exist_ok=True)
    info = path.lstat()
    if not stat.S_ISDIR(info.st_mode) or info.st_uid != os.getuid() or info.st_mode & 0o077:
        raise OSError("Unexpected owner of the in-memory staging directory")
    return path


def sweep():
    """Drop projects whose run was killed. They hold only generated files."""
    folder = base()
    with retention.guard(folder):
        homes = list(folder.iterdir())
        found = retention.users() if homes else []
        for home in homes:
            handle = retention.lock(home)
            if handle is None:
                continue
            if retention.user_of(home, found) is None:
                shutil.rmtree(home)
            os.close(handle)


class Home:
    """Where one target's project lives, from staging until its products are verified."""

    def __init__(self, stage, release):
        self.stage, self.path, self.handle = stage, stage, None
        size, total = RELEASE if release else VALIDATION
        try:
            sweep()
            if shutil.disk_usage(SHM).free < size or headroom(cgroup()) < total:
                return
            with retention.guard(base()):
                path = base() / f"{stage.parents[3].name}-{stage.name}"
                path.mkdir(mode=0o700)
                self.path, self.handle = path, retention.lock(path)
            # The Editor finds these beside its project.
            for name in ("run", "build-input.json"):
                (path / name).symlink_to(stage / name)
        except (OSError, KeyError, StopIteration, ValueError):
            self.drop()
            self.path = stage

    @property
    def memory(self):
        return self.path != self.stage

    @property
    def project(self):
        return self.path / "Project"

    def settle(self):
        """Move the products to disk, so every later check reads the files that stay."""
        if self.memory:
            shutil.copytree(self.project / "Builds", self.stage / "Project/Builds", symlinks=True)
            self.drop()
            self.path = self.stage

    def close(self, failed):
        if not self.memory:
            return
        if failed and self.project.is_dir():
            def skip(folder, _):
                return {self.project: {"Library", "Temp", "Builds"},
                        self.project / "Assets": {"StreamingAssets"}}.get(Path(folder), set())
            try:
                shutil.copytree(self.project, self.stage / "Project", symlinks=True, ignore=skip, dirs_exist_ok=True)
            except (OSError, shutil.Error):
                retention.say("Could not keep the failed project")
        self.drop()

    def drop(self):
        if self.handle is not None:
            shutil.rmtree(self.path, ignore_errors=True)
            os.close(self.handle)
            self.handle = None

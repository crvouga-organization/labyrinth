"""Private runtime directories, player arguments, readiness and process lifetime."""

from contextlib import contextmanager
import ctypes
import os
from pathlib import Path
import re
import shutil
import subprocess
import time

from .build import local, read_json, require


STARTUP_LIMIT = 180
CLOSE_LIMIT = 30


def check_display(target):
    if target == "mac":
        # A remote shell must never accidentally open a window on the console.
        require("SSH_CONNECTION" not in os.environ and os.stat("/dev/console").st_uid == os.getuid(),
                "Run Play Labyrinth from the active Mac desktop")
        graphics = ctypes.CDLL("/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics")
        count = ctypes.c_uint32()
        require(graphics.CGGetActiveDisplayList(0, None, ctypes.byref(count)) == 0 and count.value > 0,
                "No active Mac display")
        return
    display = os.environ.get("DISPLAY", "")
    require(re.fullmatch(r"(?:unix)?:[0-9]+(?:\.[0-9]+)?", display),
            "Play Labyrinth requires a local X11 or XWayland desktop with an active display")
    for tool, flags, pattern in (("xrandr", ["--listactivemonitors"], r"Monitors:\s*[1-9]"),
                                 ("xdpyinfo", [], r"dimensions:\s*[1-9]\d*x[1-9]\d*")):
        executable = shutil.which(tool)
        if executable:
            check = subprocess.run([executable, *flags], stdin=subprocess.DEVNULL, capture_output=True,
                                   timeout=4, text=True, env={**os.environ, "LC_ALL": "C"})
            require(check.returncode == 0 and re.search(pattern, check.stdout),
                    "No active display on this desktop")
            return
    raise ValueError("Cannot verify an active display without xrandr or xdpyinfo")


@contextmanager
def exclusive(root):
    import fcntl
    work = local(root / ".local/player")
    work.mkdir(mode=0o700, parents=True, exist_ok=True)
    with local(work / "active.lock").open("a") as lock:
        try:
            fcntl.flock(lock, fcntl.LOCK_EX | fcntl.LOCK_NB)
        except BlockingIOError:
            raise ValueError("A player or review already owns this checkout") from None
        # Children inherit the lock so an interrupted launcher cannot leave
        # an overlapping player behind. Close the descriptor to release it.
        yield work, lock.fileno()


def environment(directory, offscreen, silent):
    # Do not inherit installed game settings, update paths, credentials or
    # server endpoints. Unity's preferences and temporary files are private too.
    env = {"PATH": os.defpath}
    for name, leaf in (("HOME", "home"), ("XDG_DATA_HOME", "data"), ("XDG_CACHE_HOME", "cache"),
                       ("XDG_CONFIG_HOME", "config"), ("XDG_STATE_HOME", "state"), ("TMPDIR", "tmp")):
        path = directory / "runtime" / leaf
        path.mkdir(mode=0o700, parents=True)
        env[name] = str(path)
    inherit = ["LANG", "LC_ALL", "LC_CTYPE", "TZ"]
    if not offscreen:
        inherit.extend(("DISPLAY", "XAUTHORITY", "WAYLAND_DISPLAY", "XDG_RUNTIME_DIR"))
        auth = Path.home() / ".Xauthority"
        if auth.is_file():
            env["XAUTHORITY"] = str(auth)
    if not silent:
        inherit.extend(("XDG_RUNTIME_DIR", "PULSE_SERVER", "PULSE_COOKIE"))
    env.update({key: os.environ[key] for key in inherit if key in os.environ})
    return env


def player_args(directory, *, seed=None, profile=None, join=None, offscreen=False, silent=False):
    require(sum(value is not None for value in (seed, profile, join)) == 1,
            "Select a single island, profile or local room")
    args = ["-logFile", str(directory / "player.log"),
            "--data-root", str(directory / "data"), "--review-output", str(directory / "output")]
    if profile is not None:
        require(valid_profile(profile), "Invalid local profile ID")
        args.extend(("--profile", profile))
    elif join is not None:
        room = re.fullmatch(r"ws://127\.0\.0\.1:([1-9][0-9]{0,4})/room", join)
        require(room and int(room[1]) <= 65535, "Expected a private loopback room")
        args.extend(("--join", join))
    else:
        require(valid_seed(seed), "Invalid island seed")
        args.extend(("--seed", seed))
    if offscreen:
        args.extend(("-batchmode", "--offscreen"))
    if silent:
        args.extend(("-noaudio", "--silent"))
    return args


def server_args(directory, seed, *, desktop=False):
    require(seed is None or valid_seed(seed), "Invalid island seed")
    return ["-batchmode", "-nographics", "-noaudio", "-logFile", str(directory / "server.log"),
            *(["--serve"] if desktop else []),
            "--listen", "127.0.0.1:0", *(["--seed", seed] if seed is not None else []),
            "--data-root", str(directory / "data"),
            "--ready-output", str(directory / "output/endpoint"), "--stop-file", str(directory / "output/stop")]


def room_address(path):
    require(local(path).is_file() and path.stat().st_size <= 32, "Invalid server readiness file")
    address = path.read_text(encoding="ascii")
    parsed = re.fullmatch(r"127\.0\.0\.1:([1-9][0-9]{0,4})", address)
    require(parsed and int(parsed[1]) <= 65535, "Server did not bind a private loopback port")
    return f"ws://{address}/room"


def valid_profile(value):
    return isinstance(value, str) and re.fullmatch(r"[A-Za-z0-9][A-Za-z0-9_.-]{0,127}", value)


def valid_seed(value):
    return isinstance(value, str) and re.fullmatch(r"(?:0|[1-9][0-9]{0,19})", value) and int(value) < 2**64


def player_ready(path, *, seed=None, profile=None, seat=0, hosted=False, offscreen=False, silent=False):
    data = read_json(path, limit=8192)
    for key in ("seat", "run", "tick", "frame", "width", "height"):
        require(type(data.get(key)) is int and data[key] >= 0, f"Invalid seated player {key}")
    require(valid_seed(data.get("seed")) and (seed is None or data["seed"] == seed) and
            data["seat"] == seat and data.get("hosted") is hosted and
            data.get("offscreen") is offscreen and data.get("silent") is silent and
            0 < data["width"] <= 16384 and 0 < data["height"] <= 16384,
            "Unexpected seat, seed or display in player-ready.json")
    if hosted:
        require(data.get("profile") == "", "Unexpected local profile on a room seat")
    else:
        require(valid_profile(data.get("profile")) and (profile is None or data["profile"] == profile),
                "The player did not restore the selected profile")
    return data


class Child:
    def __init__(self, executable, args, directory, lock, *, offscreen=True, silent=True):
        self.directory = directory
        self.output = directory / "output"
        env = environment(directory, offscreen, silent)
        with (directory / "process.log").open("xb") as log:
            self.started = time.monotonic()
            self.process = subprocess.Popen([executable, *args], cwd=directory, env=env, pass_fds=(lock,),
                                            start_new_session=True, stdin=subprocess.DEVNULL, stdout=log,
                                            stderr=subprocess.STDOUT)

    def await_file(self, name):
        path = self.output / name
        while not path.exists():
            require(self.process.poll() is None, f"Process exited before {name}. See {self.directory}")
            require(time.monotonic() - self.started < STARTUP_LIMIT,
                    f"Timed out waiting for {name}. See {self.directory}")
            time.sleep(0.05)
        self.ready_ms = (time.monotonic() - self.started) * 1000
        return path

    def check_running(self):
        require(self.process.poll() is None, f"Process exited early. See {self.directory}")

    def stop(self):
        if self.process.poll() is None:
            try:
                (self.output / "stop").touch(exist_ok=False)
                self.process.wait(timeout=CLOSE_LIMIT)
            except (OSError, subprocess.TimeoutExpired):
                self.process.terminate()
                try:
                    self.process.wait(timeout=5)
                except subprocess.TimeoutExpired:
                    self.process.kill()
                    self.process.wait()
                raise ValueError(f"Process did not close cleanly. See {self.directory}") from None

    def check_exit(self):
        require(self.process.poll() == 0, f"Process failed. See {self.directory}")

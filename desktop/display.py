"""A private software X11 display for launcher and recovery checks."""
from contextlib import contextmanager
import os
import subprocess


@contextmanager
def software(width, height):
    env = dict(os.environ, LIBGL_ALWAYS_SOFTWARE="1", LP_NUM_THREADS="2")
    env.pop("WAYLAND_DISPLAY", None)
    env.pop("DISPLAY", None)
    with subprocess.Popen(["Xvfb", "-displayfd", "1", "-screen", "0", f"{width}x{height}x24",
                           "-nolisten", "tcp", "-noreset"], env=env, stdout=subprocess.PIPE) as x:
        try:
            number = x.stdout.readline().decode().strip()
            if not number.isdecimal():
                raise RuntimeError("Private Xvfb failed to start")
            env["DISPLAY"] = ":" + number
            yield env
        finally:
            x.terminate()

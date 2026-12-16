"""Play Labyrinth from the selected worktree, watching for compatible builds."""

import os
from pathlib import Path
import sys


def main(args):
    root = Path(__file__).resolve().parents[1]
    os.chdir(root)
    # Keep the same session owner and signal path as an interactive ./lab play.
    os.execv(sys.executable, [sys.executable, str(root / "lab"), "play", *(args or ["--watch"])])


if __name__ == "__main__":
    main(sys.argv[1:])

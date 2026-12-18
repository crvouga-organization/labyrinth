"""Play or review a verified Labyrinth package in the selected checkout."""

import argparse
from decimal import Decimal
import os
from pathlib import Path
import re
import signal
import subprocess
import sys

from .build import native_host
from .launch import check_display, exclusive, valid_profile, valid_seed
from .play import play
from .review import review


ROOT = Path(__file__).resolve().parents[2]


def seed(text):
    if not re.fullmatch("[0-9]{1,20}", text) or not valid_seed(str(int(text))):
        raise argparse.ArgumentTypeError("Use a decimal seed from 0 to 18446744073709551615")
    return str(int(text))


def seconds(text):
    if not re.fullmatch(r"[0-9]{1,4}(?:\.[0-9]{1,6})?", text) or Decimal(text) > 3600:
        raise argparse.ArgumentTypeError("Use 0 to 3600 seconds")
    return int(Decimal(text) * 1_000_000)


def clip(text):
    fields = text.split(":")
    if len(fields) == 2:
        start, duration = map(seconds, fields)
        if duration >= 1_000_000 and start + duration <= 3_600_000_000:
            return start, duration
    raise argparse.ArgumentTypeError("Use START:DURATION in seconds, at least one second within the first hour")


def parse(argv):
    parser = argparse.ArgumentParser(prog="./lab", description=__doc__, allow_abbrev=False)
    commands = parser.add_subparsers(required=True, dest="command")
    game = commands.add_parser("play", help="start or continue a local expedition", allow_abbrev=False)
    path = game.add_mutually_exclusive_group()
    path.add_argument("--seed", type=seed, help="island seed, default 7")
    path.add_argument("--profile", help="continue a local profile by its ID")
    game.add_argument("--recover", action="store_true", help="open the previous clean copy of this expedition")
    game.add_argument("--watch", action="store_true", help="resume after a verified compatible package arrives")
    study = commands.add_parser("review", help="record an isolated native voyage", allow_abbrev=False)
    study.add_argument("--seed", type=seed, default="7")
    study.add_argument("--crew", type=int, choices=range(1, 5), default=1)
    study.add_argument("--actions", type=Path, help="ordered CSV of ordinary commands, one row per tick and seat")
    study.add_argument("--clip", type=clip, default=(0, 0), metavar="START:DURATION",
                       help="record a bounded interval in elapsed seconds")
    study.add_argument("--timings-only", action="store_true", help="omit picture and stereo recording")
    study.add_argument("--warmup", type=seconds, dest="warmup_us", metavar="SECONDS",
                       help="discard initial intervals from timing statistics (default 5, clips 0)")
    for command in (game, study):
        command.add_argument("--offscreen", action="store_true",
                             help="render silently in batch mode. Play closes after the first seated frame")
        command.add_argument("--silent", action="store_true", help="disable player audio")
    args = parser.parse_args(argv)
    args.silent = args.silent or args.offscreen
    if args.command == "play":
        if args.profile is not None and not valid_profile(args.profile):
            parser.error("Use a local profile ID")
        if args.seed is None and args.profile is None:
            args.seed = "7"
        if args.offscreen and args.watch:
            parser.error("--watch requires interactive play")
    else:
        if args.offscreen and not args.actions and not args.clip[1]:
            parser.error("Offscreen review requires --actions or a bounded --clip")
        if args.warmup_us is None:
            args.warmup_us = 0 if args.clip[1] else 5_000_000
        if args.warmup_us >= (args.clip[1] or 3_600_000_000):
            parser.error("Warm-up must leave time for measured frames")
    return args


def main(argv):
    options = parse(argv)
    os.umask(0o077)

    def close(*_):
        signal.signal(signal.SIGTERM, signal.SIG_IGN)
        raise KeyboardInterrupt

    signal.signal(signal.SIGTERM, close)
    try:
        target = native_host()
        if not options.offscreen:
            check_display(target)
        with exclusive(ROOT) as (work, lock):
            run = play if options.command == "play" else review
            run(ROOT, work, lock, target, options)
    except KeyboardInterrupt:
        return 130
    except (KeyError, OSError, ValueError, TypeError, RuntimeError, subprocess.SubprocessError) as error:
        print(f"Labyrinth stopped. {error}", file=sys.stderr)
        return 1
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))

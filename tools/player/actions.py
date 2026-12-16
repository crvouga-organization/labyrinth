"""Bounded public inputs for one to four independent seats."""

from __future__ import annotations

import hashlib
import io
import math
from pathlib import Path
import re
import struct

from .build import require


VERBS = ("None", "Use", "Drop", "Call", "ResetWeight", "Sleep", "New")
COLUMNS = "tick,seat,x,z,yaw,pitch,verb,slot,loud"
COMMAND = struct.Struct("<4fBBB")
HOUR = 3600 * 30


def header(seed, crew):
    return f"Labyrinth,1,{seed},{crew}\n{COLUMNS}\n"


def valid_command(x, z, yaw, pitch, verb, slot, loud):
    return (math.hypot(x, z) <= 1.001001 and abs(yaw) <= 10000 and abs(pitch) <= 1.550001
            and 0 <= verb < len(VERBS) and 0 <= slot <= 3 and 0 <= loud <= 255)


def rows(raw, seed, crew):
    if raw is None:
        return
    data = io.TextIOWrapper(io.BytesIO(raw), encoding="ascii", newline=None)
    require(data.readline() + data.readline() == header(seed, crew),
            "Input recording has a different format, seed or crew")
    previous = -1
    for line in data:
        fields = line.rstrip("\n").split(",")
        require(len(line) <= 256 and len(fields) == 9 and fields[6] in VERBS and
                all(re.fullmatch(r"[0-9]+", fields[i]) for i in (0, 1, 7, 8)) and
                all(re.fullmatch(r"[+.0-9eE-]+", value) for value in fields[2:6]),
                "Malformed input command")
        tick, seat = map(int, fields[:2])
        require(tick < HOUR and seat < crew and tick * crew + seat > previous,
                "Input commands must be unique, ordered by tick and seat, and within one hour")
        previous = tick * crew + seat
        values = (*map(float, fields[2:6]), VERBS.index(fields[6]), int(fields[7]), int(fields[8]))
        require(valid_command(*values), "Command outside player input limits")
        yield tick, seat, COMMAND.pack(*values)
    require(previous >= 0, "Empty input recording")


def read_actions(path: Path | None, seed, crew):
    if path is None:
        return None
    require(path.is_file() and path.stat().st_size <= 64 * 1024 * 1024, "Missing or oversized input recording")
    raw = path.read_bytes()
    for _ in rows(raw, seed, crew):
        pass
    return raw


def request(options, seat, raw, session, digest):
    return {"version": 1, "session": session, "packageSha256": digest,
            "seed": options.seed, "crew": options.crew, "seat": seat,
            "actionsSha256": hashlib.sha256(raw).hexdigest() if raw is not None else "",
            "startUs": options.clip[0], "lengthUs": options.clip[1],
            "movie": seat == 0 and not options.timings_only,
            "stereo": seat == 0 and not options.timings_only and not options.silent}

"""Check a closed player's raw observations before publishing a local study."""

import bisect
from collections import namedtuple
import csv
from itertools import zip_longest
import json
import math
from pathlib import Path
import struct

from .actions import COMMAND, VERBS, header, rows, valid_command
from .build import local, read_json, require
from .package import file_digest


# Keep these layouts together with VoyageTrace. Unit suffixes are part of the
# exported CSV, including the clock domain of Unity's delayed timing samples.
FRAME = struct.Struct("<iqIQiiffB?i6fiiQ3d3q?")
Frame = namedtuple("Frame", """
    frame elapsedUs run tick clockTick boatPhase gateM shortcutM grip won eyeSeat
    eyeXM eyeYM eyeZM yawRad pitchRad rollRad scaledWidth scaledHeight
    frameStartTimestamp mainMs renderMs gpuMs residentBytes gcAllocatedBytes gcCollectNs picture
""")
INPUT = struct.Struct("<IQQ4fBBB")
CONTACT = struct.Struct("<iQQBi4f")


def records(path, layout, count):
    require(type(count) is int and 0 <= count <= 5_000_000 and
            local(path).is_file() and path.stat().st_size == count * layout.size,
            f"Missing or truncated {path.name}")
    with path.open("rb") as stream:
        for _ in range(count):
            yield layout.unpack(stream.read(layout.size))


def distribution(values):
    if not values:
        return None
    ordered = sorted(values)
    n = len(ordered)
    return {"count": n, "max": ordered[-1],
            **{f"p{p}": ordered[math.ceil(p * n / 100) - 1] for p in (50, 95, 99)}}


def pace(stamps, warmup_us):
    start = bisect.bisect_left(stamps, warmup_us)
    stamps = stamps[start:]
    require(len(stamps) >= 2, "No measured frame interval after warm-up")
    deltas = [b - a for a, b in zip(stamps, stamps[1:])]
    worst = None
    for i, t in enumerate(stamps):
        if t + 5_000_000 > stamps[-1]:
            break
        # Count callback completions in (t, t+5s], including a window fully
        # consumed by one long stall. A partial tail is not a five-second sample.
        count = bisect.bisect_right(stamps, t + 5_000_000, lo=i) - i - 1
        if worst is None or count < worst["frames"]:
            worst = {"fromUs": t, "frames": count, "fps": count / 5}
    # A steady 60 Hz clock alternates 16666 and 16667 at microsecond precision.
    # Use the stated 16.67 ms budget so quantisation alone never counts a miss.
    return {"fromUs": stamps[0], "toUs": stamps[-1], "budgetMs": 16.67,
            "renderedSeatIntervalMs": distribution([us / 1000 for us in deltas]),
            "intervalsOverBudget": sum(us > 16670 for us in deltas),
            "intervalsAtLeast50Ms": sum(us >= 50000 for us in deltas),
            "worstFiveSeconds": worst}


def validate_observation(output, request, expected_hash, build, ready):
    observed = read_json(output / "observation.json", 65536)
    require(read_json(output / "review.json") == request and
            expected_hash == file_digest(output / "review.json") == observed.get("requestSha256"),
            "Review observation belongs to a different launch")
    require(request["packageSha256"] == build.digest and
            observed.get("buildGuid") == build.unity_build_id and
            observed.get("unity") == build.editor and
            json.dumps(json.loads(observed["identity"]), sort_keys=True) == json.dumps(build.identity, sort_keys=True),
            "Running player and verified package differ")
    for key, value in (("seat", request["seat"]), ("crew", request["crew"]),
                       ("width", ready["width"]), ("height", ready["height"]),
                       ("batchMode", ready["offscreen"])):
        require(type(observed.get(key)) is type(value) and observed[key] == value,
                f"Unexpected review {key}")
    for key in ("unity", "os", "cpu", "gpu", "api", "preset"):
        require(isinstance(observed.get(key), str) and observed[key].strip(), f"Missing runtime {key}")
    require(observed["api"] != "Null" and (build.target != "mac" or observed["api"] == "Metal"),
            "Expected a rendering graphics device")
    require(type(observed.get("pictures")) is int and
            ((observed["pictures"] >= 2) if request["movie"] else (observed["pictures"] == 0)),
            "Unexpected number of captured frames")
    return observed


def trace_frames(output, observation, ready, request, warmup_us):
    stamps, pictures = [], []
    counters = {key: [] for key in ("mainMs", "renderMs", "gpuMs", "gcAllocatedBytes", "gcCollectMs")}
    previous = None
    last_timer = 0
    peak = 0
    milestones = {}
    start = request["startUs"]
    end = start + request["lengthUs"]
    with (output / "frames.csv").open("x", newline="") as stream:
        csv_out = csv.writer(stream)
        csv_out.writerow(Frame._fields)
        for data in records(output / "frames.bin", FRAME, observation["frames"]):
            frame = Frame(*data)
            t = frame.elapsedUs
            require(all(math.isfinite(v) for v in data if isinstance(v, float)) and
                    0 <= frame.grip <= 4 and frame.won == (frame.grip == 4) and
                    0 <= frame.eyeSeat < 4 and 0 <= frame.boatPhase < 540 and
                    frame.run == ready["run"] and frame.tick >= ready["tick"] and
                    0 < frame.scaledWidth <= 16384 and 0 < frame.scaledHeight <= 16384,
                    "Invalid voyage frame or changed expedition")
            if previous is None:
                require(frame.frame >= ready["frame"] and t == 0, "Trace did not start at the seated player")
                require(frame.boatPhase == 0 and not frame.won, "Expected a fresh voyage aboard the ship")
            else:
                require(frame.frame > previous.frame and t > previous.elapsedUs and frame.tick >= previous.tick,
                        "Frame, clock or authority tick moved backwards")
            previous = frame
            csv_out.writerow(data)
            if t >= start:
                stamps.append(t)
            if frame.picture:
                require(request["movie"] and t >= start, "Unexpected image outside requested clip")
                pictures.append((frame.frame, t))
            if frame.frameStartTimestamp:
                require(frame.frameStartTimestamp > last_timer, "Repeated Unity timing sample")
                last_timer = frame.frameStartTimestamp
            require(min(frame.mainMs, frame.renderMs, frame.gpuMs) >= 0 and
                    (frame.frameStartTimestamp or not (frame.mainMs or frame.renderMs or frame.gpuMs)),
                    "Unidentified frame timing sample")
            if t >= start + warmup_us:
                for key in ("mainMs", "renderMs", "gpuMs"):
                    value = getattr(frame, key)
                    if value > 0:
                        counters[key].append(value)
                if frame.gcAllocatedBytes >= 0:
                    counters["gcAllocatedBytes"].append(frame.gcAllocatedBytes)
                if frame.gcCollectNs >= 0:
                    counters["gcCollectMs"].append(frame.gcCollectNs / 1_000_000)
                peak = max(peak, frame.residentBytes)
            # These are observations of a real crossing, never triggers for play.
            if frame.boatPhase == 270:
                milestones.setdefault("ashoreUs", t)
            if "ashoreUs" in milestones and frame.gateM > 0:
                milestones.setdefault("gateMovedUs", t)
            if "gateMovedUs" in milestones and frame.grip == 1 and frame.shortcutM > 0:
                milestones.setdefault("carriedWithShortcutOpenUs", t)
            if "carriedWithShortcutOpenUs" in milestones and frame.boatPhase == 0:
                milestones.setdefault("homeUs", t)
            if frame.won and "homeUs" in milestones:
                milestones.setdefault("securedUs", t)
    require(previous is not None and previous.tick > ready["tick"] and len(pictures) == observation["pictures"],
            "No live authority progression or incomplete picture trace")
    if request["lengthUs"]:
        require(previous.elapsedUs >= end, "Review stopped before the requested clip ended")
    else:
        require(previous.won and "securedUs" in milestones and
                previous.elapsedUs - milestones["securedUs"] >= 6_000_000,
                "Incomplete voyage or fewer than six seconds after securing the Tideglass")
    summary = {"milestones": milestones, "peakResidentBytes": peak or None,
               **pace(stamps, start + warmup_us),
               **{key: distribution(values) for key, values in counters.items()}}
    return summary, pictures


def trace_inputs(output, request, observation, ready, raw):
    seat = request["seat"]
    scheduled = ((tick, command) for tick, owner, command in rows(raw, request["seed"], request["crew"])
                 if owner == seat)
    expected = next(scheduled, None)
    previous_sequence, previous_tick = 0, ready["tick"]
    require(observation["inputs"] > 0, "Missing player commands")
    with (output / "inputs.csv").open("x", newline="") as stream:
        csv_out = csv.writer(stream)
        csv_out.writerow("ordinal,run,observedTick,sequence,x,z,yaw,pitch,verb,slot,loud".split(","))
        for ordinal, data in enumerate(records(output / "inputs.bin", INPUT, observation["inputs"])):
            run, tick, sequence, *values = data
            require(run == ready["run"] and tick >= previous_tick and sequence > previous_sequence and
                    valid_command(*values), "Missing or invalid player input sequence")
            if expected and expected[0] == ordinal:
                require(COMMAND.pack(*values) == expected[1], "Submitted command differs from the input recording")
                expected = next(scheduled, None)
            elif raw is not None or seat != 0 or ready.get("offscreen"):
                require(values[0] == values[1] == values[4] == values[6] == 0, "Unexpected active review input")
            csv_out.writerow([ordinal, run, tick, sequence, *values[:4], VERBS[values[4]], *values[5:]])
            previous_sequence, previous_tick = sequence, tick
    require(request["lengthUs"] or expected is None, "Voyage ended before all recorded commands were submitted")


def trace_contacts(output, observation):
    with (output / "contacts.csv").open("x", newline="") as stream:
        csv_out = csv.writer(stream)
        csv_out.writerow("frame,tick,sequence,kind,source,xM,yM,zM,loudness".split(","))
        for data in records(output / "contacts.bin", CONTACT, observation["contacts"]):
            require(all(math.isfinite(v) for v in data[5:]) and 0 <= data[-1] <= 1, "Invalid contact sample")
            csv_out.writerow(data)


def write_recording(directory: Path, seed, crew):
    # Save all commands actually submitted, including gaps and manual input.
    # This can be used as --actions without copying account or room data.
    streams = [records(directory / f"seat-{seat}/output/inputs.bin", INPUT, count)
               for seat, count in enumerate(crew)]
    with (directory / "actions.csv").open("x", encoding="ascii", newline="") as recording:
        recording.write(header(seed, len(crew)))
        writer = csv.writer(recording, lineterminator="\n")
        for ordinal, commands in enumerate(zip_longest(*streams)):
            for seat, data in enumerate(commands):
                if data:
                    _, _, _, x, z, yaw, pitch, verb, slot, loud = data
                    writer.writerow((ordinal, seat, x, z, yaw, pitch, VERBS[verb], slot, loud))

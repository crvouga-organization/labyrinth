"""Mux local camera readbacks and the actual listener recording after play."""

import json
import math
import os
import shutil
import subprocess

from .build import local, require
from .package import file_digest


def tools():
    paths = shutil.which("ffmpeg"), shutil.which("ffprobe")
    require(all(paths), "Movie review requires local FFmpeg and ffprobe. Use --timings-only for a trace.")
    return paths


def check_stereo(output, observation, first, last, enabled):
    path = local(output / "stereo.f32le")
    rate = observation["sampleRate"]
    count = observation["sampleFrames"]
    offset = observation["audioStartUs"]
    if not enabled:
        require(rate == count == offset == 0 and not path.exists(), "Unexpected listener recording")
        return []
    require(type(rate) is int and 8000 <= rate <= 192000 and type(count) is int and count > 0
            and path.is_file() and path.stat().st_size == count * 8,
            "Missing or truncated live stereo mix")
    require(type(offset) is int and 0 <= offset - first <= 200_000 and
            abs(offset + count * 1_000_000 / rate - last) <= 200_000,
            "Stereo and camera clocks diverged by more than 200 ms")
    signal = False
    with path.open("rb") as stream:
        for block in iter(lambda: stream.read(1024 * 1024), b""):
            samples = memoryview(block).cast("f")
            require(all(map(math.isfinite, samples)), "Non-finite audio sample")
            signal = signal or any(samples)
    require(signal, "Live listener captured only zeroes")
    return ["-itsoffset", f"{(offset - first) / 1e6:.6f}", "-f", "f32le", "-ar", str(rate),
            "-ac", "2", "-protocol_whitelist", "file", "-i", path.name]


def movie(output, pictures, request, observation, encoders):
    """Use frame timestamps, never an assumed game or display rate."""
    first, last = pictures[0][1], pictures[-1][1]
    sound = check_stereo(output, observation, first, last, request["stereo"])
    ffmpeg, ffprobe = encoders
    frames = local(output / "frames")
    require({p.name for p in frames.iterdir()} == {f"{i}.jpg" for i, _ in pictures},
            "Picture files do not match the recorded camera frames")
    # Only decimal frame IDs from the binary trace enter this file. The concat
    # demuxer needs -safe 0 to accept per-file time bases. Forbid network I/O.
    with (output / "movie.ffconcat").open("x", encoding="ascii") as sequence:
        sequence.write("ffconcat version 1.0\n")
        for index, (frame, when) in enumerate(pictures):
            path = local(frames / f"{frame}.jpg")
            require(path.is_file() and path.stat().st_size > 0, "Missing camera readback")
            sequence.write(f"file frames/{frame}.jpg\noption framerate 1000\n")
            if index + 1 < len(pictures):
                sequence.write(f"duration {(pictures[index + 1][1] - when) / 1e6:.6f}\n")

    common = {"cwd": output, "env": {"PATH": os.defpath, "HOME": str(output)},
              "stdin": subprocess.DEVNULL, "check": True, "timeout": 3600}
    destination = "voyage.mp4"
    with (output / "encode.log").open("xb") as log:
        subprocess.run([ffmpeg, "-nostdin", "-n", "-v", "error", "-xerror", "-f", "concat",
                        "-safe", "0", "-protocol_whitelist", "file", "-i", "movie.ffconcat",
                        *sound, "-map", "0:v:0", "-c:v", "libx264", "-crf", "16",
                        "-pix_fmt", "yuv420p", "-fps_mode", "vfr",
                        *(["-map", "1:a:0", "-c:a", "aac", "-b:a", "192k"] if sound else []),
                        destination], stderr=log, **common)
        result = subprocess.run([ffprobe, "-v", "error", "-count_packets", "-protocol_whitelist", "file",
                                 "-show_entries", "stream=codec_type,width,height,duration,nb_read_packets,channels",
                                 "-of", "json", destination], stdout=subprocess.PIPE, stderr=log, **common)
    streams = json.loads(result.stdout)["streams"]
    require(len(streams) == (2 if sound else 1), "Movie stream count mismatch")
    video = streams[0]
    duration = (last - first) / 1e6
    require(video["codec_type"] == "video" and video["width"] == observation["width"] and
            video["height"] == observation["height"] and int(video["nb_read_packets"]) == len(pictures)
            and abs(float(video["duration"]) - duration) < 0.1, "Movie lost frames or changed the clip duration")
    if sound:
        audio = streams[1]
        require(audio["codec_type"] == "audio" and audio["channels"] == 2 and
                abs(float(audio["duration"]) - duration) < 0.25, "Missing or truncated stereo stream")
    return {"path": destination, "sha256": file_digest(output / destination),
            "frames": len(pictures), "firstUs": first, "lastUs": last, "stereo": bool(sound)}

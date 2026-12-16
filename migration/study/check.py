"""Check a real dock export without playing audio or writing a capture."""
import argparse
import json
from math import floor, pi
from pathlib import Path

import moderngl
import numpy as np

import landing
import render


def check_contacts(folder, poses, drive):
    _, record = landing.check_mix(folder, len(poses))
    mix = json.loads(record.read_bytes())
    contacts = mix["events"]
    if any(hit["sample"] * render.RATE != hit["tick"] * mix["rate"] for hit in contacts):
        raise ValueError("Contact timestamp is not the sensor's emission tick")
    steps = [e for e in contacts if e.get("source") == "Crew" and e["cue"] == "Foot"]
    attributed = all("source" in e for e in contacts)
    if attributed and len(steps) != mix["feet"]:
        raise ValueError("Passenger contact count mismatch")
    if any(poses[e["tick"]]["boat_z"] != poses[e["tick"] - 1]["boat_z"] for e in steps):
        raise ValueError("Unexpected step during the hands-off boat ride")
    # Calculate blade crossings directly from the signed phase, independently
    # of the mixer's acoustic travel delay and the mesh's joint transforms.
    rate = drive["radians_per_second"]
    sign = -1 if rate < 0 else 1
    pitch = 2 * pi / drive["paddles"]

    def blade(tick):
        angle = drive["initial_radians"] + rate * tick / render.RATE
        return floor((sign * angle + drive["entry_radians"]) / pitch)

    moving = abs(rate) * drive["radius_m"] >= 0.01 and drive["entry_radians"] > 0
    expected = [t for t in range(1, len(poses)) if moving and blade(t - 1) != blade(t)]
    measured = [e["tick"] for e in contacts if e["cue"] == "Wheel"]
    if measured != expected:
        raise ValueError(f"Paddle entries {measured} disagree with wheel rotation {expected}")
    drift = "no steps from boat drift" if attributed else "older mix lacks per-emitter IDs"
    print(f"{len(contacts)} timestamped contacts, {len(measured)} paddle entries, {drift}")


def check_bodies(ctx, folder, poses):
    capture = render.Capture(ctx, folder / "harbor.mesh", (1280, 720), 1)
    residents = capture.residents
    if residents is None:
        raise ValueError("Expected a recorded village")
    life = json.loads((folder / "landing.life.json").read_bytes())
    if life["route_sha256"] != landing.sha(folder / "landing.json") or life["ticks"] != len(poses):
        raise ValueError("Village and camera replay differ")
    for start in range(0, len(poses), 60):
        frames = residents.frames[start:start + 60]
        if not np.isfinite(frames).all() or (np.linalg.det(frames[:, :, :3, :3]) <= 0).any():
            raise ValueError("Missing, collapsed or reflected joint")

    # The observer, water and light stay fixed. Remove only the human skins,
    # then restore the same tick. Read the physical depths before compositing.
    def snapshot():
        rgb = capture.render(poses[551])
        if ctx.error != "GL_NO_ERROR":
            raise RuntimeError("OpenGL failure while replaying the dock")
        depths = [np.frombuffer(fbo.depth_attachment.read(), "<f4")
                  for fbo in (capture.scene, capture.sea, *capture.shadow)]
        return rgb, depths

    original, before = snapshot()
    capture.residents = None
    _, empty = snapshot()
    capture.residents = residents
    replay, after = snapshot()
    if original != replay or any(not np.array_equal(a, b) for a, b in zip(before, after)):
        raise ValueError("Restoring the same tick changed the image or shadows")
    changed = [np.count_nonzero(a != b) for a, b in zip(before, empty)]
    if changed[1]:
        raise ValueError("Removing residents changed the water surface")
    print(f"Tick 551 changed depth pixels for scene, water and both shadows {changed}. Exact replay.")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("folder", type=Path)
    source = parser.parse_args().folder.resolve()
    route = render.camera_path(source / "landing.json")
    if len(route) < 552 or any(p["tick"] != t for t, p in enumerate(route)):
        parser.error("Expected a complete consecutive crossing")
    check_contacts(source, route, render.wheel_drive(source / "harbor.mesh"))
    context = moderngl.create_standalone_context(require=330, backend="egl")
    try:
        check_bodies(context, source, route)
    finally:
        context.release()

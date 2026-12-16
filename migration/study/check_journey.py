"""Read a first-leg export, test one physical change offscreen and write no images."""
import argparse
import json
from pathlib import Path

import moderngl
import numpy as np

import journey
import render


def verify(poses, fittings, contacts):
    # With the lid and bar heights changing, the surveyed hinges and sills stay put.
    world = fittings.matrices
    for index, field in enumerate(("gate", "shortcut", "sluice"), 1):
        height = np.array([p[field] for p in poses])
        sill = world[:, index, 1, 3] - height
        if np.ptp(sill) > 0.0001 or np.ptp(height) < 0.001:
            raise ValueError(f"Unresolved travel at {field}")
    if np.ptp(world[:, 9, :3, 3], axis=0).max() > 0.0001:
        raise ValueError("The lid left its hinge")
    if not np.array_equal(fittings.visible[:, 10], [p["visible"] for p in poses]):
        raise ValueError("Cargo disagrees with the room snapshot")
    won = [p["tick"] for p in poses if p["won"]]
    banks = [e["tick"] for e in contacts["events"] if e["cue"] == "Bank" and e["accepted"]]
    if not won or banks != won[:1] or len(won) != len(poses) + 1 - won[0]:
        raise ValueError("Expected one cradle strike on the first secured tick")
    if any((e["tick"] - 1) * contacts["rate"] != e["sample"] * render.RATE for e in contacts["events"]):
        raise ValueError("An emission slipped relative to its observation")
    print(f"{len(poses)} verified poses and {len(contacts['events'])} emissions. Single bank at {won[0]}.")


def shutter(capture, poses):
    lift = np.array([p["gate"] for p in poses])
    index = int(np.argmin(np.abs(lift - lift.max() * 0.5)))
    pose = poses[index]

    def depths():
        capture.shadow_key[:] = [None] * len(capture.shadow)
        capture.render(pose)
        if capture.ctx.error != "GL_NO_ERROR":
            raise RuntimeError("OpenGL failure while observing the shutter")
        return [np.frombuffer(fbo.depth_attachment.read(), "<f4")
                for fbo in (capture.scene, capture.sea, *capture.shadow)]

    before = depths()
    # Substitute only the measured closed height, keeping the viewer and scene
    # at the original time. This diagnostic never changes the input files.
    heights = capture.fittings.matrices[:, 1, 1, 3]
    height = heights[index]
    try:
        heights[index] = heights[lift.argmin()]
        closed = depths()
    finally:
        heights[index] = height
    after = depths()
    if any(not np.array_equal(a, b) for a, b in zip(before, after)):
        raise ValueError("Restoring the gate did not restore the original depths")
    changed = [int(np.count_nonzero(a != b)) for a, b in zip(before, closed)]
    if not changed[0] or changed[1] or not any(changed[2:]):
        raise ValueError(f"Unexpected scene, water or shadow response {changed}")
    print(f"Gate test at tick {pose['tick']} changed depth pixels in scene, water and shadows {changed}. "
          "Exact restoration.")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("inputs", type=Path)
    folder = parser.parse_args().inputs
    _, observations = journey.load(folder)
    ctx = moderngl.create_standalone_context(require=330, backend="egl")
    study = render.Capture(ctx, folder / "district.mesh", journey.SIZE, 1)
    study.fittings = journey.Fittings(study, folder, len(observations))
    verify(observations, study.fittings, json.loads((folder / "contacts.json").read_bytes()))
    shutter(study, observations)
    ctx.release()

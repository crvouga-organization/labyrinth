"""Load the portable Tailor bind panels and one set of BodyMotion joints per tick."""
from dataclasses import dataclass
import hashlib
import json
import struct

import moderngl
import numpy as np


MAX_JOINTS = 32


@dataclass
class Body:
    joints: slice
    depth: moderngl.VertexArray
    surface: moderngl.VertexArray


def digest(path):
    with path.open("rb") as stream:
        return hashlib.file_digest(stream, "sha256").hexdigest()


class Residents:
    def __init__(self, ctx, mesh, depth, surface):
        source = mesh.with_suffix(".cast")
        if source.stat().st_size > 1 << 30:
            raise ValueError("Motion export exceeds the 1 GiB review budget")
        record = json.loads((mesh.parent / "landing.life.json").read_bytes())
        self.census = record
        if (record["schema"] != 1 or record["mesh_sha256"] != digest(mesh) or
                record["cast_sha256"] != digest(source) or record["hz"] != 30):
            raise ValueError("Motion export does not match the island")
        self.bodies = []
        self.depth = depth
        cursor = 0
        with source.open("rb") as stream:
            magic, ticks, count = struct.unpack("<8sII", stream.read(16))
            if (magic != b"LABCAST1" or ticks != record["ticks"] or not 1 <= ticks <= 10000 or
                    count != len(record["people"]) or count > 64):
                raise ValueError("Bad resident count or clock")
            for _ in range(count):
                bones, nv, ni = struct.unpack("<III", stream.read(12))
                if not (1 <= bones <= MAX_JOINTS and 1 <= nv <= 100000 and 3 <= ni <= 600000 and ni % 3 == 0):
                    raise ValueError("Bad skin or triangle count")
                vertices = np.fromfile(stream, "<f4", count=nv * 11).reshape(nv, 11)
                indices = np.fromfile(stream, "<u4", count=ni)
                ids = vertices[:, 10]
                if (len(indices) != ni or indices.max() >= nv or not np.isfinite(vertices).all() or
                        not np.array_equal(ids, np.floor(ids)) or ids.min() < 0 or ids.max() >= bones):
                    raise ValueError("Invalid resident panel or joint assignment")
                vbo, ibo = ctx.buffer(vertices), ctx.buffer(indices)
                attrs = (vbo, "3f 3f 3f 1f 1f", "point", "normal", "tint", "material", "joint")
                silhouette = (vbo, "3f 28x 1f", "point", "joint")
                self.bodies.append(Body(slice(cursor, cursor + bones),
                                        ctx.vertex_array(depth, [silhouette], ibo),
                                        ctx.vertex_array(surface, [attrs], ibo)))
                cursor += bones
            offset = stream.tell()
        if source.stat().st_size != offset + ticks * cursor * 64:
            raise ValueError("Truncated or trailing motion data")
        shape = (ticks, cursor, 4, 4)
        self.frames = np.memmap(source, "<f4", "r", offset=offset, shape=shape) if cursor else np.empty(shape, "f4")
        self.palette = np.zeros((MAX_JOINTS, 4, 4), dtype="f4")
        self.tick = None
        print(f"{count} residents, {cursor} joints, {ticks} observations", flush=True)

    def select(self, tick):
        if int(tick) != tick or not 0 <= tick < len(self.frames):
            raise ValueError("No recorded motion for this tick")
        self.tick = int(tick)
        if not np.isfinite(self.frames[self.tick]).all():
            raise ValueError("Nonfinite body transform")

    def draw(self, program, planes):
        program["animated"].value = True
        radius = 2.5 * np.linalg.norm(planes[:, :3], axis=1)
        for actor in self.bodies:
            bones = self.frames[self.tick, actor.joints]
            # C# writes System.Numerics row vectors. GLSL reads the same bytes
            # as columns, including the translation in the final vec4.
            pelvis = bones[0, 3, :]
            if (planes @ pelvis < -radius).any():
                continue
            self.palette[:len(bones)] = bones
            program["joints"].write(self.palette)
            (actor.depth if program is self.depth else actor.surface).render()
        program["animated"].value = False

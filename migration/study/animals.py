"""Stream C# animal deformations with fixed colour, material and index buffers."""
import struct

import numpy as np

from residents import digest


class Animal:
    def __init__(self, stream, ctx, depth, surface):
        nv, ni = struct.unpack("<II", stream.read(8))
        if not 1 <= nv <= 100000 or not 3 <= ni <= 600000 or ni % 3:
            raise ValueError("Invalid animal mesh dimensions")
        dye = np.fromfile(stream, "u1", count=nv * 4).astype("f4").reshape(nv, 4)
        dye[:, :3] /= 255.0
        indices = np.fromfile(stream, "<u4", count=ni)
        if len(indices) != ni or indices.max() >= nv:
            raise ValueError("Invalid animal skin indices")
        ibo = ctx.buffer(indices)
        colour = ctx.buffer(dye)
        self.points = np.empty((nv, 6), dtype="f4")
        self.geometry = ctx.buffer(reserve=self.points.nbytes, dynamic=True)
        self.depth = ctx.vertex_array(depth, [(self.geometry, "3f 12x", "point")], ibo)
        attrs = [(self.geometry, "3f 3f", "point", "normal"), (colour, "3f 1f", "tint", "material")]
        self.surface = ctx.vertex_array(surface, attrs, ibo)
        self.size = 12 + nv * 12

    def load(self, frame, offset):
        origin = np.frombuffer(frame, "<f4", count=3, offset=offset)
        packed = np.frombuffer(frame, "<i2", count=self.points.size, offset=offset + 12)
        self.points[:] = packed.reshape(self.points.shape)
        self.points[:, :3] *= 1 / 4096
        self.points[:, :3] += origin
        self.points[:, 3:] *= 1 / 32767
        if not np.isfinite(origin).all():
            raise ValueError("Missing animal root")
        self.geometry.write(self.points)


class Animals:
    def __init__(self, ctx, mesh, depth, surface, census):
        source = mesh.with_suffix(".wild")
        if census["wild_sha256"] != digest(source):
            raise ValueError("Animal timeline does not match the recorded village")
        with source.open("rb") as stream:
            magic, ticks, count = struct.unpack("<8sII", stream.read(16))
            if (magic != b"LABWILD1" or ticks != census["ticks"] or count > 64 or
                    count != census["animals"]["sheep"] + census["animals"]["birds"]):
                raise ValueError("Invalid animal timeline")
            self.animals = [Animal(stream, ctx, depth, surface) for _ in range(count)]
            start = stream.tell()
        stride = sum(animal.size for animal in self.animals)
        if source.stat().st_size != start + ticks * stride:
            raise ValueError("Truncated or trailing animal frames")
        shape = (ticks, stride)
        self.frames = np.memmap(source, "u1", "r", offset=start, shape=shape) if stride else np.empty(shape, "u1")
        self.depth = depth
        print(f"{count} animals, {ticks} observed poses each", flush=True)

    def select(self, tick):
        if int(tick) != tick or not 0 <= tick < len(self.frames):
            raise ValueError("No recorded animal motion for this tick")
        frame = self.frames[int(tick)]
        offset = 0
        for animal in self.animals:
            animal.load(frame, offset)
            offset += animal.size

    def draw(self, program):
        program["placement"].write(np.eye(4, dtype="f4"))
        for animal in self.animals:
            (animal.depth if program is self.depth else animal.surface).render()

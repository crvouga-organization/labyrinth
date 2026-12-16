#!/usr/bin/env python3
"""Offscreen mesh study. The C# export owns every triangle, camera and boat pose."""
import argparse
from dataclasses import dataclass
import hashlib
import json
from math import cos, isfinite, sin, tan
from pathlib import Path
import struct
import subprocess
import tempfile
import time

import moderngl as gl
import numpy as np
from PIL import Image

from animals import Animals
from residents import MAX_JOINTS, Residents


ROOT = Path(__file__).resolve().parent
FOV, NEAR, FAR = 1.17, 0.035, 2400.0
WATER = -6.18
RATE = 30
SHADOW_SIZE = 2560
RADII = (34.0, 196.0)
LIGHT_DEPTH = 1400.0
VERSION = "#version 330 core\n"
RIG = f"uniform mat4 joints[{MAX_JOINTS}];\n" + """
uniform mat4 transform, placement;
uniform bool animated;
in float joint;
in vec3 point;
mat4 model() { return animated ? joints[int(joint)] : placement; }
"""
DEPTH_VERTEX = RIG + """
void main() { gl_Position = transform * (model() * vec4(point, 1)); }
"""
SURFACE_VERTEX = RIG + """
in vec3 normal, tint;
in float material;
out vec3 world, local, facing, grainNormal, pigment;
flat out int kind;
void main() {
    mat4 body = model();
    world = (body * vec4(point, 1)).xyz;
    local = point;
    pigment = tint;
    facing = (animated ? transpose(inverse(mat3(body))) : mat3(body)) * normal;
    grainNormal = normal;
    kind = int(material + 0.5);
    gl_Position = transform * vec4(world, 1);
}
"""
WATER_VERTEX = """
uniform mat4 transform;
in vec3 point, normal, tint;
out vec3 hue, tilted;
out float stage;
void main() {
    hue = tint;
    tilted = normal;
    stage = point.y;
    gl_Position = transform * vec4(point, 1);
}
"""
WATER_FRAGMENT = """
uniform float waterLevel;
in vec3 hue, tilted;
in float stage;
layout(location=0) out vec4 pigment;
layout(location=1) out vec2 slope;
void main() {
    pigment = vec4(hue, smoothstep(0.008, 0.18, stage - waterLevel));
    slope = normalize(tilted).xz;
}
"""
SCREEN_VERTEX = """
out vec2 uv;
void main() {
    uv = vec2((gl_VertexID << 1) & 2, gl_VertexID & 2);
    gl_Position = vec4(uv * 2.0 - 1.0, 0.0, 1.0);
}
"""


def unit(v):
    return v / np.linalg.norm(v)


SUN = unit(np.array([-0.52, 0.395, 0.77]))
LIGHT_X = unit(np.cross([0, 1, 0], SUN))
LIGHT = np.array([LIGHT_X, np.cross(SUN, LIGHT_X), -SUN])


def camera(pose, aspect):
    yaw, pitch = pose["yaw"], pose["pitch"]
    eye = np.array([pose[k] for k in ("x", "y", "z")], dtype=float)
    right = np.array([cos(yaw), 0, -sin(yaw)])
    forward = np.array([sin(yaw) * cos(pitch), sin(pitch), cos(yaw) * cos(pitch)])
    # +Z points into the scene. Pass both the view and its ray basis to GLSL.
    basis = np.array([right, np.cross(forward, right), forward])
    view = np.eye(4)
    view[:3, :3] = basis
    view[:3, 3] = -basis @ eye
    h = tan(FOV / 2)
    projection = np.zeros((4, 4))
    projection[0, 0] = 1 / (aspect * h)
    projection[1, 1] = 1 / h
    projection[2, 2] = (FAR + NEAR) / (FAR - NEAR)
    projection[2, 3] = -2 * FAR * NEAR / (FAR - NEAR)
    projection[3, 2] = 1
    return eye, projection @ view, basis.T @ np.diag([aspect * h, h, 1.0])


def light_camera(eye, radius):
    # Cache the map over small camera motions. Anchor its texels in world space.
    snap = np.array([radius / 8, radius / 8, LIGHT_DEPTH / 8])
    center = np.rint((LIGHT @ eye) / snap) * snap
    projection = np.eye(4)
    projection[:3, :3] = LIGHT
    projection[:3, 3] = -center
    return np.diag([1 / radius, 1 / radius, 1 / LIGHT_DEPTH, 1]) @ projection


def uniforms(program, **values):
    for name, value in values.items():
        if name not in program:
            continue
        if isinstance(value, np.ndarray):
            if value.ndim == 2:
                program[name].write(value.T.astype("f4").tobytes())
            else:
                program[name].value = tuple(value)
        else:
            program[name].value = value


@dataclass
class Chunk:
    group: int
    depth: gl.VertexArray
    surface: gl.VertexArray
    center: np.ndarray
    extent: np.ndarray


def wheel_drive(mesh):
    path = mesh.with_suffix(".wheel.json")
    if not path.exists():  # LABMESH1 predates the wheel sidecar.
        return None
    if path.stat().st_size > 4096:
        raise ValueError("Unexpected wheel sidecar size")
    drive = json.loads(path.read_bytes())
    if not isinstance(drive, dict) or drive.get("schema") != 1:
        raise ValueError("Unknown wheel sidecar")
    with mesh.open("rb") as stream:
        if drive.get("mesh_sha256") != hashlib.file_digest(stream, "sha256").hexdigest():
            raise ValueError("Wheel sidecar belongs to another mesh")
    for key, size in (("pivot_m", 3), ("axis", 3), ("radius_m", 1), ("immersion_m", 1), ("radians_per_second", 1)):
        values = drive.get(key) if size > 1 else [drive.get(key)]
        if (not isinstance(values, list) or len(values) != size or
                not all(type(v) in (int, float) and isfinite(v) for v in values)):
            raise ValueError(f"Bad wheel measurement {key}")
    initial = drive.get("initial_radians", 0)
    if (type(initial) not in (int, float) or not isfinite(initial) or
            abs(np.linalg.norm(drive["axis"]) - 1) > 1e-5 or drive["radius_m"] <= 0 or
            not 0 <= drive["immersion_m"] <= drive["radius_m"]):
        raise ValueError("Bad wheel axis or immersion")
    return drive


def placements(boat, drive, seconds):
    fixed, launch, wheel = np.eye(4), np.eye(4), np.eye(4)
    launch[:3, 3] = boat
    if drive is not None:
        pivot = np.array(drive["pivot_m"])
        axis = unit(np.array(drive["axis"]))
        x, y, z = axis
        angle = drive.get("initial_radians", 0) + drive["radians_per_second"] * seconds
        cross = np.array([[0, -z, y], [z, 0, -x], [-y, x, 0]])
        rotation = np.eye(3) + sin(angle) * cross + (1 - cos(angle)) * (cross @ cross)
        wheel[:3, :3] = rotation
        wheel[:3, 3] = pivot - rotation @ pivot
    return fixed, launch, fixed, wheel


def exact(stream, size):
    data = stream.read(size)
    if len(data) != size:
        raise ValueError("Truncated LABMESH1 export")
    return data


def water_normals(vertices, indices):
    # The first export uses +Y normals even on sloping streams. Average only
    # triangles sharing a vertex, leaving the exact elevations and edges intact.
    if not np.all(vertices[:, 4] == 1.0):
        return vertices
    points = vertices[:, :3]
    normals = np.zeros_like(points)
    for start in range(0, len(indices), 300_000):
        faces = indices[start:start + 300_000].reshape(-1, 3)
        a, b, c = (points[faces[:, i]] for i in range(3))
        area = np.cross(b - a, c - a)
        area *= np.sign(area[:, 1:2])
        for i in range(3):
            np.add.at(normals, faces[:, i], area)
    lengths = np.linalg.norm(normals, axis=1)
    result = vertices.copy()
    np.divide(normals, lengths[:, None], out=result[:, 3:6], where=lengths[:, None] > 1e-8)
    return result


def load_mesh(ctx, path, depth_program, surface_program, water_program):
    chunks = []
    triangles = 0
    if path.stat().st_size > 512 << 20:
        raise ValueError("Study mesh exceeds the 512 MiB input budget")
    with path.open("rb") as stream:
        magic, count = struct.unpack("<8sI", exact(stream, 12))
        if magic != b"LABMESH1" or not 1 <= count <= 16384:
            raise ValueError("Expected a nonempty LABMESH1 export")
        for _ in range(count):
            group, nv, ni = struct.unpack("<BII", exact(stream, 9))
            if group > 3 or not 1 <= nv <= 4_000_000 or not 3 <= ni <= 24_000_000 or ni % 3:
                raise ValueError("Invalid chunk kind or triangle count")
            vertices = np.frombuffer(exact(stream, nv * 40), "<f4").reshape(nv, 10)
            indices = np.frombuffer(exact(stream, ni * 4), "<u4")
            if not np.isfinite(vertices).all() or indices.max() >= nv:
                raise ValueError("Nonfinite vertex or out-of-range index")
            if group == 2:
                vertices = water_normals(vertices, indices)
            lo, hi = vertices[:, :3].min(axis=0), vertices[:, :3].max(axis=0)
            vbo, ibo = ctx.buffer(vertices), ctx.buffer(indices)
            depth = ctx.vertex_array(depth_program, [(vbo, "3f 28x", "point")], ibo)
            if group == 2:
                attrs = (vbo, "3f 3f 3f 4x", "point", "normal", "tint")
                surface = ctx.vertex_array(water_program, [attrs], ibo)
            else:
                attrs = (vbo, "3f 3f 3f 1f", "point", "normal", "tint", "material")
                surface = ctx.vertex_array(surface_program, [attrs], ibo)
            chunks.append(Chunk(group, depth, surface, (lo + hi) * 0.5, (hi - lo) * 0.5))
            triangles += ni // 3
            del vertices, indices
        if stream.read(1):
            raise ValueError("Trailing data after the exported mesh")
    print(f"{len(chunks)} chunks, {triangles:,} triangles", flush=True)
    return chunks


class Capture:
    def __init__(self, ctx, mesh, resolution, scale):
        self.ctx = ctx
        self.resolution = resolution
        self.size = tuple(n * scale for n in resolution)
        common = (ROOT / "lighting.glsl").read_text()
        self.depth = ctx.program(vertex_shader=VERSION + DEPTH_VERTEX, fragment_shader=VERSION + "void main(){}")
        self.surface = ctx.program(vertex_shader=VERSION + SURFACE_VERTEX,
                                   fragment_shader=VERSION + common + (ROOT / "surface.glsl").read_text())
        self.resolve = ctx.program(vertex_shader=VERSION + SCREEN_VERTEX, fragment_shader=(
            VERSION + "#define SCREEN_PASS\n" + common + (ROOT / "resolve.glsl").read_text()))
        self.finish = ctx.program(vertex_shader=VERSION + SCREEN_VERTEX,
                                  fragment_shader=VERSION + (ROOT / "finish.glsl").read_text())
        self.compose = ctx.vertex_array(self.resolve, [])
        self.grade = ctx.vertex_array(self.finish, [])
        self.water = ctx.program(vertex_shader=VERSION + WATER_VERTEX, fragment_shader=VERSION + WATER_FRAGMENT)
        self.chunks = load_mesh(ctx, mesh, self.depth, self.surface, self.water)
        self.wheel = wheel_drive(mesh)
        self.fittings = None
        self.residents = (Residents(ctx, mesh, self.depth, self.surface)
                          if mesh.with_suffix(".cast").is_file() else None)
        self.animals = None
        if self.residents is not None and self.residents.census.get("wild_sha256"):
            self.animals = Animals(ctx, mesh, self.depth, self.surface, self.residents.census)

        def texture(size, components=4, dtype="f2"):
            result = ctx.texture(size, components, dtype=dtype)
            result.repeat_x = result.repeat_y = False
            return result

        def depth(size, compare=False):
            result = ctx.depth_texture(size)
            result.compare_func = "<=" if compare else ""
            result.filter = (gl.LINEAR, gl.LINEAR) if compare else (gl.NEAREST, gl.NEAREST)
            result.repeat_x = result.repeat_y = False
            return result

        self.shadow = [ctx.framebuffer(depth_attachment=depth((SHADOW_SIZE, SHADOW_SIZE), True)) for _ in RADII]
        self.shadow_key = [None] * len(RADII)
        self.scene = ctx.framebuffer([texture(self.size), texture(self.size, 4, "f1")], depth(self.size))
        self.scene.color_attachments[1].filter = (gl.NEAREST, gl.NEAREST)
        self.sea = ctx.framebuffer([texture(self.size, 4, "f1"), texture(self.size, 2)], depth(self.size))
        for attachment in self.sea.color_attachments:
            attachment.filter = (gl.NEAREST, gl.NEAREST)
        half = tuple(n // 2 for n in self.size)
        self.mirror = ctx.framebuffer([texture(half)], ctx.depth_renderbuffer(half))
        self.hdr = ctx.framebuffer([texture(self.size)])
        self.final = ctx.framebuffer([texture(resolution, 4, "f1")])

        # One repeatable, mip-filtered noise field for moving weather and surface grain.
        data = np.random.default_rng(71235).integers(0, 256, (512, 512, 4), dtype=np.uint8)
        self.noise = ctx.texture((512, 512), 4, data)
        self.noise.build_mipmaps()
        for program in (self.surface, self.resolve):
            uniforms(program, sun=SUN, noiseMap=0, nearShadow=1, farShadow=2, waterLevel=WATER,
                     texelMetres=tuple(2 * r / SHADOW_SIZE for r in RADII))
        uniforms(self.water, waterLevel=WATER)
        uniforms(self.resolve, scene=3, normalMap=4, surfaceDepth=5, waterDepth=6, reflection=7,
                 waterPigment=8, waterSlope=9, nearFar=(NEAR, FAR), focalPixels=self.size[1] / (2 * tan(FOV / 2)))
        uniforms(self.finish, hdr=0, pixel=(1 / resolution[0], 1 / resolution[1]), lod=float(scale - 1))
        self.mirror_plane = np.diag([1.0, -1.0, 1.0, 1.0])
        self.mirror_plane[1, 3] = 2 * WATER

    def draw(self, program, matrix, models, water=False):
        uniforms(program, transform=matrix)
        # Cull whole exported chunks. Never infer new surfaces from the camera.
        planes = np.vstack((matrix[3] + matrix[:3], matrix[3] - matrix[:3]))
        normals, constants = planes[:, :3], planes[:, 3]
        absolute = np.abs(normals)
        prior = -1
        for chunk in self.chunks:
            if (chunk.group == 2) != water:
                continue
            model = models[chunk.group]
            if model is None:
                continue
            basis = model[:3, :3]
            center = basis @ chunk.center + model[:3, 3]
            extent = np.abs(basis) @ chunk.extent
            if (normals @ center + constants + absolute @ extent < -0.01).any():
                continue
            if prior != chunk.group:
                uniforms(program, placement=model)
                prior = chunk.group
            (chunk.depth if program is self.depth else chunk.surface).render()
        if not water and self.residents is not None:
            self.residents.draw(program, planes)
        if not water and self.animals is not None:
            self.animals.draw(program)

    def render(self, pose):
        eye, vp, rays = camera(pose, self.size[0] / self.size[1])
        boat = (pose["boat_x"], 0.0, pose["boat_z"])
        seconds = pose["tick"] / RATE
        models = placements(boat, self.wheel, seconds)
        if self.fittings is not None:
            models += self.fittings.placements(pose["tick"])
        if self.residents is not None:
            self.residents.select(pose["tick"])
        if self.animals is not None:
            self.animals.select(pose["tick"])
        matrices = [light_camera(eye, r) for r in RADII]
        self.ctx.enable_only(gl.DEPTH_TEST)  # two-sided, including mirrored geometry
        for i, (target, matrix) in enumerate(zip(self.shadow, matrices)):
            key = (matrix.tobytes(), boat, models[3].tobytes(), self.residents and self.residents.tick,
                   self.animals and pose["tick"], self.fittings and pose["tick"])
            if self.shadow_key[i] != key:
                target.use()
                target.clear(depth=1.0)
                self.draw(self.depth, matrix, models)
                self.shadow_key[i] = key
        self.noise.use(0)
        for i, shadow in enumerate(self.shadow):
            shadow.depth_attachment.use(i + 1)
        for program in (self.surface, self.resolve):
            uniforms(program, eye=eye, seconds=seconds, nearLight=matrices[0], farLight=matrices[1])
        self.sea.use()
        self.sea.clear(depth=1.0)
        self.draw(self.water, vp, models, water=True)
        self.mirror.use()
        self.mirror.clear()
        uniforms(self.surface, mirrored=True, eye=(self.mirror_plane @ np.append(eye, 1))[:3])
        self.draw(self.surface, vp @ self.mirror_plane, models)
        self.scene.use()
        self.scene.clear()
        uniforms(self.surface, mirrored=False, eye=eye)
        self.draw(self.surface, vp, models)
        self.ctx.disable(gl.DEPTH_TEST)
        self.hdr.use()
        for i, texture in enumerate([*self.scene.color_attachments, self.scene.depth_attachment,
                                     self.sea.depth_attachment, self.mirror.color_attachments[0],
                                     *self.sea.color_attachments], 3):
            texture.use(i)
        uniforms(self.resolve, rays=rays)
        self.compose.render(vertices=3)
        colour = self.hdr.color_attachments[0]
        colour.build_mipmaps(max_level=6)
        self.final.use()
        colour.use(0)
        self.grade.render(vertices=3)
        return self.final.read(components=3, alignment=1)


def camera_path(path):
    if path.stat().st_size > 64 << 20:
        raise ValueError("Camera file exceeds the 64 MiB study budget")
    poses = json.loads(path.read_bytes())
    if not isinstance(poses, list):
        raise ValueError("Expected an array of camera samples")
    keys = ("tick", "x", "y", "z", "yaw", "pitch", "boat_x", "boat_z")
    for p in poses:
        if not isinstance(p, dict) or not all(isinstance(p.get(k), (int, float)) and isfinite(p[k]) for k in keys):
            raise ValueError("Every sample needs a finite camera, tick and boat pose")
    return poses


def save(capture, poses, output):
    width, height = capture.resolution
    suffix = output.suffix.lower()
    began = time.perf_counter()
    output.parent.mkdir(parents=True, exist_ok=True)
    with tempfile.TemporaryDirectory(dir=output.parent) as temp:
        target = Path(temp) / ("study" + suffix)
        if suffix == ".png":
            image = Image.frombytes("RGB", capture.resolution, capture.render(poses[0]), "raw", "RGB", 0, -1)
            image.save(target)
        else:
            filters = ("vflip,scale=out_color_matrix=bt709:out_range=tv,"
                       "setparams=range=limited:color_primaries=bt709:color_trc=iec61966-2-1:colorspace=bt709")
            command = ["ffmpeg", "-nostdin", "-hide_banner", "-loglevel", "error", "-f", "rawvideo",
                       "-pix_fmt", "rgb24", "-video_size", f"{width}x{height}", "-framerate", str(RATE), "-i", "-",
                       "-vf", filters, "-an", "-c:v", "libx264", "-pix_fmt", "yuv420p", "-threads", "2",
                       "-crf", "15", "-preset", "veryfast", "-movflags", "+faststart", str(target)]
            with subprocess.Popen(command, stdin=subprocess.PIPE) as ffmpeg:
                for pose in poses:
                    ffmpeg.stdin.write(capture.render(pose))
                ffmpeg.stdin.close()
                if ffmpeg.wait():
                    raise RuntimeError("FFmpeg could not encode the offline study")
        target.replace(output)
    elapsed = time.perf_counter() - began
    print(f"{len(poses)} frame(s), ticks {poses[0]['tick']} to {poses[-1]['tick']}, "
          f"{elapsed:.2f}s offline capture, {output}", flush=True)
    return elapsed


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("mesh", type=Path)
    parser.add_argument("cameras", type=Path)
    parser.add_argument("out", type=Path)
    parser.add_argument("--width", type=int, default=1280)
    parser.add_argument("--frame", type=int)
    parser.add_argument("--start", type=int, default=0)
    parser.add_argument("--count", type=int)
    parser.add_argument("--scale", type=int, choices=(1, 2), help="internal linear resolution multiplier")
    args = parser.parse_args()
    suffix = args.out.suffix.lower()
    if suffix not in (".png", ".mp4"):
        parser.error("Choose .png or .mp4 for the output")
    video = suffix == ".mp4"
    if not 320 <= args.width <= 2560 or args.width % 32:
        parser.error("Use a 16:9 width from 320 to 2560 divisible by 32")
    poses = camera_path(args.cameras)
    start = args.frame if args.frame is not None else args.start
    count = (len(poses) - start if args.count is None else args.count) if video else 1
    if start < 0 or count < 1 or start + count > len(poses):
        parser.error("Requested frames fall outside the exported camera path")
    poses = poses[start:start + count]
    if args.out.resolve() in (args.mesh.resolve(), args.cameras.resolve()):
        parser.error("Output would replace the supplied scene")
    width, height = args.width, args.width * 9 // 16
    ctx = gl.create_standalone_context(require=330, backend="egl")
    print(f"Offline EGL study on {ctx.info['GL_RENDERER']} at {width}x{height}", flush=True)
    capture = Capture(ctx, args.mesh, (width, height), args.scale or (1 if video else 2))
    save(capture, poses, args.out)
    ctx.release()


if __name__ == "__main__":
    main()

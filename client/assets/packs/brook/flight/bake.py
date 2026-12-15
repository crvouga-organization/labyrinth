"""Original dyed flax. Blender is Z up. The export converts to glTF metres, Y up."""
import math
from pathlib import Path
import tempfile
import bpy
import cairosvg

root = Path(__file__).resolve().parent
bpy.ops.wm.read_factory_settings(use_empty=True)
cols, rows = 32, 22
vertices, quads, st = [], [], []
for j in range(rows + 1):
    t = j / rows
    for i in range(cols + 1):
        u = i / cols
        x = (u - .5) * .94
        fold = .041 * math.sin(19 * u + 1.7 * t) + .012 * math.sin(31 * u + 2 * t)
        y = fold * (.1 + t) + .129 * math.sin(t * 2.1) + .048 * x * t
        drop = 1.41 - .085 * abs(x) + .018 * math.cos(38 * u)
        vertices.append((x, y, -t * drop))
        st.append((u, 1 - t))
        if i and j:
            n = len(vertices) - 1
            quads.append((n - cols - 2, n - 1, n, n - cols - 1))

mesh = bpy.data.meshes.new("Fly")
mesh.from_pydata(vertices, [], quads)
mesh.update()
uvs = mesh.uv_layers.new(name="UVMap")
for loop in mesh.loops:
    uvs.data[loop.index].uv = st[loop.vertex_index]
for polygon in mesh.polygons:
    polygon.use_smooth = True
obj = bpy.data.objects.new("Flight", mesh)
bpy.context.collection.objects.link(obj)
mat = bpy.data.materials.new("Flax")
mat.use_nodes = True
nodes = mat.node_tree.nodes
surface = nodes.get("Principled BSDF")
surface.inputs["Roughness"].default_value = .94
paint = nodes.new("ShaderNodeTexImage")
with tempfile.TemporaryDirectory() as work:
    image = str(Path(work) / "cloth.png")
    cairosvg.svg2png(url=str(root / "cloth.svg"), write_to=image)
    paint.image = bpy.data.images.load(image)
    paint.image.pack()
    mat.node_tree.links.new(paint.outputs["Color"], surface.inputs["Base Color"])
    mesh.materials.append(mat)
    bpy.ops.export_scene.gltf(filepath=str(root / "model.glb"), export_format="GLB",
                              export_animations=False, export_yup=True,
                              export_image_format="AUTO", export_cameras=False, export_lights=False)

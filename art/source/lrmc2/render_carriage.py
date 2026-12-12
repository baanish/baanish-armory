"""Render the game mesh with the composed paint. Run in Blender with -- <export_dir> [samples]."""
import json
import math
import sys
from pathlib import Path

import bpy
from mathutils import Matrix, Quaternion, Vector

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "lance"))
from cycles_gpu import enable_cycles_gpu

args = sys.argv[sys.argv.index("--")+1:]
folder = Path(args[0])
model = json.loads((folder / "interloper.json").read_text())
bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene
scene.render.engine = "CYCLES"
enable_cycles_gpu(scene)
scene.cycles.samples = int(args[1]) if len(args) > 1 else 48
scene.cycles.use_denoising = True
scene.render.resolution_x, scene.render.resolution_y = 1920, 1080
scene.render.resolution_percentage = 100
scene.world = bpy.data.worlds.new("Sky")
scene.world.use_nodes = True
scene.world.node_tree.nodes["Background"].inputs["Color"].default_value = (.42, .50, .60, 1)
for power, angles in ((2.4, (25,-15,150)), (1.4, (115,30,-30))):
    bpy.ops.object.light_add(type="SUN", rotation=tuple(map(math.radians, angles)))
    bpy.context.object.data.energy = power
    bpy.context.object.data.angle = math.radians(18)

paint = bpy.data.materials.new("Interloper")
paint.use_nodes = True
nodes, links = paint.node_tree.nodes, paint.node_tree.links
shader = nodes["Principled BSDF"]
for file, socket in (("Interloper.png", "Base Color"), ("InterloperNormal.png", "Normal")):
    tex = nodes.new("ShaderNodeTexImage")
    tex.image = bpy.data.images.load(str(folder / file))
    output = tex.outputs["Color"]
    if socket == "Normal":
        tex.image.colorspace_settings.name = "Non-Color"
        normal = nodes.new("ShaderNodeNormalMap")
        links.new(output, normal.inputs["Color"])
        output = normal.outputs["Normal"]
    links.new(output, shader.inputs[socket])

swap = Matrix(((1,0,0,0), (0,0,1,0), (0,1,0,0), (0,0,0,1)))
objects = {}
for node in model["nodes"]:
    if node["lod"] > 0:
        continue
    name = node["name"]
    mesh = None
    if node["lod"] == 0:
        mesh = bpy.data.meshes.new(name)
        coords = node["vertices"]
        tri = node["indices"]
        mesh.from_pydata(list(zip(coords[::3], coords[2::3], coords[1::3])), [],
                         list(zip(tri[::3], tri[2::3], tri[1::3])))
        uv = mesh.uv_layers.new()
        for loop in mesh.loops:
            i = 2*loop.vertex_index
            uv.data[loop.index].uv = node["uv"][i:i+2]
        normals = node["normals"]
        mesh.shade_smooth()
        mesh.normals_split_custom_set_from_vertices(list(zip(normals[::3], normals[2::3], normals[1::3])))
        mesh.materials.append(paint)
    obj = bpy.data.objects.new(name, mesh)
    scene.collection.objects.link(obj)
    obj.parent = objects.get(node["parent"])
    objects[name] = obj
    forward, up = Vector(node["forward"]), Vector(node["up"])
    matrix = Matrix((up.cross(forward), up, forward)).transposed().to_4x4()
    matrix.translation = Vector(node["position"])
    obj.matrix_basis = swap @ matrix @ swap

bpy.ops.object.camera_add()
camera = scene.camera = bpy.context.object
camera.data.type = "ORTHO"
for name, frame, eye, width in (
    ("right", 72, (8,2.5,.8), 5.7),
    ("left", 72, (-8,2.5,.8), 5.7),
    ("flight", 72, (-6,8,4), 6.5),
    ("open", 138, (7,4,-1.6), 5.9),
    ("belly", 72, (5,8,-6), 6.4),
    ("rear", 72, (3,-6,1.6), 5.6),
):
    for node in model["nodes"]:
        if node["lod"] > 0:
            continue
        obj = objects[node["name"]]
        obj.hide_render = node["interior"] and not model["openFrames"][0] <= frame <= model["openFrames"][1]
        if node["motion"]:
            key = node["motion"][10*frame:10*frame+10]
            rotation = Quaternion((key[6], *key[3:6]))
            obj.matrix_basis = swap @ Matrix.LocRotScale(Vector(key[:3]), rotation, Vector(key[7:])) @ swap
    camera.location = eye
    camera.rotation_euler = (Vector((0,2.5,0))-camera.location).to_track_quat("-Z", "Y").to_euler()
    camera.data.ortho_scale = width
    scene.render.filepath = str(folder / "views" / f"{name}.png")
    bpy.ops.render.render(write_still=True)

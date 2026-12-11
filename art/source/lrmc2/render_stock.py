"""Render the LRMC-2 Interloper beside the stock ALM-C450 and AAM-29 Scythe.

Run: blender --background --factory-startup <lrmc2.blend> --python art/source/lrmc2/render_stock.py -- <output_dir> <exported Assets dir> [samples] [scale percent]
"""
import math
import os
import sys

import bpy
from mathutils import Vector

sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "lance"))
from cycles_gpu import enable_cycles_gpu  # noqa: E402
from stock_assets import StockAssets  # noqa: E402

args = sys.argv[sys.argv.index("--") + 1:]
OUT, ASSETS = args[:2]
STOCK = (("ALM-C450", "CruiseMissile1_PLACEHOLDER.prefab", 2.7), ("AAM-29 Scythe", "AAM2_PLACEHOLDER.prefab", 3.55))

scene = bpy.context.scene
enable_cycles_gpu(scene)
if len(args) > 2:
    scene.cycles.samples = int(args[2])
if len(args) > 3:
    scene.render.resolution_percentage = int(args[3])
scene.view_settings.view_transform = "AgX"
scene.world.node_tree.nodes["Background"].inputs["Color"].default_value = (0.42, 0.5, 0.6, 1)
scene.world.node_tree.nodes["Background"].inputs["Strength"].default_value = 0.9
for obj in list(scene.objects):
    if obj.type == "CAMERA" or obj.name.startswith("Scythe"):
        bpy.data.objects.remove(obj)
stock = StockAssets(ASSETS)


def label(text, x, y):
    curve = bpy.data.curves.new(text, "FONT")
    curve.body = text
    curve.size = 0.17
    curve.align_x = "RIGHT"
    curve.align_y = "CENTER"
    obj = bpy.data.objects.new(text, curve)
    obj.location = (x, y, 0)
    obj.rotation_euler = (0, 0, math.pi / 2)
    white = bpy.data.materials.new(text)
    white.use_nodes = True
    white.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = (0.9, 0.9, 0.9, 1)
    curve.materials.append(white)
    scene.collection.objects.link(obj)
    labels.append(obj)


labels = []
lengths = {"LRMC-2 Interloper": 6.0}
for name, prefab, x in STOCK:
    collection = bpy.data.collections.new(name)
    scene.collection.children.link(collection)
    stock.prefab(os.path.join(ASSETS, "GameObject", prefab), collection)
    bpy.context.view_layer.update()
    corners = [o.matrix_world @ Vector(c) for o in collection.objects for c in o.bound_box]
    tail, nose = min(c.y for c in corners), max(c.y for c in corners)
    for obj in collection.objects:
        if obj.parent is None:
            obj.location += Vector((x, -tail, 0))
    lengths[name] = nose - tail
for name, x in (("LRMC-2 Interloper", 0.0),) + tuple((s[0], s[2]) for s in STOCK):
    label(f"{name}  {lengths[name]:.2f} m", x, -0.25)


def render(name, loc, target, res, ortho=0.0, lens=50, rotation=None):
    cam_data = bpy.data.cameras.new(name)
    cam_data.lens = lens
    if ortho:
        cam_data.type = "ORTHO"
        cam_data.ortho_scale = ortho
    cam = bpy.data.objects.new(name, cam_data)
    cam.location = loc
    cam.rotation_euler = rotation or (Vector(target) - Vector(loc)).to_track_quat("-Z", "Y").to_euler()
    scene.collection.objects.link(cam)
    scene.camera = cam
    scene.render.resolution_x, scene.render.resolution_y = res
    scene.render.filepath = os.path.join(OUT, f"{name}.png")
    bpy.ops.render.render(write_still=True)


render("5-stock-comparison-top", (1.2, 2.2, 20.0), None, (1920, 1080), ortho=10.4, rotation=(0, 0, math.pi / 2))
for obj in labels:
    obj.hide_render = True
render("5-stock-comparison-three-quarter", (8.7, 9.8, 4.6), (1.6, 2.7, 0), (1920, 1080), lens=40)

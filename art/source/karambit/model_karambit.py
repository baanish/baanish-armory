"""Paint and bake the SAAM-18 Karambit in Blender, after the Raytheon Peregrine.

Run: blender --background --factory-startup --python art/source/karambit/model_karambit.py -- <karambit.json dir> <output_dir> <stencil_dir>
Reads the mesh build_karambit.py writes and writes karambit.json, karambit.png, karambit_normal.png and
karambit_ao.png (for KarambitAssetBuild.Author) with one material and a baked layout.

One light grey paint over the body, radome, strakes, fins and nozzle, as the round has always worn, two blue bands
and a small black SAAM-18 stencil on each flank. The mesh is unchanged.
"""
import json
import math
import os
import sys

import bmesh
import bpy

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.join(HERE, ".."))
sys.path.insert(0, os.path.join(HERE, "..", "lance"))
import bake  # noqa: E402

args = sys.argv[sys.argv.index("--") + 1:]
SOURCE, OUT, STENCILS = args[:3]
RADIUS = 0.06
SHOULDER = -0.915 + 1.814801 * (1 - 0.42)   # body to radome, Unity Z
BANDS = (-0.915 + 0.33, -0.915 + 1.00)

bpy.ops.wm.read_factory_settings(use_empty=True)
with open(os.path.join(SOURCE, "karambit.json"), encoding="utf8") as f:
    model = json.load(f)
v = model["vertices"]
bm = bmesh.new()
verts = [bm.verts.new((v[i], v[i + 2], v[i + 1])) for i in range(0, len(v), 3)]
paints = {
    "body": bake.Paint((196, 199, 201), roughness=0.5, grime=0.35, wear=0.25, wear_colour=(150, 152, 154),
                       seams=[SHOULDER, BANDS[0] - 0.02, BANDS[0] + 0.02, BANDS[1] - 0.02, BANDS[1] + 0.02, -0.30, 0.55],
                       decals=[bake.Decal(os.path.join(STENCILS, "karambit_main.png"), (0.0, 0.0, -0.445), 0.075, 0, side) for side in (1, -1)]),
    "radome": bake.Paint((196, 199, 201), roughness=0.4, grime=0.25, wear=0.15, wear_colour=(170, 172, 174)),
    "fin": bake.Paint((196, 199, 201), roughness=0.5, grime=0.4, wear=0.35, wear_colour=(150, 152, 154)),
    "band": bake.Paint((45, 83, 170), roughness=0.55, grime=0.3, wear=0.2, wear_colour=(150, 152, 154)),
    "nozzle": bake.Paint((196, 199, 201), roughness=0.5, grime=0.8, wear=0.2, wear_colour=(150, 152, 154)),
}
names = list(paints)
for submesh, part in enumerate(model["submeshes"]):
    idx = part["indices"]
    for i in range(0, len(idx), 3):
        tri = [verts[idx[i]], verts[idx[i + 2]], verts[idx[i + 1]]]
        if len(set(tri)) < 3:
            continue
        try:
            face = bm.faces.new(tri)
        except ValueError:
            continue
        centre = face.calc_center_median()
        radius = math.hypot(centre.x, centre.z)
        region = ("band" if submesh == 1 else "fin" if radius > RADIUS + 0.002 else "nozzle" if centre.y < -0.905
                  else "radome" if centre.y > SHOULDER else "body")
        face.material_index = names.index(region)
        face.smooth = True
bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-6)
data = bpy.data.meshes.new("karambit")
bm.to_mesh(data)
bm.free()
obj = bpy.data.objects.new("karambit", data)
bpy.context.scene.collection.objects.link(obj)
for name in names:
    data.materials.append(bake.material(name, paints[name]))
bake.smooth_by_angle(obj, 35)
os.makedirs(OUT, exist_ok=True)
bake.finish([obj], "karambit", 2048, OUT)
bpy.ops.wm.save_as_mainfile(filepath=os.path.join(OUT, "karambit.blend"))

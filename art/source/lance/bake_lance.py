"""Bake the AGK-4 Lance rounds' paint, grime and wear into game maps.

Run: blender --background --factory-startup <lance.blend> --python art/source/lance/bake_lance.py -- <output_dir> <lance.png>
Opens the model build_lance.py saved and writes lance.json (flight round), lance_folded.json (carried round, fins
folded) and the shared lance.png, lance_normal.png and lance_ao.png (for LanceAssetBuild.Author). Colour and
smoothness come from the painted atlas (lance_paint.py); the bake adds crevice grime, flow streaks and worn edges.
The folded round takes the flight round's baked UVs face for face, so one set of maps serves both.
"""
import os
import sys

import bpy

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
sys.path.insert(0, os.path.join(HERE, ".."))
import bake  # noqa: E402
from lance_shape import LENGTH  # noqa: E402

OUT, ATLAS = sys.argv[sys.argv.index("--") + 1:][:2]
CENTRE = (0.0, -LENGTH / 2, 0.0)

lance, folded = bpy.data.objects["Lance"], bpy.data.objects["LanceFolded"]
paint = bake.Paint((0, 0, 0), grime=0.4, wear=0.3, wear_colour=(120, 118, 104), image=os.path.abspath(ATLAS))
material = bake.material("lance", paint)
for obj in (lance, folded):
    bake.smooth_by_angle(obj, 35)
    obj.data.materials.clear()
    obj.data.materials.append(material)
os.makedirs(OUT, exist_ok=True)
lance, _ = bake.finish([lance], "lance", 1024, OUT, offset=CENTRE)
transfer = folded.modifiers.new("uv", "DATA_TRANSFER")
transfer.object, transfer.use_loop_data = lance, True
transfer.data_types_loops = {"UV"}
transfer.loop_mapping = "POLYINTERP_NEAREST"
folded.data.uv_layers.new(name="bake")
folded.data.uv_layers.active = folded.data.uv_layers["bake"]
transfer.layers_uv_select_src = "bake"
transfer.layers_uv_select_dst = "bake"
bake.apply(folded)
bake.write_json(folded, os.path.join(OUT, "lance_folded.json"), "lance_folded", CENTRE)

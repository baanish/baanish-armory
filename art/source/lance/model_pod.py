"""Build, paint and bake the AGK-4 Lance 4-round pod in Blender.

Run: blender --background --factory-startup --python art/source/lance/model_pod.py -- <output_dir> <stencil_dir>
Writes lance_4pod.json, lance_4pod.png, lance_4pod_normal.png, lance_4pod_ao.png (for LanceAssetBuild.Author),
lance_4pod.blend for review renders and seats.json (the four rounds' centres in the pod prefab's root space).

The pod follows the B-13L5: a fat cylinder in three bays joined by riveted bands, a pointed ogive fairing whose
scalloped cut-outs let each tube exit, an open rear where the tube cluster shows, and a strongback on top with two
suspension lugs 14 inches apart, sway-brace pads and an electrical connector. The four tubes are open bores
through the whole pod, so the loaded rounds show from both ends and each tube empties as it fires. The pod is as
long as the 3.92 m Lance needs (B-13L5 proportions at that length), and its lugs meet the hardpoint at the same
height as before.
"""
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
OUT, STENCILS = args[0], args[1]

POD_ORIGIN = (0.0, -0.294, -0.005)   # the pod's transform in the prefab root (Unity)
AXIS = 0.0528                        # body axis height, pod-local Unity Y
SEAT_Z = -0.0624                     # round centres along the pod
R = 0.20                             # body radius
TUBE_OFFSET, TUBE, BORE = 0.11, 0.058, 0.05
TUBES = [(TUBE_OFFSET * math.cos(a), AXIS + TUBE_OFFSET * math.sin(a)) for a in (math.pi / 4, 3 * math.pi / 4, 5 * math.pi / 4, 7 * math.pi / 4)]
REAR, SHOULDER, TIP = -2.04, 1.50, 2.12
BANDS = (-1.30, -0.15, 1.00)
TOP = 0.314                          # the hardpoint face
LUG_Z = 0.178                        # 14 inch lug spacing
SEGMENTS = 48
BORE_SEGMENTS = 28

bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene


def b(x, y, z):
    """Unity pod-local point to Blender."""
    return (x, z, y)


def lathe(name, profile, centre=(0.0, AXIS), segments=SEGMENTS, cap=True):
    """Solid of revolution about Unity Z: profile [(z, r)], ends closed where r > 0 unless cap is False."""
    bm = bmesh.new()
    rings = []
    for z, r in profile:
        if r <= 1e-6:
            rings.append([bm.verts.new(b(centre[0], centre[1], z))])
        else:
            rings.append([bm.verts.new(b(centre[0] + r * math.cos(2 * math.pi * k / segments),
                                         centre[1] + r * math.sin(2 * math.pi * k / segments), z)) for k in range(segments)])
    for ra, rb in zip(rings, rings[1:]):
        for k in range(segments):
            quad = [ra[k % len(ra)], ra[(k + 1) % len(ra)], rb[(k + 1) % len(rb)], rb[k % len(rb)]]
            unique = list(dict.fromkeys(quad))
            if len(unique) >= 3:
                bm.faces.new(unique)
    for ring in (rings[0], rings[-1]) if cap else ():
        if len(ring) > 1:
            bm.faces.new(ring)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    data = bpy.data.meshes.new(name)
    bm.to_mesh(data)
    bm.free()
    obj = bpy.data.objects.new(name, data)
    scene.collection.objects.link(obj)
    return obj


def box(name, lo, hi):
    bpy.ops.mesh.primitive_cube_add(size=1)
    obj = bpy.context.active_object
    obj.name = name
    lo_b, hi_b = b(*lo), b(*hi)
    obj.location = [(p + q) / 2 for p, q in zip(lo_b, hi_b)]
    obj.scale = [abs(q - p) for p, q in zip(lo_b, hi_b)]
    bpy.ops.object.transform_apply(scale=True, location=False)
    return obj


def cylinder_x(name, centre, radius, length, segments=24):
    bpy.ops.mesh.primitive_cylinder_add(vertices=segments, radius=radius, depth=length, location=b(*centre), rotation=(0, math.pi / 2, 0))
    obj = bpy.context.active_object
    obj.name = name
    return obj


def cut(target, tool, operation="DIFFERENCE"):
    mod = target.modifiers.new("cut", "BOOLEAN")
    mod.operation, mod.object, mod.solver = operation, tool, "EXACT"
    bake.apply(target)
    bpy.data.objects.remove(tool)


def ogive(z, length):
    """Tangent-ogive radius at distance z from the tip of a nose this long."""
    rho = (R ** 2 + length ** 2) / (2 * R)
    return math.sqrt(max(rho ** 2 - (length - z) ** 2, 0)) + R - rho


nose_length = TIP - SHOULDER
# Rings close up toward the sharp tip, where the curvature is.
nose = [(SHOULDER + nose_length * t, ogive(nose_length * (1 - t), nose_length)) for t in [1 - (1 - i / 18) ** 1.6 for i in range(18)]]
nose += [(TIP - 0.004, 0.0015), (TIP, 0.0)]
shell = lathe("shell", [(REAR, R - 0.03), (REAR, R - 0.006), (REAR + 0.006, R), (SHOULDER, R)] + nose[1:])
# The rear lip stands proud of a recessed face, as on the real pod.
cut(shell, lathe("recess", [(REAR - 0.05, R - 0.018), (REAR + 0.035, R - 0.018)]))
for i, (x, y) in enumerate(TUBES):
    # The bore runs out through the fairing, so each tube's exit is just its own bore cut in the curve.
    cut(shell, lathe(f"bore{i}", [(REAR - 0.2, BORE), (TIP + 0.2, BORE)], (x, y), BORE_SEGMENTS))
parts = [shell]
for i, (x, y) in enumerate(TUBES):
    rim = lathe(f"rim{i}", [(REAR + 0.045, BORE), (REAR + 0.012, BORE), (REAR + 0.012, TUBE), (REAR + 0.045, TUBE)], (x, y), BORE_SEGMENTS, cap=False)
    parts.append(rim)
for z in BANDS + (REAR + 0.09, SHOULDER - 0.03):
    band = lathe(f"band{z:.2f}", [(z - 0.03, R - 0.002), (z - 0.03, R + 0.0035), (z + 0.03, R + 0.0035), (z + 0.03, R - 0.002)], cap=False)
    parts.append(band)
strongback = box("strongback", (-0.045, R + AXIS - 0.01, -0.74), (0.045, TOP - 0.012, 0.74))
parts.append(strongback)
for z in (-LUG_Z, LUG_Z):
    parts.append(box(f"lugbase{z}", (-0.024, TOP - 0.016, z - 0.04), (0.024, TOP - 0.010, z + 0.04)))
    lug = cylinder_x(f"lug{z}", (0.0, TOP - 0.021, z), 0.021, 0.016)
    cut(lug, cylinder_x("lughole", (0.0, TOP - 0.021, z), 0.009, 0.05))
    cut(lug, box("lugfloor", (-0.05, TOP - 0.06, z - 0.05), (0.05, TOP - 0.016, z + 0.05)))
    parts.append(lug)
for z in (-0.44, 0.44):
    for side in (-1, 1):
        parts.append(box(f"pad{z}{side}", (side * 0.075 - 0.022, AXIS + R - 0.012, z - 0.03), (side * 0.075 + 0.022, AXIS + R + 0.016, z + 0.03)))
connector = lathe("connector", [(0.0, 0.0), (0.0, 0.024), (0.03, 0.024), (0.03, 0.0)], segments=24)
connector.rotation_euler = (0, 0, 0)
parts.append(box("connector_block", (0.050, AXIS + R - 0.02, -0.07), (0.085, AXIS + R + 0.018, 0.01)))
bpy.data.objects.remove(connector)
parts.append(box("arming_panel", (-0.03, AXIS - R - 0.006, 0.55), (0.03, AXIS - R + 0.02, 0.72)))
for part in parts:
    bake.bevel(part, 0.002 if part.name.startswith(("strongback", "lug", "pad", "connector", "arming")) else 0.0012)

decals = [bake.Decal(os.path.join(STENCILS, "pod_main.png"), (0.0, AXIS + 0.045, 0.40), 0.46, 0, side) for side in (1, -1)]
decals += [bake.Decal(os.path.join(STENCILS, "pod_data.png"), (0.0, AXIS - 0.03, 0.40), 0.40, 0, side) for side in (1, -1)]
panels = []
for side in (1, -1):
    panels += [(-0.95, -0.55, AXIS - 0.07, AXIS + 0.07, side), (0.20, 0.70, AXIS - 0.15, AXIS - 0.08, side)]
paint = bake.Paint((98, 104, 102), roughness=0.62, grime=0.55, wear=0.35, wear_colour=(150, 152, 150),
                   seams=[z + d for z in BANDS for d in (-0.03, 0.03)] + [SHOULDER], decals=decals, axis=(0.0, AXIS),
                   rivets=[(z + d, 40, R + 0.0035) for z in BANDS for d in (-0.017, 0.017)] + [(SHOULDER - 0.03, 40, R + 0.0035), (REAR + 0.09, 40, R + 0.0035)],
                   panels=panels)
metal = bake.Paint((88, 90, 92), roughness=0.45, metallic=0.6, grime=0.6, wear=0.5, wear_colour=(170, 170, 168))
pod_mat, metal_mat = bake.material("pod", paint), bake.material("pod_metal", metal)
for part in parts:
    part.data.materials.append(metal_mat if part.name.startswith(("lug", "rim")) else pod_mat)

os.makedirs(OUT, exist_ok=True)
obj, _ = bake.finish(parts, "lance_4pod", 2048, OUT)
bpy.ops.wm.save_as_mainfile(filepath=os.path.join(OUT, "lance_4pod.blend"))
seats = [(POD_ORIGIN[0] + x, POD_ORIGIN[1] + y, POD_ORIGIN[2] + SEAT_Z) for x, y in TUBES]
with open(os.path.join(OUT, "seats.json"), "w", encoding="utf8", newline="\n") as f:
    import json
    json.dump({"rounds": [round(c, 6) for seat in seats for c in seat]}, f, indent=1)

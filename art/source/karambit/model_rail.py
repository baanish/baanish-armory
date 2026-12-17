"""Build, paint and bake the Karambit lane rail in Blender.

Run: blender --background --factory-startup --python art/source/karambit/model_rail.py -- <output_dir> <stencil_dir>
Writes karambit_rail.json, karambit_rail.png, karambit_rail_normal.png and karambit_rail_ao.png (for
KarambitAssetBuild.Author) and karambit_rail.blend for review renders.

The rail is drawn in the frame of the game's single missile rail it stands in for (top at Y 0.1146 on the hardpoint
plane, launch-rail underside at -0.0845, Z -1.09 to 0.99), because KarambitAssetBuild fits it to each tandem lane:
it shortens it to the lane and slopes it onto the two rounds. Everything below Y 0 (a low, narrow housing with
tapered ends, the T-section launch rail, three shoe stops, an umbilical block and a lanyard fitting) moves down to
the rounds whole; the thin web above it, hung from a narrow mounting shoe at the hardpoint plane, takes up the drop.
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

TOP, FLOOR = 0.1146, -0.0845
FRONT, REAR = 0.99, -1.09

bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene


def b(x, y, z):
    return (x, z, y)


def rounded(corners, radius, steps=4):
    """A closed outline through corner points [(x, y)], each corner rounded with the given radius."""
    out = []
    count = len(corners)
    for k in range(count):
        p, prev, nxt = corners[k], corners[k - 1], corners[(k + 1) % count]
        r = radius[k] if isinstance(radius, (list, tuple)) else radius
        a = (prev[0] - p[0], prev[1] - p[1])
        c = (nxt[0] - p[0], nxt[1] - p[1])
        la, lc = math.hypot(*a), math.hypot(*c)
        a, c = (a[0] / la, a[1] / la), (c[0] / lc, c[1] / lc)
        start = (p[0] + a[0] * r, p[1] + a[1] * r)
        end = (p[0] + c[0] * r, p[1] + c[1] * r)
        for i in range(steps + 1):
            t = i / steps
            q0 = (start[0] + (p[0] - start[0]) * t, start[1] + (p[1] - start[1]) * t)
            q1 = (p[0] + (end[0] - p[0]) * t, p[1] + (end[1] - p[1]) * t)
            out.append((q0[0] + (q1[0] - q0[0]) * t, q0[1] + (q1[1] - q0[1]) * t))
    return out


def loft(name, outline, stations, anchor_y):
    """Rings of the outline at stations [(z, sx, sy)], scaled about X 0 and Y anchor_y, capped at both ends."""
    bm = bmesh.new()
    rings = [[bm.verts.new(b(x * sx, anchor_y + (y - anchor_y) * sy, z)) for x, y in outline] for z, sx, sy in stations]
    for ra, rb in zip(rings, rings[1:]):
        for k in range(len(ra)):
            bm.faces.new([ra[k], ra[(k + 1) % len(ra)], rb[(k + 1) % len(rb)], rb[k]])
    bm.faces.new(rings[0])
    bm.faces.new(list(reversed(rings[-1])))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    data = bpy.data.meshes.new(name)
    bm.to_mesh(data)
    bm.free()
    obj = bpy.data.objects.new(name, data)
    scene.collection.objects.link(obj)
    return obj


def box(name, lo, hi):
    outline = [(lo[0], lo[1]), (hi[0], lo[1]), (hi[0], hi[1]), (lo[0], hi[1])]
    return loft(name, [(x, y) for x, y in outline], [(lo[2], 1, 1), (hi[2], 1, 1)], 0.0)


def taper(z0, z1, s0, steps=6):
    """Stations easing from scale s0 at z0 to full size at z1 along a quarter sine."""
    return [(z0 + (z1 - z0) * i / steps, s0 + (1 - s0) * math.sin(math.pi / 2 * i / steps),
             s0 + (1 - s0) * math.sin(math.pi / 2 * i / steps)) for i in range(steps + 1)]


housing_outline = rounded([(0.024, 0.0), (-0.024, 0.0), (-0.026, -0.045), (-0.018, -0.056), (0.018, -0.056), (0.026, -0.045)],
                          [0.008, 0.008, 0.006, 0.004, 0.004, 0.006])
rear = taper(REAR, -0.90, 0.4)
front = list(reversed([(FRONT - (z - REAR) * (FRONT - 0.80) / (-0.90 - REAR), sx, sy) for z, sx, sy in taper(REAR, -0.90, 0.35)]))
housing = loft("housing", housing_outline, rear + front, -0.03)
web = loft("web", rounded([(0.006, TOP - 0.01), (-0.006, TOP - 0.01), (-0.006, -0.006), (0.006, -0.006)], 0.002, steps=2),
           [(-0.82, 1, 0.3), (-0.66, 1, 1), (0.56, 1, 1), (0.72, 1, 0.3)], TOP - 0.01)
shoe = loft("shoe", rounded([(0.02, TOP), (-0.02, TOP), (-0.022, TOP - 0.014), (0.022, TOP - 0.014)], 0.003, steps=2),
            [(-0.88, 0.8, 1), (-0.84, 1, 1), (0.74, 1, 1), (0.78, 0.8, 1)], TOP)
t_rail = rounded([(-0.010, FLOOR), (0.010, FLOOR), (0.018, -0.073), (0.018, -0.054), (-0.018, -0.054), (-0.018, -0.073)],
                 [0.002, 0.002, 0.002, 0.001, 0.001, 0.002], steps=2)
rail = loft("t_rail", t_rail, [(-0.95, 0.7, 1), (-0.92, 1, 1), (0.80, 1, 1), (0.84, 0.7, 1)], -0.054)
parts = [housing, web, shoe, rail]
for z in (-0.55, 0.05, 0.62):
    parts.append(box(f"stop{z}", (-0.02, -0.064, z - 0.025), (0.02, -0.054, z + 0.025)))
parts.append(box("umbilical", (0.024, -0.044, 0.40), (0.034, -0.010, 0.56)))
parts.append(box("connector", (0.032, -0.036, 0.44), (0.040, -0.018, 0.50)))
parts.append(box("lanyard", (-0.034, -0.038, -0.68), (-0.024, -0.020, -0.62)))
for part in parts:
    bake.bevel(part, 0.0015 if part.name != "housing" else 0.002)

decals = [bake.Decal(os.path.join(STENCILS, "rail_data.png"), (0.0, -0.028, -0.30), 0.24, 0, side) for side in (1, -1)]
panels = []
for side in (1, -1):
    panels += [(-0.80, -0.62, -0.042, -0.012, side), (0.10, 0.30, -0.042, -0.012, side)]
    panels += [(z, z + 0.16, 0.02, 0.085, side) for z in (-0.55, -0.15, 0.25)]
grey = bake.Paint((148, 152, 150), roughness=0.6, grime=0.5, wear=0.35, wear_colour=(178, 180, 178),
                  seams=[-0.90, -0.10, 0.80], decals=decals, axis=(0.0, -0.03), panels=panels)
metal = bake.Paint((84, 86, 88), roughness=0.4, metallic=0.7, grime=0.7, wear=0.5, wear_colour=(170, 170, 168))
dark = bake.Paint((60, 62, 64), roughness=0.5, grime=0.6, wear=0.3, wear_colour=(130, 132, 134))
materials = {"grey": bake.material("rail_grey", grey), "metal": bake.material("rail_metal", metal), "dark": bake.material("rail_dark", dark)}
for part in parts:
    key = "metal" if part.name.startswith(("t_rail", "stop")) else "dark" if part.name.startswith(("connector", "lanyard")) else "grey"
    part.data.materials.append(materials[key])

os.makedirs(OUT, exist_ok=True)
bake.finish(parts, "karambit_rail", 1024, OUT)
bpy.ops.wm.save_as_mainfile(filepath=os.path.join(OUT, "karambit_rail.blend"))

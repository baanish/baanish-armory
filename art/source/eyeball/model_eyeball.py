"""Build, paint and bake the Eyeball-XL in Blender.

Run: blender --background --factory-startup --python art/source/eyeball/model_eyeball.py -- <output_dir> <stencil_dir>
Writes eyeball_xl.json, eyeball_xl.png, eyeball_xl_normal.png and eyeball_xl_ao.png (for EyeballVisualImport.Author)
and eyeball_xl.blend for review renders.

A black body after the RIM-67 Standard: a long cylinder in sections joined by riveted bands, four dorsal strakes
that run narrow along most of the body and step out to a wide aft section ahead of the tail, four clipped tail
fins on actuator fairings, a wiring raceway under the body, two launch hooks on top for the rail, a yellow
warhead band and a recessed nozzle. All of it is in an X so the top stays clear for the rail. It keeps the round's
length (tail at Z -2.205, sensor tip at 2.12) and fin reach, so the rail, launch and fit are unchanged. The sensor
nose is part of the body: one smooth curve from the body's diameter to a pointed tip on the axis, with three flat
facets ground into its underside (straight down and 45 degrees either side). Each carries a long swept window of
red-tinted sensor glass, wide at the back and narrowing toward the tip, looking down and ahead: the outlines and
planes of the Armory's earlier sensor nose (eyeball_sensor.json), enlarged a quarter along their length.
"""
import json
import math
import os
import sys

import bmesh
import bpy
from mathutils import Vector

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.join(HERE, ".."))
sys.path.insert(0, os.path.join(HERE, "..", "lance"))
import bake  # noqa: E402

args = sys.argv[sys.argv.index("--") + 1:]
OUT, STENCILS = args[0], args[1]

TAIL, NOSE, TIP = -2.205, 1.40, 2.12
# (roll angle, Z where the facet starts, its depth from the axis at the tip, window (centre Z, half length, half width))
WINDOW_SCALE = 1.25        # along each window's length; across too, except the underside one, which meets both chines
WINDOW_SHIFT = 0.06        # metres the windows sit further back than on the earlier, blunter nose
R = 0.13
JOINTS = (-1.70, -0.10, 0.95)
WARHEAD_BAND = 1.28
SEGMENTS = 40
# (roll angle, Z where the facet starts, its depth from the axis at the tip, window (centre Z, half length, half width))
bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene


def b(x, y, z):
    return (x, z, y)


def lathe(name, profile, segments=SEGMENTS, cap=True):
    bm = bmesh.new()
    rings = []
    for z, r in profile:
        rings.append([bm.verts.new(b(0, 0, z))] if r <= 1e-6 else
                     [bm.verts.new(b(r * math.cos(2 * math.pi * k / segments), r * math.sin(2 * math.pi * k / segments), z)) for k in range(segments)])
    for ra, rb in zip(rings, rings[1:]):
        for k in range(segments):
            quad = list(dict.fromkeys([ra[k % len(ra)], ra[(k + 1) % len(ra)], rb[(k + 1) % len(rb)], rb[k % len(rb)]]))
            if len(quad) >= 3:
                bm.faces.new(quad)
    for ring in (rings[0], rings[-1]) if cap else ():
        if len(ring) > 1:
            bm.faces.new(ring)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    return to_object(name, bm)


def to_object(name, bm):
    data = bpy.data.meshes.new(name)
    bm.to_mesh(data)
    bm.free()
    obj = bpy.data.objects.new(name, data)
    scene.collection.objects.link(obj)
    return obj


def prism(name, outline, angle, thickness, root):
    """A flat plate whose outline [(z, h)] stands out radially from radius root at roll angle (Unity)."""
    radial = (math.cos(angle), math.sin(angle))
    side = (-math.sin(angle), math.cos(angle))
    bm = bmesh.new()
    layers = []
    for s in (-1, 1):
        layers.append([bm.verts.new(b(radial[0] * (root + h) + side[0] * s * thickness / 2,
                                      radial[1] * (root + h) + side[1] * s * thickness / 2, z)) for z, h in outline])
    bm.faces.new(layers[0])
    bm.faces.new(list(reversed(layers[1])))
    count = len(outline)
    for k in range(count):
        bm.faces.new([layers[0][k], layers[0][(k + 1) % count], layers[1][(k + 1) % count], layers[1][k]])
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    return to_object(name, bm)


def box(name, lo, hi, angle=math.pi / 2):
    """A box in a frame rolled so that local +Y points at angle (Unity): lo/hi are (across, out, z)."""
    out = (math.cos(angle), math.sin(angle))
    across = (math.sin(angle), -math.cos(angle))
    bm = bmesh.new()
    verts = {}
    for i, a in enumerate((lo[0], hi[0])):
        for j, o in enumerate((lo[1], hi[1])):
            for k, z in enumerate((lo[2], hi[2])):
                verts[i, j, k] = bm.verts.new(b(across[0] * a + out[0] * o, across[1] * a + out[1] * o, z))
    for f in (((0, 0, 0), (0, 1, 0), (0, 1, 1), (0, 0, 1)), ((1, 0, 0), (1, 0, 1), (1, 1, 1), (1, 1, 0)),
              ((0, 0, 0), (0, 0, 1), (1, 0, 1), (1, 0, 0)), ((0, 1, 0), (1, 1, 0), (1, 1, 1), (0, 1, 1)),
              ((0, 0, 0), (1, 0, 0), (1, 1, 0), (0, 1, 0)), ((0, 0, 1), (0, 1, 1), (1, 1, 1), (1, 0, 1))):
        bm.faces.new([verts[k] for k in f])
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    return to_object(name, bm)


def nose_radius(z):
    """The nose curve: tangent to the body at NOSE, closing to a point on the axis at TIP."""
    t = min(max((z - NOSE) / (TIP - NOSE), 0.0), 1.0)
    return R * max(1 - t ** 2.4, 0.0)


def solid(name, rings):
    """A closed solid between rings of Unity points with matching counts, capped at both ends."""
    bm = bmesh.new()
    loops = [[bm.verts.new(b(*p)) for p in ring] for ring in rings]
    for la, lb in zip(loops, loops[1:]):
        for k in range(len(la)):
            bm.faces.new([la[k], la[(k + 1) % len(la)], lb[(k + 1) % len(lb)], lb[k]])
    bm.faces.new(loops[0])
    bm.faces.new(list(reversed(loops[-1])))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    return to_object(name, bm)


def cut(target, tool):
    mod = target.modifiers.new("cut", "BOOLEAN")
    mod.operation, mod.object, mod.solver = "DIFFERENCE", tool, "EXACT"
    bake.apply(target)
    bpy.data.objects.remove(tool)


def windows():
    """Each sensor window of eyeball_sensor.json: its outward normal, centre and outline in order (Unity)."""
    with open(os.path.join(HERE, "eyeball_sensor.json"), encoding="utf8") as f:
        nose = json.load(f)
    v, triangles = nose["vertices"], nose["submeshes"][1]
    parent = {}

    def root(i):
        while parent.setdefault(i, i) != i:
            i = parent[i]
        return i
    for tri in triangles:
        for i in tri[1:]:
            parent[root(i)] = root(tri[0])
    groups = {}
    for tri in triangles:
        groups.setdefault(root(tri[0]), []).append(tri)
    out = []
    for tris in groups.values():
        normal = Vector()
        for i, j, k in tris:
            normal += (Vector(v[j]) - Vector(v[i])).cross(Vector(v[k]) - Vector(v[i]))
        normal.normalize()
        points = [Vector(v[i]) for i in {i for tri in tris for i in tri}]
        centre = sum(points, Vector()) / len(points)
        along = (Vector((0, 0, 1)) - normal * normal.z).normalized()
        across = normal.cross(along)
        underside = abs(normal.x) < 0.1
        scale_across = 1.0 if underside else WINDOW_SCALE
        outline = sorted(points, key=lambda q: math.atan2((q - centre).dot(along), (q - centre).dot(across)))
        outline = [centre + along * (q - centre).dot(along) * WINDOW_SCALE + across * (q - centre).dot(across) * scale_across
                   for q in outline]
        # The pointed nose is slimmer near the tip, so each window sits WINDOW_SHIFT further back, and its plane
        # moves along its normal until the whole outline lies 4 mm inside the nose curve, where its facet holds it.
        centre.z -= WINDOW_SHIFT
        outline = [q - Vector((0, 0, WINDOW_SHIFT)) for q in outline]
        for _ in range(20):
            proud = max(math.hypot(q.x, q.y) - nose_radius(q.z) for q in outline) + 0.004
            if abs(proud) <= 1e-5:
                break
            centre -= normal * proud
            outline = [q - normal * proud for q in outline]
        out.append((normal, centre, outline))
    return out


def facet_tool(normal, centre):
    """The half-space beyond a window's plane, near the nose."""
    along = (Vector((0, 0, 1)) - normal * normal.z).normalized()
    across = normal.cross(along)
    rings = [[tuple(centre + along * a + across * c + normal * o) for c, o in ((-0.4, 0.0), (0.4, 0.0), (0.4, 0.3), (-0.4, 0.3))]
             for a in (-0.4, 0.4)]
    return solid("facet", rings)


def glass_slab(name, normal, outline):
    """The window as a thin slab standing 0.4 mm proud of its facet."""
    return solid(name, [[tuple(q + normal * o) for q in outline] for o in (-0.002, 0.0004)])


def mark_facet_edges(obj, normals):
    """Facet borders stay sharp, so each flat shades flat and the curve beside it stays smooth."""
    bm = bmesh.new()
    bm.from_mesh(obj.data)
    flat = {f for f in bm.faces for n in normals if f.normal.dot(Vector(b(*n))) > 0.9995}
    for e in bm.edges:
        if sum(f in flat for f in e.link_faces) == 1:
            e.smooth = False
    bm.to_mesh(obj.data)
    bm.free()


body = lathe("body", [(TAIL + 0.08, 0.0), (TAIL + 0.08, 0.109), (TAIL, 0.109), (TAIL, 0.112), (TAIL + 0.012, 0.12), (TAIL + 0.03, 0.127), (TAIL + 0.05, R)] +
             [(NOSE + (TIP - NOSE) * t, nose_radius(NOSE + (TIP - NOSE) * t)) for t in [1 - (1 - i / 20) ** 1.5 for i in range(20)]] +
             [(TIP, 0.0)])
sensors = windows()
glass = []
for k, (normal, centre, outline) in enumerate(sensors):
    cut(body, facet_tool(normal, centre))
    glass.append(glass_slab(f"glass{k}", normal, outline))
mark_facet_edges(body, [normal for normal, _, _ in sensors])
# A cup whose inside is the exhaust cone, set into the open tail with its lip standing 4 mm proud.
nozzle = lathe("nozzle", [(TAIL + 0.075, 0.0), (TAIL + 0.075, 0.055), (TAIL - 0.004, 0.096), (TAIL - 0.004, 0.106), (TAIL + 0.075, 0.106), (TAIL + 0.075, 0.0)])
parts = [body, nozzle]
bands = []
for z in JOINTS:
    band = lathe(f"joint{z}", [(z - 0.018, R - 0.002), (z - 0.018, R + 0.0025), (z + 0.018, R + 0.0025), (z + 0.018, R - 0.002)], cap=False)
    bands.append(band)
warhead = lathe("warhead", [(WARHEAD_BAND - 0.03, R - 0.002), (WARHEAD_BAND - 0.03, R + 0.0006), (WARHEAD_BAND + 0.03, R + 0.0006),
                            (WARHEAD_BAND + 0.03, R - 0.002)], cap=False)
strake = [(0.62, 0.0), (0.50, 0.026), (-0.64, 0.026), (-0.80, 0.072), (-1.56, 0.072), (-1.66, 0.0)]
tail_fin = [(TAIL + 0.03, 0.0), (TAIL + 0.50, 0.0), (TAIL + 0.205, 0.235), (TAIL + 0.04, 0.235)]
fins = []
for k in range(4):
    angle = math.pi / 4 + k * math.pi / 2
    fins.append(prism(f"strake{k}", strake, angle, 0.008, R - 0.003))
    fins.append(prism(f"fin{k}", tail_fin, angle, 0.012, R - 0.003))
    fins.append(box(f"fairing{k}", (-0.018, R - 0.01, TAIL + 0.02), (0.018, R + 0.016, TAIL + 0.56), angle))
hooks = [box(f"hook{z}", (-0.012, R - 0.004, z - 0.035), (0.012, R + 0.024, z + 0.035)) for z in (-1.2, 0.2)]
hooks += [box(f"hooktop{z}", (-0.022, R + 0.018, z - 0.03), (0.022, R + 0.026, z + 0.03)) for z in (-1.2, 0.2)]
raceway = box("raceway", (-0.022, R - 0.006, -1.62), (0.022, R + 0.016, 0.90), -math.pi / 2)
umbilical = box("umbilical", (-0.03, R - 0.004, -0.62), (0.03, R + 0.02, -0.50), math.pi / 2)
for part in fins + hooks + [raceway, umbilical]:
    bake.bevel(part, 0.0025 if part.name.startswith(("raceway", "fairing", "umbilical")) else 0.0015)
for part in [body] + bands + [warhead]:
    bake.smooth_by_angle(part, 30)

decals = [bake.Decal(os.path.join(STENCILS, "eyeball_main.png"), (0.0, 0.004, 0.42), 0.36, 0, side) for side in (1, -1)]
decals += [bake.Decal(os.path.join(STENCILS, "eyeball_data.png"), (0.0, -0.034, 0.42), 0.30, 0, side) for side in (1, -1)]
black = bake.Paint((24, 25, 27), roughness=0.55, grime=0.45, wear=0.35, wear_colour=(92, 94, 96),
                   seams=[z + d for z in JOINTS for d in (-0.018, 0.018)] + [TAIL + 0.05], decals=decals,
                   rivets=[(z + d, 36, R + 0.0025) for z in JOINTS for d in (-0.009, 0.009)],
                   panels=[(-1.35, -1.0, -0.06, 0.03, s) for s in (1, -1)] + [(0.05, 0.25, -0.05, 0.05, s) for s in (1, -1)])
fin_paint = bake.Paint((30, 31, 33), roughness=0.5, grime=0.5, wear=0.45, wear_colour=(100, 102, 104))
metal = bake.Paint((44, 42, 40), roughness=0.45, metallic=0.6, grime=0.8, wear=0.3, wear_colour=(140, 138, 134))
glass_paint = bake.Paint((92, 22, 26), roughness=0.06, grime=0.1, wear=0.0)
yellow = bake.Paint((196, 156, 28), roughness=0.5, grime=0.5, wear=0.3, wear_colour=(80, 80, 80))
materials = {name: bake.material(name, paint) for name, paint in
             (("black", black), ("fin", fin_paint), ("metal", metal), ("glass", glass_paint), ("yellow", yellow))}
for part in [body] + bands + [raceway, umbilical]:
    part.data.materials.append(materials["black"])
for part in fins:
    part.data.materials.append(materials["fin"])
for part in hooks + [nozzle]:
    part.data.materials.append(materials["metal"])
warhead.data.materials.append(materials["yellow"])
for part in glass:
    part.data.materials.append(materials["glass"])

os.makedirs(OUT, exist_ok=True)
bake.finish([body, nozzle] + bands + [warhead] + fins + hooks + [raceway, umbilical] + glass, "eyeball_xl", 2048, OUT)
bpy.ops.wm.save_as_mainfile(filepath=os.path.join(OUT, "eyeball_xl.blend"))

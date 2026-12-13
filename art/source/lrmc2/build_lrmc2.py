"""Build the LRMC-2 Interloper blockout in Blender and render review images.

Run: blender --background --factory-startup --python art/source/lrmc2/build_lrmc2.py -- <output_dir>

The Interloper is an air-launched carrier for two AAM-29 Scythes. Its body is a lifting body with a flat belly
and a crowned top, lofted from superellipse sections so it renders smooth at any distance. A chin intake feeds
a centreline turbojet. Each flank has a bay holding one Scythe, stowed level, behind a clamshell door
pair split at the chine; two telescopic rams per bay push the Scythe straight out sideways. Scissor wings swing
out from under the belly and two canted tail fins fold flat for carriage.

The missile points along +Y with the nozzle exit at Y=0, Z up. Units are metres. The Scythes here are
stand-ins of stock size; render_stock.py sets the stock Scythe beside the Interloper for scale.
"""
import math
import os
import sys

import bmesh
import bpy
import numpy as np
from mathutils import Matrix, Vector
from mathutils.bvhtree import BVHTree

sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "lance"))
from cycles_gpu import enable_cycles_gpu  # noqa: E402

LENGTH = 5.0          # nozzle exit to nose tip
TAIL_Y = 0.06         # the body ends here; the nozzle lip sticks out behind it
HALF_WIDTH = 0.59
TOP = 0.40            # domed crown above the chine line
BOTTOM = 0.25         # broad flat belly below it
N_TOP, N_BOTTOM = 2.2, 3.6   # across-the-section exponents: domed top, flat belly
M_TOP, M_BOTTOM = 1.8, 1.8   # below 2 the top and belly meet in a soft chine instead of a round flank
NOSE_START = 3.6      # planform ogive, so the nose spans the full width
CROWN_START = 3.3     # the top line starts down earlier, for a pointed side profile
CHIN_START = 4.25
NOSE_BLUNT = 0.3      # share of an elliptical nose blended into the ogive, rounding the tip
TIP_Z = -0.06         # the tip sits a little below the flank line, lifting-body style
TAIL_START = 1.2
TAIL_SECTION = (0.4, 0.28, 0.25)   # half-width, top, bottom where the body meets the nozzle
NOZZLE_RADIUS = 0.21
NOZZLE_Z = 0.1        # the exhaust sits above the chine line, so the aft belly sweeps up into it

BAY = (0.85, 4.6)     # each flank bay and its door run between these stations
DOOR_TOP, DOOR_BOTTOM = 0.32, 0.20   # doors cover the flank between z = -DOOR_BOTTOM and +DOOR_TOP
SKIN = 0.012
BAY_INNER_X = 0.11
UPPER_OPEN = math.radians(100)
LOWER_OPEN = math.radians(52)

SCYTHE_LENGTH = 3.65  # stock-size stand-in: 3.65 m, 160 mm body, X fins about 0.44 m tip to tip
SCYTHE_RADIUS = 0.08
SCYTHE_FIN = 0.22
SCYTHE_X = 0.29
SCYTHE_PITCH = 0.0    # stowed level in the bay
RAM_Y = (1.53, 3.38)
RAM_STROKE = 0.62
SHOE_RADIUS = 0.093   # the stock Scythe body is about 0.09 m in radius
SHOE_ARC = math.radians(35)   # half the cradle's wrap, short of the X fins on stock rounds

WING_PIVOT_Y = 2.6
WING = dict(span=2.1, root_chord=0.7, tip_chord=0.32, sweep=0.3, thickness=0.06)   # thin enough that the stacked roots clear
WING_SWEEP = math.radians(20)
FIN = dict(span=0.85, root_chord=0.95, tip_chord=0.36, sweep=0.62, thickness=0.06)
FIN_X, FIN_Y = 0.13, 0.58
FIN_CANT, FIN_STOWED = math.radians(35), math.radians(100)
LUG_Y = (2.08, 2.84)   # 30 in suspension lugs

RING = 160

args = sys.argv[sys.argv.index("--") + 1:]
OUT = args[0]
os.makedirs(OUT, exist_ok=True)
bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene


def smoothstep(e0, e1, x):
    t = min(max((x - e0) / (e1 - e0), 0.0), 1.0)
    return t * t * (3 - 2 * t)


def lerp(a, b, t):
    return a + (b - a) * t


def ogive(y, start, radius):
    """Tangent-ogive radius at station y, for a nose running from start to the tip at LENGTH."""
    length = LENGTH - start
    x = LENGTH - y
    if x >= length:
        return radius
    rho = (radius ** 2 + length ** 2) / (2 * radius)
    pointed = max(math.sqrt(max(rho ** 2 - (length - x) ** 2, 0.0)) + radius - rho, 0.0)
    return lerp(pointed, radius * math.sqrt(max(1 - (1 - x / length) ** 2, 0.0)), NOSE_BLUNT)


def section(y):
    """Half-width, top and bottom extents, flank-line height and the two exponents at station y."""
    tail = smoothstep(TAIL_START, TAIL_Y, y)
    zc = TIP_Z * smoothstep(NOSE_START, LENGTH, y) + NOZZLE_Z * tail
    a = lerp(ogive(y, NOSE_START, HALF_WIDTH), TAIL_SECTION[0], tail)
    z_top = lerp(TIP_Z + ogive(y, CROWN_START, TOP - TIP_Z), NOZZLE_Z + TAIL_SECTION[1], tail)
    z_bottom = lerp(TIP_Z - ogive(y, CHIN_START, BOTTOM + TIP_Z), NOZZLE_Z - TAIL_SECTION[2], tail)
    return (max(a, 0.002), max(z_top - zc, 0.002), max(zc - z_bottom, 0.002), zc,
            lerp(N_TOP, 2.0, tail), lerp(N_BOTTOM, 2.0, tail), lerp(M_TOP, 2.0, tail), lerp(M_BOTTOM, 2.0, tail))


def superellipse_point(theta, a, t, b, zc, n_top, n_bottom, m_top, m_bottom):
    """Point on (|x|/a)^n + (|z - zc|/h)^m = 1, with n and m set separately for the top and the belly."""
    c, s = math.cos(theta), math.sin(theta)
    n, m = (n_top, m_top) if s >= 0 else (n_bottom, m_bottom)
    x = a * math.copysign(abs(c) ** (2 / n), c)
    z = zc + (t if s >= 0 else b) * math.copysign(abs(s) ** (2 / m), s)
    return x, z


def top_z(x, y):
    a, t, _, zc, n, _, m, _ = section(y)
    return zc + t * max(1 - abs(x / a) ** n, 0) ** (1 / m)


def bottom_z(x, y):
    a, _, b, zc, _, n, _, m = section(y)
    return zc - b * max(1 - abs(x / a) ** n, 0) ** (1 / m)


def material(name, color, metallic=0.0, roughness=0.5):
    mat = bpy.data.materials.new(name)
    if mat.node_tree is None:
        mat.use_nodes = True
    bsdf = mat.node_tree.nodes["Principled BSDF"]
    bsdf.inputs["Base Color"].default_value = (*color, 1)
    bsdf.inputs["Metallic"].default_value = metallic
    bsdf.inputs["Roughness"].default_value = roughness
    mat.diffuse_color = (*color, 1)
    mat.metallic = metallic
    mat.roughness = roughness
    return mat


PAINT = material("paint", (0.2, 0.215, 0.235), roughness=0.42)
DARK = material("bay", (0.025, 0.026, 0.028), roughness=0.7)
CHROME = material("ram_rod", (0.75, 0.76, 0.78), metallic=1.0, roughness=0.18)
RAM = material("ram_body", (0.08, 0.085, 0.09), metallic=0.6, roughness=0.4)
NOZZLE = material("nozzle", (0.05, 0.045, 0.04), metallic=0.8, roughness=0.45)
SCYTHE = material("scythe", (0.62, 0.63, 0.62), roughness=0.4)
PYLON = material("pylon", (0.16, 0.2, 0.27), roughness=0.5)
INK = material("ink", (0.0, 0.0, 0.0), roughness=1.0)
LINER = material("bay_liner", (0.1, 0.104, 0.11), roughness=0.65)
PRIMER = material("tank_primer", (0.26, 0.29, 0.19), roughness=0.6)
AVIONICS = material("avionics", (0.04, 0.042, 0.045), roughness=0.55)
TUBE = material("tube", (0.56, 0.57, 0.59), metallic=1.0, roughness=0.3)
LOOM = material("loom", (0.016, 0.016, 0.014), roughness=0.85)
DIELECTRIC = material("antenna", (0.1, 0.104, 0.108), roughness=0.3)
LIP = material("intake_lip", (0.36, 0.37, 0.38), metallic=0.8, roughness=0.35)
HINGE = material("hinge_steel", (0.3, 0.31, 0.32), metallic=0.9, roughness=0.32)
BRONZE = material("thrust_washer", (0.55, 0.36, 0.18), metallic=1.0, roughness=0.35)


def mesh_object(name, verts, faces, materials, smooth=True, mat_index=None, recalc=True):
    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata([tuple(v) for v in verts], [], faces)
    mesh.validate()
    for m in materials:
        mesh.materials.append(m)
    for i, p in enumerate(mesh.polygons):
        p.use_smooth = smooth
        if mat_index:
            p.material_index = mat_index[i]
    if recalc:
        bm = bmesh.new()
        bm.from_mesh(mesh)
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
        bm.to_mesh(mesh)
        bm.free()
    obj = bpy.data.objects.new(name, mesh)
    scene.collection.objects.link(obj)
    return obj


def mirrored(verts, faces):
    return [(-x, y, z) for x, y, z in verts], [list(reversed(f)) for f in faces]


def solidify(obj, thickness):
    mod = obj.modifiers.new("skin", "SOLIDIFY")
    mod.thickness = thickness
    mod.offset = -1
    mod.use_even_offset = True


def box_mesh(x0, x1, y0, y1, z0, z1):
    v = [(x, y, z) for x in (x0, x1) for y in (y0, y1) for z in (z0, z1)]
    return v, [[0, 1, 3, 2], [4, 6, 7, 5], [0, 4, 5, 1], [2, 3, 7, 6], [0, 2, 6, 4], [1, 5, 7, 3]]


def pipe_mesh(path, radius, segments=8, caps=True):
    """A tube swept along path; radius is one value or one per path point. Frames are parallel-transported so the
    tube never twists at a bend."""
    path = [Vector(p) for p in path]
    radii = radius if isinstance(radius, (list, tuple)) else [radius] * len(path)
    pv, pf, n = [], [], None
    for k, p in enumerate(path):
        t = (path[min(k + 1, len(path) - 1)] - path[max(k - 1, 0)]).normalized()
        if n is None:
            ref = Vector((0, 0, 1)) if abs(t.z) < 0.9 else Vector((1, 0, 0))
            n = (ref - t * ref.dot(t)).normalized()
        else:
            n = (n - t * n.dot(t)).normalized()
        b = t.cross(n)
        pv += [tuple(p + radii[k] * (math.cos(a) * n + math.sin(a) * b))
               for a in (2 * math.pi * q / segments for q in range(segments))]
    for k in range(len(path) - 1):
        for q in range(segments):
            q1 = (q + 1) % segments
            pf.append([k * segments + q, k * segments + q1, (k + 1) * segments + q1, (k + 1) * segments + q])
    if caps:
        pf += [list(reversed(range(segments))), list(range((len(path) - 1) * segments, len(path) * segments))]
    return pv, pf


body_detail = []   # fixed hardware exported as part of Body


def detail(obj):
    body_detail.append(obj)
    return obj


# ---- Body -----------------------------------------------------------------------------------------------
def door_angles():
    """Ring angles where the door edges meet the mid-body flank at z = DOOR_TOP and -DOOR_BOTTOM."""
    up = math.asin((DOOR_TOP / TOP) ** (M_TOP / 2))
    down = math.asin((DOOR_BOTTOM / BOTTOM) ** (M_BOTTOM / 2))
    return up, down


UP, DOWN = door_angles()
thetas = [2 * math.pi * j / RING for j in range(RING)]
DOOR_J = {}
for key, angle in (("r_top", UP), ("r_bottom", 2 * math.pi - DOWN),
                   ("l_top", math.pi - UP), ("l_bottom", math.pi + DOWN)):
    j = min(range(RING), key=lambda k: abs(thetas[k] - angle))
    thetas[j] = angle
    DOOR_J[key] = j


def stations():
    ys = list(np.linspace(TAIL_Y, BAY[0], 34))
    ys += list(np.linspace(BAY[0], BAY[1], 130))[1:]
    ys += list(np.linspace(BAY[1], LENGTH - 0.3, 34))[1:]
    ys += [LENGTH - 0.3 * (1 - u) ** 1.6 for u in np.linspace(0, 1, 46)[1:-1]][0:]
    return ys


YS = stations()
I0, I1 = YS.index(BAY[0]), YS.index(BAY[1])
rings = []
for y in YS:
    sec = section(y)
    rings.append([(x, y, z) for x, z in (superellipse_point(th, *sec) for th in thetas)])


def vid(i, j):
    return i * RING + j % RING


def door_faces(side):
    lo, hi = (DOOR_J["r_bottom"] - RING, DOOR_J["r_top"]) if side > 0 else (DOOR_J["l_top"], DOOR_J["l_bottom"])
    return {(i, j % RING) for i in range(I0, I1) for j in range(lo, hi)}


DOORS = {1: door_faces(1), -1: door_faces(-1)}
verts = [v for ring in rings for v in ring]
faces = []
for i in range(len(YS) - 1):
    for j in range(RING):
        if (i, j) in DOORS[1] or (i, j) in DOORS[-1]:
            continue
        if 3.26 < YS[i] < 3.67 and abs(j + .5 - RING * .75) < 1:
            continue
        faces.append([vid(i, j), vid(i + 1, j), vid(i + 1, j + 1), vid(i, j + 1)])
tip = len(verts)
verts.append((0.0, LENGTH, TIP_Z))
last = len(YS) - 1
for j in range(RING):
    faces.append([vid(last, j), tip, vid(last, j + 1)])
cap = len(verts)  # tail cap: its own vertices, so the cap edge stays sharp under smooth shading
verts += rings[0]
verts += [(NOZZLE_RADIUS * math.cos(th), TAIL_Y, NOZZLE_Z + NOZZLE_RADIUS * math.sin(th)) for th in thetas]
for j in range(RING):
    faces.append([cap + j, cap + (j + 1) % RING, cap + RING + (j + 1) % RING, cap + RING + j])
body = mesh_object("Interloper", verts, faces, [PAINT])
solidify(body, SKIN)

# Doors: the skin patches cut out of the body, split at the chine into a clamshell pair. The upper panel hinges
# on its top edge, the lower on its bottom edge, and each hangs from its own pivot whose local Z is the hinge axis.
door_parts = []
door_hinges, door_keys = {}, {}
for side, top_key, bottom_key in ((1, "r_top", "r_bottom"), (-1, "l_top", "l_bottom")):
    for panel, hinge_j in (("Upper", DOOR_J[top_key]), ("Lower", DOOR_J[bottom_key])):
        # The hinge runs fore and aft through the edge's outermost point, so the curved panel only swings outward;
        # a chord between the edge's end points sits inside mid-bay and would sweep the door into the fuselage.
        edge = [rings[i][hinge_j] for i in range(I0, I1 + 1)]
        hx = side * max(abs(p[0]) for p in edge)
        hz = max(p[2] for p in edge) if panel == "Upper" else min(p[2] for p in edge)
        h0, h1 = Vector((hx, YS[I0], hz)), Vector((hx, YS[I1], hz))
        z_axis = (h1 - h0).normalized()
        x_axis = (Vector((side, 0, 0)) - z_axis * side * z_axis.x).normalized()
        frame = Matrix((x_axis, z_axis.cross(x_axis), z_axis)).transposed().to_4x4()
        frame.translation = h0
        to_local = frame.inverted()
        used = sorted((i, j) for i, j in DOORS[side] if (j < RING // 2) == (panel == "Upper"))
        index, dverts, dfaces = {}, [], []
        for i, j in used:
            quad = [(i, j), (i + 1, j), (i + 1, (j + 1) % RING), (i, (j + 1) % RING)]
            for key in quad:
                if key not in index:
                    index[key] = len(dverts)
                    dverts.append(to_local @ Vector(rings[key[0]][key[1]]))
            dfaces.append([index[k] for k in quad])
        name = f"{'R' if side > 0 else 'L'}{panel}"
        pivot = bpy.data.objects.new(f"BayDoorPivot{name}", None)
        scene.collection.objects.link(pivot)
        pivot.matrix_world = frame
        door = mesh_object(f"BayDoor{name}", dverts, dfaces, [PAINT], recalc=False)
        solidify(door, SKIN)
        door.parent = pivot
        seam = Vector(rings[(I0 + I1) // 2][0 if side > 0 else RING // 2])
        nudge = frame @ Matrix.Rotation(0.1, 4, "Z") @ to_local @ seam
        door_parts.append((door, 1 if side * (nudge.x - seam.x) > 0 else -1))
        door_hinges[door.name], door_keys[door.name] = (h0, h1), sorted(index, key=index.get)

# Bay liners: walls from each door edge in to the bay's inner wall, plus end walls.
def bay_liner():
    top_j, bottom_j = DOOR_J["r_top"], DOOR_J["r_bottom"]
    inset = lambda v: (v[0] - SKIN, v[1], v[2])
    lverts, lfaces = [], []
    for i in range(I0, I1 + 1):
        pt, pb = inset(rings[i][top_j]), inset(rings[i][bottom_j])
        lverts += [pt, (BAY_INNER_X, pt[1], pt[2]), (BAY_INNER_X, pb[1], pb[2]), pb]
    for k in range(I1 - I0):
        for e in range(3):
            a, b = 4 * k + e, 4 * k + e + 1
            lfaces.append([a, b, b + 4, a + 4])
    for i, base in ((I0, 0), (I1, 4 * (I1 - I0))):
        end = list(range(base, base + 4))
        for j in range(bottom_j - RING + 1, top_j):
            end.append(len(lverts))
            lverts.append(inset(rings[i][j]))
        lfaces.append(end[::-1] if i == I0 else end)
    return lverts, lfaces


liner_v, liner_f = bay_liner()
mesh_object("BayR", liner_v, liner_f, [LINER], smooth=False, recalc=False)
mesh_object("BayL", *mirrored(liner_v, liner_f), [LINER], smooth=False, recalc=False)


# ---- Lathed parts ----------------------------------------------------------------------------------------
def lathe(name, profile, mats, segments=64, centre=(0.0, 0.0), mat_of=None, smooth=True, recalc=True):
    """Revolve [(radius, y)] about the Y axis through centre (x, z)."""
    lv, lf, li = [], [], []
    for r, y in profile:
        for k in range(segments):
            a = 2 * math.pi * k / segments
            lv.append((centre[0] + r * math.cos(a), y, centre[1] + r * math.sin(a)))
    for p in range(len(profile) - 1):
        for k in range(segments):
            k1 = (k + 1) % segments
            lf.append([p * segments + k, p * segments + k1, (p + 1) * segments + k1, (p + 1) * segments + k])
            li.append(mat_of(p) if mat_of else 0)
    obj = mesh_object(name, lv, lf, mats, smooth=smooth, mat_index=li if mat_of else None, recalc=recalc)
    bm = bmesh.new()
    bm.from_mesh(obj.data)
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-6)
    bm.to_mesh(obj.data)
    bm.free()
    return obj


DUCT = material("duct", (0.004, 0.004, 0.005), roughness=0.95)
# The exhaust closes at the turbine face, with a tail cone at its centre, as the stock missiles' nozzles end.
FACE_Y, FACE_R, CONE_R, CONE_TIP_Y = 0.30, 0.13, 0.06, 0.14
lathe("Nozzle", [(NOZZLE_RADIUS + 0.004, TAIL_Y + 0.05), (NOZZLE_RADIUS + 0.004, TAIL_Y), (NOZZLE_RADIUS, 0.0),
                 (NOZZLE_RADIUS - 0.018, 0.0), (0.14, 0.18), (FACE_R, FACE_Y), (CONE_R, FACE_Y), (0.0, CONE_TIP_Y)],
      [NOZZLE, DARK, DUCT], centre=(0, NOZZLE_Z), mat_of=lambda p: (0, 0, 0, 1, 1, 2, 0)[p], recalc=False)
# Liner ribs down the convergent section.
nv, nf = [], []
for k in range(18):
    a = 2 * math.pi * k / 18
    path = [((NOZZLE_RADIUS - 0.02 - 0.285 * y) * math.cos(a), y, NOZZLE_Z + (NOZZLE_RADIUS - 0.02 - 0.285 * y)
             * math.sin(a)) for y in (0.012, 0.19)]
    pv_, pf_ = pipe_mesh(path, 0.004, segments=4)
    nf += [[len(nv) + q for q in f] for f in pf_]
    nv += pv_
detail(mesh_object("NozzleLiner", nv, nf, [NOZZLE], smooth=False))


# ---- Chin intake -----------------------------------------------------------------------------------------
INTAKE_LIP_Y, INTAKE_BACK_Y = 4.05, 3.05
INTAKE_HALF_WIDTH, INTAKE_DEPTH, INTAKE_WALL, INTAKE_N = 0.42, 0.30, 0.025, 2.4
# The duct narrows into the gap between the bays before it climbs, then rises in an S to the engine face, whose floor
# sits above the mouth's roof: no straight sight line through the mouth reaches it.
ENGINE_FACE_Y, ENGINE_FACE = 3.30, (BAY_INNER_X - 0.015, 0.15, -0.09)   # station; half-width, half-height, centre z
DUCT_NARROW_Y, DUCT_CLIMB_Y = 3.72, 3.72
INTAKE_RING = 64
INTAKE_ANGLES = [2 * math.pi * k / INTAKE_RING for k in range(INTAKE_RING)]


def intake_ring(y, inset=0.0):
    u = smoothstep(INTAKE_BACK_Y, INTAKE_LIP_Y - 0.25, y)
    a, _, b, zc = section(y)[:4]
    half_w = INTAKE_HALF_WIDTH * (0.6 + 0.4 * u) - inset
    floor = zc - b - INTAKE_DEPTH * u + inset
    pts = []
    for t in INTAKE_ANGLES:
        c, s = math.cos(t), math.sin(t)
        x = half_w * math.copysign(abs(c) ** (2 / INTAKE_N), c)
        roof, w = bottom_z(x, y), abs(s) ** (2 / INTAKE_N)
        pts.append((x, y, roof + (0.02 - inset) * w if s >= 0 else lerp(roof, min(floor, roof), w)))
    return pts


def duct_ring(y):
    mouth = intake_ring(INTAKE_LIP_Y, INTAKE_WALL)
    fw = smoothstep(INTAKE_LIP_Y - 0.02, DUCT_NARROW_Y, y)
    fz = smoothstep(DUCT_CLIMB_Y, ENGINE_FACE_Y, y)
    fa, fb, fz0 = ENGINE_FACE
    pts = []
    for (x, _, z), t in zip(mouth, INTAKE_ANGLES):
        c, s = math.cos(t), math.sin(t)
        ex = fa * math.copysign(abs(c) ** (2 / INTAKE_N), c)
        ez = fz0 + fb * math.copysign(abs(s) ** (2 / INTAKE_N), s)
        pts.append((lerp(x, ex, fw), y, lerp(z, ez, fz)))
    return pts


DUCT_YS = list(np.linspace(INTAKE_LIP_Y - 0.02, ENGINE_FACE_Y, 12))


def intake():
    """A rounded U under the belly, its duct climbing in an S to a dark engine face with a hub at its centre."""
    steps = 40
    loops = [intake_ring(y) for y in np.linspace(INTAKE_BACK_Y, INTAKE_LIP_Y, steps)]
    loops.append(intake_ring(INTAKE_LIP_Y + 0.012, INTAKE_WALL / 2))
    loops.append(intake_ring(INTAKE_LIP_Y, INTAKE_WALL))
    loops += [duct_ring(y) for y in DUCT_YS]
    fa, fb, fz0 = ENGINE_FACE
    hub = [(0.35 * x, ENGINE_FACE_Y, fz0 + 0.35 * (z - fz0)) for x, _, z in loops[-1]]
    loops.append(hub)
    iv, iface, imat = [], [], []
    for loop in loops:
        iv += loop
    for p in range(len(loops) - 1):
        for k in range(INTAKE_RING):
            k1 = (k + 1) % INTAKE_RING
            iface.append([p * INTAKE_RING + k, (p + 1) * INTAKE_RING + k, (p + 1) * INTAKE_RING + k1, p * INTAKE_RING + k1])
            imat.append(0 if p < steps - 1 else 2 if p <= steps else 1 if p < steps + 4 else 3)
    tip = len(iv)
    iv.append((0.0, ENGINE_FACE_Y + 0.07, fz0))
    base = (len(loops) - 1) * INTAKE_RING
    for k in range(INTAKE_RING):
        iface.append([base + k, tip, base + (k + 1) % INTAKE_RING])
        imat.append(2)
    iface.append(list(range(INTAKE_RING)))
    imat.append(0)
    # Above the bay floors the duct must stay between the bays' inner walls.
    for x, y, z in (v for loop in loops[steps + 2:] for v in loop):
        assert z < -DOOR_BOTTOM - 0.005 or abs(x) <= BAY_INNER_X - 0.01, f"intake duct enters a bay at {x:.3f}, {y:.3f}, {z:.3f}"
    mouth = np.array([(x, min(z, bottom_z(x, INTAKE_LIP_Y))) for x, _, z in intake_ring(INTAKE_LIP_Y, INTAKE_WALL)])
    area = 0.5 * abs(np.dot(mouth[:, 0], np.roll(mouth[:, 1], 1)) - np.dot(mouth[:, 1], np.roll(mouth[:, 0], 1)))
    width, height = 2 * mouth[:, 0].max(), bottom_z(0, INTAKE_LIP_Y) - mouth[:, 1].min()
    print(f"interloper: intake mouth {width:.3f} x {height:.3f} m, area {area:.4f} m2")
    return mesh_object("ChinIntake", iv, iface, [PAINT, DARK, LIP, DUCT], mat_index=imat, recalc=False)


intake()


# ---- Lifting surfaces ------------------------------------------------------------------------------------
def airfoil(chord, thickness, m=18):
    xs = [(1 - math.cos(math.pi * k / m)) / 2 for k in range(m + 1)]
    half = [5 * thickness * (0.2969 * math.sqrt(x) - 0.126 * x - 0.3516 * x * x + 0.2843 * x ** 3 - 0.1036 * x ** 4)
            for x in xs]
    upper = [(-x * chord, h * chord) for x, h in zip(xs, half)]
    lower = [(-x * chord, -h * chord) for x, h in zip(xs, half)][1:-1][::-1]
    return upper + lower


def panel(span, root_chord, tip_chord, sweep, thickness, stations=4):
    """A straight tapered panel with a clipped tip: span along +X from the root, leading edge toward +Y, root
    centred on mid-chord at the origin."""
    pv, pf, loop = [], [], None
    for k in range(stations + 1):
        s = span * k / stations
        chord = lerp(root_chord, tip_chord, k / stations)
        le = root_chord / 2 - sweep * k / stations
        pts = airfoil(chord, thickness)
        loop = len(pts)
        pv += [(s, le + dy, dz) for dy, dz in pts]
    for k in range(stations):
        for p in range(loop):
            p1 = (p + 1) % loop
            pf.append([k * loop + p, k * loop + p1, (k + 1) * loop + p1, (k + 1) * loop + p])
    pf.append(list(reversed(range(loop))))
    pf.append(list(range(stations * loop, (stations + 1) * loop)))
    return pv, pf


def hinge_ring(r0, r1, h, bevel=0.004, segments=40):
    """A bevelled annulus about local Z, as (verts, faces)."""
    prof = [(r0, -h), (r1 - bevel, -h), (r1, bevel - h), (r1, h - bevel), (r1 - bevel, h), (r0, h)]
    v = [(r * math.cos(2 * math.pi * k / segments), r * math.sin(2 * math.pi * k / segments), z)
         for r, z in prof for k in range(segments)]
    f = [[p * segments + k, p * segments + (k + 1) % segments, (p + 1) % len(prof) * segments + (k + 1) % segments,
          (p + 1) % len(prof) * segments + k] for p in range(len(prof)) for k in range(segments)]
    return v, f


# Each wing root carries a steel lug ring round the pivot post; the two rings stack with a bronze thrust washer
# between them, and a flanged retainer, domed cap and castellated nut close the post under the lower wing.
wv, wf = panel(**WING)
rv, rf = hinge_ring(0.041, 0.095, 0.0215)
wing_mats = [0] * len(wf) + [1] * len(rf)
wv, wf = wv + rv, wf + [[len(wv) + q for q in f] for f in rf]
belly_z = section(WING_PIVOT_Y)[3] - section(WING_PIVOT_Y)[2]
wing_r = mesh_object("WingR", wv, wf, [PAINT, HINGE], mat_index=wing_mats)
wing_l = mesh_object("WingL", *mirrored(wv, wf), [PAINT, HINGE], mat_index=wing_mats)
WING_Z = {1: belly_z - 0.025, -1: belly_z - 0.07}
post = lathe("WingPivot", [(0.0, 0.012), (0.04, 0.012), (0.04, -0.0466), (0.1, -0.0466), (0.1, -0.0484),
                           (0.04, -0.0484), (0.04, -0.092), (0.104, -0.092), (0.104, -0.098), (0.1, -0.102),
                           (0.07, -0.102), (0.066, -0.11), (0.056, -0.117), (0.04, -0.122), (0.0, -0.124)],
             [HINGE, BRONZE], segments=48, mat_of=lambda p: 1 if p in (2, 3, 4) else 0)
post.matrix_world = Matrix.Translation((0, WING_PIVOT_Y, belly_z)) @ Matrix.Rotation(math.pi / 2, 4, "X")
post.data.set_sharp_from_angle(angle=math.radians(40))
hv, hf = [], []


def hardware(verts, faces, matrix):
    hf.extend([[len(hv) + q for q in f] for f in faces])
    hv.extend(matrix @ Vector(v) for v in verts)


def hex_prism(r, z0, z1):
    ring = [(r * math.cos(math.pi * k / 3), r * math.sin(math.pi * k / 3)) for k in range(6)]
    return ([(x, y, z0) for x, y in ring] + [(x, y, z1) for x, y in ring],
            [list(range(6)), list(range(11, 5, -1))] + [[k, (k + 1) % 6, 6 + (k + 1) % 6, 6 + k] for k in range(6)])


at_post = Matrix.Translation((0, WING_PIVOT_Y, belly_z))
hardware(*hex_prism(0.026, -0.121, -0.134), at_post)
for k in range(6):
    hardware(*box_mesh(0.012, 0.026, -0.006, 0.006, -0.14, -0.133), at_post @ Matrix.Rotation(math.pi / 3 * k, 4, "Z"))
for k in range(8):
    a = math.pi / 8 + math.pi / 4 * k
    hardware(*hex_prism(0.0075, -0.1015, -0.107), at_post @ Matrix.Translation((0.086 * math.cos(a), 0.086 * math.sin(a), 0)))
hardware(*pipe_mesh([(-0.024, 0, -0.128), (-0.03, 0, -0.1375), (0.03, 0, -0.1375), (0.031, 0, -0.127)], 0.0022,
                    segments=6), at_post @ Matrix.Rotation(math.pi / 6, 4, "Z"))
detail(mesh_object("WingPivotHardware", hv, hf, [HINGE], smooth=False))

fv, ff = panel(**FIN)
fin_r = mesh_object("FinR", fv, ff, [PAINT])
fin_l = mesh_object("FinL", *mirrored(fv, ff), [PAINT])
for surface in (wing_r, wing_l, fin_r, fin_l):
    surface.data.set_sharp_from_angle(angle=math.radians(40))
fin_front, fin_back = FIN_Y + FIN["root_chord"] / 2, FIN_Y - FIN["root_chord"] / 2
FIN_PITCH = math.atan2(top_z(FIN_X, fin_front) - top_z(FIN_X, fin_back), fin_front - fin_back)


# ---- Scythes and rams ------------------------------------------------------------------------------------
def scythe(name):
    nose = 0.55
    prof = [(0.0, 0.0), (0.062, 0.0), (0.072, 0.03), (SCYTHE_RADIUS, 0.12)]
    prof += [(SCYTHE_RADIUS, SCYTHE_LENGTH - nose)]
    rho = (SCYTHE_RADIUS ** 2 + nose ** 2) / (2 * SCYTHE_RADIUS)
    for k in range(1, 13):
        x = nose * (1 - k / 12)
        r = math.sqrt(max(rho ** 2 - (nose - x) ** 2, 0)) + SCYTHE_RADIUS - rho
        prof.append((max(r, 0.0), SCYTHE_LENGTH - x))
    obj = lathe(name, prof, [SCYTHE], segments=40)
    fins = []
    for y0, root, tip_c, sweep in ((1.55, 0.5, 0.12, 0.34), (0.06, 0.34, 0.22, 0.12)):
        for q in range(4):
            a = math.pi / 4 + q * math.pi / 2
            out = Vector((math.cos(a), 0, math.sin(a)))
            side = Vector((-math.sin(a), 0, math.cos(a))) * 0.003
            pts = [out * (SCYTHE_RADIUS - 0.01) + Vector((0, y0 + root, 0)),
                   out * (SCYTHE_RADIUS - 0.01) + Vector((0, y0, 0)),
                   out * SCYTHE_FIN + Vector((0, y0 + root - sweep - tip_c, 0)),
                   out * SCYTHE_FIN + Vector((0, y0 + root - sweep, 0))]
            base = len(fins)
            fins += [p + side for p in pts] + [p - side for p in pts]
            yield_faces.append([base, base + 1, base + 2, base + 3])
            yield_faces.append([base + 7, base + 6, base + 5, base + 4])
            for e in range(4):
                e1 = (e + 1) % 4
                yield_faces.append([base + e, base + 4 + e, base + 4 + e1, base + e1])
    fin_obj = mesh_object(name + "Fins", fins, list(yield_faces), [SCYTHE], smooth=False)
    yield_faces.clear()
    fin_obj.parent = obj
    return obj


yield_faces = []
scythes = {1: scythe("ScytheR"), -1: scythe("ScytheL")}


def tube(name, x0, x1, radius, mats, segments=28):
    """A capped cylinder along X."""
    return lathe(name, [(0.0, x0), (radius, x0), (radius, x1), (0.0, x1)], mats, segments=segments, smooth=False)


def shoe(name):
    arc = SHOE_ARC
    r0, r1, half = SHOE_RADIUS, SHOE_RADIUS + 0.015, 0.08
    sv, sf, steps = [], [], 12
    for k in range(steps + 1):
        a = math.pi - arc + 2 * arc * k / steps
        for r in (r0, r1):
            for y in (-half, half):
                sv.append((r * math.cos(a), y, r * math.sin(a)))
    for k in range(steps):
        b = 4 * k
        sf += [[b, b + 1, b + 5, b + 4], [b + 2, b + 6, b + 7, b + 3], [b, b + 4, b + 6, b + 2], [b + 1, b + 3, b + 7, b + 5]]
    sf += [[0, 2, 3, 1], [4 * steps, 4 * steps + 1, 4 * steps + 3, 4 * steps + 2]]
    return mesh_object(name, sv, sf, [RAM], smooth=False)


rams = []
for side in (1, -1):
    for y in RAM_Y:
        barrel = lathe("RamBarrel", [(0.0, 0.0), (0.05, 0.0), (0.05, 0.008), (0.036, 0.008), (0.036, 0.058),
                                     (0.041, 0.058), (0.041, 0.075), (0.03, 0.075), (0.0, 0.075)], [RAM], segments=28,
                       smooth=False)
        stages = [tube("RamStage", 0.0, 1.0, r, [CHROME]) for r in (0.026, 0.02, 0.014)]
        rams.append((side, y, barrel, stages, shoe("RamShoe")))


def fit_scythe():
    """Tail position (y, z) that sits a Scythe at SCYTHE_PITCH inside its bay with the most room, so it still leaves
    through the door opening on a straight sideways push."""
    obj = scythes[1]
    pts = np.array([v.co[:] for o in (obj, *obj.children) for v in o.data.vertices])
    ys = np.array(YS[I0:I1 + 1])
    door_hi = np.array([rings[i][DOOR_J["r_top"]][2] for i in range(I0, I1 + 1)]) - 0.01
    door_lo = np.array([rings[i][DOOR_J["r_bottom"]][2] for i in range(I0, I1 + 1)]) + 0.01
    sec = np.array([section(y) for y in ys]).T
    x = SCYTHE_X + pts[:, 0]
    assert x.min() >= BAY_INNER_X + 0.01, "Scythe hits the bay inner wall"
    y_rel = pts[:, 1] * math.cos(SCYTHE_PITCH) - pts[:, 2] * math.sin(SCYTHE_PITCH)
    z_rel = pts[:, 1] * math.sin(SCYTHE_PITCH) + pts[:, 2] * math.cos(SCYTHE_PITCH)
    found = None
    for tail_y in np.arange(BAY[0] + 0.02 - y_rel.min(), BAY[1] - 0.02 - y_rel.max() + 1e-9, 0.005):
        y = tail_y + y_rel
        a, t, b, zc, nt, nb, mt, mb = (np.interp(y, ys, row) for row in sec)
        u = (x + SKIN + 0.01) / a
        if u.max() >= 1:
            continue
        top = zc + t * (1 - u ** nt) ** (1 / mt) - SKIN - 0.01
        bottom = zc - b * (1 - u ** nb) ** (1 / mb) + SKIN + 0.01
        lo = (np.maximum(np.interp(y, ys, door_lo), bottom) - z_rel).max()
        hi = (np.minimum(np.interp(y, ys, door_hi), top) - z_rel).min()
        if lo <= hi and (found is None or hi - lo > found[0]):
            found = (hi - lo, tail_y, (lo + hi) / 2)
    assert found, "the Scythe does not fit the bay at SCYTHE_PITCH"
    return found[1], found[2]


SCYTHE_TAIL_Y, SCYTHE_TAIL_Z = fit_scythe()
print(f"interloper: Scythe pitch {math.degrees(SCYTHE_PITCH):.1f} deg nose-up, tail at y {SCYTHE_TAIL_Y:.2f} z {SCYTHE_TAIL_Z:.3f} m")


def scythe_z(y):
    return SCYTHE_TAIL_Z + (y - SCYTHE_TAIL_Y) * math.tan(SCYTHE_PITCH)


def along_x(x0, x1, y, side, z=0.0):
    """Matrix placing a unit-length X-axis part between x0 and x1 (body-side distances) on a flank."""
    m = Matrix.Translation((side * x0, y, z)) @ Matrix.Rotation(-side * math.pi / 2, 4, "Z")
    return m @ Matrix.Diagonal((1, x1 - x0, 1, 1))


# lathe() revolves about Y, so ram parts are built along Y and turned onto X here.
def set_ram(side, y, barrel, stages, shoe_obj, extension):
    contact, z = SCYTHE_X - SHOE_RADIUS + extension, scythe_z(y)
    barrel.matrix_world = Matrix.Translation((side * BAY_INNER_X, y, z)) @ Matrix.Rotation(-side * math.pi / 2, 4, "Z")
    start, rod = BAY_INNER_X + 0.05, contact - (BAY_INNER_X + 0.05)
    for k, st in enumerate(stages):
        a, b = start + rod * k / 3 - (0.01 if k else 0), start + rod * (k + 1) / 3
        st.matrix_world = along_x(a, max(b, a + 0.012), y, side, z)
    shoe_obj.matrix_world = Matrix.Translation((side * (SCYTHE_X + extension), y, z)) @ Matrix.Rotation(
        SCYTHE_PITCH, 4, "X") @ (Matrix.Scale(-1, 4, (1, 0, 0)) if side < 0 else Matrix())


# ---- Bay fill --------------------------------------------------------------------------------------------
# Each bay carries a conformal fuel tank under its ceiling, an avionics rack on the inner wall between and ahead of
# the pushers, a hydraulic accumulator and batteries on the floor, wall frames, looms and lines. All of it sits
# inboard of the Scythe or above and below its fins; check_bay_fill() proves the push-out never meets it.
BAY_YS = np.array(YS[I0:I1 + 1])


def bay_edge(key, y):
    """(x, z) of a door edge at station y, with x inset to the bay liner."""
    j = DOOR_J[key]
    x = np.interp(y, BAY_YS, [rings[i][j][0] for i in range(I0, I1 + 1)]) - SKIN
    return float(x), float(np.interp(y, BAY_YS, [rings[i][j][2] for i in range(I0, I1 + 1)]))


def ceiling(y):
    return bay_edge("r_top", y)[1]


def floor_z(y0, y1=None):
    return max(bay_edge("r_bottom", y)[1] for y in np.linspace(y0, y0 if y1 is None else y1, 6))


def merge(*meshes):
    verts, faces = [], []
    for mv, mf in meshes:
        faces += [[k + len(verts) for k in f] for f in mf]
        verts += [tuple(v) for v in mv]
    return verts, faces


def bay_part(name, mesh, mats, smooth=False):
    for side in (1, -1):
        verts, faces = mesh if side > 0 else mirrored(*mesh)
        detail(mesh_object(f"{name}{'R' if side > 0 else 'L'}", verts, faces, mats, smooth=smooth))


def rounded(points, r=0.02):
    """The path with each inner corner cut back by r on both legs, so a pipe bends instead of pinching."""
    pts = [Vector(p) for p in points]
    out = [pts[0]]
    for a, b, c in zip(pts, pts[1:], pts[2:]):
        out += [b + (a - b).normalized() * min(r, (a - b).length / 2), b + (c - b).normalized() * min(r, (c - b).length / 2)]
    return out + [pts[-1]]


def tank_mesh(y0, y1, x0, x1, bottom, ceiling_gap, scale=1.0, stations=None, segments=32, caps=True):
    cx, half_w = (x0 + x1) / 2, (x1 - x0) / 2
    ys = stations if stations is not None else [(y0 + y1) / 2 + (y1 - y0) / 2 * math.sin(p)
                                                for p in np.linspace(-math.pi / 2, math.pi / 2, 43)[1:-1]]
    tv, tf = [], []
    for y in ys:
        top = ceiling(y) - ceiling_gap
        cz, half_h = (top + bottom) / 2, (top - bottom) / 2
        u = abs(2 * (y - (y0 + y1) / 2) / (y1 - y0))
        s = scale * (1 - min(u, 1.0) ** 6) ** (1 / 6)
        for k in range(segments):
            a = 2 * math.pi * k / segments
            c, d = math.cos(a), math.sin(a)
            z = cz + s * half_h * math.copysign(abs(d) ** 0.5, d)
            tv.append((cx + s * half_w * math.copysign(abs(c) ** 0.5, c), y, min(z, ceiling(y) - 0.001)))
    for k in range(len(ys) - 1):
        for q in range(segments):
            q1 = (q + 1) % segments
            tf.append([k * segments + q, k * segments + q1, (k + 1) * segments + q1, (k + 1) * segments + q])
    if caps:
        for k, y in ((0, y0), (len(ys) - 1, y1)):
            top = ceiling(y) - ceiling_gap
            tv.append((cx, y, (top + bottom) / 2))
            tf += [[len(tv) - 1, k * segments + (q + 1) % segments, k * segments + q] for q in range(segments)]
    return tv, tf


TANK = dict(y0=1.0, y1=3.64, x0=0.15, x1=0.33, bottom=0.215, ceiling_gap=0.008)
FRAME_Y = (0.95, 1.3, 1.75, 2.15, 2.55, 2.95, 3.25, 3.6, 3.95, 4.3)
STRAP_Y = (1.3, 1.75, 2.15, 2.55, 2.95, 3.25)
bay_part("BayFuelTank", tank_mesh(**TANK), [PRIMER], smooth=True)
bay_part("BayTankStraps", merge(*(tank_mesh(**TANK, scale=1.04, stations=(y - 0.014, y + 0.014), caps=False)
                                  for y in STRAP_Y)), [NOZZLE])

frames, bay_solids = [], []
for y in FRAME_Y:
    (xt, zt), (xb, zb) = bay_edge("r_top", y), bay_edge("r_bottom", y)
    frames += [box_mesh(BAY_INNER_X, xt - 0.02, y - 0.011, y + 0.011, zt - 0.008, zt),
               box_mesh(BAY_INNER_X, BAY_INNER_X + 0.01, y - 0.011, y + 0.011, zb, zt),
               box_mesh(BAY_INNER_X, xb - 0.02, y - 0.011, y + 0.011, zb, zb + 0.008)]
    bay_solids.append(frames[-2])
for y in RAM_Y:
    z = SCYTHE_TAIL_Z
    frames.append(box_mesh(BAY_INNER_X - 0.002, BAY_INNER_X + 0.005, y - 0.065, y + 0.065, z - 0.065, z + 0.065))
bay_part("BayFrames", merge(*frames), [RAM])

bolts = [box_mesh(BAY_INNER_X + 0.005, BAY_INNER_X + 0.011, y + dy - 0.006, y + dy + 0.006, SCYTHE_TAIL_Z + dz - 0.006,
                  SCYTHE_TAIL_Z + dz + 0.006) for y in RAM_Y for dy in (-0.052, 0.052) for dz in (-0.052, 0.052)]

# Line-replaceable units: (y start, width in y, depth out from the wall, stacked as two half-height units)
RACK_Z = (-0.03, 0.095)
LRUS = []
for y, widths in ((1.66, (0.2, 0.15, 0.24, 0.12, 0.18, 0.22, 0.14, 0.2)), (3.47, (0.2, 0.26))):
    for k, w in enumerate(widths):
        LRUS.append((y, w, (0.05, 0.042, 0.05, 0.038, 0.046, 0.05, 0.042, 0.046)[k], k in (3, 6)))
        y += w + 0.018
rack, handles, plugs, looms = [], [], [], []
for y0, y1 in ((1.645, 3.265), (3.455, 3.95)):
    for z0, z1 in ((RACK_Z[0] - 0.012, RACK_Z[0]), (RACK_Z[1], RACK_Z[1] + 0.012)):
        rack.append(box_mesh(BAY_INNER_X, BAY_INNER_X + 0.03, y0, y1, z0, z1))
        bay_solids.append(rack[-1])
for y, w, depth, split in LRUS:
    x0, x1 = BAY_INNER_X + 0.008, BAY_INNER_X + 0.008 + depth
    tiers = ((RACK_Z[0], sum(RACK_Z) / 2 - 0.003), (sum(RACK_Z) / 2 + 0.003, RACK_Z[1])) if split else (RACK_Z,)
    for z0, z1 in tiers:
        rack += [box_mesh(x0, x1, y, y + w, z0 + 0.002, z1 - 0.002), box_mesh(x1, x1 + 0.004, y - 0.002, y + w + 0.002, z0, z1)]
        bay_solids.append(rack[-2])
        zh = z1 - 0.018
        handles.append(pipe_mesh(rounded([(x1 + 0.003, y + 0.03, zh), (x1 + 0.012, y + 0.03, zh),
                                          (x1 + 0.012, y + w - 0.03, zh), (x1 + 0.003, y + w - 0.03, zh)], 0.006),
                                 0.0028, segments=6))
        for q in range(1 + int(w > 0.17)):
            py = y + w * (q + 1) / (2 + int(w > 0.17))
            plugs.append(pipe_mesh([(x1 + 0.003, py, z0 + 0.022), (x1 + 0.012, py, z0 + 0.022)], 0.009, segments=12))
            plugs.append(pipe_mesh([(x1 + 0.012, py, z0 + 0.022), (x1 + 0.019, py, z0 + 0.022)], 0.006, segments=10))
    looms.append(pipe_mesh(rounded([(BAY_INNER_X + 0.03, y + w / 2, RACK_Z[1] + 0.012), (BAY_INNER_X + 0.03, y + w / 2, RACK_Z[1] + 0.03),
                                    (BAY_INNER_X + 0.012, y + w / 2, RACK_Z[1] + 0.05), (BAY_INNER_X + 0.012, y + w / 2, 0.255),
                                    (BAY_INNER_X + 0.024, y + w / 2 - 0.03, 0.272)], 0.012), 0.0042, segments=6))

loom_ys = np.linspace(0.93, 4.42, 60)
loom_path = [(BAY_INNER_X + 0.024, y, min(0.272, ceiling(y) - 0.03)) for y in loom_ys]
looms.append(pipe_mesh(loom_path, 0.01, segments=10))
clamps = [box_mesh(BAY_INNER_X, BAY_INNER_X + 0.038, y - 0.007, y + 0.007, z - 0.013, z + 0.013)
          for y in (0.95, *np.arange(1.2, 4.4, 0.26)) for z in [min(0.272, ceiling(y) - 0.03)]]

# Floor: a hydraulic accumulator on two saddles feeding both pushers, a battery pair, a release unit aft and the
# seeker and datalink electronics forward under the Scythe's nose.
BOTTLE = (1.68, 2.24, 0.22, 0.034)
by0, by1, bx, br = BOTTLE
bz = floor_z(by0, by1) + 0.008 + br + 0.004
bottle = lathe("_bottle", [(0.0, 0.0), (br * 0.55, 0.004), (br * 0.9, br * 0.45), (br, br), (br, by1 - by0 - br),
                           (br * 0.9, by1 - by0 - br * 0.45), (br * 0.55, by1 - by0 - 0.004), (0.0, by1 - by0)], [NOZZLE],
               segments=24, smooth=True)
bottle_mesh = ([tuple(Matrix.Translation((bx, by0, bz)) @ v.co) for v in bottle.data.vertices],
               [list(p.vertices) for p in bottle.data.polygons])
bpy.data.objects.remove(bottle)
bay_part("BayAccumulator", bottle_mesh, [NOZZLE], smooth=True)

boxes = []
for y0, y1, x0, x1, h in ((2.35, 2.6, 0.2, 0.33, 0.04), (2.7, 2.95, 0.2, 0.33, 0.04), (1.0, 1.4, 0.2, 0.3, 0.036),
                          (3.98, 4.28, 0.15, 0.31, 0.08)):
    z0 = floor_z(y0, y1) + 0.008
    boxes += [box_mesh(x0, x1, y0, y1, z0, z0 + h - 0.006), box_mesh(x0 - 0.003, x1 + 0.003, y0 - 0.003, y1 + 0.003, z0 + h - 0.006, z0 + h)]
    bay_solids.append(boxes[-2])
for y in (by0 + 0.1, by1 - 0.1):
    z0 = floor_z(y - 0.02, y + 0.02) + 0.008
    boxes.append(box_mesh(bx - 0.04, bx + 0.04, y - 0.02, y + 0.02, z0, bz - br * 0.6))
bay_part("BayBoxes", merge(*boxes, *rack), [AVIONICS])
for y in (2.38, 2.56, 2.73, 2.91):
    z0 = floor_z(y - 0.02, y + 0.02) + 0.048
    plugs.append(pipe_mesh([(0.31, y, z0 - 0.001), (0.31, y, z0 + 0.008)], 0.008, segments=10))
for y in (2.4, 2.92):
    z0 = floor_z(y - 0.02, y + 0.02) + 0.048
    looms.append(pipe_mesh(rounded([(0.31, y, z0 + 0.008), (0.31, y, z0 + 0.012), (0.18, y, z0 + 0.012),
                                    (BAY_INNER_X + 0.012, y, z0 + 0.012), (BAY_INNER_X + 0.012, y, RACK_Z[0] - 0.012)], 0.015),
                           0.0045, segments=6))
bay_part("BayConnectors", merge(*plugs, *bolts), [NOZZLE])
bay_part("BayLooms", merge(*looms), [LOOM], smooth=True)
bay_part("BayClamps", merge(*clamps), [TUBE])

lines = []
for ram_y, toward, end_y in ((RAM_Y[0], 1, by0 + 0.03), (RAM_Y[1], -1, by1 - 0.03)):
    for k, dx in enumerate((0.0, 0.018)):
        rise_y = ram_y + toward * (0.072 + 0.016 * k)
        fz = floor_z(min(rise_y, end_y), max(rise_y, end_y)) + 0.014
        lines.append(pipe_mesh(rounded([(bx - 0.02 + dx, end_y, bz - br * 0.4), (bx - 0.02 + dx, end_y, fz),
                                        (BAY_INNER_X + 0.04 + dx, end_y, fz), (BAY_INNER_X + 0.04 + dx, rise_y, fz),
                                        (BAY_INNER_X + 0.012, rise_y, fz + 0.02), (BAY_INNER_X + 0.012, rise_y, SCYTHE_TAIL_Z - 0.02 + 0.02 * k),
                                        (BAY_INNER_X + 0.045, rise_y, SCYTHE_TAIL_Z - 0.02 + 0.02 * k),
                                        (BAY_INNER_X + 0.045, ram_y + toward * 0.034, SCYTHE_TAIL_Z - 0.02 + 0.02 * k)], 0.014),
                               0.005, segments=8))
fy = TANK["y1"] - 0.2
lines.append(pipe_mesh(rounded([(0.2, fy, TANK["bottom"] + 0.006), (0.2, fy, TANK["bottom"] - 0.02),
                                (BAY_INNER_X + 0.014, fy + 0.05, TANK["bottom"] - 0.02), (BAY_INNER_X + 0.014, fy + 0.05, 0.13),
                                (BAY_INNER_X, fy + 0.05, 0.13)], 0.02), 0.007, segments=8))
bay_part("BayLines", merge(*lines), [TUBE], smooth=True)


# ---- Carriage: suspension lugs and a stand-in pylon --------------------------------------------------------
# Each lug is a forged eye on a base pad, its hole across the body, its top where the rack hooks expect it.
for y in LUG_Y:
    z = top_z(0, y)
    lathe("Lug", [(0.013, -0.01), (0.027, -0.01), (0.027, 0.01), (0.013, 0.01), (0.013, -0.01)], [NOZZLE],
          segments=24, smooth=False).matrix_world = Matrix.Translation((0, y, z + 0.02)) @ Matrix.Rotation(
        -math.pi / 2, 4, "Z")
    base = mesh_object("LugBase", *box_mesh(-0.024, 0.024, y - 0.05, y + 0.05, z - 0.012, z + 0.008), [NOZZLE],
                       smooth=False)
    base.modifiers.new("round", "BEVEL").width = 0.004

pylon_parts = []
pv, pf = [], []
py = np.linspace(1.46, 3.46, 40)
for y in py:
    u = (y - 2.46) / 1.0
    w = 0.075 * math.sqrt(max(1 - u ** 4, 0.0)) + 0.002
    z0 = top_z(0, 2.46) + 0.04
    pv += [(w * math.cos(a), y, z0 + 0.17 + 0.17 * math.copysign(abs(math.sin(a)) ** 0.5, math.sin(a)) * (1 if math.sin(a) > 0 else max(1 - u ** 6, 0.05)))
           for a in (2 * math.pi * k / 32 for k in range(32))]
for k in range(len(py) - 1):
    for p in range(32):
        p1 = (p + 1) % 32
        pf.append([k * 32 + p, k * 32 + p1, (k + 1) * 32 + p1, (k + 1) * 32 + p])
pf += [list(reversed(range(32))), list(range((len(py) - 1) * 32, len(py) * 32))]
pylon_parts.append(mesh_object("PylonStandIn", pv, pf, [PYLON]))
wz = top_z(0, 2.46) + 0.04 + 0.34
wing_slab = mesh_object("AircraftWingStandIn", [(sx * 1.6, y, wz + dz) for sx in (-1, 1) for y in (1.2, 3.7) for dz in (0, 0.07)],
                        [[0, 2, 6, 4], [1, 5, 7, 3], [0, 1, 3, 2], [4, 6, 7, 5], [0, 4, 5, 1], [2, 3, 7, 6]], [PYLON], smooth=False)
bevel = wing_slab.modifiers.new("round", "BEVEL")
bevel.width, bevel.segments = 0.03, 3
pylon_parts.append(wing_slab)


# ---- Skin hardware ---------------------------------------------------------------------------------------
def skin_pad(name, xc, yc, w, l, proud=0.003, mats=(RAM,), steps=4):
    """A thin doubler plate that follows the top skin, its underside buried just below it."""
    xs, ys = np.linspace(xc - w / 2, xc + w / 2, steps), np.linspace(yc - l / 2, yc + l / 2, steps)
    pv = [(x, y, top_z(x, y) + dz) for dz in (proud, -0.004) for y in ys for x in xs]
    g = lambda k, i, j: k * steps * steps + i * steps + j
    pf = []
    for i in range(steps - 1):
        for j in range(steps - 1):
            pf.append([g(0, i, j), g(0, i, j + 1), g(0, i + 1, j + 1), g(0, i + 1, j)])
            pf.append([g(1, i, j), g(1, i + 1, j), g(1, i + 1, j + 1), g(1, i, j + 1)])
    rim = [(0, j) for j in range(steps)] + [(i, steps - 1) for i in range(1, steps)]
    rim += [(steps - 1, j) for j in range(steps - 2, -1, -1)] + [(i, 0) for i in range(steps - 2, 0, -1)]
    for (i, j), (i1, j1) in zip(rim, rim[1:] + rim[:1]):
        pf.append([g(0, i, j), g(1, i, j), g(1, i1, j1), g(0, i1, j1)])
    return detail(mesh_object(name, pv, pf, list(mats), smooth=False))


# Sway-brace pads where the rack's braces bear either side of each lug.
for y in LUG_Y:
    for side in (1, -1):
        skin_pad("SwayBracePad", side * 0.2, y, 0.08, 0.1)

# Datalink blade on the forward spine, lower than the lug eyes.
DATALINK_Y = 3.95
blade = [(DATALINK_Y + 0.07, -0.006), (DATALINK_Y - 0.06, -0.006), (DATALINK_Y - 0.075, 0.042),
         (DATALINK_Y - 0.03, 0.042)]
z0 = top_z(0, DATALINK_Y)
pv = [(x, y, z0 + z) for x in (-0.004, 0.004) for y, z in blade]
detail(mesh_object("DatalinkBlade", pv, [[0, 1, 2, 3], [7, 6, 5, 4]] + [[k, (k + 1) % 4, 4 + (k + 1) % 4, 4 + k]
                                                                       for k in range(4)], [DIELECTRIC], smooth=False))

# SARH rear reference antenna: an aft-looking dielectric blister on the spine ahead of the fins.
ref_path = [(0, y, top_z(0, y) - 0.006) for y in np.linspace(1.12, 1.3, 7)]
rv, rf = pipe_mesh(ref_path, [0.024, 0.026, 0.025, 0.022, 0.017, 0.01, 0.002], segments=16)
centres = [p[2] for p in ref_path for _ in range(16)]
detail(mesh_object("SarhReferenceAntenna", [(x, y, c + 0.6 * (z - c)) for (x, y, z), c in zip(rv, centres)], rf,
                   [DIELECTRIC]))

# Fin hinge fairings: a barrel along each fin's hinge line, wrapping the fin root as it folds.
for side in (1, -1):
    hinge = Vector((side * FIN_X, FIN_Y, top_z(FIN_X, FIN_Y) - 0.008))
    axis = Vector((0, math.cos(FIN_PITCH), math.sin(FIN_PITCH)))
    ts = np.linspace(fin_back - FIN_Y - 0.03, fin_front - FIN_Y + 0.04, 8)
    radii = [0.006, 0.026, 0.032, 0.032, 0.032, 0.032, 0.026, 0.006]
    fv2, ff2 = pipe_mesh([hinge + float(t) * axis for t in ts], radii, segments=20)
    detail(mesh_object("FinHingeFairing", fv2, ff2, [PAINT]))

# Door hinge knuckles ride on each door's hinge axis (its pivot's local Z), so they turn in place as it opens.
for side, top_key, bottom_key in ((1, "r_top", "r_bottom"), (-1, "l_top", "l_bottom")):
    for panel, hinge_j in (("Upper", DOOR_J[top_key]), ("Lower", DOOR_J[bottom_key])):
        door = bpy.data.objects[f"BayDoor{'R' if side > 0 else 'L'}{panel}"]
        h0, _ = door_hinges[door.name]
        near = [YS[i] for i in range(I0, I1 + 1)
                if math.hypot(abs(rings[i][hinge_j][0]) - abs(h0.x), rings[i][hinge_j][2] - h0.z) < 0.006]
        for yc in map(float, np.linspace(near[0] + 0.12, near[-1] - 0.12, 4)):
            kv, kf = pipe_mesh([(0, 0, yc - YS[I0] - 0.05), (0, 0, yc - YS[I0] + 0.05)], 0.011, segments=12)
            knuckle = mesh_object(f"{door.name}Hinge", kv, kf, [NOZZLE])
            knuckle.parent = door


# ---- States ----------------------------------------------------------------------------------------------
def set_state(wings, fins, doors, rams_out, pylon):
    a = lerp(math.pi / 2, WING_SWEEP, wings)
    wing_r.matrix_world = Matrix.Translation((0, WING_PIVOT_Y, WING_Z[1])) @ Matrix.Rotation(-a, 4, "Z")
    wing_l.matrix_world = Matrix.Translation((0, WING_PIVOT_Y, WING_Z[-1])) @ Matrix.Rotation(a, 4, "Z")
    cant = lerp(FIN_STOWED, FIN_CANT, fins)
    for side, obj in ((1, fin_r), (-1, fin_l)):
        hinge = (side * FIN_X, FIN_Y, top_z(FIN_X, FIN_Y) - 0.008)
        obj.matrix_world = (Matrix.Translation(hinge) @ Matrix.Rotation(FIN_PITCH, 4, "X")
                            @ Matrix.Rotation(side * (cant - math.pi / 2), 4, "Y"))
    for door, sign in door_parts:
        travel = LOWER_OPEN if door.name.endswith("Lower") else UPPER_OPEN
        door.matrix_basis = Matrix.Rotation(sign * travel * doors, 4, "Z")
    ext = RAM_STROKE * rams_out
    for side, y, barrel, stages, shoe_obj in rams:
        set_ram(side, y, barrel, stages, shoe_obj, ext)
    for side, obj in scythes.items():
        obj.matrix_world = Matrix.Translation((side * (SCYTHE_X + ext), SCYTHE_TAIL_Y, SCYTHE_TAIL_Z)) @ Matrix.Rotation(
            SCYTHE_PITCH, 4, "X")
    for obj in pylon_parts:
        obj.hide_render = not pylon


FPS, FRAME_COUNT, RELEASE_S = 24, 231, 5.6


def pose_at(t):
    wings = smoothstep(1.0, 2.5, t) - smoothstep(3.4, 4.6, t)
    fins = smoothstep(1.6, 2.8, t)
    doors = smoothstep(3.4, 4.6, t) - smoothstep(7.4, 8.6, t)
    push = smoothstep(5.0, RELEASE_S, t) - smoothstep(6.4, 7.0, t)
    set_state(wings, fins, doors, push, False)
    fall = t - RELEASE_S
    if fall > 0:
        for side, obj in scythes.items():
            obj.matrix_world = Matrix.Translation((
                side * (SCYTHE_X + RAM_STROKE + 1.8 * fall),
                SCYTHE_TAIL_Y - 2 * fall ** 2,
                SCYTHE_TAIL_Z - 4.905 * fall ** 2)) @ Matrix.Rotation(-0.25 * fall, 4, "X")


def world_points(objs):
    """Evaluated vertices of objs in world space, their polygons for a BVH tree, and each polygon's object name."""
    deps = bpy.context.evaluated_depsgraph_get()
    verts, polys, names = [], [], []
    for obj in objs:
        ev = obj.evaluated_get(deps)
        mesh = ev.to_mesh()
        polys += [[len(verts) + k for k in p.vertices] for p in mesh.polygons]
        names += [obj.name] * len(mesh.polygons)
        verts += [obj.matrix_world @ v.co for v in mesh.vertices]
        ev.to_mesh_clear()
    return verts, polys, names


def check_bay_fill(margin=0.004):
    """The fixed hardware must keep clear of every moving part: the doors through their swing, then the ram stages,
    shoes and Scythes along the whole push-out."""
    moving = [o for s in scythes.values() for o in (s, *s.children)]
    moving += [o for _, _, _, stages, shoe_obj in rams for o in (*stages, shoe_obj)] + [d for d, _ in door_parts]
    set_state(wings=True, fins=True, doors=False, rams_out=False, pylon=False)
    bpy.context.view_layer.update()
    fv, fp, fixed_names = world_points(body_detail)
    fixed = BVHTree.FromPolygons(fv, fp)
    for doors, push in [(k / 10, 0.0) for k in range(11)] + [(1.0, k / 31) for k in range(1, 32)]:
        set_state(wings=True, fins=True, doors=doors, rams_out=push, pylon=False)
        bpy.context.view_layer.update()
        verts, polys, names = world_points(moving)
        hits = {(fixed_names[i], names[j]) for i, j in fixed.overlap(BVHTree.FromPolygons(verts, polys))}
        hits |= {(fixed_names[n[2]], "a vertex") for n in (fixed.find_nearest(v, margin) for v in verts) if n[0]}
        assert not hits, f"bay hardware meets a moving part at doors {doors:.1f}, push-out {push:.2f}: {sorted(hits)}"


def check_wing_clearance():
    for frame in range(FRAME_COUNT):
        pose_at(frame / FPS)
        bpy.context.view_layer.update()
        for wing in (wing_r, wing_l):
            door = bpy.data.objects[f"BayDoor{wing.name[-1]}Lower"]
            panel = BVHTree.FromPolygons(*world_points([door, *door.children])[:2])
            surface = BVHTree.FromPolygons(*world_points([wing, *wing.children])[:2])
            assert not surface.overlap(panel), f"{door.name} crosses {wing.name} at frame {frame}"
            payload = scythes[1 if wing == wing_r else -1]
            load = BVHTree.FromPolygons(*world_points([payload, *payload.children])[:2])
            upper = bpy.data.objects[door.name.replace("Lower", "Upper")]
            lid = BVHTree.FromPolygons(*world_points([upper, *upper.children])[:2])
            assert not surface.overlap(lid), f"{upper.name} crosses {wing.name} at frame {frame}"
            for part, tree in ((door, panel), (upper, lid), (wing, surface)):
                assert not load.overlap(tree), f"{payload.name} crosses {part.name} at frame {frame}"
    print(f"interloper: both Scythes, wings and doors clear over {FRAME_COUNT} frames")


check_bay_fill()
check_wing_clearance()


# ---- Report the numbers the renders are judged on ----------------------------------------------------------
mid = [v for v in rings[YS.index(min(YS, key=lambda y: abs(y - 3.0)))]]
WIDTH = max(v[0] for v in mid) - min(v[0] for v in mid)
HEIGHT = max(v[2] for v in mid) - min(v[2] for v in mid)
RATIO = WIDTH / HEIGHT
print(f"interloper: length {LENGTH:.2f} m, section {WIDTH:.3f} x {HEIGHT:.3f} m, ratio {RATIO:.2f}:1")


# ---- Panel skin (renders only) ----------------------------------------------------------------------------
# Panel lines, fasteners and the radome joint drawn into an image over the loft's own surface coordinates: station
# y along it, and s round each ring by arc length, a quarter of the turn per quadrant so the spine sits at s = 0.25,
# the belly at 0.75 and the chines at 0 and 0.5. Each skin vertex carries (cos 2 pi s, y, sin 2 pi s), which
# interpolates smoothly across the seam and rides along with the doors as they open.
def ring_s(ring):
    p = np.array(ring)[:, [0, 2]]
    seg = np.linalg.norm(np.roll(p, -1, axis=0) - p, axis=1)
    s = np.zeros(RING)
    for q in range(4):
        js = range(q * RING // 4, (q + 1) * RING // 4)
        cum = np.concatenate([[0], np.cumsum(seg[list(js)])])
        s[list(js)] = 0.25 * q + 0.25 * cum[:-1] / cum[-1]
    return s


RING_S = [ring_s(r) for r in rings]


def skin_attribute(obj, coords):
    flat = [c for y, s in coords for c in (math.cos(2 * math.pi * s), y, math.sin(2 * math.pi * s))]
    obj.data.attributes.new("skin", "FLOAT_VECTOR", "POINT").data.foreach_set("vector", flat)


body_coords = [(YS[i], RING_S[i][j]) for i in range(len(YS)) for j in range(RING)]
body_coords += [(LENGTH, 0.25)] + [(TAIL_Y, RING_S[0][j]) for j in range(RING)] * 2
assert len(body_coords) == len(body.data.vertices)
skin_attribute(body, body_coords)
for door, _ in door_parts:
    skin_attribute(door, [(YS[i], RING_S[i][j]) for i, j in door_keys[door.name]])

W, H = 4096, 2048
grooves, rivets, tint = (np.zeros((H, W), np.float32) for _ in range(3))
tint += 0.5
mid_ring = np.array(rings[YS.index(min(YS, key=lambda y: abs(y - 3.0)))])[:, [0, 2]]
quarter = [np.linalg.norm(np.diff(mid_ring[q * RING // 4:(q + 1) * RING // 4 + 1], axis=0), axis=1).sum() for q in range(3)]
top_m, bottom_m = 4 * quarter[0], 4 * quarter[2]   # metres of skin per unit s on the upper and lower halves
px_u = lambda y: y / LENGTH * W
px_v = lambda s: s * H
RIVET = np.array([[0.2, 0.6, 0.2], [0.6, 1, 0.6], [0.2, 0.6, 0.2]], np.float32)


def ds(m, s):
    return m / (top_m if (s % 1) < 0.5 else bottom_m)


def rivet(y, s):
    u, v = int(round(px_u(y))), int(round(px_v(s % 1))) % H
    rows = [(v + k) % H for k in (-1, 0, 1)]
    rivets[rows, u - 1:u + 2] = np.maximum(rivets[rows, u - 1:u + 2], RIVET)


def joint(y, s0=0.0, s1=1.0, pitch=0.035):
    u = int(round(px_u(y)))
    rows = np.arange(int(px_v(s0)), int(px_v(s1))) % H
    grooves[rows, u - 1:u + 2] = 1
    s = s0
    while s < s1:
        for off in (-0.012, 0.012):
            rivet(y + off, s)
        s += ds(pitch, s)


def seam(s, y0, y1, pitch=0.035, row=0.012):
    v = int(round(px_v(s % 1))) % H
    grooves[[(v - 1) % H, v, (v + 1) % H], int(px_u(y0)):int(px_u(y1))] = 1
    for y in np.arange(y0 + row, y1 - row / 2, pitch):
        for sign in (-1, 1):
            rivet(y, s + sign * ds(row, s))


def access(y0, y1, s0, s1, shade):
    for y in (y0, y1):
        joint(y, s0, s1)
    for s in (s0, s1):
        seam(s, y0, y1)
    u0, u1, v0, v1 = int(px_u(y0)) + 2, int(px_u(y1)) - 1, int(px_v(s0)) + 2, int(px_v(s1)) - 1
    tint[v0:v1, u0:u1] = shade


def mirror(s0, s1):
    return (0.5 - s1) % 1, (0.5 - s0) % 1


for y in (0.5, BAY[0], BAY[1], 4.72):   # tail cone, bay section ends, radome joint
    joint(y)
SPINE = ds(0.13, 0.25)
for k, (y0, y1) in enumerate([(0.9, 1.08), (1.36, 1.98), (2.16, 2.76), (2.92, 3.5), (3.58, 3.86), (4.06, 4.52)]):
    access(y0, y1, 0.25 - SPINE, 0.25 + SPINE, 0.47 + 0.02 * (k % 3))
door_top = np.interp(YS[I0:I1 + 1], YS[I0:I1 + 1], [RING_S[i][DOOR_J["r_top"]] for i in range(I0, I1 + 1)])
door_bottom = [RING_S[i][DOOR_J["r_bottom"]] for i in range(I0, I1 + 1)]
s_top, s_bottom = float(min(door_top)), float(max(door_bottom))
for y0, y1 in ((1.0, 2.0), (2.2, 3.3), (3.5, 4.3)):
    for lo, hi in ((s_top + ds(0.03, 0.2), 0.25 - SPINE - ds(0.02, 0.2)), (s_bottom + ds(0.03, 0.9), 1 - ds(0.03, 0.9))):
        if hi - lo > ds(0.06, lo):
            for a, b in ((lo, hi), mirror(lo, hi)):
                access(y0, y1, a, b, 0.53)
BELLY = ds(0.14, 0.75)
for y0, y1 in ((1.0, 2.3), (2.9, 4.1)):
    access(y0, y1, 0.75 - BELLY, 0.75 + BELLY, 0.46)
for q in range(4):
    access(0.56, 0.82, q * 0.25 + ds(0.05, q * 0.25 + 0.1), (q + 1) * 0.25 - ds(0.05, q * 0.25 + 0.1), 0.52)
# Door fastener rows: just inside the hinge and keyed edges and the chine seam.
for i in range(I0 + 2, I1 - 1, 2):
    y = YS[i]
    for s in (RING_S[i][DOOR_J["r_top"]] - ds(0.014, 0.1), ds(0.014, 0.1), 1 - ds(0.014, 0.9),
              RING_S[i][DOOR_J["r_bottom"]] + ds(0.014, 0.9)):
        rivet(y, s)
        rivet(y, 0.5 - s)
# Fuel filler cap beside the spine.
cap_u, cap_v = px_u(2.46), px_v(0.25 + SPINE + ds(0.07, 0.2))
yy, xx = np.mgrid[0:H, 0:W]
ring_px = np.abs(np.hypot((xx - cap_u) * (LENGTH / W), (yy - cap_v) * (top_m / H)) - 0.035) < 0.002
grooves[ring_px] = 1
del yy, xx


def soften(a):
    return (a + np.roll(a, 1, 0) + np.roll(a, -1, 0) + np.roll(a, 1, 1) + np.roll(a, -1, 1)) / 5


pixels = np.stack([soften(grooves), soften(rivets), tint, np.ones_like(tint)], axis=-1)
skin_image = bpy.data.images.new("skin_panels", W, H, alpha=False)
skin_image.colorspace_settings.name = "Non-Color"   # set before the pixels: it regenerates the buffer
skin_image.pixels.foreach_set(np.clip(pixels, 0, 1).astype(np.float32).ravel())
skin_image.filepath_raw = os.path.join(OUT, "skin_panels.png")
skin_image.file_format = "PNG"
skin_image.save()
skin_image.source = "FILE"
skin_image.pack()
del pixels, grooves, rivets, tint

# Stencils: words set in Blender's own font, triangulated and rasterised into a second skin image holding ink colour
# and coverage. Each stencil reads upright for someone standing on its side, or nose-up from above or below.
ink = np.zeros((H, W, 4), np.float32)
WHITE, RED, AMBER = (0.75, 0.75, 0.71), (0.55, 0.05, 0.035), (0.75, 0.55, 0.08)
READING = {"right": ((1, 0), (0, 1)), "left": ((-1, 0), (0, -1)), "spine": ((0, -1), (1, 0)), "belly": ((0, -1), (1, 0))}


def glyph_outline(text):
    curve = bpy.data.curves.new("stencil", "FONT")
    curve.body, curve.align_x, curve.space_line = text, "CENTER", 1.35
    obj = bpy.data.objects.new("stencil", curve)
    scene.collection.objects.link(obj)
    bpy.context.view_layer.update()
    mesh = obj.evaluated_get(bpy.context.evaluated_depsgraph_get()).to_mesh()
    bm = bmesh.new()
    bm.from_mesh(mesh)
    bmesh.ops.triangulate(bm, faces=bm.faces)
    tris = np.array([[(v.co.x, v.co.y) for v in f.verts] for f in bm.faces])
    bm.free()
    obj.to_mesh_clear()
    bpy.data.objects.remove(obj)
    bpy.data.curves.remove(curve)
    return tris


CAP_HEIGHT = glyph_outline("H")[..., 1].max()


def glyphs(text, height):
    """Triangles of text in metres, centred, its capitals height tall."""
    tris = glyph_outline(text) * (height / CAP_HEIGHT)
    lo, hi = tris.reshape(-1, 2).min(0), tris.reshape(-1, 2).max(0)
    return tris - [(lo[0] + hi[0]) / 2, (lo[1] + hi[1]) / 2]


def outline(w, h, line):
    """Triangles of a rectangular frame w by h with its bars line thick."""
    bars = [(-w / 2, -h / 2, w / 2, -h / 2 + line), (-w / 2, h / 2 - line, w / 2, h / 2),
            (-w / 2, -h / 2, -w / 2 + line, h / 2), (w / 2 - line, -h / 2, w / 2, h / 2)]
    return np.array([t for x0, y0, x1, y1 in bars for t in (((x0, y0), (x1, y0), (x1, y1)), ((x0, y0), (x1, y1), (x0, y1)))])


def disc(r0, r1, n=32):
    a = [2 * math.pi * k / n for k in range(n + 1)]
    ring = [((r0 * math.cos(p), r0 * math.sin(p)), (r1 * math.cos(p), r1 * math.sin(p))) for p in a]
    return np.array([t for (i0, o0), (i1, o1) in zip(ring, ring[1:]) for t in ((i0, o0, o1), (i0, o1, i1))])


def stencil(tris, y, s, facing, color, ss=4):
    """Rasterise local triangles (metres, x reading right, y up) onto the skin round (y, s)."""
    (ry, rs), (uy, us) = READING[facing]
    m_per_s = top_m if (s % 1) < 0.5 else bottom_m
    u = px_u(y + ry * tris[..., 0] + uy * tris[..., 1])
    v = px_v(s + (rs * tris[..., 0] + us * tris[..., 1]) / m_per_s)
    u0, v0 = int(math.floor(u.min())), int(math.floor(v.min()))
    w, h = int(math.ceil(u.max())) - u0 + 1, int(math.ceil(v.max())) - v0 + 1
    hit = np.zeros((h * ss, w * ss), bool)
    gu, gv = (u - u0) * ss - 0.5, (v - v0) * ss - 0.5
    for (ax, bx, cx), (ay, by, cy) in zip(gu, gv):
        x0, x1 = max(int(min(ax, bx, cx)), 0), min(int(max(ax, bx, cx)) + 2, w * ss)
        y0, y1 = max(int(min(ay, by, cy)), 0), min(int(max(ay, by, cy)) + 2, h * ss)
        yy, xx = np.mgrid[y0:y1, x0:x1]
        e = [(qx - px) * (yy - py) - (qy - py) * (xx - px) for (px, py), (qx, qy) in
             (((ax, ay), (bx, by)), ((bx, by), (cx, cy)), ((cx, cy), (ax, ay)))]
        inside = ((e[0] >= 0) & (e[1] >= 0) & (e[2] >= 0)) | ((e[0] <= 0) & (e[1] <= 0) & (e[2] <= 0))
        hit[y0:y1, x0:x1] |= inside
    cover = hit.reshape(h, ss, w, ss).mean(axis=(1, 3))
    rows, cols = np.arange(v0, v0 + h)[:, None] % H, np.arange(u0, u0 + w)[None, :]
    patch = ink[rows, cols]
    patch[..., :3] = patch[..., :3] * (1 - cover[..., None]) + np.array(color) * cover[..., None]
    patch[..., 3] = np.maximum(patch[..., 3], cover)
    ink[rows, cols] = patch


def label(text, y, s, facing, height, color=WHITE, frame=None):
    tris = glyphs(text, height)
    if frame:
        span = tris.reshape(-1, 2)
        w, h = np.ptp(span[:, 0]) + 2.4 * height, np.ptp(span[:, 1]) + 1.6 * height
        tris = np.concatenate([tris, outline(w, h, frame)])
    stencil(tris, y, s, facing, color)


DOOR_MID = ds(0.15, 0.1)
for side, facing in ((1, "right"), (-1, "left")):
    flip = (lambda s: s % 1) if side > 0 else (lambda s: (0.5 - s) % 1)
    label("LRMC-2 INTERLOPER", 2.75, flip(DOOR_MID), facing, 0.05)
    label("BAANISH ARMORY  S/N 0001  LOT 01", 2.75, flip(DOOR_MID - ds(0.075, 0.1)), facing, 0.022)
    label("CAUTION\nBAY DOOR AND EJECTOR RAMS\nKEEP CLEAR WHEN ARMED", 1.45,
          flip(-ds(0.09, 0.9)), facing, 0.02, AMBER, frame=0.004)
    label("DANGER  INTAKE", 4.2, flip(-ds(0.06, 0.9)), facing, 0.032, RED, frame=0.005)
    label("DANGER  EXHAUST", 0.62, flip(ds(0.09, 0.1)), facing, 0.03, RED, frame=0.005)
for y in (1.62, 3.2, 4.3):
    label("NO STEP", y, 0.25, "spine", 0.04)
for y, sign in zip(LUG_Y, (-1, 1)):
    label("HOIST", y + sign * 0.11, 0.25, "spine", 0.022)
label("FUEL  JP-10\nGROUND BEFORE REFUELING", 2.46 + 0.17, 0.25 + SPINE + ds(0.07, 0.2), "left", 0.018)
for y in (1.25, 4.3):
    stencil(disc(0.022, 0.03), y, 0.75, "belly", WHITE)
    label("JACK POINT", y - 0.07, 0.75, "belly", 0.02)
stencil_image = bpy.data.images.new("skin_stencils", W, H, alpha=True)
stencil_image.colorspace_settings.name = "Non-Color"
stencil_image.alpha_mode = "CHANNEL_PACKED"
stencil_image.pixels.foreach_set(ink.ravel())
stencil_image.filepath_raw = os.path.join(OUT, "skin_stencils.png")
stencil_image.file_format = "PNG"
stencil_image.save()
stencil_image.source = "FILE"
stencil_image.pack()
del ink

PANELS = material("paint_panels", (0.2, 0.215, 0.235), roughness=0.42)
skin_nodes, skin_links = PANELS.node_tree.nodes, PANELS.node_tree.links


def node_op(kind, a, b=None, vector=False):
    n = skin_nodes.new("ShaderNodeVectorMath" if vector else "ShaderNodeMath")
    n.operation = kind
    for k, v in enumerate((a, b)):
        if v is None:
            continue
        if isinstance(v, bpy.types.NodeSocket):
            skin_links.new(v, n.inputs[3 if vector and kind == "SCALE" and k == 1 else k])
        else:
            n.inputs[3 if vector and kind == "SCALE" and k == 1 else k].default_value = v
    return n.outputs["Vector" if vector else "Value"]


skin_attr = skin_nodes.new("ShaderNodeAttribute")
skin_attr.attribute_name = "skin"
skin_xyz = skin_nodes.new("ShaderNodeSeparateXYZ")
skin_links.new(skin_attr.outputs["Vector"], skin_xyz.inputs[0])
skin_uv = skin_nodes.new("ShaderNodeCombineXYZ")
skin_links.new(node_op("DIVIDE", skin_xyz.outputs["Y"], LENGTH), skin_uv.inputs[0])
skin_links.new(node_op("FRACT", node_op("ADD", node_op("DIVIDE", node_op("ARCTAN2", skin_xyz.outputs["Z"], skin_xyz.outputs["X"]), 2 * math.pi), 1.0)),
          skin_uv.inputs[1])
skin_tex = skin_nodes.new("ShaderNodeTexImage")
skin_tex.image, skin_tex.interpolation = skin_image, "Linear"
skin_links.new(skin_uv.outputs[0], skin_tex.inputs["Vector"])
skin_rgb = skin_nodes.new("ShaderNodeSeparateColor")
skin_links.new(skin_tex.outputs["Color"], skin_rgb.inputs[0])
groove, fastener, shade = skin_rgb.outputs
radome = node_op("GREATER_THAN", skin_xyz.outputs["Y"], 4.72)
paint_rgb = node_op("ADD", node_op("SCALE", (0.04, 0.012, -0.03), radome, vector=True), (0.2, 0.215, 0.235), vector=True)
lightness = node_op("ADD", node_op("ADD", node_op("MULTIPLY", groove, -0.7), node_op("MULTIPLY", shade, 0.6)), node_op("MULTIPLY", fastener, 0.2))
bsdf = skin_nodes["Principled BSDF"]
stencil_tex = skin_nodes.new("ShaderNodeTexImage")
stencil_tex.image, stencil_tex.interpolation = stencil_image, "Linear"
skin_links.new(skin_uv.outputs[0], stencil_tex.inputs["Vector"])
painted = skin_nodes.new("ShaderNodeMix")
painted.data_type = "RGBA"
skin_links.new(stencil_tex.outputs["Alpha"], painted.inputs["Factor"])
skin_links.new(node_op("SCALE", paint_rgb, node_op("ADD", lightness, 0.7), vector=True), painted.inputs["A"])
skin_links.new(stencil_tex.outputs["Color"], painted.inputs["B"])
skin_links.new(painted.outputs["Result"], bsdf.inputs["Base Color"])
skin_links.new(node_op("ADD", node_op("MULTIPLY", groove, 0.2), node_op("SUBTRACT", 0.42, node_op("MULTIPLY", radome, 0.08))), bsdf.inputs["Roughness"])
skin_bump = skin_nodes.new("ShaderNodeBump")
skin_bump.inputs["Strength"].default_value = 1.0
skin_bump.inputs["Distance"].default_value = 0.0015
skin_links.new(node_op("SUBTRACT", node_op("MULTIPLY", fastener, 0.5), groove), skin_bump.inputs["Height"])
skin_links.new(skin_bump.outputs["Normal"], bsdf.inputs["Normal"])
for obj in [body] + [door for door, _ in door_parts]:
    obj.data.materials[0] = PANELS


# ---- Renders ---------------------------------------------------------------------------------------------
SAMPLES = int(args[1]) if len(args) > 1 else 128
SCALE = 100 if len(args) < 3 else int(args[2])
scene.render.engine = "CYCLES"
enable_cycles_gpu(scene)
scene.cycles.samples = SAMPLES
scene.cycles.use_denoising = True
scene.render.resolution_percentage = SCALE
scene.view_settings.view_transform = "AgX"
world = bpy.data.worlds.new("sky")
scene.world = world
world.use_nodes = True if world.node_tree is None else world.use_nodes
SKY = world.node_tree.nodes["Background"]

sun = bpy.data.objects.new("Sun", bpy.data.lights.new("Sun", "SUN"))
sun.data.energy = 3.2
sun.data.angle = math.radians(4)
sun.rotation_euler = (math.radians(40), math.radians(-25), math.radians(150))
scene.collection.objects.link(sun)
fill = bpy.data.objects.new("Fill", bpy.data.lights.new("Fill", "SUN"))
fill.data.energy = 0.8
fill.rotation_euler = (math.radians(120), math.radians(30), math.radians(-30))
scene.collection.objects.link(fill)


def look(name, loc, target, lens=50, ortho=0.0, rotation=None):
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
    return cam


def shoot(name, res):
    scene.render.resolution_x, scene.render.resolution_y = res
    scene.render.filepath = os.path.join(OUT, f"{name}.png")
    bpy.ops.render.render(write_still=True)
    return scene.render.filepath


def backdrop(color, strength):
    SKY.inputs["Color"].default_value = (*color, 1)
    SKY.inputs["Strength"].default_value = strength


# ---- Stills ----------------------------------------------------------------------------------------------
backdrop((0.42, 0.5, 0.6), 0.9)
set_state(wings=True, fins=True, doors=False, rams_out=False, pylon=False)
look("cam_flight", (-5.5, 9.8, -7.8), (0, 2.4, -0.1))
shoot("1-flight-three-quarter", (1920, 1080))

set_state(wings=False, fins=True, doors=True, rams_out=True, pylon=False)
look("cam_release", (-7.4, 7.1, 1.2), (-0.3, 2.35, 0.0))
shoot("2-release", (1920, 1080))

set_state(wings=False, fins=False, doors=False, rams_out=False, pylon=True)
look("cam_pylon", (6.4, 9.1, -1.7), (0, 2.35, 0.15))
shoot("3-stowed-on-pylon", (1920, 1080))

set_state(wings=False, fins=True, doors=True, rams_out=False, pylon=False)
look("cam_bay", (-1.9, 3.3, 0.42), (-0.24, 2.45, 0.02), lens=28)
shoot("5-bay-loaded", (1920, 1080))
for obj in (o for s in scythes.values() for o in (s, *s.children)):
    obj.hide_render = True
shoot("6-bay-empty", (1920, 1080))
for obj in (o for s in scythes.values() for o in (s, *s.children)):
    obj.hide_render = False

set_state(wings=False, fins=True, doors=False, rams_out=False, pylon=False)
look("cam_top", (1.7, 4.9, 1.6), (0.0, 2.7, 0.25), lens=35)
shoot("7-top-close-up", (1920, 1080))

set_state(wings=True, fins=True, doors=False, rams_out=False, pylon=False)
look("cam_hinge", (-1.0, 3.6, -1.2), (0.0, 2.6, belly_z - 0.07), lens=50)
shoot("8-wing-hinge", (1920, 1080))
set_state(wings=False, fins=True, doors=False, rams_out=False, pylon=False)
look("cam_markings", (3.1, 2.65, -0.45), (0.0, 2.65, -0.05), lens=24)
shoot("9-markings", (1920, 1080))
set_state(wings=True, fins=True, doors=False, rams_out=False, pylon=False)
look("cam_intake", (1.5, 5.6, -0.95), (0.0, 3.95, -0.33), lens=35)
shoot("10-intake", (1920, 1080))


# ---- Orthographic sheet ------------------------------------------------------------------------------------
annotations = []
FACING = {"front": (math.pi / 2, 0, math.pi), "side": (math.pi / 2, 0, math.pi / 2), "top": (0, 0, math.pi / 2)}


def bar(view, p0, p1, width=0.014):
    p0, p1 = Vector(p0), Vector(p1)
    d = p1 - p0
    obj = lathe("Dim", [(0.0, 0.0), (width / 2, 0.0), (width / 2, d.length), (0.0, d.length)], [INK], segments=8,
                smooth=False)
    obj.matrix_world = Matrix.Translation(p0) @ d.to_track_quat("Y", "Z").to_matrix().to_4x4()
    annotations.append((view, obj))


def dimension(view, p0, p1, tick):
    bar(view, p0, p1)
    for p in (p0, p1):
        bar(view, Vector(p) - Vector(tick), Vector(p) + Vector(tick))


def text(view, body, loc, size=0.13, align="CENTER"):
    curve = bpy.data.curves.new("Note", "FONT")
    curve.body = body
    curve.size = size
    curve.align_x = align
    curve.align_y = "CENTER"
    curve.materials.append(INK)
    obj = bpy.data.objects.new("Note", curve)
    obj.location = loc
    obj.rotation_euler = FACING[view]
    scene.collection.objects.link(obj)
    annotations.append((view, obj))


mid_y = YS[min(range(len(YS)), key=lambda i: abs(YS[i] - 3.0))]
z_lo, z_hi = min(v[2] for v in mid), max(v[2] for v in mid)
yf = LENGTH + 0.6
dimension("front", (HALF_WIDTH, yf, z_lo - 0.42), (-HALF_WIDTH, yf, z_lo - 0.42), (0, 0, 0.05))
text("front", f"width {WIDTH:.2f} m", (0, yf, z_lo - 0.6))
dimension("front", (HALF_WIDTH + 0.3, yf, z_lo), (HALF_WIDTH + 0.3, yf, z_hi), (0.05, 0, 0))
text("front", f"height\n{HEIGHT:.2f} m", (HALF_WIDTH + 0.62, yf, (z_lo + z_hi) / 2))
text("front", f"section {RATIO:.2f} : 1\n(width : height at {mid_y:.1f} m from the tail)", (0, yf, 1.25), size=0.12)
dimension("side", (1.6, 0.0, z_lo - 0.55), (1.6, LENGTH, z_lo - 0.55), (0, 0, 0.06))
text("side", f"length {LENGTH:.2f} m", (1.6, LENGTH / 2, z_lo - 0.78), size=0.17)
set_state(wings=True, fins=True, doors=False, rams_out=False, pylon=False)
bpy.context.view_layer.update()
SPAN = 2 * max((wing_r.matrix_world @ v.co).x for v in wing_r.data.vertices)
dimension("top", (-SPAN / 2, 1.1, 2.0), (SPAN / 2, 1.1, 2.0), (0, 0.06, 0))
text("top", f"span {SPAN:.2f} m, wings out", (-SPAN / 2 - 0.22, 1.1, 2.0), size=0.17)

backdrop((1.0, 1.0, 1.0), 1.0)
scene.view_settings.view_transform = "Standard"
set_state(wings=True, fins=True, doors=False, rams_out=False, pylon=False)
views = []
for name, loc, scale, res in (("side", (25, 2.5, -0.25), 7.0, (1800, 900)),
                              ("top", (0, 2.5, 25), 7.0, (1800, 1350)),
                              ("front", (0, LENGTH + 20, 0.2), 3.5, (900, 900))):
    for view, obj in annotations:
        obj.hide_render = view != name
    look(f"cam_{name}", loc, None, ortho=scale, rotation=FACING[name])
    views.append(shoot(f"_ortho-{name}", res))
for _, obj in annotations:
    obj.hide_render = True

w = 1800 * SCALE // 100
images = [bpy.data.images.load(path) for path in views]
sheet = np.ones((sum(img.size[1] for img in images), w, 4), dtype=np.float32)
row_top = sheet.shape[0]
for img, path in zip(images, views):
    iw, ih = img.size
    row_top -= ih
    x0 = (w - iw) // 2
    sheet[row_top:row_top + ih, x0:x0 + iw] = np.array(img.pixels[:], dtype=np.float32).reshape(ih, iw, 4)
    bpy.data.images.remove(img)
    os.remove(path)
out = bpy.data.images.new("ortho", w, sheet.shape[0], alpha=True)
out.pixels[:] = sheet.ravel()
out.filepath_raw = os.path.join(OUT, "4-ortho-sheet.png")
out.file_format = "PNG"
out.save()

set_state(wings=True, fins=True, doors=False, rams_out=False, pylon=False)
bpy.ops.wm.save_as_mainfile(filepath=os.path.join(OUT, "lrmc2.blend"))
print(f"interloper: span {SPAN:.2f} m with the wings out, renders in {OUT}")

"""Build the LRMC-2 Interloper blockout in Blender and render review images.

Run: blender --background --factory-startup --python art/source/lrmc2/build_lrmc2.py -- <output_dir>

The Interloper is an air-launched carrier for two AAM-29 Scythes. Its body is a lifting body with a flat belly
and a crowned top, lofted from superellipse sections so it renders smooth at any distance. A chin intake feeds
a centreline turbojet. Each flank has a bay holding one Scythe, stowed slightly nose-up, behind a clamshell door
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

sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "lance"))
from cycles_gpu import enable_cycles_gpu  # noqa: E402

LENGTH = 6.0          # nozzle exit to nose tip
TAIL_Y = 0.06         # the body ends here; the nozzle lip sticks out behind it
HALF_WIDTH = 0.62
TOP = 0.42            # domed crown above the chine line
BOTTOM = 0.26         # broad flat belly below it
N_TOP, N_BOTTOM = 2.2, 3.6   # across-the-section exponents: domed top, flat belly
M_TOP, M_BOTTOM = 1.8, 1.8   # below 2 the top and belly meet in a soft chine instead of a round flank
NOSE_START = 4.1      # planform ogive, so the nose spans the full width
CROWN_START = 3.8     # the top line starts down earlier, for a pointed side profile
CHIN_START = 4.8
NOSE_BLUNT = 0.3      # share of an elliptical nose blended into the ogive, rounding the tip
TIP_Z = -0.06         # the tip sits a little below the flank line, lifting-body style
TAIL_START = 1.5
TAIL_SECTION = (0.27, 0.22, 0.21)   # half-width, top, bottom where the body meets the nozzle
NOZZLE_RADIUS = 0.165
NOZZLE_Z = 0.1        # the exhaust sits above the chine line, so the aft belly sweeps up into it

BAY = (1.25, 5.0)     # each flank bay and its door run between these stations
DOOR_TOP, DOOR_BOTTOM = 0.32, 0.20   # doors cover the flank between z = -DOOR_BOTTOM and +DOOR_TOP
SKIN = 0.012
BAY_INNER_X = 0.11
DOOR_OPEN = math.radians(100)

SCYTHE_LENGTH = 3.65  # stock-size stand-in: 3.65 m, 160 mm body, X fins about 0.44 m tip to tip
SCYTHE_RADIUS = 0.08
SCYTHE_FIN = 0.22
SCYTHE_X = 0.29
RAM_Y = (1.95, 3.8)
RAM_STROKE = 0.62

WING_PIVOT_Y = 3.1
WING = dict(span=1.75, root_chord=0.52, tip_chord=0.3, sweep=0.12, thickness=0.08, tip_round=0.14)
WING_SWEEP = math.radians(20)
FIN = dict(span=0.55, root_chord=0.75, tip_chord=0.3, sweep=0.38, thickness=0.07, tip_round=0.08)
FIN_X, FIN_Y = 0.13, 0.5
FIN_CANT, FIN_STOWED = math.radians(35), math.radians(100)
LUG_Y = (2.55, 3.31)   # 30 in suspension lugs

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
    ys += list(np.linspace(BAY[1], 5.6, 34))[1:]
    ys += [LENGTH - (LENGTH - 5.6) * (1 - u) ** 1.6 for u in np.linspace(0, 1, 46)[1:-1]][0:]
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
for side, top_key, bottom_key in ((1, "r_top", "r_bottom"), (-1, "l_top", "l_bottom")):
    for panel, hinge_j in (("Upper", DOOR_J[top_key]), ("Lower", DOOR_J[bottom_key])):
        h0, h1 = Vector(rings[I0][hinge_j]), Vector(rings[I1][hinge_j])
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

# Bay liners: walls from each door edge in to the bay's inner wall, plus end walls.
for side in (1, -1):
    top_j = DOOR_J["r_top" if side > 0 else "l_top"]
    bottom_j = DOOR_J["r_bottom" if side > 0 else "l_bottom"]
    inset = lambda v: (v[0] - side * SKIN, v[1], v[2])
    lverts, lfaces = [], []
    for i in range(I0, I1 + 1):
        pt, pb = inset(rings[i][top_j]), inset(rings[i][bottom_j])
        lverts += [pt, (side * BAY_INNER_X, pt[1], pt[2]), (side * BAY_INNER_X, pb[1], pb[2]), pb]
    for k in range(I1 - I0):
        for e in range(3):
            a, b = 4 * k + e, 4 * k + e + 1
            lfaces.append([a, b, b + 4, a + 4])
    for i, base in ((I0, 0), (I1, 4 * (I1 - I0))):
        js = range(bottom_j, top_j + 1) if side < 0 else [j % RING for j in range(bottom_j - RING, top_j + 1)]
        arc = [len(lverts) + k for k in range(len(js))]
        lverts += [inset(rings[i][j]) for j in js]
        lfaces.append(arc + [base + 1, base + 2] if side > 0 else arc + [base + 2, base + 1])
    mesh_object(f"Bay{'R' if side > 0 else 'L'}", lverts, lfaces, [DARK], smooth=False)


# ---- Lathed parts ----------------------------------------------------------------------------------------
def lathe(name, profile, mats, segments=64, centre=(0.0, 0.0), mat_of=None, smooth=True):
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
    obj = mesh_object(name, lv, lf, mats, smooth=smooth, mat_index=li if mat_of else None)
    bm = bmesh.new()
    bm.from_mesh(obj.data)
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-6)
    bm.to_mesh(obj.data)
    bm.free()
    return obj


lathe("Nozzle", [(NOZZLE_RADIUS + 0.004, TAIL_Y + 0.05), (NOZZLE_RADIUS + 0.004, TAIL_Y), (NOZZLE_RADIUS, 0.0),
                 (NOZZLE_RADIUS - 0.018, 0.0), (0.135, 0.2), (0.125, 0.42), (0.0, 0.42)], [NOZZLE], centre=(0, NOZZLE_Z))
lathe("TailCone", [(0.0, 0.09), (0.03, 0.12), (0.07, 0.24), (0.075, 0.42)], [NOZZLE], centre=(0, NOZZLE_Z))


# ---- Chin intake -----------------------------------------------------------------------------------------
def intake():
    lip_y, back_y, duct_y = 4.6, 3.3, 4.2
    top = section(lip_y)[3] - section(lip_y)[2] + 0.035
    n = 2.6
    steps = 40
    ring_n = 48
    angles = [2 * math.pi * k / ring_n for k in range(ring_n)]

    def ring(y, scale=1.0):
        u = smoothstep(back_y, lip_y - 0.25, y)
        belly = section(y)[3] - section(y)[2]
        bottom = belly - 0.2 * u
        half_w = 0.27 * (0.45 + 0.55 * u) * scale
        mid, half_h = (top + bottom) / 2, (top - bottom) / 2 * scale
        return [(half_w * math.copysign(abs(math.cos(a)) ** (2 / n), math.cos(a)), y,
                 mid + half_h * math.copysign(abs(math.sin(a)) ** (2 / n), math.sin(a))) for a in angles]

    loops = [ring(y) for y in np.linspace(back_y, lip_y, steps)]
    loops.append(ring(lip_y + 0.012, 0.94))
    loops.append(ring(lip_y, 0.86))
    duct = [ring(y, 0.86 - 0.08 * (lip_y - y) / (lip_y - duct_y)) for y in np.linspace(lip_y - 0.02, duct_y, 8)]
    loops += duct
    iv, iface, imat = [], [], []
    for loop in loops:
        iv += loop
    for p in range(len(loops) - 1):
        for k in range(ring_n):
            k1 = (k + 1) % ring_n
            iface.append([p * ring_n + k, p * ring_n + k1, (p + 1) * ring_n + k1, (p + 1) * ring_n + k])
            imat.append(1 if p >= steps + 1 else 0)
    iface.append(list(range((len(loops) - 1) * ring_n, len(loops) * ring_n)))
    imat.append(1)
    iface.append(list(reversed(range(ring_n))))
    imat.append(0)
    mouth = np.array([(x, z) for x, _, z in ring(lip_y, 0.86)])
    area = 0.5 * abs(np.dot(mouth[:, 0], np.roll(mouth[:, 1], 1)) - np.dot(mouth[:, 1], np.roll(mouth[:, 0], 1)))
    print(f"interloper: intake mouth {2 * mouth[:, 0].max():.3f} x {np.ptp(mouth[:, 1]):.3f} m, area {area:.4f} m2")
    return mesh_object("ChinIntake", iv, iface, [PAINT, DARK], mat_index=imat)


intake()


# ---- Lifting surfaces ------------------------------------------------------------------------------------
def airfoil(chord, thickness, m=18):
    xs = [(1 - math.cos(math.pi * k / m)) / 2 for k in range(m + 1)]
    half = [5 * thickness * (0.2969 * math.sqrt(x) - 0.126 * x - 0.3516 * x * x + 0.2843 * x ** 3 - 0.1036 * x ** 4)
            for x in xs]
    upper = [(-x * chord, h * chord) for x, h in zip(xs, half)]
    lower = [(-x * chord, -h * chord) for x, h in zip(xs, half)][1:-1][::-1]
    return upper + lower


def panel(span, root_chord, tip_chord, sweep, thickness, tip_round, stations=30):
    """A tapered panel with a rounded tip: span along +X from the root, leading edge toward +Y, root centred on
    mid-chord at the origin."""
    pv, pf, loop = [], [], None
    for k in range(stations + 1):
        s = (span - 0.003) * math.sin(math.pi / 2 * k / stations)
        full = lerp(root_chord, tip_chord, s / span)
        over = s - (span - tip_round)
        f = math.sqrt(max(1 - (over / tip_round) ** 2, 0.0)) if over > 0 else 1.0
        chord = max(full * f, 0.004)
        le = root_chord / 2 - sweep * s / span - (full - chord) / 2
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


wv, wf = panel(**WING)
belly_z = section(WING_PIVOT_Y)[3] - section(WING_PIVOT_Y)[2]
wing_r = mesh_object("WingR", wv, wf, [PAINT])
wing_l = mesh_object("WingL", *mirrored(wv, wf), [PAINT])
WING_Z = {1: belly_z - 0.025, -1: belly_z - 0.07}
lathe("WingPivot", [(0.0, -0.035), (0.075, -0.035), (0.075, 0.035), (0.0, 0.035)], [NOZZLE], segments=40,
      smooth=False).matrix_world = Matrix.Translation((0, WING_PIVOT_Y, belly_z - 0.035)) @ Matrix.Rotation(
    math.pi / 2, 4, "X")

fv, ff = panel(**FIN)
fin_r = mesh_object("FinR", fv, ff, [PAINT])
fin_l = mesh_object("FinL", *mirrored(fv, ff), [PAINT])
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
    arc = math.radians(55)
    r0, r1, half = SCYTHE_RADIUS + 0.003, SCYTHE_RADIUS + 0.018, 0.08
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
        barrel = tube("RamBarrel", 0.0, 0.07, 0.036, [RAM])
        stages = [tube("RamStage", 0.0, 1.0, r, [CHROME]) for r in (0.026, 0.02, 0.014)]
        rams.append((side, y, barrel, stages, shoe("RamShoe")))


def fit_scythe():
    """Steepest nose-up pitch at which a Scythe sits inside its bay and still leaves through the door opening on a
    straight sideways push, trying fin rolls from + to X. Returns the pitch, the roll and the tail position (y, z)."""
    obj = scythes[1]
    unrolled = np.array([v.co[:] for o in (obj, *obj.children) for v in o.data.vertices])
    ys = np.array(YS[I0:I1 + 1])
    door_hi = np.array([rings[i][DOOR_J["r_top"]][2] for i in range(I0, I1 + 1)]) - 0.01
    door_lo = np.array([rings[i][DOOR_J["r_bottom"]][2] for i in range(I0, I1 + 1)]) + 0.01
    sec = np.array([section(y) for y in ys]).T
    best = None
    for roll, deg in ((r, d) for r in np.radians(np.arange(-45, 1, 5)) for d in np.arange(0.0, 20.0, 0.1)):
        pts = unrolled @ np.array(Matrix.Rotation(roll, 3, "Y")).T
        x = SCYTHE_X + pts[:, 0]
        if x.min() < BAY_INNER_X + 0.01:
            continue
        th = math.radians(deg)
        y_rel = pts[:, 1] * math.cos(th) - pts[:, 2] * math.sin(th)
        z_rel = pts[:, 1] * math.sin(th) + pts[:, 2] * math.cos(th)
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
        if found and (best is None or th > best[0]):
            best = (th, roll, found[1], found[2])
    assert best, "no Scythe pitch fits the bay"
    return best


SCYTHE_PITCH, SCYTHE_ROLL, SCYTHE_TAIL_Y, SCYTHE_TAIL_Z = fit_scythe()
print(f"interloper: Scythe pitch {math.degrees(SCYTHE_PITCH):.1f} deg nose-up, fin roll {math.degrees(SCYTHE_ROLL):.0f} deg, "
      f"tail at y {SCYTHE_TAIL_Y:.2f} z {SCYTHE_TAIL_Z:.3f} m")


def scythe_z(y):
    return SCYTHE_TAIL_Z + (y - SCYTHE_TAIL_Y) * math.tan(SCYTHE_PITCH)


def along_x(x0, x1, y, side, z=0.0):
    """Matrix placing a unit-length X-axis part between x0 and x1 (body-side distances) on a flank."""
    m = Matrix.Translation((side * x0, y, z)) @ Matrix.Rotation(-side * math.pi / 2, 4, "Z")
    return m @ Matrix.Diagonal((1, x1 - x0, 1, 1))


# lathe() revolves about Y, so ram parts are built along Y and turned onto X here.
def set_ram(side, y, barrel, stages, shoe_obj, extension):
    contact, z = SCYTHE_X - SCYTHE_RADIUS + extension, scythe_z(y)
    barrel.matrix_world = Matrix.Translation((side * BAY_INNER_X, y, z)) @ Matrix.Rotation(-side * math.pi / 2, 4, "Z")
    start, rod = BAY_INNER_X + 0.05, contact - (BAY_INNER_X + 0.05)
    for k, st in enumerate(stages):
        a, b = start + rod * k / 3 - (0.01 if k else 0), start + rod * (k + 1) / 3
        st.matrix_world = along_x(a, max(b, a + 0.012), y, side, z)
    shoe_obj.matrix_world = Matrix.Translation((side * (SCYTHE_X + extension), y, z)) @ Matrix.Rotation(
        SCYTHE_PITCH, 4, "X") @ (Matrix.Scale(-1, 4, (1, 0, 0)) if side < 0 else Matrix())


# ---- Carriage: suspension lugs and a stand-in pylon --------------------------------------------------------
for y in LUG_Y:
    z = top_z(0, y)
    lathe("Lug", [(0.0, -0.02), (0.035, -0.02), (0.035, 0.02), (0.0, 0.02)], [NOZZLE], segments=24,
          smooth=False).matrix_world = Matrix.Translation((0, y, z + 0.012)) @ Matrix.Rotation(math.pi / 2, 4, "Y")

pylon_parts = []
pv, pf = [], []
py = np.linspace(1.85, 4.05, 40)
for y in py:
    u = (y - 2.95) / 1.1
    w = 0.075 * math.sqrt(max(1 - u ** 4, 0.0)) + 0.002
    z0 = top_z(0, 2.93) + 0.04
    pv += [(w * math.cos(a), y, z0 + 0.17 + 0.17 * math.copysign(abs(math.sin(a)) ** 0.5, math.sin(a)) * (1 if math.sin(a) > 0 else max(1 - u ** 6, 0.05)))
           for a in (2 * math.pi * k / 32 for k in range(32))]
for k in range(len(py) - 1):
    for p in range(32):
        p1 = (p + 1) % 32
        pf.append([k * 32 + p, k * 32 + p1, (k + 1) * 32 + p1, (k + 1) * 32 + p])
pf += [list(reversed(range(32))), list(range((len(py) - 1) * 32, len(py) * 32))]
pylon_parts.append(mesh_object("PylonStandIn", pv, pf, [PYLON]))
wz = top_z(0, 2.93) + 0.04 + 0.34
wing_slab = mesh_object("AircraftWingStandIn", [(sx * 1.6, y, wz + dz) for sx in (-1, 1) for y in (1.7, 4.2) for dz in (0, 0.07)],
                        [[0, 2, 6, 4], [1, 5, 7, 3], [0, 1, 3, 2], [4, 6, 7, 5], [0, 4, 5, 1], [2, 3, 7, 6]], [PYLON], smooth=False)
bevel = wing_slab.modifiers.new("round", "BEVEL")
bevel.width, bevel.segments = 0.03, 3
pylon_parts.append(wing_slab)


# ---- States ----------------------------------------------------------------------------------------------
def set_state(wings, fins, doors, rams_out, pylon):
    a = WING_SWEEP if wings else math.pi / 2
    wing_r.matrix_world = Matrix.Translation((0, WING_PIVOT_Y, WING_Z[1])) @ Matrix.Rotation(-a, 4, "Z")
    wing_l.matrix_world = Matrix.Translation((0, WING_PIVOT_Y, WING_Z[-1])) @ Matrix.Rotation(a, 4, "Z")
    cant = FIN_CANT if fins else FIN_STOWED
    for side, obj in ((1, fin_r), (-1, fin_l)):
        hinge = (side * FIN_X, FIN_Y, top_z(FIN_X, FIN_Y) - 0.008)
        obj.matrix_world = (Matrix.Translation(hinge) @ Matrix.Rotation(FIN_PITCH, 4, "X")
                            @ Matrix.Rotation(side * (cant - math.pi / 2), 4, "Y"))
    for door, sign in door_parts:
        door.matrix_basis = Matrix.Rotation(sign * DOOR_OPEN if doors else 0.0, 4, "Z")
    ext = RAM_STROKE if rams_out else 0.0
    for side, y, barrel, stages, shoe_obj in rams:
        set_ram(side, y, barrel, stages, shoe_obj, ext)
    for side, obj in scythes.items():
        obj.matrix_world = Matrix.Translation((side * (SCYTHE_X + ext), SCYTHE_TAIL_Y, SCYTHE_TAIL_Z)) @ Matrix.Rotation(
            SCYTHE_PITCH, 4, "X") @ Matrix.Rotation(side * SCYTHE_ROLL, 4, "Y")
    for obj in pylon_parts:
        obj.hide_render = not pylon


# ---- Report the numbers the renders are judged on ----------------------------------------------------------
mid = [v for v in rings[YS.index(min(YS, key=lambda y: abs(y - 3.0)))]]
WIDTH = max(v[0] for v in mid) - min(v[0] for v in mid)
HEIGHT = max(v[2] for v in mid) - min(v[2] for v in mid)
RATIO = WIDTH / HEIGHT
print(f"interloper: length {LENGTH:.2f} m, section {WIDTH:.3f} x {HEIGHT:.3f} m, ratio {RATIO:.2f}:1")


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


backdrop((0.42, 0.5, 0.6), 0.9)
set_state(wings=True, fins=True, doors=False, rams_out=False, pylon=False)
look("cam_flight", (-5.5, 10.3, -7.8), (0, 2.9, -0.1))
shoot("1-flight-three-quarter", (1920, 1080))

set_state(wings=True, fins=True, doors=True, rams_out=True, pylon=False)
look("cam_release", (-7.4, 7.6, 1.2), (-0.3, 2.85, 0.0))
shoot("2-release", (1920, 1080))

set_state(wings=False, fins=False, doors=False, rams_out=False, pylon=True)
look("cam_pylon", (6.4, 9.6, -1.7), (0, 2.85, 0.15))
shoot("3-stowed-on-pylon", (1920, 1080))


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
SPAN = 2 * max((wing_r.matrix_world @ Vector(c)).x for c in wing_r.bound_box)
dimension("top", (-SPAN / 2, 1.6, 2.0), (SPAN / 2, 1.6, 2.0), (0, 0.06, 0))
text("top", f"span {SPAN:.2f} m, wings out", (-SPAN / 2 - 0.22, 1.6, 2.0), size=0.17)

backdrop((1.0, 1.0, 1.0), 1.0)
scene.view_settings.view_transform = "Standard"
set_state(wings=True, fins=True, doors=False, rams_out=False, pylon=False)
views = []
for name, loc, scale, res in (("side", (25, 3.0, -0.25), 7.0, (1800, 900)),
                              ("top", (0, 3.0, 25), 7.0, (1800, 900)),
                              ("front", (0, LENGTH + 20, 0.2), 3.5, (900, 900))):
    for view, obj in annotations:
        obj.hide_render = view != name
    look(f"cam_{name}", loc, None, ortho=scale, rotation=FACING[name])
    views.append(shoot(f"_ortho-{name}", res))
for _, obj in annotations:
    obj.hide_render = True

w = 1800 * SCALE // 100
h = 900 * SCALE // 100
sheet = np.ones((3 * h, w, 4), dtype=np.float32)
for row, path in enumerate(views):
    img = bpy.data.images.load(path)
    iw, ih = img.size
    px = np.array(img.pixels[:], dtype=np.float32).reshape(ih, iw, 4)
    x0 = (w - iw) // 2
    sheet[(2 - row) * h:(2 - row) * h + ih, x0:x0 + iw] = px
    bpy.data.images.remove(img)
    os.remove(path)
out = bpy.data.images.new("ortho", w, 3 * h, alpha=True)
out.pixels[:] = sheet.ravel()
out.filepath_raw = os.path.join(OUT, "4-ortho-sheet.png")
out.file_format = "PNG"
out.save()

set_state(wings=True, fins=True, doors=False, rams_out=False, pylon=False)
bpy.ops.wm.save_as_mainfile(filepath=os.path.join(OUT, "lrmc2.blend"))
print(f"interloper: span {SPAN:.2f} m with the wings out, renders in {OUT}")

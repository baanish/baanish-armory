"""Build the Lance rocket in Blender and save it as lance.blend for export_lance_meshes.py and bake_lance.py.

Run: blender --background --factory-startup --python art/source/lance/build_lance.py -- <output_dir>

Lance is a 12-sided low-poly body in sections, with a 24-sided nozzle and boat-tail where its round silhouette
shows, laid out on its own atlas (lance.png, from lance_paint.py) in the APKWS style: olive drab motor and body, a
black joint band, a yellow warhead band, a white stencil on one motor casing, dark nozzle and penetrator tip, and
dark glass laser windows. lance_shape.ATLAS places each strip.
The rocket points along +Y with the nozzle exit at Y=0. Units are meters.
"""
import math
import os
import sys

import bmesh
import bpy

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from lance_shape import (ATLAS, BOATTAIL, FIN_ROOT, FIN_SPAN, FIN_THICKNESS, FIN_TIP, NOZZLE,  # noqa: E402
                         NOZZLE_BELL, NOZZLE_LIP, NOZZLE_THROAT, RADIUS, TIP_LENGTH, TIP_Y, WINDOW_WIDTH, body_layout, ogive)

OUT = sys.argv[sys.argv.index("--") + 1]
os.makedirs(OUT, exist_ok=True)
bpy.ops.wm.read_factory_settings(use_empty=True)

SIDES = 12


def rect_strip(u0, v0, u1, v1):
    """UV for (s, t) over an atlas rectangle: t runs along u (the body's length), s runs along v (half a ring)."""
    return lambda s, t: (u0 + t * (u1 - u0), v0 + s * (v1 - v0))


STRIPS = {name: rect_strip(*rect) for name, rect in ATLAS.items()}
OPTICS_UV = tuple((a + b) / 2 for a, b in zip(ATLAS["glass"][:2], ATLAS["glass"][2:]))

verts, faces, face_uvs, face_smooth = [], [], [], []


def on_body(r, a):
    """The radius at angle a of the 12-sided body ring through radius r, so a finer ring can meet it without a gap."""
    step = math.tau / SIDES
    return r * math.cos(step / 2) / math.cos((a % step) - step / 2)


def lathe(profile, strip, flip=False, sides=SIDES, meets_body=False):
    """Revolve (radius, y) rings into a section; UVs repeat per half ring, the stencil strip's once round.
    meets_body lays the last ring on the 12-sided body's outline."""
    uv = STRIPS[strip]
    half = sides if strip == "motor_stencil" else sides // 2
    base = len(verts)
    y_back, y_front = profile[0][1], profile[-1][1]
    for j, (r, y) in enumerate(profile):
        for k in range(sides):
            a = math.tau * k / sides
            radius = on_body(r, a) if meets_body and j == len(profile) - 1 else r
            verts.append((radius * math.cos(a), y, radius * math.sin(a)))
    for j in range(len(profile) - 1):
        for k in range(sides):
            side = k // half
            loop = ((j, k), (j, k + 1), (j + 1, k + 1), (j + 1, k))
            faces.append([base + jj * sides + kk % sides for jj, kk in loop])
            uvs = []
            for jj, kk in loop:
                t = (profile[jj][1] - y_back) / (y_front - y_back)
                uvs.append(uv((kk - side * half) / half, 1 - t if flip else t))
            face_uvs.append(uvs)
            face_smooth.append(True)


def cap(radius, y, strip, sides=SIDES):
    """A flat disk facing backward, mapped onto a flat strip."""
    uv = STRIPS[strip]
    center = len(verts)
    verts.append((0, y, 0))
    for k in range(sides):
        a = math.tau * k / sides
        verts.append((radius * math.cos(a), y, radius * math.sin(a)))
    for k in range(sides):
        ring = [center + 1 + k, center + 1 + (k + 1) % sides]
        faces.append([center, *ring])
        face_uvs.append([uv(0.5 + 0.5 * verts[i][0] / radius, 0.5 + 0.5 * verts[i][2] / radius)
                         for i in (center, *ring)])
        face_smooth.append(False)


def fin(index, root=FIN_ROOT, tip=FIN_TIP, span=FIN_SPAN, thickness=FIN_THICKNESS):
    """A small clipped-delta tail fin: a flat plate with thin edges."""
    uv = STRIPS["fin"]
    outline = [(root[0], 0.0), (root[1], 0.0), (tip[1], span), (tip[0], span)]
    angle = math.tau * index / 4 + math.pi / 4
    c, s = math.cos(angle), math.sin(angle)
    base = len(verts)
    for side in (1, -1):
        for y, h in outline:
            r, w = RADIUS - 0.002 + h, side * thickness / 2
            verts.append((r * c - w * s, y, r * s + w * c))
    coords = [((y - root[0]) / (root[1] - root[0]), h / span) for y, h in outline]
    top, bottom = list(range(base, base + 4)), list(range(base + 4, base + 8))
    for loop in (top, bottom[::-1]):
        faces.append(loop)
        face_uvs.append([uv(*coords[(i - base) % 4]) for i in loop])
        face_smooth.append(False)
    for a in range(4):
        b = (a + 1) % 4
        faces.append([top[a], bottom[a], bottom[b], top[b]])
        face_uvs.append([uv(*coords[a]), uv(*coords[a]), uv(*coords[b]), uv(*coords[b])])
        face_smooth.append(False)


# Motor end: an exposed nozzle bell with a dark throat, then a short boat-tail.
# The body is built from its own tail at Y=0, then everything moves forward by NOZZLE so the exit sits at Y=0.
lathe(NOZZLE_BELL, "nozzle", sides=2 * SIDES)
lathe(NOZZLE_LIP, "nozzle", sides=2 * SIDES)
lathe(NOZZLE_THROAT, "nozzle", flip=True, sides=2 * SIDES)
cap(NOZZLE_THROAT[-1][0], NOZZLE_THROAT[-1][1], "throat", sides=2 * SIDES)
lathe(BOATTAIL, "aft", sides=2 * SIDES, meets_body=True)

layout, y, window_y = body_layout()
for strip, back, front, flip in layout:
    lathe([(RADIUS, back), (RADIUS, front)], strip, flip)

# Long tangent-ogive nose in the warhead's olive, ending in a dark penetrator tip.
nose_length = TIP_Y - y
stations = [y + (nose_length - TIP_LENGTH) * i / 6 for i in range(7)]
lathe([(ogive(TIP_Y - s, nose_length), s) for s in stations], "warhead", flip=True)
tip_stations = [stations[-1] + TIP_LENGTH * i / 3 for i in range(4)]
lathe([(max(ogive(TIP_Y - s, nose_length), 0.0004), s) for s in tip_stations], "tip")

first_fin_face = len(faces)
for i in range(4):
    fin(i)


def laser_window(index, y0, y1, width=WINDOW_WIDTH, height=0.0012):
    """A long raised window on a flat face of the 12-sided body, between two fins."""
    angle = math.tau * (index * 3 + 0.5) / SIDES
    normal = (math.cos(angle), math.sin(angle))
    side = (-normal[1], normal[0])
    apothem = RADIUS * math.cos(math.pi / SIDES)
    base = len(verts)
    for h in (0.0, height):
        for y, w in ((y0, -1), (y1, -1), (y1, 1), (y0, 1)):
            d = apothem + h
            verts.append((normal[0] * d + side[0] * w * width / 2, y, normal[1] * d + side[1] * w * width / 2))
    top = [base + 4, base + 5, base + 6, base + 7]
    loops = [top] + [[base + a, base + (a + 1) % 4, base + 4 + (a + 1) % 4, base + 4 + a] for a in range(4)]
    for loop in loops:
        faces.append(loop)
        face_uvs.append([OPTICS_UV] * 4)
        face_smooth.append(False)


first_window_face = len(faces)
for i in range(4):
    laser_window(i, *window_y)

mesh = bpy.data.meshes.new("lance")
mesh.from_pydata([(x, y + NOZZLE, z) for x, y, z in verts], [], faces)
uv_layer = mesh.uv_layers.new(name="UVMap")
for poly, uvs, smooth in zip(mesh.polygons, face_uvs, face_smooth):
    poly.use_smooth = smooth
    for loop_index, coord in zip(poly.loop_indices, uvs):
        uv_layer.data[loop_index].uv = coord
# Each section is its own unwelded ring set, so orienting them one by one can turn a lone ring (such as the
# nozzle lip) inward. Orient a welded copy of the whole shell instead, where outward is unambiguous, and flip
# the matching faces here. The game's materials are single-sided, so a flipped face is a hole.
bm = bmesh.new()
bm.from_mesh(mesh)
welded = bm.copy()
bmesh.ops.remove_doubles(welded, verts=welded.verts, dist=1e-5)
bmesh.ops.recalc_face_normals(welded, faces=welded.faces)
if len(welded.faces) != len(bm.faces):
    raise RuntimeError("welding the shell merged faces; section rings no longer line up")
bm.normal_update()
welded.normal_update()
bmesh.ops.reverse_faces(bm, faces=[f for f, w in zip(bm.faces, welded.faces) if f.normal.dot(w.normal) < 0])
welded.free()
bm.to_mesh(mesh)
bm.free()
print(f"lance mesh: {len(mesh.vertices)} vertices, {sum(len(p.vertices) - 2 for p in mesh.polygons)} triangles")

lance = bpy.data.objects.new("Lance", mesh)
bpy.context.collection.objects.link(lance)

# The carried round has its fins folded away inside the pod.
folded = mesh.copy()
folded.name = "lance_folded"
bm = bmesh.new()
bm.from_mesh(folded)
bm.faces.ensure_lookup_table()
bmesh.ops.delete(bm, geom=[bm.faces[i] for i in range(first_fin_face, first_window_face)], context="FACES")
bm.to_mesh(folded)
bm.free()
lance_folded = bpy.data.objects.new("LanceFolded", folded)
lance_folded.hide_render = True  # it shares the flight round's place, so it would occlude that round's bake
bpy.context.collection.objects.link(lance_folded)

bpy.ops.wm.save_as_mainfile(filepath=os.path.join(OUT, "lance.blend"))

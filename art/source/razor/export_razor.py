"""Export the Razor airframe's mesh levels and its deployment and release animation.

Run: blender --background --factory-startup --python art/source/razor/export_razor.py -- <output_dir>
Writes interloper.json in Unity axes for Lrmc2ModelImport, and copies the finished pylon adapter's three detail levels beside
it. Each part is one node on its own pivot, and each carrier kind's paint (paint_razor.py) fits the same UVs.
"""

import json
import math
import shutil
import sys
from pathlib import Path

import bmesh
import bpy
import numpy as np
from mathutils import Matrix, Vector

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE))
sys.dont_write_bytecode = True
import razor_atlas as atlas
from razor_shape import RACKS, RAM_Y, SEAT_Y, STAGES, WING_Y, Razor, smooth, stage_mesh

OUT = Path(sys.argv[sys.argv.index("--") + 1]).resolve()
ROOT = "LRMC2_Interloper"
FPS, FRAMES = 24, 231
# Detail level: the share of triangles kept, and the small or enclosed parts left out.
LEVELS = [
    (1, ()),
    (0.30, ("Link", "Bearing", "Guides", "Sleeve")),
    (0.07, ("Link", "Bearing", "Guides", "Sleeve", "Pivot", "Barrels", "Cover")),
]
SWAP = Matrix(((1, 0, 0, 0), (0, 0, 1, 0), (0, 1, 0, 0), (0, 0, 0, 1)))

shape = Razor().build()


def pose_at(t):
    """The clip: wings drop, swing and seat, fins open, the doors open round the push-out and close again."""
    drop, swing, seat = smooth(0.84, 1.0, t), smooth(1.0, 2.5, t), smooth(2.5, 2.78, t)
    return dict(
        wings=0.25 * drop + 0.59 * swing + 0.16 * seat,
        fins=smooth(1.6, 2.8, t),
        doors=smooth(3.4, 4.6, t) - smooth(7.4, 8.6, t),
        push=smooth(5.0, 5.6, t) - smooth(6.4, 7.0, t),
    )


def pivot(name, v):
    if name in ("Body", "Bays"):
        return np.zeros(3)
    if name in shape.hinge:
        return shape.hinge[name][0]
    if name.startswith(("Wing", "Fin")):
        return shape.matrix(name)[:3, 3]
    if name in ("Pivot", "Sleeve"):
        return np.array([0, WING_Y, v[:, 2].max()])
    return (v.min(0) + v.max(0)) / 2


def tidy(mesh, name):
    """Weld, orient and shade a part. Creases stay hard, and the body stays smooth only along its length."""
    bm = bmesh.new()
    bm.from_mesh(mesh)
    bmesh.ops.remove_doubles(bm, verts=list(bm.verts), dist=1e-6)
    bmesh.ops.dissolve_degenerate(bm, edges=list(bm.edges), dist=1e-8)
    bmesh.ops.recalc_face_normals(bm, faces=list(bm.faces))
    bm.normal_update()
    if name == "Body" and sum(f.normal.z * f.calc_area() for f in bm.faces if f.calc_center_median().z > 0.36) < 0:
        bmesh.ops.reverse_faces(bm, faces=list(bm.faces))
    if name == "Bays":
        for side in (-1, 1):
            faces = [f for f in bm.faces if f.calc_center_median().x * side > 0]
            if sum(f.normal.z * f.calc_area() for f in faces if f.calc_center_median().z < -0.15) < 0:
                bmesh.ops.reverse_faces(bm, faces=faces)
    bm.normal_update()
    if name in ("Body", "Pivot", "Sleeve", "Fittings") or name.startswith(("Fin", "Wing", "Bearing", "Barrels", "BayDoor", "Stage")):
        crease = math.radians({"Body": 14, "Fittings": 32}.get(name, 23))
        for face in bm.faces:
            face.smooth = True
        for edge in bm.edges:
            along = abs((edge.verts[0].co - edge.verts[1].co).normalized().y)
            edge.smooth = edge.is_manifold and edge.calc_face_angle() < crease and (name != "Body" or along < 0.15)
    bm.to_mesh(mesh)
    bm.free()
    mesh.update()


def make_mesh(name, origin, points, polygons, colors):
    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata([tuple(Vector(p) - origin) for p in points], [], polygons)
    used = list(dict.fromkeys(colors))
    for key in used:
        mesh.materials.append(materials[key])
    mesh.polygons.foreach_set("material_index", [used.index(key) for key in colors])
    tidy(mesh, name)
    mesh.calc_loop_triangles()
    return mesh


def surface(name, key, center, normal):
    """The atlas region or swatch a face takes."""
    (x, y, z), (nx, ny, nz) = center, normal
    if name == "Fittings":
        return "metal" if key == "lid" and x * nx <= 0 else key
    if name == "Bays":
        if abs(nx) > 0.99 and abs(x) < 0.012:
            return "wall"
        if abs(ny) > 0.99 and abs(x) < 0.3:
            return "end"
        if abs(nz) > 0.9 and abs(x) < 0.3:
            return "deck"
        return "lining"
    if name == "Body" and key == "grey":
        if y < 0.117 and (abs(ny) > 0.48 or ny < 0 and z < -0.01 and abs(x) < 0.35 and z > -0.198):
            return "hot" if y < 0.02 else "aft"
        if y > 4.927 and (abs(ny) > 0.54 or abs(x) < 0.17 and -0.124 < z < -0.048):
            return "intake"
        if abs(nx) > 0.73:
            return "lining" if x * nx < 0 and z < -0.17 else "sideR" if x >= 0 else "sideL"
        if nz > 0.45 and z > -0.08:
            return "top"
        if nz < -0.55:
            return "bottom"
        return "edge" if z < -0.18 else "grey"
    if name == "Body":
        return key
    if name.startswith("BayDoor"):
        return ("sideR" if x > 0 else "sideL") if x * nx > 0.15 else "door" if x * nx < -0.14 else "seal"
    if name.startswith(("Wing", "Fin")):
        return name[:-1] if abs(nz) > 0.42 else "grey"
    if name == "Cover":
        return "Cover" if abs(nz) > 0.42 else "grey"
    if name in ("Pivot", "Sleeve"):
        return "metal" if abs(nz) < 0.45 else "edge"
    if name.startswith("Stage"):
        return "metal" if abs(x) >= 0.95 else "rod"
    if name.startswith("Shoes") and x * nx > 0:
        return "shoe"
    if name.startswith("Barrels") and x * nx > 0:
        return "flange"
    return "metal"


def bay_point(key, name, point, center):
    x, y, z = point
    if key == "wall":
        a, b = (y - 0.8) / 3.85, (0.35 - z) / 0.56
    elif key == "door":
        edge = shape.edge(y, 1 if name.endswith("Upper") else -1)[2]
        split = shape.edge(y, 0)[2]
        a, b = (y - 0.76) / 3.94, (edge - z) / (edge - split)
    elif key == "deck":
        a, b = abs((y / 0.4) % 2 - 1), abs(x) / 0.42
    elif key == "end":
        a, b = abs(x) / 0.46, (0.32 - z) / 0.54
    elif key == "lid":
        lo, hi = next((lo, hi) for lo, hi in RACKS if lo < center.y < hi)
        a, b = (y - lo) / (hi - lo), (0.073 - z) / 0.157
    else:
        width, height = (0.14, 0.10) if key == "shoe" else (0.14, 0.14)
        a = 0.5 + (y - min(RAM_Y, key=lambda ram: abs(center.y - ram))) / width
        b = 0.5 + (shape.seat[1] - z) / height
    u, v, w, h = atlas.BAY_TILES[key]
    return u + w * a, v + h * b


def reduce(mesh, name, share):
    if share == 1 or len(mesh.loop_triangles) < 60:
        return mesh
    obj = bpy.data.objects.new("reduce", mesh.copy())
    bpy.context.scene.collection.objects.link(obj)
    flat = obj.modifiers.new("Flat", "DECIMATE")
    flat.decimate_type = "DISSOLVE"
    flat.angle_limit = math.radians(2 if share > 0.1 else 6)
    flat.delimit = {"MATERIAL"}
    obj.modifiers.new("Triangles", "TRIANGULATE")
    bpy.context.view_layer.update()
    count = len(obj.evaluated_get(bpy.context.evaluated_depsgraph_get()).data.polygons)
    budget = max(40, share * len(mesh.loop_triangles))
    if count > budget:
        obj.modifiers.new("Collapse", "DECIMATE").ratio = budget / count
    out = bpy.data.meshes.new_from_object(obj.evaluated_get(bpy.context.evaluated_depsgraph_get()))
    bpy.data.objects.remove(obj)
    tidy(out, name)
    out.calc_loop_triangles()
    return out


def geometry(mesh, name, origin):
    indices, vertices, normals, uvs, lookup = [], [], [], [], {}
    side = 1 if name.endswith("R") else -1
    corners = mesh.corner_normals
    keys = [
        surface(name, mesh.materials[p.material_index].name, p.center + origin, p.normal) for p in mesh.polygons
    ]
    for tri in mesh.loop_triangles:
        if tri.area < 1e-9:
            continue
        key = keys[tri.polygon_index]
        across = max(range(3), key=lambda i: abs(tri.normal[i]))
        for k in (0, 2, 1):
            point = mesh.vertices[tri.vertices[k]].co
            n = corners[tri.loops[k]].vector
            if n.dot(tri.normal) <= 0:
                n = tri.normal
            if key in atlas.BAY_TILES:
                u, v = bay_point(key, name, point + origin, tri.center + origin)
            elif key in atlas.REGIONS:
                u, v = atlas.region_point(key, *(point + origin), side)
            else:
                a, b = (c for i, c in enumerate(point + origin - Vector((0, 2.5, 0))) if i != across)
                u, v = atlas.swatch_point(key, a, b)
            corner = (*point[:], *n[:], u / atlas.SIZE, 1 - v / atlas.SIZE)
            if corner not in lookup:
                lookup[corner] = len(lookup)
                vertices.extend(unity(point))
                normals.extend(unity(n))
                uvs.extend(round(c, 7) for c in corner[6:])
            indices.append(lookup[corner])
    return dict(vertices=vertices, normals=normals, uv=uvs, indices=indices)


def unity(v):
    return [round(v[i], 7) for i in (0, 2, 1)]


def node(name, parent=ROOT, position=(0, 0, 0), lod=-1, interior=False, motion=(), mesh=None):
    empty = dict(vertices=[], normals=[], uv=[], indices=[])
    return dict(
        name=name, parent=parent, position=unity(position), forward=[0, 0, 1], up=[0, 1, 0],
        lod=lod, interior=interior, motion=list(motion), **(mesh or empty),
    )


bpy.ops.wm.read_factory_settings(use_empty=True)
materials = {key: bpy.data.materials.new(key) for key in (*atlas.SWATCHES, "lid")}
fittings = shape.bay_detail()
poses = [pose_at(frame / FPS) for frame in range(FRAMES)]
nodes, totals = [node(ROOT, "")], [0] * len(LEVELS)
for name, part in shape.parts.items():
    # Door links and pusher stages stretch, so they keep their unit shape and take the whole pose. Every other part is the
    # folded part on its own pivot.
    link = name.startswith(("Link", "Stage"))
    v, faces, keys = part.arrays() if link else shape.posed(name)
    origin = Vector((0, 0, 0)) if link else Vector(pivot(name, v))

    mesh = make_mesh(name, origin, v, faces, keys)

    folded = Matrix.Identity(4) if link else Matrix(shape.matrix(name).tolist()).inverted() @ Matrix.Translation(origin)
    motion = []
    for pose in poses:
        place = SWAP @ Matrix(shape.matrix(name, **pose).tolist()) @ folded @ SWAP
        position, turn, scale = place.decompose()
        assert (Matrix.LocRotScale(position, turn, scale) - place).row[0].length < 1e-5, name
        motion.extend(round(c, 7) + 0.0 for c in (*position, turn.x, turn.y, turn.z, turn.w, *scale))
    if motion == motion[:10] * FRAMES:
        motion = []
    for lod, (share, left_out) in enumerate(LEVELS):
        if name.startswith(left_out) if left_out else False:
            continue
        # The middle level keeps the pusher stages whole: collapsing edges would leave them visibly bent.
        if lod == 0 and name.startswith("Stage"):
            stage = stage_mesh(1 if name.endswith("R") else -1, STAGES[int(name[5])], 24)
            level = make_mesh(name, origin, *stage.arrays())
        else:
            level = reduce(mesh, name, 1 if lod == 1 and name.startswith("Stage") else share)
        data = geometry(level, name, origin)
        if lod == 0 and name in fittings:
            detail = make_mesh("Fittings", origin, *fittings[name].arrays())
            extra = geometry(detail, "Fittings", origin)
            start = len(data["vertices"]) // 3
            data["indices"].extend(start + i for i in extra["indices"])
            for field in ("vertices", "normals", "uv"):
                data[field].extend(extra[field])
        totals[lod] += len(data["indices"]) // 3
        interior = name.startswith(("Link", "Barrels", "Shoes", "Stage"))
        if lod == 0:
            nodes.append(node(name, ROOT, origin, 0, interior, motion, data))
        else:
            nodes.append(node(f"{name}_LOD{lod}", name, lod=lod, interior=interior, mesh=data))
for side, label in ((1, "R"), (-1, "L")):
    nodes.append(node("ScytheSeat" + label, ROOT, (side * shape.seat[0], SEAT_Y, shape.seat[1])))

points = []
for entry in nodes:
    if entry["lod"] == 0 and not entry["name"].startswith(("Link", "Stage")):
        points.append(np.array(entry["vertices"]).reshape(-1, 3) + entry["position"])
low, high = np.vstack(points).min(0), np.vstack(points).max(0)
assert np.allclose(high - low, (0.916, 0.676, 5.0), atol=5e-4), (low, high)
opened = [frame for frame, pose in enumerate(poses) if pose["doors"] > 0]
data = dict(nodes=nodes, fps=FPS, frames=FRAMES, openFrames=[min(opened), max(opened)])
OUT.mkdir(parents=True, exist_ok=True)
(OUT / "interloper.json").write_text(json.dumps(data, separators=(",", ":"), allow_nan=False), encoding="utf8")
for level in ("adapter", "adapter_lod1", "adapter_lod2"):
    shutil.copyfile(HERE / f"{level}.json", OUT / f"{level}.json")
print("razor: exported", len(nodes), "nodes, triangles", totals, "folded box", low.round(4), high.round(4))

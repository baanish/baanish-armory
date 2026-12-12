"""Export the Interloper mesh levels and visual animation.

Run: blender --background --factory-startup --python art/source/lrmc2/export_lrmc2.py -- <output_dir>
"""
import json
import math
import os
import sys
from pathlib import Path

import bpy
import numpy as np
from mathutils import Matrix, Vector
from mathutils.bvhtree import BVHTree

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE))
import carriage

OUT = Path(sys.argv[sys.argv.index("--") + 1]).resolve()
BUILD = HERE / "build_lrmc2.py"
model = {"__file__": str(BUILD), "__name__": "lrmc2_build"}
source = BUILD.read_text(encoding="utf8")
exec(compile(source[:source.index("# ---- Report the numbers")], str(BUILD), "exec"), model)
model["pose_at"](0)
bpy.context.view_layer.update()
levels = [carriage.build(model, lod) for lod in range(3)]
totals = [sum(len(mesh.loop_triangles) for mesh in level.values()) for level in levels]
print("interloper: triangles", totals)
assert 3474 >= totals[0] > totals[1] > totals[2] > 0


def unity(v):
    return [round(v[i], 7) for i in (0, 2, 1)]


def geometry(mesh):
    indices, vertices, normals, uv, lookup = [], [], [], [], {}
    if mesh:
        corners = mesh.corner_normals
        coords = mesh.uv_layers.active.data
        for tri in mesh.loop_triangles:
            assert tri.area > 1e-11, (mesh.name, tri.index)
            for k in (0, 2, 1):
                loop = tri.loops[k]
                p = mesh.vertices[mesh.loops[loop].vertex_index].co
                n = corners[loop].vector
                if n.dot(tri.normal) <= 0:
                    n = tri.normal
                u = coords[loop].uv
                key = (*p, *n, *u)
                if key not in lookup:
                    lookup[key] = len(lookup)
                    vertices.extend(unity(p))
                    normals.extend(unity(n))
                    uv.extend(round(x, 7) for x in u)
                indices.append(lookup[key])
    return dict(vertices=vertices, normals=normals, uv=uv, indices=indices)


ROOT = "LRMC2_Interloper"
nodes, tracks = [], {}
objects = bpy.data.objects
swap = Matrix(((1,0,0,0),(0,0,1,0),(0,1,0,0),(0,0,0,1)))


def node(name, parent=ROOT, frame=Matrix.Identity(4), moving=None):
    interior = name == "Interior" or name.startswith("Pusher")
    for lod, level in enumerate(levels):
        mesh = level.get(name)
        if lod and not mesh:
            continue
        local = Matrix.Identity(4) if lod else frame
        rot = local.to_quaternion().to_matrix()
        entry = dict(name=f"{name}_LOD{lod}" if lod else name, parent=name if lod else parent,
                     position=unity(local.translation), forward=unity(rot.col[1]), up=unity(rot.col[2]),
                     lod=lod if mesh else -1, interior=interior, motion=[], **geometry(mesh))
        nodes.append(entry)
        if moving and not lod:
            tracks[name] = (entry, moving)


node(ROOT, "")
node("Body")
node("Interior")
for name in ("WingR", "WingL", "FinR", "FinL"):
    obj = objects[name]
    node(name, ROOT, obj.matrix_world, lambda obj=obj: obj.matrix_world)
for door, sign in model["door_parts"]:
    pivot = door.parent
    node(pivot.name, ROOT, pivot.matrix_world)
    node(door.name, pivot.name, door.matrix_basis, lambda door=door: door.matrix_basis)
for side, y, barrel, stages, shoe in model["rams"]:
    name = f"Pusher{'R' if side > 0 else 'L'}{'Fwd' if y > 3 else 'Aft'}"
    frame = Matrix.Translation(barrel.matrix_world.translation) @ Matrix.Rotation(0 if side > 0 else math.pi, 4, "Z")
    node(name, ROOT, frame)
    for label, obj in zip(("Barrel","Stage0","Stage1","Stage2","Shoe"), (barrel,*stages,shoe)):
        mirror = Matrix.Diagonal((side,1,1,1)) if obj == shoe else Matrix.Identity(4)
        def local(obj=obj, inverse=frame.inverted(), mirror=mirror):
            return inverse @ obj.matrix_world @ mirror
        node(name+label, name, local(), local)
for side, obj in model["scythes"].items():
    node("ScytheSeat" + ("R" if side > 0 else "L"), ROOT, obj.matrix_world)


def tree(mesh, matrix):
    return BVHTree.FromPolygons([matrix @ v.co for v in mesh.vertices],
                                [t.vertices[:] for t in mesh.loop_triangles], all_triangles=True)


opened = []
for frame in range(model["FRAME_COUNT"]):
    model["pose_at"](frame / model["FPS"])
    bpy.context.view_layer.update()
    for name, (entry, local) in tracks.items():
        pos, quat, scale = (swap @ local() @ swap).decompose()
        entry["motion"].extend(round(x, 7) for x in (*pos, quat.x, quat.y, quat.z, quat.w, *scale))
    if objects["BayDoorRLower"].matrix_basis.to_quaternion().angle > 0:
        opened.append(frame)
    for side in "RL":
        wing, door = "Wing"+side, "BayDoor"+side+"Lower"
        payload = model["scythes"][1 if side == "R" else -1]
        load = BVHTree.FromPolygons(*model["world_points"]([payload, *payload.children])[:2])
        for level in levels:
            a = tree(level[wing], objects[wing].matrix_world)
            b = tree(level[door], objects[door].matrix_world)
            assert not a.overlap(b), (frame, side, level[door].name)
            upper = "BayDoor"+side+"Upper"
            lid = tree(level[upper], objects[upper].matrix_world)
            assert not a.overlap(lid), (frame, side, level[upper].name)
            for part, surface in ((wing, a), (door, b), (upper, lid)):
                assert not load.overlap(surface), (frame, side, level[part].name, "Scythe")
for entry, _ in tracks.values():
    keys = entry["motion"]
    if keys == keys[:10] * model["FRAME_COUNT"]:
        entry["motion"] = []
data = dict(nodes=nodes, fps=model["FPS"], frames=model["FRAME_COUNT"], openFrames=[min(opened),max(opened)])
OUT.mkdir(parents=True, exist_ok=True)
(OUT / "interloper.json").write_text(json.dumps(data, separators=(",", ":"), allow_nan=False), encoding="utf8")
print("interloper: exported", len(nodes), "nodes; lower doors clear both wings on all levels and frames")


def bake_bay():
    points, faces, colors = [], [], []
    palette = {"FuelTank": (124,128,101), "TankStraps": (63,65,69), "Frames": (121,128,136),
               "Boxes": (83,88,96), "Accumulator": (130,129,121), "Connectors": (163,152,125),
               "Looms": (34,37,40), "Clamps": (137,142,145), "Lines": (157,158,159)}
    for name, color in palette.items():
        obj = objects["Bay"+name+"R"]
        offset = len(points)
        points.extend(obj.matrix_world @ v.co for v in obj.data.vertices)
        for tri in obj.data.loop_triangles:
            faces.append([offset+i for i in tri.vertices])
            colors.append(color)
    tree = BVHTree.FromPolygons(points, faces, all_triangles=True)
    depth = np.full((768,3840), model["BAY_INNER_X"], dtype=np.float32)
    base = np.full((*depth.shape,3), (54,59,65), dtype=np.uint8)
    for row in range(depth.shape[0]):
        z = .4 - (row+.5)/1024
        for col in range(depth.shape[1]):
            hit, _, index, _ = tree.ray_cast((1,.85+(col+.5)/1024,z), (-1,0,0))
            if hit is not None:
                depth[row,col] = hit.x
                base[row,col] = colors[index]
    np.savez_compressed(OUT / "bay.npz", depth=depth, base=base)


bake_bay()

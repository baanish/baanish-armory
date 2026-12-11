"""Export the LRMC-2 Interloper in its carriage pose as Unity-axis JSON for Lrmc2ModelImport.cs.

Runs build_lrmc2.py up to its render section, so the geometry is the reviewed blockout's, then stows the wings
and fins, shuts the doors and retracts the rams. Writes interloper.json: one node per moving part, each with its
local transform in Unity axes and its mesh in its own space. Axes convert from Blender (X right, Y forward, Z up)
to Unity (X right, Y up, Z forward); that swap is a reflection, so triangle winding is reversed.

    LRMC2_Interloper          root at the nozzle exit, nose along +Z
      Body                    fuselage, intake, nozzle, tail cone, bay liners and fill, lugs, wing post and skin hardware
      WingR, WingL            pivot on the wing post
      FinR, FinL              pivot on the fin hinge
      BayDoorPivot{R,L}{Upper,Lower}/BayDoor{R,L}{Upper,Lower}   doors open about the pivot's Y
      Pusher{R,L}{Aft,Fwd}/{Barrel,Stage0..2,Shoe}               rams extend along the pivot's +X (outboard)
      ScytheSeat{R,L}         stowed Scythe nozzle exit; +Z along the Scythe, level

Run: blender --background --factory-startup --python art/source/lrmc2/export_lrmc2.py -- <output_dir>
"""
import json
import math
import os
import sys

import bpy
from mathutils import Matrix

HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.abspath(sys.argv[sys.argv.index("--") + 1])
BUILD = os.path.join(HERE, "build_lrmc2.py")
source = open(BUILD, encoding="utf-8").read()
model = {"__file__": BUILD, "__name__": "lrmc2_build"}
exec(compile(source[:source.index("# ---- Report the numbers")], BUILD, "exec"), model)
model["set_state"](wings=False, fins=False, doors=False, rams_out=False, pylon=False)
# The lofts carry render density (160 segments a ring); a carried store needs far less.
for name in ("Interloper", "BayDoorRUpper", "BayDoorRLower", "BayDoorLUpper", "BayDoorLLower"):
    bpy.data.objects[name].modifiers.new("decimate", "DECIMATE").ratio = 0.25
bpy.context.view_layer.update()
depsgraph = bpy.context.evaluated_depsgraph_get()


def to_unity(v):
    return [round(v[0], 6), round(v[2], 6), round(v[1], 6)]


def rigid(matrix):
    loc, rot, _ = matrix.decompose()
    return Matrix.Translation(loc) @ rot.to_matrix().to_4x4()


def mesh_data(parts, frame):
    """parts: mesh objects baked into the node frame (a rigid world matrix) as one mesh. Shares vertices that
    agree in position and normal."""
    vertices, normals, indices, index = [], [], [], {}
    inverse = frame.inverted()
    for obj in parts:
        mesh = bpy.data.meshes.new_from_object(obj.evaluated_get(depsgraph))
        to_frame = inverse @ obj.matrix_world
        mesh.transform(to_frame)
        if to_frame.determinant() < 0:
            mesh.flip_normals()
        mesh.calc_loop_triangles()
        normal_of = mesh.corner_normals
        for tri in mesh.loop_triangles:
            corners = []
            for loop in tri.loops:
                co, normal = to_unity(mesh.vertices[mesh.loops[loop].vertex_index].co), to_unity(normal_of[loop].vector)
                key = (tuple(co), tuple(round(n, 4) for n in normal))
                if key not in index:
                    index[key] = len(vertices) // 3
                    vertices += co
                    normals += normal
                corners.append(index[key])
            indices += [corners[0], corners[2], corners[1]]
        bpy.data.meshes.remove(mesh)
    return vertices, normals, indices


nodes = []


def node(name, parent, world, parts=(), parent_world=Matrix()):
    local = parent_world.inverted() @ world
    rotation = local.to_3x3()
    vertices, normals, indices = mesh_data(parts, world) if parts else ([], [], [])
    nodes.append({"name": name, "parent": parent, "position": to_unity(local.translation),
                  "forward": to_unity(rotation.col[1]), "up": to_unity(rotation.col[2]),
                  "vertices": vertices, "normals": normals, "indices": indices})
    return world


ROOT = "LRMC2_Interloper"
node(ROOT, "", Matrix())
objects = bpy.data.objects
node("Body", ROOT, Matrix(), [o for o in objects if o.type == "MESH" and o.parent is None and (
    o.name in ("Interloper", "ChinIntake", "Nozzle", "TailCone", "BayL", "BayR", "WingPivot") or o.name.startswith("Lug"))]
    + model["body_detail"])
for name in ("WingR", "WingL", "FinR", "FinL"):
    node(name, ROOT, rigid(objects[name].matrix_world), [objects[name]])
for pivot in sorted((o for o in objects if o.name.startswith("BayDoorPivot")), key=lambda o: o.name):
    frame = node(pivot.name, ROOT, rigid(pivot.matrix_world))
    for door in pivot.children:
        node(door.name, pivot.name, frame, [door, *door.children], frame)
for side, y, barrel, stages, shoe in model["rams"]:
    name = f"Pusher{'R' if side > 0 else 'L'}{'Fwd' if y > 3 else 'Aft'}"
    frame = node(name, ROOT, Matrix.Translation(barrel.matrix_world.translation) @ Matrix.Rotation(
        0.0 if side > 0 else math.pi, 4, "Z"))
    for label, part in [("Barrel", barrel)] + [(f"Stage{k}", s) for k, s in enumerate(stages)] + [("Shoe", shoe)]:
        node(name + label, name, frame, [part], frame)
for side in (1, -1):
    node(f"ScytheSeat{'R' if side > 0 else 'L'}", ROOT,
         Matrix.Translation((side * model["SCYTHE_X"], model["SCYTHE_TAIL_Y"], model["SCYTHE_TAIL_Z"]))
         @ Matrix.Rotation(model["SCYTHE_PITCH"], 4, "X"))

os.makedirs(OUT, exist_ok=True)
with open(os.path.join(OUT, "interloper.json"), "w", encoding="utf8", newline="\n") as f:
    json.dump({"nodes": nodes}, f, separators=(",", ":"))
for n in nodes:
    print(f"interloper export: {n['name']} <- {n['parent'] or '-'} at {n['position']}, {len(n['indices']) // 3} triangles")

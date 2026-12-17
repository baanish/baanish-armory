"""Blender side of the Armory's art pipeline: build objects from meshkit parts, bevel them, paint them with
procedural shaders and bake the paint into texture maps for the game.

Run inside Blender (bpy). Each weapon's model script builds its parts with meshkit, hands them here as objects with
a Paint, and calls finish(), which joins them, unwraps one non-overlapping UV layout and bakes four maps:
albedo with URP smoothness in alpha, tangent-space normal (OpenGL, as Unity reads it), and ambient occlusion. It
writes the mesh in Unity axes as JSON for ArmoryArt.ImportMesh.

The paint is procedural so every asset gets the same treatment: a base colour, grime in crevices from the AO and
Bevel nodes, flow streaks along the body, worn edges, grooved panel seams as bump, and stencils projected onto a
flank from a text image so they read upright from outside on both sides.
"""
import json
import math
from dataclasses import dataclass, field

import bmesh
import bpy
import numpy as np

from cycles_gpu import enable_cycles_gpu


@dataclass
class Decal:
    """A stencil image on one flank. centre and width are Unity metres (height 0 keeps the image's aspect); side is
    +1 for +X, -1 for -X."""
    image: str
    centre: tuple
    width: float
    height: float
    side: int


@dataclass
class Paint:
    colour: tuple
    roughness: float = 0.6
    metallic: float = 0.0
    grime: float = 0.5           # crevice and streak darkening
    wear: float = 0.3            # edge chipping toward wear_colour
    wear_colour: tuple = (0.42, 0.43, 0.44)
    seams: list = field(default_factory=list)   # Unity Z of grooved ring seams
    seam_width: float = 0.0012
    decals: list = field(default_factory=list)
    axis: tuple = (0.0, 0.0)     # Unity (X, Y) of the body axis, for rivet rows
    rivets: list = field(default_factory=list)  # (Unity Z, count, body radius) rows of domed rivet heads
    panels: list = field(default_factory=list)  # (z0, z1, y0, y1, side) Unity rectangles grooved on one flank
    image: str = None            # a painted atlas to take colour and smoothness (alpha) from, instead of colour
    image_uv: str = "UVMap"      # the UV layer that atlas is laid out on


def srgb(c):
    return tuple(((x / 255) / 12.92 if x / 255 <= 0.04045 else ((x / 255 + 0.055) / 1.055) ** 2.4) for x in c[:3]) + (1.0,)


def object_from_mesh(mesh, name=None):
    """A Blender object from a meshkit Mesh in Unity axes (X right, Y up, Z forward)."""
    verts = [(x, z, y) for x, y, z in mesh.vertices]
    faces = []
    for indices in mesh.submeshes:
        faces += [(indices[i], indices[i + 2], indices[i + 1]) for i in range(0, len(indices), 3)]
    data = bpy.data.meshes.new(name or mesh.name)
    data.from_pydata(verts, [], faces)
    data.validate()
    bm = bmesh.new()
    bm.from_mesh(data)
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-6)
    bm.to_mesh(data)
    bm.free()
    for poly in data.polygons:
        poly.use_smooth = True
    obj = bpy.data.objects.new(name or mesh.name, data)
    bpy.context.scene.collection.objects.link(obj)
    return obj


def bevel(obj, width=0.0015, angle=35, segments=1):
    """Smooth-shade the part, chamfer its hard edges and keep flat faces flat with weighted normals."""
    obj.data.shade_smooth()
    mod = obj.modifiers.new("bevel", "BEVEL")
    mod.width, mod.segments, mod.limit_method = width, segments, "ANGLE"
    mod.angle_limit = math.radians(angle)
    mod.harden_normals = True
    mod.miter_outer = "MITER_ARC"
    obj.modifiers.new("weighted", "WEIGHTED_NORMAL").keep_sharp = True
    apply(obj)


def smooth_by_angle(obj, angle=35):
    """Smooth shading with edges sharper than angle kept sharp, for parts that are not bevelled."""
    select(obj)
    bpy.ops.object.shade_smooth_by_angle(angle=math.radians(angle), keep_sharp_edges=True)


def select(obj):
    bpy.context.view_layer.objects.active = obj
    for o in bpy.context.selected_objects:
        o.select_set(False)
    obj.select_set(True)


def apply(obj):
    select(obj)
    for mod in list(obj.modifiers):
        bpy.ops.object.modifier_apply(modifier=mod.name)


def material(name, paint):
    mat = bpy.data.materials.new(name)
    mat.use_nodes = True
    nt = mat.node_tree
    n, link = nt.nodes, nt.links.new
    bsdf = n["Principled BSDF"]
    coords = n.new("ShaderNodeTexCoord")
    xyz = n.new("ShaderNodeSeparateXYZ")
    link(coords.outputs["Object"], xyz.inputs[0])

    def math_node(op, a, b=None, clamp=False):
        node = n.new("ShaderNodeMath")
        node.operation, node.use_clamp = op, clamp
        for i, value in enumerate((a, b)):
            if value is None:
                continue
            if isinstance(value, (int, float)):
                node.inputs[i].default_value = value
            else:
                link(value, node.inputs[i])
        return node.outputs[0]

    def noise(scale, stretch=(1, 1, 1), detail=6):
        mapping = n.new("ShaderNodeMapping")
        mapping.inputs["Scale"].default_value = stretch
        link(coords.outputs["Object"], mapping.inputs[0])
        tex = n.new("ShaderNodeTexNoise")
        tex.inputs["Scale"].default_value = scale
        tex.inputs["Detail"].default_value = detail
        link(mapping.outputs[0], tex.inputs["Vector"])
        return tex.outputs["Fac"]

    ao = n.new("ShaderNodeAmbientOcclusion")
    ao.inputs["Distance"].default_value = 0.08
    ao.samples = 16
    crevice = math_node("POWER", math_node("SUBTRACT", 1.0, ao.outputs["AO"], clamp=True), 0.7)
    streak = math_node("MULTIPLY", math_node("SUBTRACT", noise(6, (14, 0.6, 14), 4), 0.45, clamp=True), 1.6)
    mottle = noise(22, detail=8)
    dirt = math_node("ADD", math_node("MULTIPLY", crevice, 0.8), math_node("MULTIPLY", streak, 0.35))
    dirt = math_node("MULTIPLY", math_node("ADD", dirt, math_node("MULTIPLY", mottle, 0.25)), paint.grime, clamp=False)
    edge_bevel = n.new("ShaderNodeBevel")
    edge_bevel.samples = 8
    edge_bevel.inputs["Radius"].default_value = 0.004
    geo = n.new("ShaderNodeNewGeometry")
    edge_dot = n.new("ShaderNodeVectorMath")
    edge_dot.operation = "DOT_PRODUCT"
    link(edge_bevel.outputs[0], edge_dot.inputs[0])
    link(geo.outputs["Normal"], edge_dot.inputs[1])
    edge = math_node("MULTIPLY", math_node("SUBTRACT", 1.0, edge_dot.outputs["Value"]), 18.0, clamp=True)
    chips = math_node("GREATER_THAN", math_node("MULTIPLY", edge, noise(60, detail=10)), 0.42)
    worn = math_node("MULTIPLY", chips, paint.wear)

    seam = None
    for z in paint.seams:
        line = math_node("SUBTRACT", 1.0, math_node("DIVIDE", math_node("ABSOLUTE", math_node("SUBTRACT", xyz.outputs["Y"], z)), paint.seam_width), clamp=True)
        seam = line if seam is None else math_node("MAXIMUM", seam, line)

    relief = None
    def add_relief(value):
        nonlocal relief
        relief = value if relief is None else math_node("ADD", relief, value)
    if seam is not None:
        add_relief(math_node("MULTIPLY", seam, -1.0))
    normal_x = _component(n, link, geo, 0)
    for z0, z1, y0, y1, side in paint.panels:
        dy = math_node("MINIMUM", math_node("SUBTRACT", xyz.outputs["Y"], z0), math_node("SUBTRACT", z1, xyz.outputs["Y"]))
        dz = math_node("MINIMUM", math_node("SUBTRACT", xyz.outputs["Z"], y0), math_node("SUBTRACT", y1, xyz.outputs["Z"]))
        d = math_node("MINIMUM", dy, dz)
        inside = math_node("GREATER_THAN", d, 0.0)
        line = math_node("MULTIPLY", inside, math_node("SUBTRACT", 1.0, math_node("DIVIDE", d, paint.seam_width), clamp=True))
        line = math_node("MULTIPLY", line, math_node("GREATER_THAN", math_node("MULTIPLY", normal_x, side), 0.3))
        add_relief(math_node("MULTIPLY", line, -0.8))
        seam = line if seam is None else math_node("MAXIMUM", seam, line)
    for z, count, radius in paint.rivets:
        ax = math_node("SUBTRACT", xyz.outputs["X"], paint.axis[0])
        az = math_node("SUBTRACT", xyz.outputs["Z"], paint.axis[1])
        turns = math_node("MULTIPLY", math_node("ARCTAN2", az, ax), count / (2 * math.pi))
        du = math_node("MULTIPLY", math_node("SUBTRACT", math_node("FRACT", math_node("ADD", turns, 0.5)), 0.5), 2 * math.pi * radius / count)
        dv = math_node("SUBTRACT", xyz.outputs["Y"], z)
        dist = math_node("SQRT", math_node("ADD", math_node("MULTIPLY", du, du), math_node("MULTIPLY", dv, dv)))
        dome = math_node("SQRT", math_node("SUBTRACT", 1.0, math_node("POWER", math_node("DIVIDE", dist, 0.0045), 2.0), clamp=True))
        add_relief(math_node("MULTIPLY", dome, 0.9))

    atlas = None
    if paint.image:
        atlas = n.new("ShaderNodeTexImage")
        atlas.image = bpy.data.images.load(paint.image)
        atlas.interpolation = "Cubic"
        atlas_uv = n.new("ShaderNodeUVMap")
        atlas_uv.uv_map = paint.image_uv
        link(atlas_uv.outputs[0], atlas.inputs[0])
        base = atlas.outputs["Color"]
    else:
        colour = n.new("ShaderNodeRGB")
        colour.outputs[0].default_value = srgb(paint.colour)
        base = colour.outputs[0]
    for decal in paint.decals:
        image = bpy.data.images.load(decal.image)
        height = decal.height or decal.width * image.size[1] / image.size[0]
        tex = n.new("ShaderNodeTexImage")
        tex.image, tex.extension, tex.interpolation = image, "CLIP", "Cubic"
        # Unity +X flank: the viewer's right is +Z (Blender +Y); -X flank: -Z. Up is +Y (Blender +Z).
        u = math_node("ADD", math_node("MULTIPLY", math_node("SUBTRACT", xyz.outputs["Y"], decal.centre[2]), decal.side / decal.width), 0.5)
        v = math_node("ADD", math_node("DIVIDE", math_node("SUBTRACT", xyz.outputs["Z"], decal.centre[1]), height), 0.5)
        uv = n.new("ShaderNodeCombineXYZ")
        link(u, uv.inputs[0])
        link(v, uv.inputs[1])
        link(uv.outputs[0], tex.inputs["Vector"])
        facing = math_node("GREATER_THAN", math_node("MULTIPLY", _component(n, link, geo, 0), decal.side), 0.5)
        mask = math_node("MULTIPLY", tex.outputs["Alpha"], facing)
        mix = n.new("ShaderNodeMix")
        mix.data_type = "RGBA"
        link(mask, mix.inputs["Factor"])
        link(base, mix.inputs[6])
        link(tex.outputs["Color"], mix.inputs[7])
        base = mix.outputs[2]
    wear_rgb = n.new("ShaderNodeRGB")
    wear_rgb.outputs[0].default_value = srgb(paint.wear_colour)
    chipped = n.new("ShaderNodeMix")
    chipped.data_type = "RGBA"
    link(worn, chipped.inputs["Factor"])
    link(base, chipped.inputs[6])
    link(wear_rgb.outputs[0], chipped.inputs[7])
    dirt_total = dirt if seam is None else math_node("ADD", dirt, math_node("MULTIPLY", seam, 0.5))
    grimed = n.new("ShaderNodeMix")
    grimed.data_type, grimed.blend_type = "RGBA", "MULTIPLY"
    link(math_node("MINIMUM", dirt_total, 0.75), grimed.inputs["Factor"])
    link(chipped.outputs[2], grimed.inputs[6])
    grimed.inputs[7].default_value = (0.32, 0.29, 0.25, 1)
    link(grimed.outputs[2], bsdf.inputs["Base Color"])
    rough = math_node("ADD", math_node("SUBTRACT", 1.0, atlas.outputs["Alpha"]) if atlas else paint.roughness,
                      math_node("MULTIPLY", dirt_total, 0.25))
    link(math_node("MINIMUM", rough, 1.0), bsdf.inputs["Roughness"])
    bsdf.inputs["Metallic"].default_value = paint.metallic
    if relief is not None:
        bump = n.new("ShaderNodeBump")
        bump.inputs["Strength"].default_value = 0.7
        bump.inputs["Distance"].default_value = 0.0012
        link(relief, bump.inputs["Height"])
        link(bump.outputs[0], bsdf.inputs["Normal"])
    return mat


def _component(n, link, geo, axis):
    sep = n.new("ShaderNodeSeparateXYZ")
    link(geo.outputs["Normal"], sep.inputs[0])
    return sep.outputs[axis]


def finish(objects, name, size, out_dir, margin=0.004, offset=(0.0, 0.0, 0.0)):
    """Join, unwrap, bake albedo+smoothness, normal and AO; write <name>.json, <name>.png, <name>_normal.png,
    <name>_ao.png. Returns the joined object, which keeps the baked material for renders."""
    # Each part is unwrapped into its own square, and the squares are shelf-packed by surface area: Blender's
    # island packer turns every UV to NaN on the boolean-cut parts.
    sides = []
    for o in objects:
        # Bevelled boolean cuts leave zero-area and NaN-area slivers that throw the unwrap to 1e32 or NaN; they draw nothing.
        bm = bmesh.new()
        bm.from_mesh(o.data)
        bmesh.ops.delete(bm, geom=[f for f in bm.faces if not f.calc_area() >= 1e-9], context="FACES_ONLY")
        bmesh.ops.delete(bm, geom=[v for v in bm.verts if not v.link_faces], context="VERTS")
        bm.to_mesh(o.data)
        bm.free()
        select(o)
        o.data.uv_layers.active = o.data.uv_layers.new(name="bake")
        bpy.ops.object.mode_set(mode="EDIT")
        bpy.ops.mesh.select_all(action="SELECT")
        bpy.ops.uv.smart_project(angle_limit=math.radians(50), island_margin=margin * 4, area_weight=0.0, scale_to_bounds=False)
        bpy.ops.object.mode_set(mode="OBJECT")
        sides.append(math.sqrt(sum(p.area for p in o.data.polygons if math.isfinite(p.area))))
    placements = shelf_pack(sides)
    for o, (x, y, side) in zip(objects, placements):
        loops = o.data.uv_layers["bake"].data
        # Smart Project throws a few sliver faces of boolean cuts out to 1e32 or NaN; they draw nothing, so they
        # collapse onto one texel and the rest of the part keeps its own scale.
        sane = lambda uv: all(math.isfinite(c) and -0.01 <= c <= 1.01 for c in uv)
        good = [l.uv for l in loops if sane(l.uv)]
        u0, v0 = min(uv.x for uv in good), min(uv.y for uv in good)
        extent = max(max(uv.x for uv in good) - u0, max(uv.y for uv in good) - v0)
        for loop in loops:
            u, v = (loop.uv.x, loop.uv.y) if sane(loop.uv) else (u0, v0)
            loop.uv = (x + (u - u0) / extent * side, y + (v - v0) / extent * side)
    for o in bpy.context.selected_objects:
        o.select_set(False)
    for o in objects:
        o.select_set(True)
    bpy.context.view_layer.objects.active = objects[0]
    if len(objects) > 1:
        bpy.ops.object.join()
    obj = bpy.context.view_layer.objects.active
    obj.name = name
    # Faces cut by a boolean tool take an empty slot; they belong to the part's own paint.
    first = next(slot.material for slot in obj.material_slots if slot.material)
    for slot in obj.material_slots:
        if slot.material is None:
            slot.material = first
    obj.data.uv_layers.active = obj.data.uv_layers["bake"]
    layer = obj.data.uv_layers["bake"].data
    bad = [poly for poly in obj.data.polygons
           if any(math.isnan(c) or not -1e-6 <= c <= 1 + 1e-6 for i in poly.loop_indices for c in layer[i].uv)]
    if bad:
        raise ValueError(f"{name}: the unwrap left {len(bad)} faces with UVs outside 0..1, the first at {tuple(bad[0].center)} "
                         f"with area {bad[0].area:.3g} and UV {tuple(layer[bad[0].loop_indices[0]].uv)}")
    scene = bpy.context.scene
    scene.render.engine = "CYCLES"
    enable_cycles_gpu(scene)
    scene.cycles.samples = 32
    scene.render.bake.margin = 8
    maps = {}
    for kind, pass_type, colour in (("albedo", "DIFFUSE", True), ("rough", "ROUGHNESS", False),
                                    ("normal", "NORMAL", False), ("ao", "AO", False)):
        image = bpy.data.images.new(f"{name}_{kind}", size, size, alpha=False, float_buffer=False)
        image.colorspace_settings.name = "sRGB" if colour else "Non-Color"
        for slot in obj.material_slots:
            nodes = slot.material.node_tree.nodes
            node = nodes.get("bake_target") or nodes.new("ShaderNodeTexImage")
            node.name, node.image = "bake_target", image
            nodes.active = node
        print(f"baking {name} {kind}", flush=True)
        kwargs = dict(type=pass_type, margin=8, use_clear=True)
        if pass_type == "DIFFUSE":
            kwargs["pass_filter"] = {"COLOR"}
        bpy.ops.object.bake(**kwargs)
        maps[kind] = np.array(image.pixels[:]).reshape(size, size, 4)
    albedo = maps["albedo"].copy()
    albedo[..., 3] = 1.0 - maps["rough"][..., 0]
    write_png(albedo, f"{out_dir}/{name}.png", "sRGB")
    write_png(maps["normal"], f"{out_dir}/{name}_normal.png", "Non-Color")
    ao = maps["ao"].copy()
    ao[..., 1] = ao[..., 2] = ao[..., 0]
    write_png(ao, f"{out_dir}/{name}_ao.png", "Non-Color")
    write_json(obj, f"{out_dir}/{name}.json", name, offset)
    return obj, maps


def shelf_pack(sides, gap=0.004):
    """Squares scaled from the given sides, packed in rows into the unit square as large as they fit: [(x, y, side)]."""
    order = sorted(range(len(sides)), key=lambda i: -sides[i])
    def place(scale):
        out, x, y, row = {}, 0.0, 0.0, 0.0
        for i in order:
            side = sides[i] * scale
            if x + side > 1.0:
                x, y, row = 0.0, y + row + gap, 0.0
            if y + side > 1.0:
                return None
            out[i] = (x, y, side)
            x, row = x + side + gap, max(row, side)
        return [out[i] for i in range(len(sides))]
    low, high = 0.0, 1.0 / max(sides)
    for _ in range(40):
        mid = (low + high) / 2
        low, high = (mid, high) if place(mid) else (low, mid)
    return place(low)


def write_png(pixels, path, colourspace):
    size = pixels.shape[0]
    image = bpy.data.images.new("out", size, size, alpha=True, float_buffer=False)
    image.colorspace_settings.name = colourspace
    image.pixels[:] = pixels.ravel()
    image.filepath_raw, image.file_format = path, "PNG"
    image.save()
    bpy.data.images.remove(image)


def write_json(obj, path, name, offset=(0.0, 0.0, 0.0)):
    """The mesh in Unity axes with the baked UVs; offset is added in Blender axes first."""
    mesh = obj.data
    mesh.calc_loop_triangles()
    corners = mesh.corner_normals
    coords = mesh.uv_layers["bake"].data
    unity = lambda v: [round(v[i], 6) for i in (0, 2, 1)]
    shift = lambda v: [v[i] + offset[i] for i in range(3)]
    vertices, normals, uvs, indices, lookup = [], [], [], [], {}
    for tri in mesh.loop_triangles:
        if tri.area < 1e-10:
            continue
        corner_ids = []
        for k in (0, 2, 1):
            loop = tri.loops[k]
            p = mesh.vertices[mesh.loops[loop].vertex_index].co
            n = corners[loop].vector
            if not n.length > 0.5:
                n = tri.normal
            u = coords[loop].uv
            key = (round(p.x, 6), round(p.y, 6), round(p.z, 6), round(n.x, 4), round(n.y, 4), round(n.z, 4), round(u.x, 6), round(u.y, 6))
            if key not in lookup:
                lookup[key] = len(lookup)
                vertices += unity(shift(p))
                normals += [round(x, 5) for x in unity(n)]
                uvs += [round(u.x, 6), round(u.y, 6)]
            corner_ids.append(lookup[key])
        if len(set(corner_ids)) == 3:
            indices += corner_ids
    with open(path, "w", encoding="utf8", newline="\n") as f:
        json.dump({"name": name, "vertices": vertices, "normals": normals, "uv": uvs, "submeshes": [{"indices": indices}]},
                  f, separators=(",", ":"))
    print(f"{name}: {len(lookup)} vertices, {len(indices) // 3} triangles")


def baked_material(name, maps_dir):
    """A preview material over the baked maps, as the game's URP Lit material will draw them."""
    mat = bpy.data.materials.new(name + "_baked")
    mat.use_nodes = True
    nt = mat.node_tree
    n, link = nt.nodes, nt.links.new
    bsdf = n["Principled BSDF"]
    uvmap = n.new("ShaderNodeUVMap")
    uvmap.uv_map = "bake"
    def tex(file, colour):
        t = n.new("ShaderNodeTexImage")
        t.image = bpy.data.images.load(f"{maps_dir}/{file}")
        t.image.colorspace_settings.name = "sRGB" if colour else "Non-Color"
        link(uvmap.outputs[0], t.inputs[0])
        return t
    albedo, normal, ao = tex(f"{name}.png", True), tex(f"{name}_normal.png", False), tex(f"{name}_ao.png", False)
    lit = n.new("ShaderNodeMix")
    lit.data_type, lit.blend_type = "RGBA", "MULTIPLY"
    lit.inputs["Factor"].default_value = 1.0
    link(albedo.outputs["Color"], lit.inputs[6])
    link(ao.outputs["Color"], lit.inputs[7])
    link(lit.outputs[2], bsdf.inputs["Base Color"])
    inv = n.new("ShaderNodeMath")
    inv.operation = "SUBTRACT"
    inv.inputs[0].default_value = 1.0
    link(albedo.outputs["Alpha"], inv.inputs[1])
    link(inv.outputs[0], bsdf.inputs["Roughness"])
    nm = n.new("ShaderNodeNormalMap")
    nm.uv_map = "bake"
    link(normal.outputs["Color"], nm.inputs["Color"])
    link(nm.outputs[0], bsdf.inputs["Normal"])
    return mat


def game_lighting(scene, sun_elevation=38, sun_rotation=145):
    """Sky and sun close to the game's daytime look, with AgX and the camera's exposure left at 0."""
    world = bpy.data.worlds.new("sky")
    world.use_nodes = True
    n = world.node_tree.nodes
    sky = n.new("ShaderNodeTexSky")
    sky.sky_type = "NISHITA" if "NISHITA" in [i.identifier for i in sky.bl_rna.properties["sky_type"].enum_items] else sky.sky_type
    sky.sun_elevation = math.radians(sun_elevation)
    sky.sun_rotation = math.radians(sun_rotation)
    world.node_tree.links.new(sky.outputs[0], n["Background"].inputs["Color"])
    n["Background"].inputs["Strength"].default_value = 0.22
    scene.world = world
    scene.view_settings.view_transform = "AgX"
    scene.view_settings.look = "AgX - Medium High Contrast" if any(i.identifier == "AgX - Medium High Contrast" for i in scene.view_settings.bl_rna.properties["look"].enum_items) else "None"

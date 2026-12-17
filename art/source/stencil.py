"""Stencil stamping: paint text into an atlas so that it reads upright on the model, seen from outside.

A label's orientation comes from the mesh itself. stamp() finds the triangle that faces the requested flank
inside the label's atlas rectangle, takes the surface's UV tangents there, and turns and scales the text so it
reads toward the viewer's right with its top toward +Y. Axes are Unity's: X right, Y up, Z forward, so a viewer
looking at the surface has cross(up, forward) on the right. A label on each flank needs its own atlas area: one
area shared by both flanks reads upside down on one of them.
"""
import math

from PIL import Image, ImageDraw, ImageFont

from meshkit import cross, dot, sub, unit

# PIL transposes by where they send the label's reading direction (+x) and its downward direction (+y), in
# pixel axes (x right, y down).
TRANSPOSES = {
    ((1, 0), (0, 1)): None,
    ((0, -1), (1, 0)): Image.Transpose.ROTATE_90,
    ((-1, 0), (0, -1)): Image.Transpose.ROTATE_180,
    ((0, 1), (-1, 0)): Image.Transpose.ROTATE_270,
    ((-1, 0), (0, 1)): Image.Transpose.FLIP_LEFT_RIGHT,
    ((1, 0), (0, -1)): Image.Transpose.FLIP_TOP_BOTTOM,
    ((0, 1), (1, 0)): Image.Transpose.TRANSPOSE,
    ((0, -1), (-1, 0)): Image.Transpose.TRANSVERSE,
}


def _triangles(model):
    if "submeshes" in model:
        indices = [i for submesh in model["submeshes"] for i in (submesh["indices"] if isinstance(submesh, dict) else submesh)]
    else:
        indices = model["indices"]
    return [indices[i:i + 3] for i in range(0, len(indices), 3)]


def _rows(values, width):
    return [tuple(values[i:i + width]) for i in range(0, len(values), width)] if values and not isinstance(values[0], (list, tuple)) else [tuple(v) for v in values]


def surface(model, rect, facing, scale=(1.0, 1.0, 1.0)):
    """The UV tangents of the triangle inside rect (u0, v0, u1, v1) that best faces the world direction facing.

    model holds vertices, normals, uv and submeshes (or indices), flat or as rows. scale is the object scale the
    game applies. Returns (uv centroid, dP/du, dP/dv, normal)."""
    model = model if isinstance(model, dict) else vars(model)
    vertices = [tuple(p[a] * scale[a] for a in range(3)) for p in _rows(model["vertices"], 3)]
    normals = [unit(tuple(n[a] / scale[a] for a in range(3))) for n in _rows(model["normals"], 3)]
    uvs = _rows(model["uv"], 2)
    u0, v0, u1, v1 = rect
    inside = lambda uv: u0 - 1e-6 <= uv[0] <= u1 + 1e-6 and v0 - 1e-6 <= uv[1] <= v1 + 1e-6
    best = None
    for a, b, c in _triangles(model):
        if not all(inside(uvs[i]) for i in (a, b, c)):
            continue
        normal = unit(tuple(sum(normals[i][k] for i in (a, b, c)) for k in range(3)))
        (ua, va), (ub, vb), (uc, vc) = uvs[a], uvs[b], uvs[c]
        det = (ub - ua) * (vc - va) - (uc - ua) * (vb - va)
        if abs(det) < 1e-12:
            continue
        score = dot(normal, facing)
        if best is None or score > best[0]:
            e1, e2 = sub(vertices[b], vertices[a]), sub(vertices[c], vertices[a])
            dpdu = tuple((e1[k] * (vc - va) - e2[k] * (vb - va)) / det for k in range(3))
            dpdv = tuple((e2[k] * (ub - ua) - e1[k] * (uc - ua)) / det for k in range(3))
            best = (score, ((ua + ub + uc) / 3, (va + vb + vc) / 3), dpdu, dpdv, normal)
    if best is None or best[0] < 0.7:
        raise ValueError(f"no surface in {rect} faces {facing}")
    return best[1:]


def orientation(dpdu, dpdv, normal):
    """(read, up) as unit UV axes: the viewer's right and up on this surface."""
    up = (0.0, 1.0, 0.0)
    up = unit(sub(up, tuple(x * dot(up, normal) for x in normal)))
    right = cross(up, tuple(-x for x in normal))
    axes = [((1, 0), unit(dpdu)), ((-1, 0), tuple(-x for x in unit(dpdu))),
            ((0, 1), unit(dpdv)), ((0, -1), tuple(-x for x in unit(dpdv)))]
    read = max(axes, key=lambda axis: dot(axis[1], right))
    top = max((axis for axis in axes if axis[0][0] * read[0][0] == 0 and axis[0][1] * read[0][1] == 0),
              key=lambda axis: dot(axis[1], up))
    if dot(read[1], right) < 0.9 or dot(top[1], up) < 0.9:
        raise ValueError("the atlas axes do not line up with the surface's right and up")
    return read[0], top[0]


def text_image(text, colour, alpha, px=96):
    font = ImageFont.load_default(px)
    bounds = ImageDraw.Draw(Image.new("L", (1, 1))).textbbox((0, 0), text, font=font)
    image = Image.new("RGBA", (bounds[2] - bounds[0] + 4, bounds[3] - bounds[1] + 4), colour + (0,))
    ImageDraw.Draw(image).text((2 - bounds[0], 2 - bounds[1]), text, font=font, fill=colour + (alpha,))
    return image


def stamp(atlas, model, rect, facing, text, height, colour, alpha, scale=(1.0, 1.0, 1.0), at=0.5):
    """Paint text height metres tall into rect, upright on the flank facing that world direction.

    The label centres at the facing triangle across the text and at fraction at of rect along it. It shrinks to
    fit rect if needed. Returns the text height painted, in metres."""
    centre, dpdu, dpdv, normal = surface(model, rect, facing, scale)
    read, up = orientation(dpdu, dpdv, normal)
    width_px, height_px = atlas.size
    metres_per_px = (math.sqrt(dot(dpdu, dpdu)) / width_px, math.sqrt(dot(dpdv, dpdv)) / height_px)
    u0, v0, u1, v1 = rect
    span = ((u1 - u0) * width_px, (v1 - v0) * height_px)
    along, across = (0, 1) if read[0] else (1, 0)
    label = text_image(text, colour, alpha)
    read_px = height * label.width / label.height / metres_per_px[along]
    up_px = height / metres_per_px[across]
    fit = min(1.0, 0.9 * span[along] / read_px, 0.9 * span[across] / up_px)
    label = label.resize((max(1, round(read_px * fit)), max(1, round(up_px * fit))), Image.Resampling.LANCZOS)
    pixel = lambda uv: (uv[0], -uv[1])
    transpose = TRANSPOSES[(pixel(read), tuple(-x for x in pixel(up)))]
    if transpose is not None:
        label = label.transpose(transpose)
    uv = list(centre)
    uv[along] = (u0, v0)[along] + ((u1, v1)[along] - (u0, v0)[along]) * at
    x, y = uv[0] * width_px - label.width / 2, (1 - uv[1]) * height_px - label.height / 2
    x = min(max(x, u0 * width_px), u1 * width_px - label.width)
    y = min(max(y, (1 - v1) * height_px), (1 - v0) * height_px - label.height)
    atlas.alpha_composite(label, (round(x), round(y)))
    return height * fit

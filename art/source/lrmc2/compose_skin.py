"""Compose the Interloper atlas from the two accepted base paints and exported UVs.

Run with Python, Pillow, NumPy and SciPy: compose_skin.py <export_dir> <source_dir> <bold_font.ttf>
"""
import argparse
import json
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw, ImageFont, ImageFilter
from scipy.ndimage import binary_erosion, distance_transform_edt

from paint_context import BOUNDS, SIZE


N = 4096
INK = "#1c2931"
OCHRE = "#d69337"
SEAMS = (.03152, .12, .1832, .342, .638, .79, .9032)


def pt(u, v):
    return round(u * N), round((1 - v) * N)


def box(l, b, r, t):
    return (*pt(l, t), *pt(r, b))


def base(folder, name):
    with Image.open(folder / f"{name}.png") as image:
        assert image.size == (SIZE, SIZE)
        rgb = np.array(image.convert("RGB"))
    mask = np.asarray(Image.open(folder / f"{name}-guide.png").convert("L")) > 100
    painted = rgb.mean(axis=2) > 100
    coverage = (mask & painted).sum() / mask.sum()
    print(name, "paint coverage", round(coverage, 5))
    assert coverage > (.999 if name == "shell" else .98)
    if name == "foils":
        core = binary_erosion(mask & painted, iterations=4)
        row, col = distance_transform_edt(~core, return_distances=False, return_indices=True)
        rgb = rgb[row, col]
    else:
        edge = (rgb[0].astype(float) + rgb[-1]) / 2
        for k in range(12):
            for i in (k, -1-k):
                rgb[i] = edge + (rgb[i] - edge) * k / 12
    l, t, r, b = box(*BOUNDS[name])
    return Image.fromarray(rgb).resize((r-l, b-t), Image.Resampling.LANCZOS), (l, t)


def stencil(atlas, font, text, center, width, height, bounds, flip):
    face = ImageFont.truetype(str(font), 180)
    glyph = Image.new("L", (int(face.getlength(text))+32, 256))
    ImageDraw.Draw(glyph).text((12, 0), text, 255, font=face)
    glyph = glyph.crop(glyph.getbbox()).resize((round(width*N), round(height*N)), Image.Resampling.LANCZOS)
    draw = ImageDraw.Draw(glyph)
    draw.line((0, glyph.height//2, glyph.width, glyph.height//2), 0, width=3)
    if flip:
        glyph = glyph.transpose(Image.Transpose.ROTATE_180)
    x, y = pt(*center)
    x -= glyph.width//2
    y -= glyph.height//2
    l, t, r, b = box(*bounds)
    assert min(x-l, y-t, r-x-glyph.width, b-y-glyph.height) >= 20, text
    assert all(s*N < x-20 or s*N > x+glyph.width+20 for s in SEAMS), text
    for scale in (2, 4):
        mip = glyph.resize((glyph.width//scale, glyph.height//scale), Image.Resampling.BOX)
        assert mip.height >= 8 and np.asarray(mip).max() >= 180, text
    atlas.paste(INK, (x, y, x+glyph.width, y+glyph.height), glyph)


def compose(folder, source, font):
    nodes = json.loads((folder / "interloper.json").read_text())["nodes"]
    atlas = Image.new("RGB", (N, N), "#abb5b7")
    for name in BOUNDS:
        paint, origin = base(source, name)
        atlas.paste(paint, origin)
    color = ImageDraw.Draw(atlas)
    relief = Image.new("L", atlas.size, 128)
    profile = ImageDraw.Draw(relief)
    for i, tone in enumerate(("#acb6b7", "#10181d", "#414c51", "#68747b", "#889295", "#27353f")):
        u = .045 + i*.09
        color.rectangle(box(u-.03, .42, u+.03, .48), tone)
    color.rectangle(box(.9032, .50, .99, .99), "#27353f")
    color.rectangle(box(.912, .50, .925, .99), OCHRE)
    color.rectangle(box(.02, .50, .06, .99), "#515e66")

    def groove(a, b):
        line = (pt(*a), pt(*b))
        color.line(line, "#788589", 3)
        profile.line(line, 66, 4)

    for u in SEAMS:
        groove((u, .505), (u, .985))
        for v in np.arange(.511, .98, .008):
            x, y = pt(u+.003, v)
            color.ellipse((x-2, y-2, x+2, y+2), "#7d898d")
            profile.ellipse((x-3, y-3, x+3, y+3), 82)
    for node in nodes:
        if node["lod"] != 0 or not node["name"].startswith("BayDoor"):
            continue
        uv = np.array(node["uv"]).reshape(-1, 2)
        uv = uv[uv[:, 1] > .5]
        l, b = uv.min(axis=0)
        r, t = uv.max(axis=0)
        for v in (b, t):
            groove((l, v), (r, v))
        flip = "DoorL" in node["name"]
        mid = (b+t)/2
        if node["name"].endswith("Upper"):
            stencil(atlas, font, "LRMC-2", (.49, mid), .174, .029, (l,b,r,t), flip)
            stencil(atlas, font, "INTERLOPER", (.714, mid), .121, .014, (l,b,r,t), flip)
            stencil(atlas, font, "A-017", (.26, mid), .064, .012, (l,b,r,t), flip)
        else:
            for u in (.26, .71):
                rect = box(u-.036, mid-.012, u+.036, mid+.012)
                color.rounded_rectangle(rect, 16, outline="#69767a", width=4)
                profile.rounded_rectangle(rect, 16, outline=55, width=5)
                color.rectangle(box(u-.013, mid-.002, u+.013, mid+.002), INK)
    for v in (.061, .161):
        color.rectangle(box(.01, v-.05, .97, v+.05), "#465055")
        for u in np.arange(.04, .92, .075):
            color.rounded_rectangle(box(u, v-.031, u+.049, v+.031), 16, fill="#343f46")
            profile.rounded_rectangle(box(u, v-.031, u+.049, v+.031), 16, fill=81)
    atlas.save(folder / "Interloper.png")
    h = np.asarray(relief.filter(ImageFilter.GaussianBlur(1.25)), dtype=np.float32) / 48
    dy, dx = np.gradient(h)
    normal = np.stack((-dx, dy, np.ones_like(h)), axis=2)
    normal /= np.linalg.norm(normal, axis=2, keepdims=True)
    Image.fromarray(np.rint(127.5*(normal+1)).astype("uint8")).save(folder / "InterloperNormal.png")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("folder", type=Path)
    parser.add_argument("source", type=Path)
    parser.add_argument("font", type=Path)
    args = parser.parse_args()
    compose(args.folder, args.source, args.font)

"""Compose the Interloper atlas from the two accepted base paints and exported UVs.

Run with Python, Pillow, NumPy and SciPy: compose_skin.py <export_dir> <source_dir> <bold_font.ttf>
"""
import argparse
import json
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw, ImageFont, ImageFilter
from scipy.ndimage import binary_erosion, distance_transform_edt, gaussian_filter

from paint_context import BOUNDS, SIZE


N = 4096
INK = "#26272a"
OCHRE = "#e7b646"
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
    shade = rgb.mean(axis=2, keepdims=True)
    neutral = (123, 124, 129) if name == "shell" else (111, 113, 118)
    rgb = np.clip(neutral + (shade - np.median(shade))*1.4, 0, 255).astype("uint8")
    l, t, r, b = box(*BOUNDS[name])
    return Image.fromarray(rgb).resize((r-l, b-t), Image.Resampling.LANCZOS), (l, t)


def stencil(atlas, font, text, center, width, height, bounds, flip):
    face = ImageFont.truetype(str(font), 180)
    glyph = Image.new("L", (int(face.getlength(text))+32, 256))
    ImageDraw.Draw(glyph).text((12, 0), text, 255, font=face)
    glyph = glyph.crop(glyph.getbbox()).resize((round(width*N), round(height*N)), Image.Resampling.LANCZOS)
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


def bay_paint(folder, atlas, relief):
    with np.load(folder / "bay.npz") as bake:
        depth, base = bake["depth"], bake["base"]
    shadow = np.zeros_like(depth)
    for radius in (4, 16, 40):
        shadow += np.clip((gaussian_filter(depth, radius)-depth)*1024/radius, 0, 1)
    paint = base * (1 - .19*shadow[:,:,None])
    detail = (depth - gaussian_filter(depth, 10))*1024
    origin = pt(.02, .1975)
    atlas.paste(Image.fromarray(np.rint(paint).astype("uint8")), origin)
    relief.paste(Image.fromarray(np.clip(128 + detail*7, 55, 201).astype("uint8")), origin)


def compose(folder, source, font):
    nodes = json.loads((folder / "interloper.json").read_text())["nodes"]
    atlas = Image.new("RGB", (N, N), "#77787d")
    for name in BOUNDS:
        paint, origin = base(source, name)
        atlas.paste(paint, origin)
    color = ImageDraw.Draw(atlas)
    relief = Image.new("L", atlas.size, 128)
    profile = ImageDraw.Draw(relief)
    for i, tone in enumerate(("#77787d", "#10181d", "#414c51", "#68747b", "#889295", "#27353f", "#7c8065")):
        u = .045 + i*.09
        color.rectangle(box(u-.03, .42, u+.03, .48), tone)
    for l, r, tone in ((.9032, .99, "#aeafb0"), (.79, .801, OCHRE),
                       (.171, .1832, "#37393e"), (.02, .06, "#49494d"),
                       (.632, .638, "#38393d")):
        color.rectangle(box(l, .50, r, .99), tone)

    def groove(a, b):
        line = (pt(*a), pt(*b))
        color.line(line, "#53555a", 3)
        profile.line(line, 79, 4)

    for u in SEAMS:
        groove((u, .505), (u, .985))
        if u not in (.1832, .638, .9032):
            continue
        for v in np.arange(.515, .98, .47/40):
            x, y = pt(u+.006, v)
            color.ellipse((x-5, y-5, x+5, y+5), "#8c8c90", "#505156", 2)
            profile.ellipse((x-5, y-5, x+5, y+5), 69)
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
            row = mid + (.014 if flip else -.014)
            stencil(atlas, font, "LRMC-2", (.71, row), .076, .012, (l,b,r,t), flip)
            stencil(atlas, font, "INTERLOPER", (.553, row), .085, .0085, (l,b,r,t), flip)
            color.rectangle(box(.759, row-.008, .779, row+.008), "#b5b5b4")
            for j in range(-2, 3):
                v = row + j*.002
                color.line((pt(.762, v), pt(.776, v)), "#707075", 2)
            for u in (.258, .85):
                rect = box(u-.029, row-.014, u+.029, row+.014)
                color.rounded_rectangle(rect, 18, outline="#424347", width=4)
                profile.rounded_rectangle(rect, 18, outline=69, width=5)
                color.rectangle(box(u-.01, row-.003, u+.01, row+.003), INK)
                color.rectangle(box(u, row-.002, u+.009, row+.002), "#929398")
        else:
            for u in (.26, .71):
                rect = box(u-.036, mid-.012, u+.036, mid+.012)
                color.rounded_rectangle(rect, 16, outline="#54565b", width=4)
                profile.rounded_rectangle(rect, 16, outline=55, width=5)
                color.rectangle(box(u-.013, mid-.002, u+.013, mid+.002), INK)
    bay_paint(folder, atlas, relief)
    color.rectangle(box(.76, .29, .99, .335), "#555b60")
    for u in np.linspace(.77, .95, 7):
        panel = box(u+.002, .303, u+.028, .322)
        color.rounded_rectangle(panel, 15, fill="#43494e", outline="#363c42", width=3)
        profile.rounded_rectangle(panel, 15, fill=65)
        for v in (.302, .323):
            x,y = pt(u+.001, v)
            color.ellipse((x-2,y-2,x+2,y+2), "#999fa2")
    rng = np.random.default_rng(17)
    for bounds in BOUNDS.values():
        l, t, r, b = box(*bounds)
        field = np.array(atlas.crop((l,t,r,b)))
        grain = rng.normal(0, 3, field.shape[:2]).astype(np.int16)
        field = np.clip(field + grain[:,:,None], 0, 255).astype("uint8")
        atlas.paste(Image.fromarray(field), (l,t))
    atlas.save(folder / "Interloper.png")
    h = np.asarray(relief.filter(ImageFilter.GaussianBlur(1.25)), dtype=np.float32) / 64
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

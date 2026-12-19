"""Trace the Eyeball-XL loadout icon in plan view.

Run: python art/source/eyeball/eyeball_icon.py <eyeball_xl.json> <icon.png>
"""
import json
import math
import sys

from PIL import Image, ImageDraw, ImageFilter

from eyeball_shape import FIN_ROOT, JOINTS, R, STRAKE, TAIL_FIN, WARHEAD_BAND

WIDTH, HEIGHT, MARGIN, LINE, INK, SUPER = 1774, 887, 60, 5, "white", 2

with open(sys.argv[1], encoding="utf8") as source:
    mesh = json.load(source)
v = mesh["vertices"]
tail, tip = min(v[2::3]), max(v[2::3])
scale = (WIDTH - 2 * MARGIN) * SUPER / (tip - tail)
width = LINE * SUPER


def point(z, x):
    return MARGIN * SUPER + (tip - z) * scale, HEIGHT * SUPER / 2 - x * scale


points = [point(v[i + 2], v[i]) for i in range(0, len(v), 3)]
mask = Image.new("L", (WIDTH * SUPER, HEIGHT * SUPER))
draw = ImageDraw.Draw(mask)
for sub in mesh["submeshes"]:
    indices = sub["indices"]
    for i in range(0, len(indices), 3):
        draw.polygon([points[j] for j in indices[i:i + 3]], fill=255)

image = Image.new("RGB", mask.size, "black")
image.paste(INK, mask=mask.filter(ImageFilter.FIND_EDGES).filter(ImageFilter.MaxFilter(width | 1)))
draw = ImageDraw.Draw(image)
for z in (*JOINTS, WARHEAD_BAND - 0.03, WARHEAD_BAND + 0.03):
    draw.line([point(z, R), point(z, -R)], fill=INK, width=width)

# The narrow forward step lies inside the body outline in plan view. Draw the upper pair over the hull.
for plate in (STRAKE, TAIL_FIN):
    for sign in (-1, 1):
        outline = [point(z, sign * (FIN_ROOT + h) * math.cos(math.pi / 4)) for z, h in plate]
        draw.polygon(outline, fill="black")
        draw.line(outline + outline[:1], fill=INK, width=width, joint="curve")

image.resize((WIDTH, HEIGHT), Image.Resampling.LANCZOS).save(sys.argv[2])

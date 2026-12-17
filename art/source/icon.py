"""Draw a loadout icon from a model's baked mesh: its side silhouette as light line art on black.

Run: python art/source/icon.py <model.json> <icon.png> [thicken]
Matches the other loadout icons (lance_icon.py): 1774 x 887, nose left, the body's depth scaled by thicken (1.6 by
default) so a slim round still reads at icon size.
"""
import json
import sys

from PIL import Image, ImageDraw, ImageFilter

WIDTH, HEIGHT, MARGIN, LINE, INK, SUPER = 1774, 887, 60, 7, (214, 219, 214), 2


def main(model_path, out, thicken=1.6):
    with open(model_path, encoding="utf8") as f:
        model = json.load(f)
    v = model["vertices"]
    points = [(v[i + 2], v[i + 1]) for i in range(0, len(v), 3)]
    z0, z1 = min(p[0] for p in points), max(p[0] for p in points)
    mid_y = (min(p[1] for p in points) + max(p[1] for p in points)) / 2
    scale = (WIDTH - 2 * MARGIN) / (z1 - z0) * SUPER
    project = lambda p: ((MARGIN * SUPER + (z1 - p[0]) * scale), HEIGHT * SUPER / 2 - (p[1] - mid_y) * thicken * scale)
    mask = Image.new("L", (WIDTH * SUPER, HEIGHT * SUPER), 0)
    draw = ImageDraw.Draw(mask)
    for sub in model["submeshes"]:
        idx = sub["indices"]
        for i in range(0, len(idx), 3):
            draw.polygon([project(points[idx[i + k]]) for k in range(3)], fill=255)
    edge = mask.filter(ImageFilter.FIND_EDGES).filter(ImageFilter.MaxFilter(LINE * SUPER | 1))
    image = Image.new("RGB", mask.size, "black")
    image.paste(INK, mask=edge)
    image.resize((WIDTH, HEIGHT), Image.Resampling.LANCZOS).save(out)


if __name__ == "__main__":
    main(sys.argv[1], sys.argv[2], *map(float, sys.argv[3:4]))

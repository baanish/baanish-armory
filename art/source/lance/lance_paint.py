"""Paint the AGK-4 Lance's colour atlas (lance.png), which bake_lance.py weathers into the round's game maps.

Run: python art/source/lance/lance_paint.py <output.png> <lance.json>
Paints after the rocket's export (export_lance_meshes.py), since the stencil is turned to read upright on the mesh.
APKWS-style rocket: olive drab body, black joint band, yellow warhead band, white "AGK-4" stencil on the fourth
motor casing, dark nozzle and tip, dark glass windows. Alpha is smoothness.
"""
import json
import os
import sys

from PIL import Image, ImageDraw

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), ".."))
from lance_shape import ATLAS  # noqa: E402
from stencil import stamp  # noqa: E402

SIZE = 1024
OLIVE, OLIVE_DARK, OLIVE_LIGHT = (78, 83, 50), (64, 68, 42), (86, 91, 56)
PAINT = {
    "motor": (OLIVE, 90), "motor_stencil": (OLIVE, 90), "aft": (OLIVE_DARK, 90), "guidance": (OLIVE_LIGHT, 90),
    "warhead": (OLIVE, 90), "band_black": ((25, 25, 26), 80), "band_yellow": ((214, 170, 30), 90),
    "band_olive": (OLIVE_DARK, 90), "tip": ((55, 57, 60), 140), "nozzle": ((60, 58, 56), 120),
    "throat": ((30, 30, 30), 60), "glass": ((18, 26, 34), 230), "fin": (OLIVE_DARK, 90),
}


def box(name):
    u0, v0, u1, v1 = ATLAS[name]
    return round(u0 * SIZE), round((1 - v1) * SIZE), round(u1 * SIZE), round((1 - v0) * SIZE)


def main(out, rocket_path):
    atlas = Image.new("RGBA", (SIZE, SIZE))
    draw = ImageDraw.Draw(atlas)
    for name, (colour, smooth) in PAINT.items():
        left, top, right, bottom = box(name)
        draw.rectangle((left, top, right - 1, bottom - 1), fill=colour + (smooth,))
    with open(rocket_path, encoding="utf8") as f:
        rocket = json.load(f)
    for flank in ((1.0, 0.0, 0.0), (-1.0, 0.0, 0.0)):
        stamp(atlas, rocket, ATLAS["motor_stencil"], flank, "AGK-4", 0.03, (232, 232, 226), 90, at=0.6)
    atlas.save(out)
    print("wrote", out)


if __name__ == "__main__":
    main(*sys.argv[1:3])

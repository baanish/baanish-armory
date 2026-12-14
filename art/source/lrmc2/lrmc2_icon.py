"""Draw the LRMC-2 loadout icon from the carrier's own shape, in the stock weapon icons' style.

Run: python art/source/lrmc2/lrmc2_icon.py [output.png]
Light line art on black, like the stock icons and the AGK-4 Lance icon: the side outline, nose left, with the chin
intake and its mouth, the nozzle, a canted tail fin, the wing root edge-on under the belly and the flank bay
doors. The LRMC-4G and LRMC-2B fly the same airframe, so this one drawing serves all three. Same 1774 x 887 canvas as
the Eyeball-XL icon, so the same import settings apply.
"""
import math
import os
import sys
from pathlib import Path

from PIL import Image, ImageDraw

BUILD = Path(__file__).resolve().parent / "build_lrmc2.py"
source = BUILD.read_text(encoding="utf8")
shape = {"math": math}
exec(source[source.index("LENGTH = 5.0"):source.index("RING = ")], shape)
exec(source[source.index("def smoothstep"):source.index("def material")], shape)
exec(source[source.index("INTAKE_LIP_Y, INTAKE_BACK_Y ="):source.index("# The duct is the scoop's own inside")], shape)
S = type("Shape", (), shape)

WIDTH, HEIGHT = 1774, 887
MARGIN = 70
LINE = 7               # line width at full size: the stock icons' 2 px at 512
INK = (214, 219, 214)  # the stock icons' line colour
SUPERSAMPLE = 2

s = SUPERSAMPLE
width = LINE * s
scale = (WIDTH - 2 * MARGIN) / S.LENGTH
z_mid = 0.05


def px(y, z):
    """Canvas point for station y (along the carrier, tip at the left margin) and height z."""
    return ((MARGIN + (S.LENGTH - y) * scale) * s, (HEIGHT / 2 - (z - z_mid) * scale) * s)


def fairing_floor(y):
    if y > S.INTAKE_LIP_Y:
        return S.bottom_z(0, y)
    u = S.smoothstep(S.INTAKE_BACK_Y, S.INTAKE_LIP_Y - 0.25, y)
    a, _, b, zc = S.section(y)[:4]
    return min(zc - b - S.INTAKE_DEPTH * u, S.bottom_z(0, y))


image = Image.new("RGB", (WIDTH * s, HEIGHT * s), "black")
draw = ImageDraw.Draw(image)
ys = [S.TAIL_Y + (S.LENGTH - S.TAIL_Y) * i / 200 for i in range(201)]

# Tail fin: one of the two canted fins, at its projected height, drawn first so the body outline covers its root.
fin = S.FIN
cant = S.FIN_CANT
rise = fin["span"] * math.cos(cant)
root_le, root_te = S.FIN_Y + fin["root_chord"] / 2, S.FIN_Y - fin["root_chord"] / 2
tip_le = root_le - fin["sweep"]
root_z = S.top_z(0, S.FIN_Y)
draw.polygon([px(root_te, root_z), px(root_le, root_z), px(tip_le, root_z + rise), px(tip_le - fin["tip_chord"], root_z + rise)],
             fill="black", outline=INK, width=width)

top = [px(y, S.top_z(0, y)) for y in ys[:-1]] + [px(S.LENGTH, S.TIP_Z)]
bottom = [px(y, fairing_floor(y)) for y in reversed(ys[:-1])]
nozzle_lip = [px(0.0, S.NOZZLE_Z - S.NOZZLE_RADIUS), px(0.0, S.NOZZLE_Z + S.NOZZLE_RADIUS)]
draw.polygon([nozzle_lip[1]] + top + bottom + [nozzle_lip[0]], fill="black", outline=INK, width=width)


def line(*points):
    draw.line([px(*p) for p in points], fill=INK, width=width, joint="curve")


line((S.TAIL_Y, S.NOZZLE_Z - S.TAIL_SECTION[2]), (S.TAIL_Y, S.NOZZLE_Z + S.TAIL_SECTION[1]))   # nozzle into the body
belly = S.bottom_z(0, S.INTAKE_LIP_Y)
line((S.INTAKE_LIP_Y, belly), (S.INTAKE_LIP_Y, fairing_floor(S.INTAKE_LIP_Y)))                  # intake mouth
line((S.INTAKE_LIP_Y - 0.06, belly - 0.03), (S.INTAKE_LIP_Y - 0.06, fairing_floor(S.INTAKE_LIP_Y) + 0.03))
bay_ys = [S.BAY[0] + (S.BAY[1] - S.BAY[0]) * i / 60 for i in range(61)]
upper = [(y, min(S.DOOR_TOP, S.top_z(0, y) - 0.05)) for y in bay_ys]
lower = [(y, max(-S.DOOR_BOTTOM, S.bottom_z(0, y) + 0.03)) for y in bay_ys]
line(*upper, *reversed(lower), upper[0])                                                         # flank bay doors
line(*[(y, S.section(y)[3]) for y in bay_ys])                                                    # door split at the chine
wing_z = S.bottom_z(0, S.WING_PIVOT_Y) - 0.05
half = S.WING["root_chord"] / 2
draw.rounded_rectangle([px(S.WING_PIVOT_Y + half, wing_z + 0.02), px(S.WING_PIVOT_Y - half, wing_z - 0.02)],
                       radius=0.02 * scale * s, outline=INK, width=width)

out = sys.argv[1] if len(sys.argv) > 1 else str(Path(__file__).resolve().parent / "lrmc2_icon.png")
image.resize((WIDTH, HEIGHT), Image.LANCZOS).save(out)
print("wrote", out)

"""Draw the Eyeball-XL loadout icon from its shape, in the stock weapon icons' style.

Run: python art/source/eyeball/eyeball_icon.py <icon.png>
Light line art on black, like the stock icons and the AGK-4 Lance icon: the body outline, nose left, symmetric about
its axis, with one strake and one tail fin above and below (the X's 45-degree pairs as seen from the side) and panel
lines at the joints. The rail hooks, umbilical, raceway and sensor facets are left out: they sit on one side only
and break the outline at icon size. 1774 x 887, depth scaled by THICKEN so the slim round still reads.
"""
import math
import sys

from PIL import Image, ImageDraw

from eyeball_shape import FIN_ROOT, JOINTS, OUTLINE, R, STRAKE, TAIL, TAIL_FIN, TIP

WIDTH, HEIGHT, MARGIN, LINE, INK, SUPER = 1774, 887, 60, 7, (214, 219, 214), 2
THICKEN = 1.6

scale = (WIDTH - 2 * MARGIN) / (TIP - TAIL) * SUPER
mid = HEIGHT * SUPER / 2
width = LINE * SUPER


def point(z, r):
    return MARGIN * SUPER + (TIP - z) * scale, mid - r * THICKEN * scale


image = Image.new("RGB", (WIDTH * SUPER, HEIGHT * SUPER), "black")
draw = ImageDraw.Draw(image)
# Drawn first so the body outline covers their roots.
for plate in (STRAKE, TAIL_FIN):
    for sign in (-1, 1):
        draw.polygon([point(z, sign * (FIN_ROOT + h) * math.cos(math.pi / 4)) for z, h in plate],
                     fill="black", outline=INK, width=width)
draw.polygon([point(z, r) for z, r in OUTLINE] + [point(z, -r) for z, r in reversed(OUTLINE)],
             fill="black", outline=INK, width=width)
for z in JOINTS:
    draw.line([point(z, R), point(z, -R)], fill=INK, width=width)
image.resize((WIDTH, HEIGHT), Image.Resampling.LANCZOS).save(sys.argv[1])

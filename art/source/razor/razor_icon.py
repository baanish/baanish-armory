"""Draw the LRMC loadout icon from Razor's own shape, in the stock weapon icons' style.

Run: python art/source/razor/razor_icon.py [output.png]
Light line art on black, like the stock icons and the AGK-4 Lance icon: the side outline, nose left, with the folded
wing under the belly, a deployed tail fin, the sawtooth bay doors and their split, and the lips of the intake and
exhaust. All four carriers fly one airframe, so one drawing serves them all. Same 1774 x 887 canvas as the Eyeball-XL
icon, so the same import settings apply.
"""

import sys
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw

from razor_shape import LENGTH, Razor

WIDTH, HEIGHT = 1774, 887
MARGIN = 70
LINE = 7  # line width at full size: the stock icons' 2 px at 512
INK = (214, 219, 214)  # the stock icons' line colour
SUPERSAMPLE = 2

shape = Razor().build()
scale = (WIDTH - 2 * MARGIN) / LENGTH
image = Image.new("RGB", (WIDTH * SUPERSAMPLE, HEIGHT * SUPERSAMPLE), "black")
draw = ImageDraw.Draw(image)


def px(y, z):
    """Canvas point for station y (along the carrier, nose at the left margin) and height z."""
    return (MARGIN + (LENGTH - y) * scale) * SUPERSAMPLE, (HEIGHT / 2 - (z - 0.03) * scale) * SUPERSAMPLE


def outline(points):
    points = [px(*p) for p in points]
    draw.polygon(points, fill="black")
    draw.line(points + points[:2], fill=INK, width=LINE * SUPERSAMPLE, joint="curve")


def line(*points):
    draw.line([px(*p) for p in points], fill=INK, width=LINE * SUPERSAMPLE, joint="curve")


fin = shape.posed("FinR", fins=1)[0][:50].reshape(5, 10, 3)
outline([*((ring[0, 1], ring[:, 2].mean()) for ring in fin), *((ring[4, 1], ring[:, 2].mean()) for ring in fin[::-1])])
wing = np.vstack([shape.posed(name)[0] for name in ("WingR", "WingL", "Pivot")])
low, high = wing.min(0), wing.max(0)
outline([(low[1], low[2]), (high[1], low[2]), (high[1], -0.2), (low[1], -0.2)])
stations = shape.breaks
outline([(y, shape.half(y)[0, 1]) for y in stations] + [(y, shape.half(y)[5, 1]) for y in reversed(stations)])
line(*((y, shape.edge(y, 0)[2]) for y in stations if 0.85 <= y <= 4.6))
upper = shape.posed("BayDoorRUpper")[0][: 5 * (len([y for y in stations if 0.85 < y < 4.6]) + 2)].reshape(-1, 5, 3)
lower = shape.posed("BayDoorRLower")[0][: 3 * len(upper)].reshape(-1, 3, 3)
for end in (0, -1):
    line(*(tuple(p[1:]) for p in np.vstack([upper[end], lower[end, 1:]])))
line(*(tuple(p[1:]) for p in upper[:, 0]))
for y in (0.09, 4.9):
    line((y, shape.half(y)[0, 1]), (y, shape.half(y)[5, 1]))

out = Path(sys.argv[1]) if len(sys.argv) > 1 else Path(__file__).resolve().parent / "razor_icon.png"
image.resize((WIDTH, HEIGHT), Image.LANCZOS).save(out)
print("wrote", out)

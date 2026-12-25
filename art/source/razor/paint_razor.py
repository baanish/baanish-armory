"""Paint the Razor airframe's charcoal radar-absorbing coat: one 4096 px atlas per carrier.

Run with Python, Pillow, NumPy and SciPy: paint_razor.py <export_dir> [font_dir]
Writes Interloper.png, Interloper2B.png, Interloper4G.png and Interloper4S.png with smoothness in alpha, plus the
normal and occlusion maps the material layout needs. The coat is matte. Its faint tape bands follow the door edges, the
chines and a sawtooth ring at each end, and dark lines sit only where something opens. The tan and pale markings are
painted on after the coat is neutralised, so they keep their colour.
"""

import sys
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw, ImageFilter, ImageFont
from scipy.optimize import brentq

import razor_atlas as atlas
from razor_shape import BAY_FRAMES, RACKS, RAM_Y, Razor

OUT = Path(sys.argv[1])
FONTS = Path(sys.argv[2] if len(sys.argv) > 2 else "C:/Windows/Fonts")
N = atlas.SHEET
BASE, SUB, LINE, EDGE = "#414951", "#343b41", "#242b31", "#565f66"
PALE, MUTE, TAN, RUBBER = "#888f94", "#7b858c", "#b38a57", "#22282d"
# In the game's low sun a smoother coat shines as bright as its own colour. The faint blue answers the sun's warmth.
COAT_ROUGHNESS, RUBBER_ROUGHNESS = 0.85, 0.9
COAT_TONE = 0.942, 0.93, 0.956
FRAMES = [0.665, 1.84, 2.48, 3.83, 4.49]
TOOTH, TOOTH_DEPTH, TOOTH_WIDTH = 0.0512, 0.046, 0.016
# Carrier: markings as (file, designation, name, bars, how many are solid).
CARRIERS = [
    ("Interloper", "2", "INTERLOPER", 2, 2),
    ("Interloper2B", "2B", "ASSASSIN", 2, 1),
    ("Interloper4G", "4G", "TROJAN", 4, 4),
    ("Interloper4S", "4S", "SABOTEUR", 4, 0),
]

shape = Razor().build()


def xy(x, z):
    return round(x * N), round((0.55 - z) * N)


def tooth(s):
    return (np.abs((s / TOOTH) % 2 - 1) - 0.5) * TOOTH_DEPTH


def sawtooth_ring(count, low, high):
    """The station where a ring of whole teeth closes on itself round the body, its length, and its crown crossing."""
    length = count * TOOTH

    def seam(y, bottom):
        x, z = shape.half(y)[4 if bottom else 2]
        if bottom and y < 1:
            x, z = 0.385, -0.241
        return (length - x if bottom else x), z

    def crossing(center, bottom):
        y = brentq(lambda y: y - center + tooth(seam(y, bottom)[0]), center - TOOTH_DEPTH, center + TOOTH_DEPTH)
        return sum(seam(y, bottom))

    center = brentq(lambda y: crossing(y, 0) - crossing(y, 1), low, high)
    return center, length, crossing(center, 0)


RINGS = [sawtooth_ring(21, 0.15, 0.18), sawtooth_ring(11, 4.9, 4.925)]


class Sheet:
    def __init__(self, width):
        self.image = Image.new("RGB", (width * N, N), BASE)
        self.draw = ImageDraw.Draw(self.image)
        self.tape = Image.new("L", self.image.size)
        self.gaps = Image.new("L", self.image.size)

    def fill(self, points, color):
        self.draw.polygon([xy(*p) for p in points], fill=color)

    def stroke(self, points, color=LINE, width=2):
        self.draw.line([xy(*p) for p in points], fill=color, width=width, joint="curve")

    def dot(self, x, z, r, color):
        i, j = xy(x, z)
        self.draw.ellipse((i - r, j - r, i + r, j + r), fill=color)

    def band(self, points, width=21, tone="#4c545b"):
        self.stroke(points, tone, width)
        ImageDraw.Draw(self.tape).line([xy(*p) for p in points], fill=255, width=width, joint="curve")

    def panel(self, x, z, w, h, k=0.014, tone=None, tape="#4c545b"):
        points = []
        for a, b, start in ((x + w - k, z + h - k, 0), (x + k, z + h - k, 90), (x + k, z + k, 180), (x + w - k, z + k, 270)):
            for angle in np.radians(np.linspace(start, start + 90, 9)):
                points.append((a + k * np.cos(angle), b + k * np.sin(angle)))
        points += points[:1]
        if h > 0.07:
            self.band(points, 26, tape)
        if tone:
            self.fill(points, tone)
        self.stroke(points, LINE, 3)
        ImageDraw.Draw(self.gaps).line([xy(*p) for p in points], fill=255, width=3, joint="curve")

    def latch(self, x, z):
        self.panel(x - 0.032, z - 0.009, 0.064, 0.018, 0.004, SUB)
        self.stroke([(x - 0.022, z + 0.001), (x + 0.008, z + 0.001)], MUTE, 3)
        self.dot(x + 0.021, z, 2, EDGE)

    def fasteners(self, points, pitch=0.026):
        points = np.array(points)
        lengths = np.r_[0, np.cumsum(np.linalg.norm(np.diff(points, axis=0), axis=1))]
        for t in np.arange(0.012, lengths[-1] - 0.006, pitch):
            x, z = (np.interp(t, lengths, a) for a in points.T)
            i, j = xy(x, z)
            if not self.tape.crop((i - 4, j - 4, i + 5, j + 5)).getbbox():
                self.dot(x, z, 1, tuple(v - 4 for v in self.image.getpixel((i, j))))

    def teeth(self, face):
        for center, length, offset in RINGS:
            lo, hi = round((center - 0.045) * N), round((center + 0.045) * N)
            y = (np.arange(lo, hi) + 0.5) / N
            z = 0.55 - (np.arange(N)[:, None] + 0.5) / N
            if face == "top":
                s = np.abs(z - 0.05)
            elif face == "bottom":
                s = length - np.abs(z - 0.05)
            else:
                sections = np.array([shape.half(v) for v in y])
                top, high = sections[:, 2, :].T
                bottom, low = sections[:, 4, :].T if center > 4 else (0.385, -0.241)
                s = offset - z
                for edge, delta in ((high, top + high - offset), (low, length - bottom + low - offset)):
                    s = s + delta * np.maximum(0, 1 - np.abs(z - edge) / 0.017) ** 2
            distance = np.abs(y - center + tooth(s)) / np.hypot(1, TOOTH_DEPTH / TOOTH)
            coverage = Image.fromarray(np.uint8(np.clip((TOOTH_WIDTH / 2 - distance) * N + 0.5, 0, 1) * 255))
            self.image.paste("#4b535a", (lo, 0, hi, N), coverage)
            self.tape.paste(255, (lo, 0, hi, N), coverage)

    def roughness(self, tape_gloss, rubber=False):
        tape = np.asarray(self.tape.filter(ImageFilter.GaussianBlur(0.68)), float) / 255
        rough = COAT_ROUGHNESS - tape_gloss * tape
        if rubber:
            rough += (RUBBER_ROUGHNESS - rough) * np.asarray(self.gaps, float) / 255
        return Image.fromarray(np.uint8(np.round((1 - rough) * 255)))


def neutral(image):
    grey = image.convert("L", (0.213, 0.715, 0.072, 0))
    return Image.merge("RGB", [grey.point([round(v * share) for v in range(256)]) for share in COAT_TONE])


def side_sheet():
    s = Sheet(5)
    s.fill([(0, -0.44), (5, -0.44), (5, -0.085), (0.7, -0.041), (0, -0.143)], "#3c444c")
    s.fill([(0, -0.44), (0.049, -0.44), (0.074, -0.115), (0.049, 0.1), (0, 0.1)], "#504f4f")
    n = 2 + sum(0.85 < y < 4.6 for y in shape.breaks)
    upper = shape.posed("BayDoorRUpper")[0][: 5 * n].reshape(n, 5, 3)
    lower = shape.posed("BayDoorRLower")[0][: 3 * n].reshape(n, 3, 3)
    for i in (0, -1):
        s.band([tuple(p[1:]) for p in np.vstack([upper[i], lower[i, 1:]])], 36)
    for points in (upper[:, 1, 1:], (upper[:, 3, 1:] + upper[:, 4, 1:]) * 0.5):
        s.band([tuple(p) for p in points], 16, "#484f56")
    s.band([(y, shape.edge(y, 0)[2]) for y in shape.breaks], 30, "#4b535b")
    s.band([(y, shape.edge(y, 1)[2]) for y in shape.breaks], 22)
    s.teeth("side")
    for x in FRAMES:
        a, b, c, e = shape.half(x)[[2, 3, 4, 5], 1]
        s.fasteners([(x, e + 0.012), (x, b - 0.009)])
        s.fasteners([(x, b + 0.009), (x, a - 0.012)])
    for x, z, tape in [(1.05, 0.072, "#4c545b"), (4.215, -0.007, "#50585e")]:
        s.panel(x, z, 0.155, 0.091, 0.022, "#444c53", tape)
        s.latch(x + 0.077, z + 0.041)
        for a, b in [(0.024, 0.062), (0.13, 0.018)]:
            s.dot(x + a, z + b, 2, EDGE)
    for x in (1.63, 2.7, 3.3):
        for z in (-0.16, shape.edge(x, 0.888)[2]):
            if x == 1.63 and z < 0:
                continue
            s.panel(x - 0.059, z - 0.017, 0.118, 0.034, 0.012, "#3b434a")
            for u in (-0.044, 0.044):
                s.dot(x + u, z, 2, EDGE)
            s.stroke([(x - 0.026, z), (x + 0.026, z)], LINE, 3)
            s.stroke([(x - 0.024, z + 0.002), (x + 0.024, z + 0.002)], EDGE, 1)
    s.panel(1.30, 0.083, 0.33, 0.111, 0.032, "#3d454c")
    for x in (1.338, 1.592):
        for z in (0.107, 0.171):
            s.dot(x, z, 2, "#60676d")
    s.latch(1.464, 0.106)
    return s


def markings(coat, side, designation, name, bars, solid):
    """Letter one flank. The left flank runs the other way along the body, so positions mirror and letters do not."""
    s = Sheet(5)
    s.image = coat.copy()
    s.draw = ImageDraw.Draw(s.image)

    def at(y):
        return y if side == "R" else 5 - y

    def text(x, z, size, words, color=PALE, anchor="mm", font="bahnschrift.ttf"):
        s.draw.text(xy(x, z), words, fill=color, font=ImageFont.truetype(str(FONTS / font), size), anchor=anchor)

    for x in (at(1.66), at(2.30)):
        s.fill([(x - 0.018, -0.118), (x + 0.018, -0.118), (x, -0.15)], TAN)
        s.stroke([(x - 0.045, -0.159), (x + 0.045, -0.159)], TAN, 2)
        text(x, -0.096, 16, "LIFT", MUTE, font="ARIALNB.TTF")
    text(at(1.465), 0.155, 18, "ACCESS   03", MUTE)
    x = at(0.357)
    s.stroke([(x - 0.03, -0.024), (x, 0.028), (x + 0.03, -0.024), (x - 0.03, -0.024)], TAN, 3)
    for j in (-1, 0, 1):
        s.stroke([(x + j * 0.008, -0.015), (x + j * 0.008 - 0.002, -0.009), (x + j * 0.008 + 0.001, -0.002)], TAN, 2)
    text(x, -0.051, 18, "HOT", MUTE, font="ARIALNB.TTF")
    text(at(3.958), 0.041, 15, "NO STEP", MUTE)
    x = at(3.127) - 0.474
    for i in range(bars):
        u = x + i * 0.041 + (0.041 if bars == 2 else 0)
        bar = [(u, 0.059), (u + 0.026, 0.059), (u + 0.054, 0.144), (u + 0.028, 0.144)]
        if i < solid:
            s.fill(bar, TAN)
        else:
            s.stroke(bar + bar[:1], TAN, 5)
    text(x + 0.216, 0.104, 75, "LRMC-" + designation, anchor="lm")
    s.stroke([(x + 0.589, 0.069), (x + 0.589, 0.14)], MUTE, 2)
    text(x + 0.62, 0.106, 40, name, MUTE, anchor="lm", font="ARIALNB.TTF")
    written = np.any(np.asarray(coat) != np.asarray(s.image), axis=2)
    out = neutral(coat)
    out.paste(s.image, mask=Image.fromarray(written))
    return out


def top_sheet():
    s = Sheet(5)
    for side in (-1, 1):
        s.band([(y, 0.05 + side * (0.235 if y <= 3.3 else 0.235 - (y - 3.3) * 0.05)) for y in shape.breaks], 19)
        s.band([(y, 0.05 + side * shape.half(y)[2, 0]) for y in shape.breaks], 32)
        for x in (1.62, 2.31):
            u = 0.05 + side * 0.172
            s.panel(x - 0.043, u - 0.024, 0.086, 0.048, 0.014, "#3d454d")
            s.dot(x, u, 6, EDGE)
            s.dot(x, u, 4, LINE)
    s.teeth("top")
    for x in FRAMES:
        a = shape.half(x)[2, 0] - 0.015
        s.fasteners([(x, 0.05 - a), (x, 0.05 + a)])
    s.panel(3.98, -0.069, 0.313, 0.238, 0.056, "#424a52")
    for x in (4.014, 4.259):
        for z in (-0.008, 0.108):
            s.dot(x, z, 3, EDGE)
    s.latch(4.216, 0.05)
    return s


def bottom_sheet():
    s = Sheet(5)
    s.panel(3.51, -0.06, 0.264, 0.22, 0.037, "#3e454a")
    s.latch(3.719, 0.05)
    pocket = [(0.605, 0), (0.605, 0.265), (0.627, 0.296), (2.70, 0.296), (2.86, 0.151), (2.96, 0.106), (3.16, 0.045), (3.182, 0)]
    for side in (-1, 1):
        s.band([(y, 0.05 + side * (0.206 - max(0, y - 4.21) * 0.09)) for y in shape.breaks if y >= 2.8], 19)
        s.band([(y, 0.05 + side * shape.half(y)[4, 0]) for y in shape.breaks], 30)
        s.band([(y, 0.05 + side * x) for y, x in pocket], 27)
        for x in FRAMES:
            s.fasteners([(x, 0.05 + side * (0.310 if x < 2.8 else 0.006)), (x, 0.05 + side * (shape.half(x)[4, 0] - 0.009))])
    s.teeth("bottom")
    return s


def blade_sheet(part):
    s = Sheet(3 if part == "Cover" else 2)
    if part == "Cover":
        sections = [(0.605, -0.265, 0.265), (0.627, -0.288, 0.288), (2.25, -0.288, 0.288), (2.306, -0.232, 0.232)]
    else:
        rings = np.asarray(shape.parts[part + "R"].v)[:50].reshape(5, 10, 3)
        sections = [(ring[0, 0], ring[0, 1], ring[4, 1]) for ring in rings]
    for j, sign in ((1, -1), (2, 1)):
        points = [(t[0], 0.05 + t[j]) for t in sections]
        s.band(points, 30 if part == "Fin" else 48)
        if part != "Fin":
            s.fasteners([(x, z - sign * 0.041) for x, z in points], 0.027)
    for x, z, u in (sections[0], sections[-1]):
        s.band([(x, 0.05 + z), (x, 0.05 + u)], 24, "#495159")
    return s


def place(target, name, sheet):
    crop, corner = atlas.REGIONS[name]
    part = sheet.crop(crop)
    target.paste(part.resize([round(v * atlas.SCALE) for v in part.size], Image.Resampling.LANCZOS), corner)


def swatch(name):
    color, rough = atlas.SWATCHES[name]
    rgb = np.array([int(color[i : i + 2], 16) for i in (0, 2, 4)]) / 255
    if name in atlas.NEUTRAL:
        rgb = (np.array([0.213, 0.715, 0.072]) @ rgb**2.2) ** (1 / 2.2) * np.array(COAT_TONE)
    return tuple(int(round(v * 255)) for v in rgb), round((1 - rough) * 255)


def paint_bay(coat, smooth, normal):
    steel, light, dark = "#849198", "#c1c9c9", "#252e36"

    def panel(bounds, radius, color, level):
        paint.rounded_rectangle(bounds, radius, color)
        relief.rounded_rectangle(bounds, radius, level)

    def bolt(x, y, r=5):
        for size, color, level in ((r + 2, dark, 72), (r, light, 181), (r // 2, LINE, 101)):
            panel((x - size, y - size, x + size, y + size), size, color, level)

    def loom(points, width, color):
        for size, tone, level in ((width + 5, dark, 84), (width, color, 192)):
            paint.line(points, tone, size, joint="curve")
            relief.line(points, level, size, joint="curve")

    for key, (u, v, w, h) in atlas.BAY_TILES.items():
        tile = Image.new("RGB", (w, h), steel)
        height = Image.new("L", (w, h), 128)
        paint, relief = ImageDraw.Draw(tile), ImageDraw.Draw(height)
        if key == "wall":
            def at(y):
                return round(w * (y - 0.8) / 3.85)

            for a, b in zip((0.85, *BAY_FRAMES), (*BAY_FRAMES, 4.6)):
                x, end = at(a), at(b)
                panel((x + 4, 20, end - 4, 428), 20, "#45525b", 92)
                panel((x + 15, 30, end - 15, 413), 16, "#66737b", 110)
                for j in (x + 28, end - 28):
                    for k in (130, 225, 375):
                        bolt(j, k, 4)
            for j, color in enumerate((light, "#343b3f", "#b99b65")):
                z = 368 + 12 * j
                loom([(55, z), (2340, z), (2380, z - 40), (3040, z - 40)], 7, color)
            for y in (*RAM_Y, *(a + 0.08 for a, _ in RACKS)):
                x = at(y)
                loom([(x, 185), (x, 202), (x + 27, 222), (x + 27, 260)], 12, "#22282d")
                panel((x - 13, 177, x + 13, 196), 3, TAN, 165)
            for y in RAM_Y:
                x = at(y)
                panel((x - 81, 192, x + 81, 334), 18, LINE, 78)
                panel((x - 75, 198, x + 75, 328), 14, steel, 161)
                for j in (-59, 59):
                    for k in (212, 314):
                        bolt(x + j, k, 7)
            for y in np.arange(1.03, 4.5, 0.24):
                x = at(y)
                z = 380 if x < 2370 else 340
                panel((x - 6, z - 21, x + 6, z + 21), 3, steel, 209)
        elif key == "door":
            def at(y):
                return round(w * (y - 0.76) / 3.94)

            for a, b in zip((0.88, *BAY_FRAMES), (*BAY_FRAMES, 4.57)):
                x, end = at(a), at(b)
                panel((x + 11, 21, end - 11, 221), 32, light, 158)
                panel((x + 15, 25, end - 15, 217), 29, dark, 59)
                panel((x + 23, 33, end - 23, 209), 23, "#475660", 75)
                for j in (x + 32, end - 32):
                    for k in (14, 230):
                        bolt(j, k)
            panel((0, 239, w, h), 0, dark, 90)
        elif key in ("deck", "end"):
            for x in (14, 221):
                panel((x, 14, x + 182, h - 14), 19, dark, 70)
                panel((x + 7, 21, x + 175, h - 21), 13, "#57646c", 90)
                for y in (43, h - 43):
                    bolt(x + 27, y)
                    bolt(x + 155, y)
                for j in range(4):
                    panel((x + 45, 88 + j * 16, x + 137, 96 + j * 16), 4, LINE, 52)
        elif key == "lid":
            panel((0, 0, w, h), 0, "#49545b", 128)
            panel((35, 39, 349, 177), 9, dark, 83)
            panel((39, 43, 345, 173), 6, "#58646d", 141)
            for x in (26, 358):
                for y in (25, 191):
                    bolt(x, y, 8)
            for x in range(64, 209, 18):
                panel((x, 64, x + 9, 152), 4, dark, 73)
            panel((239, 68, 320, 114), 3, LINE, 160)
            panel((249, 77, 275, 105), 2, TAN, 162)
            for y in (81, 90, 99):
                paint.line((283, y, 311, y), light, 3)
            loom([(249, 141), (308, 141)], 9, steel)
        elif key == "shoe":
            panel((4, 4, 219, 155), 13, dark, 73)
            panel((8, 8, 215, 151), 10, "#65717a", 133)
            for x in (26, 197):
                for y in (25, 134):
                    bolt(x, y, 9)
            for x in (48, 126):
                panel((x, 15, x + 50, 144), 7, "#1e2428", 182)
                for y in range(25, 142, 11):
                    panel((x + 4, y, x + 46, y + 4), 2, "#464f54", 212)
        elif key == "flange":
            for r, color, level in ((77, dark, 101), (73, steel, 148), (61, dark, 78), (56, TAN, 138)):
                panel((88 - r, 88 - r, 88 + r, 88 + r), r, color, level)
            for angle in np.arange(8) * np.pi / 4:
                bolt(round(88 + 67 * np.cos(angle)), round(88 + 67 * np.sin(angle)), 4)

        dy, dx = np.gradient(np.asarray(height.filter(ImageFilter.GaussianBlur(1.6)), np.float32) / 36)
        vectors = np.stack((-dx, dy, np.ones_like(dx)), axis=2)
        vectors /= np.linalg.norm(vectors, axis=2, keepdims=True)
        normal.paste(Image.fromarray(np.uint8(128 + 127 * vectors)), (u, v))
        coat.paste(tile, (u, v))
        smooth.paste(76, (u, v, u + w, v + h))


OUT.mkdir(parents=True, exist_ok=True)
flank, top = side_sheet(), top_sheet()
mirrored = flank.image.transpose(Image.Transpose.FLIP_LEFT_RIGHT)
sheets = {"top": top, "bottom": bottom_sheet(), **{part: blade_sheet(part) for part in ("Cover", "Wing", "Fin")}}
coat = Image.new("RGB", (atlas.SIZE, atlas.SIZE), swatch("grey")[0])
smooth = Image.new("L", coat.size, round((1 - COAT_ROUGHNESS) * 255))
for name, sheet in sheets.items():
    paint = neutral(sheet.image)
    if sheet is top:
        paint.paste(RUBBER, (0, 0, *paint.size), sheet.gaps)
    place(coat, name, paint)
    place(smooth, name, sheet.roughness(0.04 if sheet is top else 0.06, sheet is top))
gloss = flank.roughness(0.06)
place(smooth, "sideR", gloss)
place(smooth, "sideL", gloss.transpose(Image.Transpose.FLIP_LEFT_RIGHT))
for name in atlas.SWATCHES:
    u, v = atlas.swatch_corner(name)
    color, shine = swatch(name)
    area = (u, v, u + atlas.SWATCH_SIZE, v + atlas.SWATCH_SIZE)
    coat.paste(color, area)
    smooth.paste(shine, area)
normal = Image.new("RGB", coat.size, (128, 128, 255))
paint_bay(coat, smooth, normal)
for file, *kind in CARRIERS:
    skin = coat.copy()
    place(skin, "sideR", markings(flank.image, "R", *kind))
    place(skin, "sideL", markings(mirrored, "L", *kind))
    skin.putalpha(smooth)
    skin.save(OUT / (file + ".png"), optimize=True)
normal.save(OUT / "Interloper_normal.png")
Image.new("RGB", (8, 8), "white").save(OUT / "Interloper_ao.png")
print("painted", ", ".join(c[0] for c in CARRIERS))

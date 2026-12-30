"""The Beacon's electronics, on two rails under the roof of the middle weapon bay.

Front to back: junction panel, tracking processor, laser power supply, capacitor bank, coolant tank and cooling unit.
Aircraft axes, metres. Writes electronics.mesh: one mesh, then the paint, normal and mask maps.
Usage: uv run --no-project --with numpy,pillow,scipy,shapely,mapbox_earcut,trimesh,embreex python electronics.py
"""
import io
import math
import struct
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw, ImageFont
from scipy.ndimage import distance_transform_edt, gaussian_filter
from scipy.spatial import cKDTree
from shapely.geometry import Polygon, box

import volley
from volley import SIZE, Noise, Part, lay_out, pack, shade

ROOF = -0.2625
HANG = -0.283  # underside of the rails, where the boxes start
HALF = 0.185
CASE, DARK, SINK, CAN, STEEL, COPPER, HOSE, POWER, LABEL = range(9)
PAINT = ((121, 125, 118), (82, 86, 86), (46, 48, 50), (80, 87, 94), (118, 116, 112), (150, 96, 62), (31, 31, 32), (158, 78, 32), (200, 198, 188))
METAL = (0.0, 0.0, 0.2, 0.0, 0.85, 0.9, 0.0, 0.0, 0.0)
GLOSS = (0.36, 0.38, 0.40, 0.46, 0.46, 0.50, 0.30, 0.34, 0.40)
X, Y, Z = np.eye(3)

volley.COLUMNS = ()  # no rockets stand in this bay
volley.DETAIL = (1.0, 2.6)


class Equipment(Part):
    @property
    def triangles(self):
        """The bay roof shades the parts below it."""
        a, b, c, d = [(x, ROOF + 0.001, z) for x, z in ((-0.6, -2.0), (0.6, -2.0), (0.6, 1.6), (-0.6, 1.6))]
        return np.concatenate((super().triangles, [[a, b, c], [a, c, d]]))

    def block(self, x, y, z, material, bevel=0.003):
        self.extrude(box(x[0], y[0], x[1], y[1]), 2, sum(z) / 2, z[1] - z[0], material, bevel)

    def fins(self, x, z, base, tip, count, material=SINK):
        """A finned plate facing down, folded from one strip. The fins run fore and aft."""
        pitch = (x[1] - x[0]) / count
        points, normals = [], []
        for i in range(count):
            left, right, middle = x[0] + i * pitch, x[0] + (i + 1) * pitch, x[0] + (i + 0.45) * pitch
            for (xa, ya), (xb, yb), n in (((left, base), (left, tip), -X), ((left, tip), (middle, tip), -Y),
                                         ((middle, tip), (middle, base), X), ((middle, base), (right, base), -Y)):
                points += [(xa, ya), (xb, yb)]
                normals += [n, n]
        points = np.array(points)
        across = np.r_[0, np.cumsum(np.linalg.norm(np.diff(points, axis=0), axis=1))]
        rows = np.stack([np.c_[points, np.full(len(points), end)] for end in z], 1)
        self.grid(rows, np.stack((normals, normals), 1), across, np.array((0, z[1] - z[0])), material)

    def cable(self, path, radius, material=HOSE, sides=7, smooth=2):
        path = np.array(path, float)
        for _ in range(smooth):
            a, b = path[:-1], path[1:]
            path = np.concatenate((path[:1], np.stack((a * 0.75 + b * 0.25, a * 0.25 + b * 0.75), 1).reshape(-1, 3)[1:-1], path[-1:]))
        self.tube(path, radius, material, sides)

    def plug(self, center, way, radius, material=STEEL):
        """A round connector on a box face, pointing forward or back."""
        steps = [(0, radius * 1.35), (0.006, radius * 1.35), (0.009, radius), (0.024, radius * 0.7)]
        if way < 0:
            steps = [(-t, r) for t, r in reversed(steps)]
        self.lathe(center, 2, steps, material, 9)

    def latch(self, side, y, z):
        x = side * (HALF + 0.003)
        self.extrude(box(y - 0.024, z - 0.011, y + 0.024, z + 0.011), 0, x, 0.006, STEEL, 0.001)
        self.extrude(box(y - 0.016, z - 0.006, y + 0.010, z + 0.006), 0, x + side * 0.005, 0.005, STEEL, 0.001)

    def handle(self, x, y, z, reach):
        self.cable([(x[0], y, z), (x[0], y, z + reach), (x[1], y, z + reach), (x[1], y, z)], 0.005, STEEL, 5, 1)

    def screws(self, xs, y, zs):
        for x in xs:
            for z in zs:
                self.lathe((x, y, z), 1, [(-0.0025, 0), (-0.0025, 0.0055), (0.001, 0.0055)], STEEL, 6)


def build():
    part, plates = Equipment(), Part()
    labels = []

    def label(center, facing, up, width, height, picture):
        center, facing, up = np.array(center) + np.array(facing) * 0.0008, np.array(facing), np.array(up)
        right = np.cross(facing, up)
        points = np.array([[center + right * u * width / 2 + up * v * height / 2 for v in (-1, 1)] for u in (-1, 1)])
        plates.grid(points, np.broadcast_to(facing, points.shape), np.array((0, width)), np.array((0, height)), LABEL)
        labels.append((center, right, up, width, height, picture))

    # Rails and cross members, bolted to the roof.
    for side in (-1, 1):
        part.block((side * 0.165 - 0.015, side * 0.165 + 0.015), (HANG, ROOF), (-1.62, 1.47), CASE, 0.002)
    for z in (-1.60, -1.06, -0.60, 0.02, 0.73, 1.27, 1.45):
        part.block((-0.15, 0.15), (HANG + 0.004, ROOF), (z - 0.017, z + 0.017), CASE, 0.002)
        for side in (-1, 1):
            part.bolt((side * 0.165, HANG, z), 1, -1, 0.0085, 0.006)

    # Junction panel: splits the cables to the sensor windows.
    part.block((-0.17, 0.17), (-0.415, HANG), (1.365, 1.385), DARK)
    for side in (-1, 1):
        gusset = Polygon(((HANG, 1.385), (HANG, 1.455), (-0.395, 1.385)))
        part.extrude(gusset, 0, side * 0.155, 0.006, DARK, 0.001)
    # Tracking processor: a sealed box cooled through its fins.
    part.block((-HALF, HALF), (-0.425, HANG), (0.80, 1.21), DARK, 0.005)
    part.block((-HALF - 0.004, HALF + 0.004), (-0.318, -0.306), (0.796, 1.214), DARK, 0.002)
    part.fins((-0.168, 0.168), (0.93, 1.185), -0.4255, -0.452, 16)
    part.screws((-0.172, 0.172), -0.425, (0.815, 1.195))
    label((-0.075, -0.425, 0.865), -Y, Z, 0.150, 0.052, 0)
    # Laser power supply: the largest box, with a chamfered lid and bolted end flanges.
    shell = Polygon(((-HALF, HANG), (-HALF, -0.440), (-0.150, -0.478), (0.150, -0.478), (HALF, -0.440), (HALF, HANG)))
    part.extrude(shell, 2, 0.37, 0.54, CASE, 0.004)
    for z in (0.104, 0.636):
        part.extrude(shell.buffer(0.005, join_style=2).intersection(box(-1, -1, 1, HANG)), 2, z, 0.016, CASE, 0.002)
    part.fins((-0.130, 0.130), (0.36, 0.60), -0.4785, -0.500, 11)
    part.screws((-0.138, 0.0, 0.138), -0.478, (0.135, 0.345))
    part.screws((-0.138, 0.138), -0.478, (0.610,))
    label((-0.066, -0.478, 0.24), -Y, Z, 0.120, 0.150, 1)
    label((0.070, -0.478, 0.24), -Y, Z, 0.115, 0.080, 2)
    # Capacitor bank: five cans strapped to a tray, joined by two copper bars.
    part.block((-HALF, 0.122), (-0.297, HANG), (-0.545, -0.035), CASE, 0.002)
    for i in range(5):
        z = -0.488 + 0.099 * i
        part.lathe((-0.031, -0.352, z), 0, [(-0.150, 0), (-0.150, 0.040), (-0.144, 0.046), (0.128, 0.046), (0.134, 0.040), (0.134, 0)], CAN, 16)
        for x in (-0.135, 0.065):
            part.lathe((x, -0.352, z), 0, [(-0.007, 0.0470), (0.007, 0.0470)], STEEL, 16)
        for y in (-0.334, -0.372):
            part.lathe((0.103, y, z), 0, [(0, 0.007), (0.016, 0.007), (0.016, 0)], STEEL, 8)
    for y in (-0.334, -0.372):
        part.extrude(box(y - 0.008, -0.505, y + 0.008, -0.070), 0, 0.112, 0.004, COPPER, 0.0008)
    for y, x in ((-0.334, 0.095), (-0.372, 0.045)):
        part.cable([(0.114, y, -0.080), (0.118, y, -0.035), (x, y, 0.020), (x, y, 0.085)], 0.0085, POWER)
        part.plug((x, y, 0.100), -1, 0.012)
    label((-0.031, -0.4001, -0.290), -Y, Z, 0.130, 0.036, 3)
    # Coolant tank.
    part.lathe((-0.02, -0.352, -0.655), 0, [(-0.155, 0), (-0.155, 0.030), (-0.138, 0.052), (0.112, 0.052), (0.129, 0.030), (0.129, 0)], DARK, 20)
    for x in (-0.115, 0.045):
        part.lathe((x, -0.352, -0.655), 0, [(-0.009, 0.0530), (0.009, 0.0530)], STEEL, 20)
        part.block((x - 0.012, x + 0.012), (-0.310, HANG), (-0.68, -0.63), CASE, 0.002)
    # Cooling unit: a fan in front, the radiator behind.
    part.block((-HALF, HALF), (-0.440, HANG), (-1.52, -0.80), CASE, 0.005)
    hub = np.array((0, -0.440, -0.965))
    part.lathe(hub, 1, [(0, 0.118), (-0.026, 0.118), (-0.026, 0.138), (0, 0.138)], DARK, 28)
    part.lathe(hub, 1, [(-0.001, 0.03), (-0.001, 0.118)], HOSE, 28)
    part.lathe(hub, 1, [(-0.017, 0), (-0.017, 0.030), (0, 0.030)], SINK, 14)
    for i in range(9):
        turn = i * math.tau / 9
        ring = lambda r, a, y: hub + (r * math.cos(turn + a), y, r * math.sin(turn + a))
        blade = np.array([[ring(0.028, 0, -0.004), ring(0.114, 0, -0.004)], [ring(0.028, 0.50, -0.016), ring(0.114, 0.42, -0.016)]])
        n = np.cross(blade[1, 0] - blade[0, 0], blade[0, 1] - blade[0, 0])
        part.grid(blade, np.broadcast_to(n / np.linalg.norm(n) * -np.sign(n[1]), blade.shape), np.array((0, 0.04)), np.array((0, 0.086)), SINK)
    for radius in (0.052, 0.086):
        around = np.linspace(0, math.tau, 25)
        part.tube(np.stack((radius * np.cos(around), np.full(25, -0.024), radius * np.sin(around)), 1) + hub, 0.0022, STEEL, 4)
    for turn in (math.pi / 4, 3 * math.pi / 4):
        reach = np.array((math.cos(turn), 0, math.sin(turn))) * 0.128
        part.tube([hub - reach - Y * 0.0265, hub + reach - Y * 0.0265], 0.0025, STEEL, 5)
    for side in (-1, 1):
        part.block((side * 0.160 - 0.009, side * 0.160 + 0.009), (-0.480, -0.439), (-1.494, -1.126), CASE, 0.002)
    for z in (-1.485, -1.135):
        part.block((-0.151, 0.151), (-0.480, -0.439), (z - 0.009, z + 0.009), CASE, 0.002)
    part.fins((-0.151, 0.151), (-1.476, -1.144), -0.4405, -0.474, 18)
    part.screws((-0.172, 0.172), -0.440, (-0.82, -1.10))
    label((-HALF, -0.362, -1.22), -X, Y, 0.150, 0.070, 4)
    label((HALF, -0.362, -1.22), X, Y, 0.150, 0.070, 4)

    # Two coolant hoses to the power supply, one from the tank to the unit.
    for x, y in ((0.150, -0.345), (0.172, -0.388)):
        part.plug((x, y, -0.80), 1, 0.014)
        part.plug((x, y, 0.100), -1, 0.014)
        part.cable([(x, y, -0.79), (x, y - 0.008, -0.35), (x, y, 0.09)], 0.0115, sides=9)
    part.cable([(-0.10, -0.400, -0.655), (-0.10, -0.425, -0.70), (-0.10, -0.395, -0.75), (-0.10, -0.390, -0.80)], 0.0100)
    part.plug((-0.10, -0.390, -0.80), 1, 0.013)
    # Power to the processor.
    for x in (-0.11, -0.06):
        part.plug((x, -0.365, 0.640), 1, 0.012)
        part.plug((x, -0.365, 0.800), -1, 0.012)
        part.cable([(x, -0.365, 0.655), (x, -0.375, 0.70), (x, -0.375, 0.745), (x, -0.365, 0.785)], 0.0080, POWER if x < -0.1 else HOSE)
    # Signal cables: processor to junction panel, then forward out of the bay. One runs back to the tail window.
    for i, x in enumerate((-0.12, -0.04, 0.04, 0.12)):
        y = -0.350 - 0.018 * (i % 2)
        part.plug((x, y, 1.210), 1, 0.011)
        part.plug((x, y, 1.365), -1, 0.011)
        part.cable([(x, y, 1.225), (x * 1.06, y - 0.012, 1.265), (x * 1.06, y - 0.012, 1.31), (x, y, 1.350)], 0.0075)
        part.plug((x, y, 1.385), 1, 0.011)
        out = x * 0.45
        part.cable([(x, y, 1.400), (x, y, 1.45), (out, -0.375, 1.52), (out, -0.375, 1.648 + abs(out) * 0.5)], 0.0075)
    part.block((-0.072, 0.072), (-0.392, -0.358), (1.575, 1.587), STEEL, 0.002)
    tail = [(-0.172, -0.345, 0.790), (-0.196, -0.335, 0.740), (-0.196, -0.300, 0.660), (-0.196, -0.296, 0.30), (-0.196, -0.296, -1.50),
            (-0.180, -0.300, -1.60), (-0.120, -0.340, -1.75), (-0.110, -0.370, -1.90), (-0.110, -0.370, -2.062)]
    part.plug((-0.168, -0.345, 0.800), -1, 0.009)
    part.cable(tail, 0.0065, sides=6, smooth=1)
    for z in (0.40, -0.10, -0.62, -1.00, -1.42):
        part.block((-0.2045, -0.184), (-0.305, -0.287), (z - 0.006, z + 0.006), STEEL, 0.001)

    for side in (-1, 1):
        for z in (0.87, 1.14, 0.20, 0.54, -0.90, -1.40):
            part.latch(side, -0.340, z)
    part.handle((0.02, 0.13), -0.405, 0.795, -0.024)
    part.handle((-0.13, -0.02), -0.420, 0.100, -0.024)
    return part, plates, labels


def pictures():
    """Label plates, drawn at 2000 pixels per metre."""
    cream, black, red, yellow = (200, 198, 188), (28, 28, 28), (142, 34, 26), (196, 158, 38)
    out = []

    def plate(width, height, ground, lines, band=None):
        image = Image.new('RGB', (int(width * 2000), int(height * 2000)), ground)
        draw = ImageDraw.Draw(image)
        top = 8
        if band:
            color, text, size = band
            draw.rectangle((0, 0, image.width, size + 16), fill=color)
            draw.text((image.width / 2, 8 + size / 2), text, (235, 232, 222), ImageFont.load_default(size), 'mm', stroke_width=1)
            top = size + 22
        step = (image.height - top - 6) / len(lines)
        for i, (text, size) in enumerate(lines):
            draw.text((image.width / 2, top + step * (i + 0.5)), text, black, ImageFont.load_default(size), 'mm', stroke_width=1)
        draw.rectangle((2, 2, image.width - 3, image.height - 3), outline=black, width=3)
        out.append(np.asarray(image, float))
        return draw, image

    plate(0.150, 0.052, cream, [('TRACK PROCESSOR', 30), ('3 CHANNEL', 24)])
    draw, image = plate(0.120, 0.150, yellow, [('', 10), ('', 10), ('', 10), ('HIGH VOLTAGE', 30), ('WAIT 5 MIN', 28)])
    draw.polygon(((120, 22), (30, 172), (210, 172)), outline=black, width=9)
    draw.polygon(((128, 62), (98, 118), (118, 118), (108, 158), (142, 104), (122, 104)), fill=black)
    out[-1] = np.asarray(image, float)
    plate(0.115, 0.080, cream, [('28 V IN', 26), ('1.2 kV OUT', 26)], (black, 'LASER POWER', 27))
    plate(0.130, 0.036, cream, [('DISCHARGE FIRST', 27)], None)
    plate(0.150, 0.070, cream, [('CHECK LEVEL', 26), ('BEFORE FLIGHT', 26)], (red, 'COOLANT', 32))
    return out


def paint(parts, islands, flats, density, labels):
    position, normal, material, owner, occlusion = shade(parts, islands, flats)
    used = material >= 0
    p, n, m, ao = position[used].astype(float), normal[used], material[used], occlusion[used]
    noise = Noise(23)
    base, metal, gloss = np.array(PAINT, float)[m], np.array(METAL)[m], np.array(GLOSS)[m]
    broad, fine = noise(p, 0.10), noise(p, 0.011)
    base *= (1 + 0.16 * (broad - 0.5) + 0.08 * (fine - 0.5))[:, None]
    gloss += 0.22 * (broad - 0.5) + 0.12 * (fine - 0.5)

    def blend(amount, color, shine=None, metallic=None):
        nonlocal base, gloss, metal
        base = base + (np.array(color, float) - base) * amount[:, None]
        gloss = gloss if shine is None else gloss + (shine - gloss) * amount
        metal = metal if metallic is None else metal + (metallic - metal) * amount

    for (center, right, up, width, height, number), picture in ((l, pictures()[l[5]]) for l in labels):
        away = p - center
        u, v = away @ right / width + 0.5, away @ up / height + 0.5
        on = (m == LABEL) & (np.abs(away @ np.cross(right, up)) < 0.001) & (u > -0.03) & (u < 1.03) & (v > -0.03) & (v < 1.03)
        rows = np.clip((1 - v[on]) * picture.shape[0], 0, picture.shape[0] - 1).astype(int)
        columns = np.clip(u[on] * picture.shape[1], 0, picture.shape[1] - 1).astype(int)
        base[on] = picture[rows, columns] * (0.90 + 0.12 * broad[on])[:, None]

    painted = np.isin(m, (CASE, DARK, SINK, CAN))
    edge = np.minimum(cKDTree(np.concatenate(parts[0].edges)).query(p, distance_upper_bound=0.03, workers=-1)[0], 9.0)
    rub = noise(p + 3.1, 0.035) * 0.65 + noise(p + 9.7, 0.006) * 0.35
    chip = painted * np.clip((rub - 0.42 - edge / 0.010) * 9, 0, 1)
    blend(chip * 0.75, (142, 142, 138), 0.52, 0.6)
    scuff = painted * np.clip((noise(p + 5.0, (0.05, 0.05, 0.007)) - 0.68) * 8, 0, 1)
    blend(scuff * 0.30, (150, 150, 144), 0.44)
    dirt = np.clip((0.80 - ao) * 1.7, 0, 1) * (0.45 + 0.55 * noise(p + 1.7, 0.03))
    blend(dirt * 0.60, (38, 35, 31), 0.20)
    stain = np.clip((noise(p + 6.4, (0.02, 0.05, 0.02)) - 0.56) * 4, 0, 1) * (0.4 + broad)
    blend(np.clip(stain, 0, 1) * 0.32, (54, 48, 40), 0.24)
    height = -0.25 * chip + 0.03 * (noise(p, 0.004, 2) - 0.5)

    nearest = tuple(distance_transform_edt(~used, return_indices=True)[1])

    def spread(values):
        sheet = np.zeros((SIZE, SIZE) + values.shape[1:], np.float32)
        sheet[used] = values
        return sheet[nearest]

    down, across = np.gradient(gaussian_filter(spread(height), 0.6) / (1000 / density))
    vector = np.stack((-across, -down, np.ones_like(down)), -1)
    vector /= np.linalg.norm(vector, axis=2, keepdims=True)
    mask = np.stack((metal, 0.25 + 0.75 * ao, np.zeros_like(metal), np.clip(gloss, 0.05, 0.95)), 1)
    as_image = lambda sheet: Image.fromarray(np.clip(sheet * 255 + 0.5, 0, 255).astype('u1'))
    return as_image(spread(np.clip(base, 0, 255) / 255)), as_image(vector / 2 + 0.5), as_image(spread(mask))


def main():
    part, plates, labels = build()
    parts = [part, plates]
    islands, flats, density = lay_out(parts)
    joined = Part()
    joined.islands = islands
    data, triangles = pack(joined, flats)
    print('triangles', triangles, 'texels per metre', round(density))
    for image in paint(parts, islands, flats, density, labels):
        file = io.BytesIO()
        image.reduce(2).save(file, 'PNG', optimize=True)
        data += struct.pack('<i', file.tell()) + file.getvalue()
    Path(__file__).with_name('electronics.mesh').write_bytes(data)


if __name__ == '__main__':
    main()

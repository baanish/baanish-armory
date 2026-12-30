"""The Beacon's three sensor windows: flat glass panes in a dark frame, on a thin flange screwed to the skin.

Metres, in each window's own plan: x across, f along its view. Writes windows.mesh: three meshes, then the paint, normal and mask maps.
Usage: uv run --no-project --with numpy,pillow,scipy,shapely,mapbox_earcut,trimesh,embreex python windows.py
"""
import io
import struct
from pathlib import Path

import numpy as np
from PIL import Image
from scipy.ndimage import distance_transform_edt, gaussian_filter
from scipy.spatial import cKDTree

from volley import Noise

# Position in the part each window sits on, which way it looks, and the skin's height there: 1, x, f, x2, xf, f2.
WINDOWS = (((2.128376, 0.044645, 1.13948), (-1.85, -0.95), 1, (-0.11848, -0.036313, -0.036522, 0.011399, -0.041101, 0.039125)),
           ((-2.128376, 0.044645, 1.13948), (1.85, -0.95), 1, (-0.11848, 0.036313, -0.036522, 0.011399, 0.041101, 0.039125)),
           ((0, 0, 0), (0, -2.497), -1, (-0.549763, 0.0, 0.12067, 0.05993, 0.0, 0.054984)))
# Corners as x, f and height above the skin. A to D run round the edge, E, F and M over the top.
CORNERS = dict(A=(0, 0.293, 0.006), B=(0.182, 0.163, 0.006), C=(0.191, -0.151, 0.008), D=(0, -0.292, 0.008),
               E=(0.129, 0.157, 0.0309), F=(0, 0.226, 0.045), M=(0, -0.03, 0.030))
PANES = ('ABEF', 'BCE', 'MCEF', 'DCM')
FRAME_HALF = 0.0040
FLANGE = 0.020
GLASS, FRAME, FLANGES = range(3)
WIDTH, HEIGHT = 2048, 1024
SCALE = 1400  # texels per metre


def unit(v):
    return v / np.linalg.norm(v, axis=-1, keepdims=True)


class Window:
    def __init__(self, number):
        self.origin, self.place, self.face, self.skin = WINDOWS[number]
        self.number, self.corners, self.count = number, [], 0
        self.build()

    def point(self, x, f, height):
        """A point above the skin in the part's space, and the skin's own normal there. The windows face down."""
        c = self.skin
        y = c[0] + c[1] * x + c[2] * f + c[3] * x * x + c[4] * x * f + c[5] * f * f
        slope = c[1] + 2 * c[3] * x + c[4] * f, c[2] + c[4] * x + 2 * c[5] * f
        n = unit(np.array((slope[0] * self.face, -1.0, slope[1] * self.face)))
        flat = np.array((self.place[0] + self.face * x, y, self.place[1] + self.face * f))
        return flat + n * height + self.origin, n

    def triangle(self, points, normals, material):
        facing = np.cross(points[1] - points[0], points[2] - points[0])
        if np.linalg.norm(facing) < 1e-10:
            return
        order = (0, 1, 2) if facing @ sum(normals) > 0 else (0, 2, 1)
        self.corners.append((np.array([points[i] for i in order]), np.array([unit(normals[i]) for i in order]), material))

    def quad(self, p, n, material):
        self.triangle([p[0], p[1], p[2]], [n[0], n[1], n[2]], material)
        self.triangle([p[0], p[2], p[3]], [n[0], n[2], n[3]], material)

    def build(self):
        panes = []
        for side in (1, -1):
            for name in PANES:
                points = np.array([self.point(CORNERS[k][0] * side, *CORNERS[k][1:])[0] for k in name])
                center = points.mean(0)
                n = unit(sum(np.cross(a - center, b - center) for a, b in zip(points, np.roll(points, -1, 0))))
                panes.append((points, n if n[1] < 0 else -n))
        # Each frame bar is rounded: its normals meet halfway where two panes share an edge.
        shared = {}
        key = lambda a, b: tuple(sorted((tuple(a.round(6)), tuple(b.round(6)))))
        for points, n in panes:
            for a, b in zip(points, np.roll(points, -1, 0)):
                shared.setdefault(key(a, b), []).append(n)
        for points, n in panes:
            back, ahead = unit(points - np.roll(points, 1, 0)), unit(np.roll(points, -1, 0) - points)
            inward = unit(ahead - back)
            corner = np.sqrt((1 + (back * ahead).sum(1)) / 2)[:, None]
            inset = lambda width, depth: points + inward * width / np.maximum(corner, 0.35) - n * depth
            crown, lip, glass = inset(FRAME_HALF - 0.0015, 0), inset(FRAME_HALF, 0.0008), inset(FRAME_HALF + 0.0004, 0.0024)
            for i in range(len(points)):
                j = (i + 1) % len(points)
                ridge = unit(sum(shared[key(points[i], points[j])]) + n * 0.001)
                across = unit(np.cross(n, ahead[i]))
                across *= np.sign(across @ (points.mean(0) - points[i]))
                self.quad((points[i], points[j], crown[j], crown[i]), (ridge, ridge, n, n), FRAME)
                self.quad((crown[i], crown[j], lip[j], lip[i]), (n, n, n + across, n + across), FRAME)
                self.quad((lip[i], lip[j], glass[j], glass[i]), (across + n * 0.3,) * 4, FRAME)
            for i in range(1, len(points) - 1):
                self.triangle((glass[0], glass[i], glass[i + 1]), (n, n, n), GLASS)

        outline = [CORNERS[k] for k in 'ABCD'] + [(-CORNERS[k][0], *CORNERS[k][1:]) for k in 'CB']
        stations = []
        for i, here in enumerate(outline):
            before, after = np.array(outline[i - 1]), np.array(outline[(i + 1) % 6])
            here = np.array(here)
            normal = lambda a, b: unit(np.array((-(b - a)[1], (b - a)[0])))
            first, second = -normal(before, here), -normal(here, after)
            if first @ here[:2] < 0:
                first, second = -first, -second
            stations += [(here, first), (here, unit(first + second)), (here, second)]
            steps = max(1, round(np.linalg.norm((after - here)[:2]) / 0.06))
            stations += [(here + (after - here) * k / steps, second) for k in range(1, steps)]
        rows = []
        for base, out in stations:
            at = lambda reach, height: self.point(*(base[:2] + out * reach), height)
            top, up = at(0, base[2])
            foot, plate, edge, sunk = (at(reach, height)[0] for reach, height in ((0.0025, 0.003), (FLANGE - 0.0015, 0.003), (FLANGE, 0.0018), (FLANGE + 0.0005, -0.003)))
            outward = unit(np.array((out[0] * self.face, 0, out[1] * self.face)))
            rows.append(((top, foot, plate, edge, sunk), (up, outward + up * 0.4, outward)))
        for (p, (up, wall, out)), (q, (up2, wall2, out2)) in zip(rows, rows[1:] + rows[:1]):
            self.quad((p[0], q[0], q[1], p[1]), (up + wall, up2 + wall2, wall2, wall), FRAME)
            self.quad((p[1], q[1], q[2], p[2]), (up, up2, up2, up), FLANGES)
            self.quad((p[2], q[2], q[3], p[3]), (up, up2, up2 + out2, up + out), FLANGES)
            self.quad((p[3], q[3], q[4], p[4]), (up + out, up2 + out2, out2, out), FLANGES)
        self.screws = []
        for i in range(6):
            a, b = np.array(outline[i][:2]), np.array(outline[(i + 1) % 6][:2])
            out = unit(np.array(((b - a)[1], -(b - a)[0])))
            out *= np.sign(out @ (a + b))
            count = round(np.linalg.norm(b - a) / 0.05)
            self.screws += [a + (b - a) * (k + 0.5) / count + out * 0.0115 for k in range(count)]

    def plan(self, points):
        flat = points - self.origin
        return np.stack(((flat[..., 0] - self.place[0]) * self.face, (flat[..., 2] - self.place[1]) * self.face), -1)

    def texels(self, points):
        middle = np.array(((self.number + 0.5) * WIDTH / 3, HEIGHT / 2))
        return self.plan(points) * (SCALE, -SCALE) + middle

    def pack(self):
        points, normals = np.concatenate([c[0] for c in self.corners]), np.concatenate([c[1] for c in self.corners])
        uv = self.texels(points) / (WIDTH, HEIGHT)
        rows = np.concatenate((points, normals, uv[:, :1], 1 - uv[:, 1:]), 1).astype('<f4')
        rows, index = np.unique(rows, axis=0, return_inverse=True)
        return struct.pack('<2i', len(rows), len(index)) + rows.tobytes() + index.astype('<u2').tobytes()


def paint(windows):
    plan = np.zeros((HEIGHT, WIDTH, 2))
    material = np.full((HEIGHT, WIDTH), -1)
    owner = np.zeros((HEIGHT, WIDTH), int)
    for window in windows:
        for points, _, kind in window.corners:
            a, b, c = window.texels(points)
            area = (b[0] - a[0]) * (c[1] - a[1]) - (c[0] - a[0]) * (b[1] - a[1])
            if abs(area) < 1e-6:
                continue
            low, high = np.floor(np.min((a, b, c), 0)).astype(int) - 1, np.ceil(np.max((a, b, c), 0)).astype(int) + 2
            x, y = np.meshgrid(np.arange(low[0], high[0]) + 0.5, np.arange(low[1], high[1]) + 0.5)
            u = ((x - a[0]) * (c[1] - a[1]) - (c[0] - a[0]) * (y - a[1])) / area
            v = ((b[0] - a[0]) * (y - a[1]) - (x - a[0]) * (b[1] - a[1])) / area
            inside = (u >= -1e-4) & (v >= -1e-4) & (u + v <= 1.0001)
            block = slice(low[1], high[1]), slice(low[0], high[0])
            flat = window.plan(points)
            plan[block][inside] = np.stack((1 - u - v, u, v), -1)[inside] @ flat
            material[block][inside], owner[block][inside] = kind, window.number
    used = material >= 0
    m, who, p = material[used], owner[used], plan[used]
    # Distance from each pane's edge, for the seal and the dirt the frame holds.
    into = distance_transform_edt(material == GLASS)[used] / SCALE
    seat = distance_transform_edt(material != FRAME)[used] / SCALE
    solid = np.c_[p[:, 0], who * 3.7, p[:, 1]]
    noise = Noise(11)
    broad, fine, grain = noise(solid, 0.09), noise(solid, 0.010), noise(solid, 0.003, 2)
    streak = noise(solid + 4.2, (0.006, 1, 0.10))

    base = np.array(((163, 201, 194), (40, 41, 42), (50, 51, 51)), float)[m]
    metal = np.array((1.0, 0.0, 0.0))[m]
    gloss = np.array((0.90, 0.36, 0.30))[m]
    shade = np.ones(len(p))
    height = np.zeros(len(p))
    glass = m == GLASS
    base *= np.where(glass, 1 + 0.05 * (broad - 0.5), 1 + 0.22 * (broad - 0.5) + 0.14 * (fine - 0.5))[:, None]
    gloss += np.where(glass, 0.05 * (broad - 0.5), 0.16 * (broad - 0.5) + 0.12 * (fine - 0.5))

    def blend(amount, color, shine):
        nonlocal base, gloss
        base = base + (np.array(color, float) - base) * amount[:, None]
        gloss = gloss + (shine - gloss) * amount

    seal = glass * np.clip(1.4 - into / 0.0022, 0, 1)
    blend(seal * 0.75, (26, 30, 30), 0.45)
    film = glass * np.clip(1 - into / 0.030, 0, 1) ** 2 * (0.25 + 0.75 * noise(solid + 8.1, 0.022))
    blend(film * 0.38, (92, 104, 99), 0.62)
    wiped = glass * np.clip((streak - 0.60) * 4, 0, 1) * np.clip((broad - 0.35) * 3, 0, 1)
    blend(wiped * 0.14, (120, 138, 133), 0.74)

    rub = np.clip((noise(solid + 3.1, 0.018) - 0.60) * 7, 0, 1)
    blend((m == FRAME) * rub * 0.35, (78, 78, 76), 0.42)
    grime = (m == FLANGES) * np.exp(-seat / 0.0035) * (0.4 + 0.6 * noise(solid + 5.5, 0.02))
    blend(grime * 0.7, (24, 23, 21), 0.18)
    shade -= 0.45 * (m == FLANGES) * np.exp(-seat / 0.003)
    drag = (m == FLANGES) * np.clip((streak - 0.52) * 4, 0, 1)
    blend(drag * 0.30, (72, 70, 66), 0.24)

    for window in windows:
        mine = (who == window.number) & (m == FLANGES)
        near, which = cKDTree(np.array(window.screws)).query(p[mine])
        angle = np.random.default_rng(window.number).uniform(0, np.pi, len(window.screws))[which]
        offset = p[mine] - np.array(window.screws)[which]
        slot = np.abs(offset[:, 0] * np.sin(angle) - offset[:, 1] * np.cos(angle))
        head = np.clip((0.0040 - near) / 0.0007 + 0.5, 0, 1)
        ring = np.exp(-((near - 0.0043) / 0.0007) ** 2)
        cut = head * np.clip((0.0008 - slot) / 0.0006 + 0.5, 0, 1) * (near < 0.0032)
        amount = np.zeros(len(p))
        amount[mine] = head * 0.45
        blend(amount, (74, 74, 73), 0.44)
        amount[mine] = np.clip(ring * 0.5 + cut * 0.7, 0, 1)
        blend(amount, (22, 21, 20), 0.18)
        height[mine] -= 0.35 * ring + 0.5 * cut

    height += np.where(glass, 0, 0.05 * (grain - 0.5))

    nearest = tuple(distance_transform_edt(~used, return_indices=True)[1])

    def spread(values):
        sheet = np.zeros((HEIGHT, WIDTH) + values.shape[1:], np.float32)
        sheet[used] = values
        return sheet[nearest]

    down, across = np.gradient(gaussian_filter(spread(height), 0.6) / (1000 / SCALE))
    vector = unit(np.stack((-across, down, np.ones_like(across)), -1))
    mask = np.stack((metal, shade, np.zeros(len(p)), np.clip(gloss, 0.05, 0.95)), 1)
    as_image = lambda sheet: Image.fromarray(np.clip(sheet * 255 + 0.5, 0, 255).astype('u1'))
    return as_image(spread(np.clip(base, 0, 255) / 255)), as_image(vector / 2 + 0.5), as_image(spread(mask))


def main():
    windows = [Window(number) for number in range(3)]
    data = b''.join(window.pack() for window in windows)
    print('triangles', [len(window.corners) for window in windows], 'screws', [len(window.screws) for window in windows])
    for image in paint(windows):
        file = io.BytesIO()
        image.save(file, 'PNG', optimize=True)
        data += struct.pack('<i', file.tell()) + file.getvalue()
    Path(__file__).with_name('windows.mesh').write_bytes(data)


if __name__ == '__main__':
    main()

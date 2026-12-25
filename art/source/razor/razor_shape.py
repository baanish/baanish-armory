"""The Razor airframe: the shape of every LRMC carrier's moving parts, and how each one moves.

Metres. +Y is forward with the exhaust at y = 0, +X right, +Z up. The folded body is 5.00 m long, 0.916 m wide and
0.676 m high, and its highest point is z = 0.40. Plain geometry with no Blender: export_razor.py meshes it and
paint_razor.py paints from it.
"""

import math
from functools import lru_cache

import numpy as np

LENGTH = 5.0
BAY = (0.85, 4.60)
SEAT_Y = 0.90  # aft end of the aft round
RAM_Y = (1.53, 3.38)
SHOE = (0.107, 0.133)
STROKE = 0.62
STAGES = (0.046, 0.036, 0.027)  # radius of each telescoping stage of a pusher arm, from the keel out
BAY_FRAMES = (1.32, 1.75, 2.17, 2.59, 3.01, 3.53, 3.94, 4.30)
RACKS = ((1.82, 2.10), (2.23, 2.52), (2.65, 2.94), (3.60, 3.87), (4.00, 4.23))
WING_Y = 2.6


def lin(y, knots):
    k = np.array(knots, float)
    return float(np.interp(y, k[:, 0], k[:, 1]))


def smooth(a, b, x):
    t = min(max((x - a) / (b - a), 0), 1)
    return t * t * (3 - 2 * t)


class Part:
    def __init__(self):
        self.v, self.f, self.m = [], [], []

    def add(self, verts, faces, mat):
        b = len(self.v)
        self.v += [tuple(map(float, p)) for p in verts]
        self.f += [[b + i for i in f] for f in faces]
        self.m += [mat] * len(faces) if isinstance(mat, str) else list(mat)

    def arrays(self):
        return np.array(self.v, float).reshape(-1, 3), self.f, self.m


def rot(axis, a):
    c, s = math.cos(a), math.sin(a)
    m = np.eye(4)
    i, j = {'x': (1, 2), 'y': (2, 0), 'z': (0, 1)}[axis]
    m[i, i] = m[j, j] = c
    m[i, j], m[j, i] = -s, s
    return m


def move(x, y, z):
    m = np.eye(4)
    m[:3, 3] = x, y, z
    return m


def frame(origin, ex, ey, ez):
    m = np.eye(4)
    m[:3, 0], m[:3, 1], m[:3, 2], m[:3, 3] = ex, ey, ez, origin
    return m


def box(x0, x1, y0, y1, z0, z1):
    v = [(x, y, z) for x in (x0, x1) for y in (y0, y1) for z in (z0, z1)]
    return v, [[0, 1, 3, 2], [4, 6, 7, 5], [0, 4, 5, 1], [2, 3, 7, 6], [0, 2, 6, 4], [1, 5, 7, 3]]


def rod(p, q, r, n=14, r2=None):
    p, q = np.array(p, float), np.array(q, float)
    t = (q - p) / np.linalg.norm(q - p)
    a = np.cross(t, [0, 0, 1.0] if abs(t[2]) < 0.9 else [1.0, 0, 0])
    a /= np.linalg.norm(a)
    b = np.cross(t, a)
    v = [
        c + rr * (math.cos(k * 2 * math.pi / n) * a + math.sin(k * 2 * math.pi / n) * b)
        for c, rr in ((p, r), (q, r if r2 is None else r2))
        for k in range(n)
    ]
    f = [[k, (k + 1) % n, n + (k + 1) % n, n + k] for k in range(n)]
    return v, f + [list(range(n))[::-1], list(range(n, 2 * n))]


def stage_mesh(s, radius, count):
    sides = np.arange(count) * 2 * math.pi / count
    rings = [
        [(s * end, r * math.cos(a), s * r * math.sin(a)) for a in sides]
        for end, r in ((0, radius), (0.95, radius), (0.95, radius + 0.005), (1, radius + 0.005))
    ]
    stage = Part()
    strip(stage, rings, 'metal', loop=True)
    stage.add(rings[-1], [list(range(count))], 'metal')
    return stage


class Design:
    def pushers(self):
        for s, side in ((1, 'R'), (-1, 'L')):
            p = self.parts['Barrels' + side] = Part()
            q = self.parts['Shoes' + side] = Part()
            for y, offset, ram in zip(RAM_Y, SHOE, ('Aft', 'Fwd')):
                for reach, radius in ((0.012, 0.066), (0.03, 0.056)):
                    p.add(*rod((s * self.keel, y, self.seat[1]), (s * (self.keel + reach), y, self.seat[1]), radius, 20), 'metal')
                x = self.seat[0] - offset - 0.012
                # Each stage runs from the keel, one unit long here, and its length is posed: the last one ends on the shoe.
                for k, radius in enumerate(STAGES):
                    self.parts[f'Stage{k}{ram}{side}'] = stage_mesh(s, radius, 16)
                q.add(
                    *box(
                        min(s * x, s * (x + 0.012)),
                        max(s * x, s * (x + 0.012)),
                        y - 0.07,
                        y + 0.07,
                        self.seat[1] - 0.05,
                        self.seat[1] + 0.05,
                    ),
                    'metal',
                )

    def posed(self, name, **pose):
        v, f, m = self.parts[name].arrays()
        t = self.matrix(name, **pose)
        return v @ t[:3, :3].T + t[:3, 3], f, m


def curve(y, points):
    for (a, p, m), (b, q, n) in zip(points, points[1:]):
        if a <= y <= b:
            t = (y - a) / (b - a)
            return p + (q - p) * t * t * (3 - 2 * t) + (b - a) * t * (1 - t) * ((1 - t) * m - t * n)
    raise ValueError(y)


def strip(p, rows, mat='grey', loop=False, caps=False):
    m, n = len(rows), len(rows[0])
    f = []
    for j in range(m - 1):
        for i in range(n if loop else n - 1):
            a, b = j * n + i, j * n + (i + 1) % n
            f.append([a, b, b + n, a + n])
    if caps:
        f.extend([list(range(n)), list(range(n * (m - 1), n * m))[::-1]])
    p.add(np.array(rows).reshape(-1, 3), f, mat)


def facet(p, rows, sign=1):
    rings = []
    for x, te, le, t in rows:
        rings.append(
            [
                (sign * x, te + q * (le - te), t * z)
                for q, z in [
                    (0, 0.029),
                    (0.285, 0.405),
                    (0.63, 0.5),
                    (0.815, 0.425),
                    (1, 0.053),
                    (1, -0.053),
                    (0.815, -0.425),
                    (0.63, -0.5),
                    (0.285, -0.405),
                    (0, -0.029),
                ]
            ]
        )
    strip(p, rings, loop=True, caps=True)


class Razor(Design):
    exhaust_height = 0.170
    keel, seat = 0.011, (0.199, 0.022)
    breaks = sorted(
        {
            0,
            0.04,
            0.09,
            0.116,
            0.16,
            0.39,
            0.48,
            0.49,
            0.495,
            0.53,
            0.6,
            0.7,
            0.85,
            1.03,
            1.15,
            1.3,
            1.63,
            1.91,
            2.2,
            2.52,
            2.7,
            2.8,
            2.86,
            2.96,
            3.08,
            3.18,
            3.3,
            3.44,
            3.66,
            3.98,
            4.21,
            4.37,
            4.6,
            4.73,
            4.9,
            5,
        }
        | {j / 100 for j in range(0, 501, 4) if j <= 70 or 85 < j < 460 or j > 473}
        | {j / 100 for j in range(474, 501, 2)}
    )
    hinge_x, hinge_z = 0.348, -0.232
    # The sawtooth ends of the doors: heights on the flank from top (1) to sill (-1), and how far each reaches past the bay.
    tooth_k = [1, 0.77, 0.56, 0.34, 0, -0.5, -1]
    tooth_reach = [0, 0.069, 0.011, 0.072, 0, 0.057, 0]

    @lru_cache(None)
    def profile(self, y):
        w = (
            lin(y, [(0, 0.399), (0.70, 0.458), (3.30, 0.433), (4.37, 0.359)])
            if y < 4.37
            else curve(y, [(4.37, 0.359, -0.082), (4.60, 0.331, -0.182), (4.73, 0.303, -0.262), (5, 0.203, -0.46)])
        )
        t = curve(
            y,
            [
                (0, -0.094, 1.02),
                (0.39, 0.186, 0.462),
                (0.70, 0.30, 0.24),
                (1.15, 0.364, 0.093),
                (1.63, 0.393, 0.027),
                (2.2, 0.40, 0),
                (2.52, 0.40, 0),
                (2.80, 0.393, -0.036),
                (3.3, 0.367, -0.079),
                (3.98, 0.271, -0.19),
                (4.37, 0.184, -0.265),
                (4.60, 0.114, -0.342),
                (4.73, 0.068, -0.37),
                (5, -0.037, -0.41),
            ],
        )
        if y < 0.7:
            height = self.exhaust_height + 0.016
            t = curve(y, [(0, height - 0.203, 0.82 - (height - 0.186) * 2.4), (0.7, 0.30, 0.24)])
        c = lin(y, [(0, -0.143), (0.7, -0.041), (5, -0.085)])
        b = (
            lin(y, [(0, -0.203), (0.7, -0.217), (4.21, -0.217)])
            if y < 4.21
            else curve(y, [(4.21, -0.217, 0), (4.73, -0.171, 0.14), (5, -0.132, 0.148)])
        )
        return w, t, c, b

    def half(self, y):
        w, t, c, b = self.profile(y)
        a = t - 0.13 * (t - c)
        h = w - 0.185 * (a - c)
        k = w - 0.41 * (c - b)
        return np.array([(0, t), (h - 0.21 * (a - c), t - 0.072 * (a - c)), (h, a), (w, c), (k, b), (0, b)])

    def edge(self, y, k):
        w, t, c, b = self.profile(y)
        z = c + (t - c) * 0.87 * k if k >= 0 else c + (c - b) * k
        return np.array([w - (0.185 if k >= 0 else -0.41) * (z - c), y, z])

    def build(self):
        self.parts = {}
        self.body = self.parts['Body'] = Part()
        self.hinge = {}
        self.crown()
        self.doors()
        self.belly()
        self.bays()
        self.fins()
        self.wings()
        self.cover()
        self.pushers()
        return self

    def crown(self):
        for s in (1, -1):
            rows = []
            for y in sorted(self.breaks + [0.7375, 0.775, 0.8125, 4.6325, 4.665, 4.6975]):
                q = self.half(y)
                rows.append([(s * x, y, z) for x, z in q[:3]])
            strip(self.body, rows)
        end = self.half(5)
        face = np.vstack([end, end[-2:0:-1] * [-1, 1]])

        def intake(y, width, height, center):
            return [(x * width, y, (z + 0.0845) * height + center) for x, z in face]

        mouth = intake(5, 1, 1, -0.0845)
        lip = intake(4.996, 0.958, 0.82, -0.0845)
        inlet = intake(4.975, 0.925, 0.76, -0.084)
        inner = intake(4.929, 0.846, 0.69, -0.081)
        back = intake(4.75, 0.59, 0.60, -0.023)
        strip(self.body, [mouth, lip, inlet, inner], loop=True)
        strip(self.body, [inner, intake(4.855, 0.733, 0.63, -0.061), back], 'shadow', True)
        self.body.add(back, [list(range(len(back)))], 'shadow')
        end = self.half(0)
        rim = np.vstack([end, end[-2:0:-1] * [-1, 1]])

        def ring(y, width, height, bottom):
            return [(x * width / 0.798, y, bottom + (z + 0.203) * height / (self.exhaust_height + 0.016)) for x, z in rim]

        h = self.exhaust_height
        lip = ring(0.006, 0.778, h, -0.195)
        duct = [
            lip,
            ring(0.033, 0.756, h - 0.009, -0.190),
            ring(0.119, 0.699, h * 0.82, -0.173),
            ring(0.249, 0.631, h * 0.768, -0.151),
            ring(0.398, 0.562, h * 0.717, -0.133),
            ring(0.495, 0.484, h * 0.68, -0.117),
        ]
        strip(self.body, [[(x, 0, z) for x, z in rim], *duct[:3]], loop=True)
        strip(self.body, duct[2:], 'shadow', True)
        self.body.add(duct[-1], [list(range(len(rim)))], 'shadow')

    def doors(self):
        for s, side in ((1, 'R'), (-1, 'L')):

            def pts(y, fac=0, offset=0):
                return np.array([self.edge(y + fac * u + offset, k) * [s, 1, 1] for k, u in zip(self.tooth_k, self.tooth_reach)])

            aft = pts(0.85, -1)
            fore = pts(4.6, 1)
            strip(self.body, [pts(y) for y in self.breaks if y <= 0.70] + [pts(0.7 + 0.15 * t, -t) for t in (0.25, 0.5, 0.75, 1)])
            strip(self.body, [pts(4.6 + 0.13 * t, 1 - t) for t in (0, 0.25, 0.5, 0.75)] + [pts(y) for y in self.breaks if y >= 4.73])
            for leaf, js in (('Upper', slice(0, 5)), ('Lower', slice(4, None))):
                up = leaf == 'Upper'
                name = 'BayDoor' + side + leaf
                p = self.parts[name] = Part()
                rows = np.array([pts(0.85, -1, 0.0045)] + [pts(y) for y in self.breaks if 0.85 < y < 4.6] + [pts(4.6, 1, -0.007)])[:, js]
                rows[:, 0 if up else -1, 2] += -0.002 if up else 0.002
                rows[:, -1 if up else 0, 2] += 0.0013 if up else -0.0013
                back = rows - [s * 0.009, 0, 0]
                strip(p, rows)
                strip(p, back)
                for j in (0, -1):
                    strip(p, [rows[j], back[j]], 'shadow')
                    strip(p, [rows[:, j], back[:, j]])
                h = rows[:, 0 if up else -1]
                self.hinge[name] = (np.array([s * abs(h[:, 0]).max(), 0, h[:, 2].max() if up else h[:, 2].min()]), s, up)
                for i, y in enumerate((1.63, 2.7, 3.3)):
                    link = self.parts[f'Link{i}' + name] = Part()
                    link.add(*box(0, 1, y - 0.032, y + 0.032, -0.004, 0.004), 'grey')
            for end, sign in ((aft, 1), (fore, -1)):
                inside = end - [s * 0.016, 0, 0]
                strip(self.body, [end, inside], 'shadow')
                strip(self.body, [inside, inside + [0, sign * 0.015, 0]], 'shadow')

    def bays(self):
        """Roof, keel wall, deck and end walls, closed up to the skin at every edge of the door openings."""
        p = self.parts['Bays'] = Part()
        for s in (1, -1):
            rows = []
            for y in (v for v in self.breaks if 0.85 <= v <= 4.6):
                (_, _, t), (_, _, b) = self.edge(y, 1), self.edge(y, -1)
                u = self.edge(y, 1)[0] - 0.012
                l = self.edge(y, -1)[0] - 0.012
                deck = max(b + 0.015, lin(y, [(0, -0.169), (2.8, -0.169), (2.96, -0.172), (3.08, -0.172), (3.98, -0.202), (5, -0.202)]))
                roof = [(u + 0.012, t), (u, t), (u, t - 0.005), (self.keel, t - 0.005)]
                rows.append([(s * x, y, z) for x, z in roof + [(self.keel, deck), (l, deck), (l, b), (l + 0.012, b)]])
            strip(p, rows)
            for row, y, sign in [(rows[0], 0.85, -1), (rows[-1], 4.6, 1)]:
                wall = np.array([self.edge(y, k) * [s, 1, 1] for k in self.tooth_k]) - [s * 0.017, 0, 0]
                notch = np.array([self.edge(y + sign * u, k) * [s, 1, 1] for k, u in zip(self.tooth_k, self.tooth_reach)])
                strip(p, [wall, notch - [s * 0.017, 0, 0], notch - [s * 0.016, 0, 0]])
                p.add([*wall, row[5], row[4], row[3]], [list(range(len(wall) + 3))], 'grey')

    def bay_detail(self):
        """Near-level fittings in the folded coordinates of their parent meshes."""
        wall = Part()
        parts = {'Bays': wall}
        for s, side in ((1, 'R'), (-1, 'L')):
            for y in BAY_FRAMES:
                top = self.edge(y, 1)[2] - 0.006
                wall.add(*box(s * self.keel, s * 0.026, y - 0.013, y + 0.013, -0.166, top), 'rib')
                wall.add(*box(s * 0.022, s * 0.28, y - 0.013, y + 0.013, top - 0.009, top + 0.005), 'rib')
            for a, b in RACKS:
                wall.add(*box(s * self.keel, s * 0.047, a, b, -0.084, 0.073), 'metal')
                wall.add(*box(s * 0.047, s * 0.054, a + 0.005, b - 0.005, -0.079, 0.068), 'lid')

            def pipe(x, z, a, b, radius, material, sides=8):
                wall.add(*rod((s * x, a, z), (s * x, b, z), radius, sides), material)

            for z, mat in ((0.125, 'seal'), (0.148, 'tube')):
                pipe(0.036, z, 1.29, 3.98, 0.009, mat)
            for y in BAY_FRAMES[:-1]:
                wall.add(*box(s * 0.025, s * 0.049, y - 0.01, y + 0.01, 0.111, 0.162), 'band')
            pipe(0.128, 0.256, 1.36, 3.07, 0.047, 'tank', 16)
            for y in (1.40, 1.75, 2.17, 2.59, 3.01):
                pipe(0.128, 0.256, y - 0.018, y + 0.018, 0.051, 'metal', 12)
                wall.add(*box(s * self.keel, s * 0.128, y - 0.018, y + 0.018, 0.24, 0.272), 'metal')
            for y in (1.36, 3.07):
                pipe(0.128, 0.256, y - 0.035, y + 0.035, 0.019, 'band')
            for x in (0.082, 0.245):
                wall.add(*box(s * x, s * (x + 0.018), 1.34, 2.78, -0.17, -0.158), 'rib')

            for leaf, upper in (('Upper', True), ('Lower', False)):
                panel = parts['BayDoor' + side + leaf] = Part()
                for y in BAY_FRAMES:
                    rows = []
                    for k in ((0.08, 0.89) if upper else (-0.12, -0.84)):
                        rows.append([
                            (self.edge(y + dy, k) - [depth, 0, 0]) * [s, 1, 1]
                            for dy, depth in ((-0.016, 0.008), (-0.010, 0.017), (0.010, 0.017), (0.016, 0.008))
                        ])
                    strip(panel, rows, 'rib', loop=True, caps=True)
        return parts

    def belly(self):
        for s in (-1, 1):
            rows = []
            for y in self.breaks:
                x, zb = self.half(y)[4]
                w = lin(
                    y,
                    [
                        (0, 0.206),
                        (0.48, 0.249),
                        (0.60, 0.296),
                        (0.85, 0.296),
                        (2.70, 0.296),
                        (2.86, 0.151),
                        (2.96, 0.106),
                        (3.16, 0.045),
                        (5, 0.042),
                    ],
                )
                d = lin(y, [(0, 0), (0.48, 0), (0.60, 0.042), (0.78, 0.052), (2.80, 0.052), (2.96, 0.022), (3.16, 0), (5, 0)])
                roof = lin(y, [(0, 0), (0.48, 0), (0.60, 0.039), (2.8, 0.039), (2.96, -0.022), (3.16, 0), (5, 0)])
                out = max(w + 0.01, min(w + 0.041, x - 0.022))
                if 4.76 <= y <= 4.84:
                    w = {4.76: 0.079, 4.78: 0.099, 4.8: 0.097, 4.82: 0.095, 4.84: 0.069}[y]
                    out = w + 0.013
                flare = smooth(0.018, 0.116, y) * (1 - smooth(0.495, 0.635, y))
                close = 1 - smooth(0.116, 0.12, y) + smooth(0.49, 0.495, y)
                cheek = [(x, zb)]
                for i, (u, v) in enumerate(
                    [(0.389, -0.232), (0.385, -0.241), (0.38, -0.239), (0.358, -0.219), (0.35, -0.214), (0.331, -0.213)]
                ):
                    q = (i + 1) / 7
                    cx = x + (out - x) * q
                    cz = zb - d * 0.89 * q
                    if 3 <= i <= 4:
                        v -= close * (0.021 if i == 3 else 0.023)
                    cheek.append((cx + (u - cx) * flare, cz + (v - cz) * flare))
                rows.append(
                    [
                        (s * a, y, z)
                        for a, z in cheek
                        + [(out, zb - d * 0.89), (w + 0.005, zb - d), (w, zb - d * 0.95), (w - 0.003, zb + roof), (0, zb + roof)]
                    ]
                )
            for j in range(len(rows) - 1):
                a, b = rows[j], rows[j + 1]
                start = self.breaks[j]
                indices = [0, *range(1 if start < 0.64 else 7, 12)]
                strip(self.body, [[row[i] for i in indices] for row in [a, b]])
                if 4.76 <= start < 4.84:
                    self.body.m[-2:] = ['bezel', 'glass']

    def wings(self):
        self.wing_z = {1: -0.231, -1: -0.273}
        for s, side in ((1, 'R'), (-1, 'L')):
            p = self.parts['Wing' + side] = Part()
            facet(
                p,
                [
                    (0.033, -0.052, 0.097, 0.030),
                    (0.128, -0.262, 0.269, 0.037),
                    (0.25, -0.277, 0.267, 0.036),
                    (1.856, 0.007, 0.215, 0.016),
                    (1.938, 0.042, 0.125, 0.009),
                ],
                s,
            )
        pivot = self.parts['Pivot'] = Part()
        a = np.arange(32) * math.pi / 16
        strip(
            pivot,
            [[(r * math.cos(t), WING_Y + r * math.sin(t), z) for t in a] for z, r in [(-0.242, 0.054), (-0.285, 0.054), (-0.292, 0.071)]],
            loop=True,
            caps=True,
        )
        strip(
            pivot,
            [
                [(r * math.cos(t), WING_Y + r * math.sin(t) * (1.65 if math.sin(t) < 0 else 1.24), z) for t in a]
                for z, r in [(-0.291, 0.086), (-0.295, 0.089), (-0.301, 0.072), (-0.304, 0.047)]
            ],
            loop=True,
            caps=True,
        )
        sleeve = self.parts['Sleeve'] = Part()
        strip(
            sleeve,
            [[(r * math.cos(t), WING_Y + r * 1.48 * math.sin(t), z) for t in a] for z, r in [(0, 0.132), (1, 0.086)]],
            loop=True,
            caps=True,
        )

    def cover(self):
        p = self.parts['Cover'] = Part()
        rows = []
        for y, w in [(0.605, 0.265), (0.627, 0.288), (2.25, 0.288), (2.306, 0.232)]:
            rows.append(
                [
                    (x, y, z)
                    for x, z in [
                        (-w, -0.180),
                        (w, -0.180),
                        (w, -0.183),
                        (w - 0.013, -0.184),
                        (0.0, -0.184),
                        (-w + 0.013, -0.184),
                        (-w, -0.183),
                    ]
                ]
            )
        strip(p, rows, loop=True, caps=True)
        rails = self.parts['Guides'] = Part()
        for s in (-1, 1):
            x = 0.264 * s
            rails.add(*box(x - 0.009, x + 0.009, 0.762, 2.19, 0, 1), 'grey')

    def fins(self):
        for s, side in ((1, 'R'), (-1, 'L')):
            p = self.parts['Fin' + side] = Part()
            facet(
                p,
                [
                    (0.0, 0.126, 0.484, 0.021),
                    (0.031, 0.123, 0.472, 0.024),
                    (0.066, 0.12, 0.444, 0.026),
                    (0.326, 0.063, 0.212, 0.014),
                    (0.342, 0.063, 0.184, 0.008),
                ],
            )
            bearing = self.parts['Bearing' + side] = Part()
            for a, b in ((0.121, 0.143), (0.467, 0.489)):
                p.add(*rod((0, a, 0), (0, b, 0), 0.0045, 12), 'grey')
            for a, b in ((0.109, 0.124), (0.486, 0.505)):
                bearing.add(*rod((s * self.hinge_x, a, self.hinge_z), (s * self.hinge_x, b, self.hinge_z), 0.0035, 12), 'grey')

    def matrix(self, name, wings=0, fins=0, doors=0, push=0):
        s = 1 if name[-1] == 'R' else -1
        travel = 0.079 * smooth(0.84, 1, wings)
        if name == 'Cover':
            return move(0, 0, -travel)
        if name == 'Guides':
            return move(0, 0, -0.177) @ np.diag([1, 1, -0.004 - travel, 1])
        if name.startswith('Wing') or name in ('Pivot', 'Sleeve'):
            rise = smooth(0.84, 1, wings)
            dz = 0.028 - 0.088 * min(1, wings * 4)
            if name == 'Sleeve':
                return move(0, 0, -0.177) @ np.diag([1, 1, dz - 0.085 + 0.044 * rise, 1])
            if name == 'Pivot':
                return move(0, 0, dz + 0.044 * rise)
            return move(0, WING_Y, self.wing_z[s] + dz + (0.002 if s == 1 else 0.044) * rise) @ rot(
                'z', -s * math.radians(90 - 67 * min(1, max(0, (wings - 0.25) / 0.59)))
            )
        if name.startswith('Fin'):
            a = math.radians(180 - 140 * fins)
            d = np.array([s * math.cos(a), 0, -math.sin(a)])
            return frame((s * self.hinge_x, 0, self.hinge_z), d, (0, 1, 0), np.cross(d, (0, 1, 0)))
        if name.startswith('BayDoor'):
            p, s, up = self.hinge[name]
            u = max(0, (doors - 0.15) / 0.85)
            angle = (-98 if up else 82) * s * u
            split = (0.01 if up else -0.01) * smooth(0.07, 0.15, doors) * (1 - smooth(0.15, 0.5, u))
            return move(s * 0.067 * min(1, doors / 0.15), 0, split) @ move(*p) @ rot('y', math.radians(angle)) @ move(*-p)
        if name.startswith('Link'):
            door = name[5:]
            p, s, up = self.hinge[door]
            y = (1.63, 2.7, 3.3)[int(name[4])]
            edge = self.edge(y, 1 if up else -1) * [s, 1, 1]
            start = edge - [s * 0.036, 0, 0.004 if up else (-0.046 if y < 3 else -0.037)]
            end = (self.matrix(door, doors=doors) @ np.r_[edge - [s * 0.003, 0, 0.019 if up else -0.019], 1])[:3]
            v = end - start
            n = np.cross(v, [0, 1, 0])
            return frame(start - [0, y, 0], v, (0, 1, 0), n / np.linalg.norm(n))
        if name.startswith('Stage'):
            ram = name[6:9] == 'Fwd'
            reach = self.seat[0] - SHOE[ram] - 0.012 - self.keel + STROKE * push
            return move(s * self.keel, RAM_Y[ram], self.seat[1]) @ np.diag([reach * (int(name[5]) + 1) / 3, 1, 1, 1])
        if name.startswith('Shoes'):
            return move(s * STROKE * push, 0, 0)
        return np.eye(4)


DESIGNS = (Razor,)

"""Lowering rack for the Q-4D (Volley): 16 rockets on two swing arm pairs, driven by one hydraulic ram.

Aircraft axes, metres, stowed pose. Writes volley.mesh: five meshes, then the paint, normal and mask maps.
Usage: uv run --no-project --with numpy,pillow,scipy,shapely,mapbox_earcut,trimesh,embreex python volley.py
"""
import io
import math
import struct
from pathlib import Path

import mapbox_earcut
import numpy as np
from PIL import Image
from scipy.ndimage import distance_transform_edt, gaussian_filter
from scipy.spatial import cKDTree
from shapely.geometry import LineString, MultiPoint, MultiPolygon, Point, Polygon, box

COLUMNS = (0.0699, 0.2096, 0.3643, 0.5040)
ROWS = (-0.3425, -0.4872)
MIDDLE = sum(ROWS) / 2
ROCKET_CENTER = -0.03
ROCKET_RADIUS = 0.0674
ARM_LENGTH = 0.62
ARM_X = 0.28695
PIN_Y = -0.29
PIVOTS = (1.59, -1.06)
SWING = 75.0
RAM_ANCHOR = (-0.291, -1.09)
RAM_PIN = (MIDDLE, PIVOTS[1] - ARM_LENGTH + 0.045)
FRAME, ARM, STEEL, CYLINDER, CHROME, HOSE = range(6)
SIZE = 2048
DETAIL = (0.8, 1.9, 1.5, 1.7, 1.3)  # texel density of each part against the average, highest where the player looks


class Part:
    """Islands of (vertices, normals, flat coordinates in metres, triangles, material), plus worn edge points."""

    def __init__(self):
        self.islands, self.edges = [], []

    def grid(self, points, normals, across, along, material):
        n, m = points.shape[:2]
        flat = np.stack(np.broadcast_arrays(np.asarray(across)[:, None], np.asarray(along)[None, :]), -1)
        a = (np.arange(n - 1)[:, None] * m + np.arange(m - 1)).ravel()
        triangles = np.concatenate((np.stack((a, a + m, a + m + 1), 1), np.stack((a, a + m + 1, a + 1), 1)))
        self.islands.append((points.reshape(-1, 3), normals.reshape(-1, 3), flat.reshape(-1, 2).astype(float), triangles, material))

    def wear(self, points):
        points = np.asarray(points)
        for a, b in zip(points, points[1:]):
            count = max(2, int(np.linalg.norm(b - a) / 0.002))
            self.edges.append(a + (b - a) * np.linspace(0, 1, count)[:, None])

    def extrude(self, shape, axis, center, length, material, bevel=0.0015):
        """Extrudes a shapely outline along one axis. The outline is in the other two axes, in xyz order."""
        for polygon in shape.geoms if isinstance(shape, MultiPolygon) else [shape]:
            self._extrude(polygon.simplify(1e-5), axis, center, length, material, bevel)

    def _extrude(self, polygon, axis, center, length, material, bevel):
        others = [i for i in range(3) if i != axis]
        end = np.eye(3)[axis]

        def lift(flat, along):
            out = np.zeros((len(flat), 3))
            out[:, others] = flat
            out[:, axis] = center + along
            return out

        inner = []
        for hole, line in [(False, polygon.exterior)] + [(True, r) for r in polygon.interiors]:
            ring = np.array(line.coords)[:-1]
            if (Polygon(ring).exterior.is_ccw) == hole:
                ring = ring[::-1]
            points, normals = [], []
            for before, here, after in zip(np.roll(ring, 1, 0), ring, np.roll(ring, -1, 0)):
                a, b = here - before, after - here
                la, lb = np.linalg.norm(a), np.linalg.norm(b)
                a, b = a / la, b / lb
                na, nb = np.array((a[1], -a[0])), np.array((b[1], -b[0]))
                if a @ b < math.cos(math.radians(25)):
                    cut = min(bevel, la / 3, lb / 3)
                    points += [here - a * cut, here + b * cut]
                    normals += [na, nb]
                    self.wear([lift(here[None], -length / 2)[0], lift(here[None], length / 2)[0]])
                else:
                    points.append(here)
                    normals.append((na + nb) / np.linalg.norm(na + nb))
            points, normals = np.array(points), np.array(normals)
            inset = points - normals * bevel
            inner.append(inset)
            loop = np.r_[np.arange(len(points)), 0]
            half = length / 2
            rows = [lift(inset, -half), lift(points, bevel - half), lift(points, half - bevel), lift(inset, half)]
            side = lift(normals, -center)
            turn = [np.tile(-end, (len(points), 1)), side, side, np.tile(end, (len(points), 1))]
            across = np.r_[0, np.cumsum(np.linalg.norm(np.diff(points[loop], axis=0), axis=1))]
            self.grid(np.stack(rows, 1)[loop], np.stack(turn, 1)[loop], across, np.array((0, bevel, length - bevel, length)), material)
            self.wear(rows[1][loop])
            self.wear(rows[2][loop])
        flat = np.concatenate(inner)
        triangles = mapbox_earcut.triangulate_float64(flat, np.cumsum([len(r) for r in inner]).astype(np.uint32)).reshape(-1, 3)
        for sign in (-1, 1):
            self.islands.append((lift(flat, sign * length / 2), np.tile(sign * end, (len(flat), 1)), flat.copy(), triangles.astype(int), material))

    def lathe(self, center, axis, profile, material, sides=28):
        """Turns (distance along axis, radius) steps. Each step keeps a hard edge."""
        u, v, w = np.eye(3)[(axis + 1) % 3], np.eye(3)[(axis + 2) % 3], np.eye(3)[axis]
        angles = np.linspace(0, math.tau, sides + 1)
        spoke = np.cos(angles)[:, None] * u + np.sin(angles)[:, None] * v
        points, normals, along, travelled = [], [], [], 0
        for (t0, r0), (t1, r1) in zip(profile, profile[1:]):
            step = math.hypot(t1 - t0, r1 - r0)
            normal = spoke * (t1 - t0) / step - w * (r1 - r0) / step
            for t, r, s in ((t0, r0, travelled), (t1, r1, travelled + step)):
                points.append(np.asarray(center) + w * t + spoke * r)
                normals.append(normal)
                along.append(s)
            travelled += step
            if r1 > 0.004:
                self.wear(points[-1])
        self.grid(np.stack(points, 1), np.stack(normals, 1), angles * max(r for _, r in profile), along, material)

    def pin(self, center, length, radius, material=STEEL):
        c, half = 0.0015, length / 2
        self.lathe(center, 0, [(-half, 0), (-half, radius - c), (c - half, radius), (half - c, radius), (half, radius - c), (half, 0)], material)

    def bolt(self, center, axis, sign, radius=0.0075, height=0.005):
        angles = np.arange(6) * math.tau / 6
        others = [i for i in range(3) if i != axis]
        hexagon = Polygon(np.asarray(center)[others] + radius * np.stack((np.cos(angles), np.sin(angles)), 1))
        self.extrude(hexagon, axis, center[axis] + sign * height / 2, height, STEEL, 0.0008)

    def tube(self, path, radius, material, sides=12):
        path = np.asarray(path, float)
        away = np.gradient(path, axis=0)
        away /= np.linalg.norm(away, axis=1)[:, None]
        u = np.cross(away[0], (0.31, 0.9, 0.2))
        rings = []
        for t in away:
            u = u - t * (u @ t)
            u /= np.linalg.norm(u)
            angles = np.linspace(0, math.tau, sides + 1)
            rings.append(np.cos(angles)[:, None] * u + np.sin(angles)[:, None] * np.cross(t, u))
        spokes = np.stack(rings, 1)
        along = np.r_[0, np.cumsum(np.linalg.norm(np.diff(path, axis=0), axis=1))]
        self.grid(path + radius * spokes, spokes, np.linspace(0, math.tau * radius, sides + 1), along, material)

    @property
    def triangles(self):
        """Corner positions, wound outwards."""
        out = []
        for points, normals, _, faces, _ in self.islands:
            corners = points[faces]
            facing = np.cross(corners[:, 1] - corners[:, 0], corners[:, 2] - corners[:, 0])
            keep = np.linalg.norm(facing, axis=1) > 1e-12
            flip = (facing * normals[faces].sum(1)).sum(1) < 0
            corners[flip] = corners[flip][:, ::-1]
            out.append(corners[keep])
        return np.concatenate(out)


def circle(y, z, radius):
    return Point(y, z).buffer(radius, quad_segs=10)


def hull(*shapes):
    joined = shapes[0]
    for shape in shapes[1:]:
        joined = joined.union(shape)
    return joined.convex_hull


def build_rack():
    part = Part()
    holes = [Point(s * x, y).buffer(0.0688, quad_segs=9) for s in (-1, 1) for x in COLUMNS for y in ROWS]
    frame = box(-0.563, -0.546, 0.563, -0.283)
    for hole in holes:
        frame = frame.difference(hole)
    frame = max(frame.geoms, key=lambda g: g.area) if isinstance(frame, MultiPolygon) else frame
    for z in (0.68, -0.05, -0.80):
        part.extrude(frame, 2, z, 0.03, FRAME)
        for side in (-1, 1):
            part.lathe((side * ARM_X, MIDDLE, z), 2, [(-0.034, 0.028), (-0.034, 0.0335), (-0.032, 0.035), (0.032, 0.035), (0.034, 0.0335), (0.034, 0.028)], STEEL)
    for side in (-1, 1):
        part.lathe((side * ARM_X, MIDDLE, -0.35), 2, [(-1.37, 0), (-1.37, 0.025), (-1.367, 0.028), (1.367, 0.028), (1.37, 0.025), (1.37, 0)], FRAME, 32)
        part.tube([(side * 0.434, MIDDLE, z) for z in np.linspace(-0.84, 0.72, 5)], 0.017, FRAME, 20)
        for pivot in PIVOTS:
            z = pivot - ARM_LENGTH
            lug = hull(circle(PIN_Y, z, 0.017), box(MIDDLE - 0.01, z - 0.030, MIDDLE + 0.02, z + 0.030))
            part.extrude(lug, 0, side * ARM_X, 0.008, STEEL)
            part.lathe((side * ARM_X, MIDDLE, z - 0.005), 2, [(-0.05, 0.028), (-0.05, 0.031), (-0.048, 0.0325), (0.048, 0.0325), (0.05, 0.031), (0.05, 0.028)], STEEL)
    part.tube([(0, MIDDLE, z) for z in np.linspace(-0.84, 0.72, 5)], 0.017, FRAME, 20)
    z = PIVOTS[1] - ARM_LENGTH
    part.lathe((0, MIDDLE, z), 0, [(-ARM_X, 0.021), (ARM_X, 0.021)], FRAME)
    for side in (-1, 1):
        cheek = hull(circle(*RAM_PIN, 0.019), circle(MIDDLE, z, 0.026))
        part.extrude(cheek, 0, side * 0.0195, 0.009, STEEL)
        part.lathe((side * 0.215, MIDDLE, z), 0, [(-0.03, 0.021), (-0.03, 0.026), (0.03, 0.026), (0.03, 0.021)], STEEL)
    part.pin((0, *RAM_PIN), 0.058, 0.0095)
    wire = [(0.0215 * math.copysign(1, x) + x, MIDDLE + y, zz) for x, y, zz in
            ((ARM_X, 0.021, 0.62), (ARM_X, 0.021, -0.02), (ARM_X, 0.021, -0.08), (ARM_X, 0.021, -0.74), (ARM_X, 0.021, -0.86), (ARM_X, 0.021, -1.55))]
    part.tube(wire, 0.0045, HOSE)
    for zz in (0.45, 0.2, -0.3, -0.55, -1.05, -1.3, -1.5):
        part.lathe((ARM_X, MIDDLE, zz), 2, [(-0.006, 0.028), (-0.006, 0.0305), (0.006, 0.0305), (0.006, 0.028)], STEEL)
    return part


def build_arm():
    """Origin at the roof pivot, pointing aft along -z to the rack pin."""
    part = Part()
    top = [(0.010, -0.02), (0.013, -0.10), (0.013, -0.40), (0.008, -0.545)]
    bottom = [(-0.020, -0.545), (-0.066, -0.16), (-0.066, -0.10), (-0.021, -0.005)]
    web = Polygon(top + bottom).union(circle(0, 0, 0.020))
    for z, radius in ((-0.115, 0.023), (-0.205, 0.021), (-0.29, 0.018), (-0.37, 0.0145), (-0.44, 0.0115)):
        depth = np.interp(-z, (0.10, 0.16, 0.545), (0.066, 0.066, 0.020))
        web = web.difference(circle((0.013 - depth) / 2, z, radius))
        part.extrude(circle((0.013 - depth) / 2, z, radius + 0.006).difference(circle((0.013 - depth) / 2, z, radius)), 0, 0, 0.026, ARM)
    part.extrude(web, 0, 0, 0.016, ARM)
    for line in (top, bottom):
        flange = LineString(line).buffer(0.0045, cap_style='flat', join_style='round')
        part.extrude(flange.intersection(box(-0.071, -0.545, 0.0175, 0)), 0, 0, 0.058, ARM)
    tongue = hull(circle(0, -ARM_LENGTH, 0.0165), box(-0.017, -0.49, 0.011, -0.48))
    for side in (-1, 1):
        part.extrude(tongue, 0, side * 0.0073, 0.005, STEEL, 0.001)
        for z in (-0.503, -0.528):
            part.bolt((side * 0.0098, -0.004, z), 0, side, 0.0065, 0.004)
    part.pin((0, 0, -ARM_LENGTH), 0.0225, 0.0095)
    part.lathe((0, 0, 0), 0, [(-0.033, 0.012), (-0.033, 0.019), (-0.0315, 0.0205), (0.0315, 0.0205), (0.033, 0.019), (0.033, 0.012)], STEEL)
    return part


def build_brackets():
    part = Part()
    for x, y, z, inner in [(s * ARM_X, PIN_Y, p, 0.034) for p in PIVOTS for s in (-1, 1)] + [(0, *RAM_ANCHOR, 0.0145)]:
        for side in (-1, 1):
            cheek = hull(circle(y, z, 0.0215), box(-0.2695, z - 0.04, -0.263, z + 0.04))
            part.extrude(cheek, 0, x + side * (inner + 0.005), 0.009, ARM)
            for dz in (-0.03, 0.03):
                part.bolt((x + side * (inner + 0.022), -0.2695, z + dz), 1, -1)
        part.extrude(box(x - inner - 0.034, z - 0.043, x + inner + 0.034, z + 0.043), 1, -0.2655, 0.008, FRAME)
        part.pin((x, y, z), 2 * inner + 0.032, 0.0115)
    return part


def build_cylinder():
    """Origin at the roof anchor, pointing along +z."""
    part = Part()
    part.lathe((0, 0, 0), 0, [(-0.013, 0.010), (-0.013, 0.0185), (-0.0115, 0.020), (0.0115, 0.020), (0.013, 0.0185), (0.013, 0.010)], STEEL)
    part.lathe((0, 0, 0), 2, [(0.012, 0), (0.012, 0.012), (0.030, 0.014), (0.030, 0.0245), (0.032, 0.026), (0.060, 0.026), (0.062, 0.0245), (0.062, 0.0225),
                              (0.365, 0.0225), (0.365, 0.0245), (0.367, 0.026), (0.400, 0.026), (0.402, 0.0245), (0.402, 0.019), (0.418, 0.019), (0.420, 0.0175), (0.420, 0.0125)], CYLINDER, 36)
    for z in (0.046, 0.384):
        part.extrude(box(-0.010, z - 0.010, 0.010, z + 0.010), 1, -0.0285, 0.012, STEEL)
    turn = np.linspace(0, math.pi / 2, 5)
    path = [(0, -0.030, 0.046)] + [(0, -0.030 - 0.008 * math.sin(t), 0.058 + 0.008 * (1 - math.cos(t))) for t in turn]
    path += [(0, -0.038, z) for z in (0.15, 0.25, 0.36)] + [(0, -0.030 - 0.008 * math.cos(t), 0.366 + 0.006 * math.sin(t)) for t in turn]
    part.tube(path, 0.0038, STEEL)
    for z in (0.14, 0.28):
        part.lathe((0, 0, z), 2, [(-0.007, 0.0225), (-0.007, 0.0245), (0.007, 0.0245), (0.007, 0.0225)], STEEL, 36)
        part.extrude(box(-0.007, z - 0.006, 0.007, z + 0.006), 1, -0.032, 0.020, STEEL)
    return part


def build_rod():
    """Origin at the rack pin, pointing along +z into the cylinder."""
    part = Part()
    part.lathe((0, 0, 0), 0, [(-0.013, 0.0095), (-0.013, 0.0175), (-0.0115, 0.019), (0.0115, 0.019), (0.013, 0.0175), (0.013, 0.0095)], STEEL)
    part.lathe((0, 0, 0), 2, [(0.012, 0), (0.012, 0.0135), (0.034, 0.0165), (0.046, 0.0165), (0.048, 0.015), (0.048, 0.0115)], STEEL, 6)
    part.lathe((0, 0, 0), 2, [(0.046, 0.0115), (0.500, 0.0115), (0.500, 0)], CHROME, 32)
    return part


def pose(degrees):
    t = math.radians(degrees)
    return np.array((0, -ARM_LENGTH * math.sin(t), ARM_LENGTH * (1 - math.cos(t))))


def turn_arm(points, degrees, pivot):
    t = math.radians(degrees)
    y, z = points[..., 1], points[..., 2]
    turned = np.stack((points[..., 0], y * math.cos(t) + z * math.sin(t), -y * math.sin(t) + z * math.cos(t)), -1)
    return turned + pivot


def aim_ram(points, degrees, rod=False):
    """Places the cylinder on its anchor, or the rod on the rack pin, each pointing at the other."""
    anchor, pin = np.array((0, *RAM_ANCHOR)), np.array((0, *RAM_PIN)) + pose(degrees)
    start, stop = (pin, anchor) if rod else (anchor, pin)
    forward = (stop - start) / np.linalg.norm(stop - start)
    right = np.cross((0, 1, 0), forward)
    right /= np.linalg.norm(right)
    return points @ np.stack((right, np.cross(forward, right), forward)) + start


def lay_out(parts):
    """Packs every island in shelves at one density, the highest that fits. Returns texel coordinates and the density."""
    islands = [island for part in parts for island in part.islands]
    scales = [scale for part, scale in zip(parts, DETAIL) for _ in part.islands]
    flats = []
    for (_, _, flat, _, _), scale in zip(islands, scales):
        flat = (flat - flat.min(0)) * scale
        flats.append(flat[:, ::-1] if flat[:, 1].max() > flat[:, 0].max() else flat)
    order = sorted(range(len(flats)), key=lambda i: -flats[i][:, 1].max())

    def shelve(density):
        spots, x, y, tall = {}, 3, 3, 0
        for i in order:
            w, h = (np.ceil(flats[i].max(0) * density) + 6).astype(int)
            if w > SIZE - 4:
                return None
            if x + w > SIZE:
                x, y, tall = 3, y + tall, 0
            if y + h > SIZE:
                return None
            spots[i] = (x, y)
            x, tall = x + w, max(tall, h)
        return spots

    low, high = 50.0, 740.0
    for _ in range(18):
        middle = (low + high) / 2
        low, high = (middle, high) if shelve(middle) else (low, middle)
    spots = shelve(low)
    return islands, [flats[i] * low + np.array(spots[i]) + 1 for i in range(len(flats))], low


class Noise:
    def __init__(self, seed):
        self.lattice = np.random.default_rng(seed).random((64, 64, 64))

    def __call__(self, points, scale, octaves=3):
        """Smooth noise from 0 to 1. Scale is the feature size in metres, one number or one per axis."""
        total, weight = 0, 0
        for octave in range(octaves):
            q = points / np.asarray(scale) * 2 ** octave + 17.3 * (octave + 1)
            base = np.floor(q).astype(int)
            f = q - base
            f = f * f * (3 - 2 * f)
            value = 0
            for corner in np.ndindex(2, 2, 2):
                w = np.prod(np.where(corner, f, 1 - f), axis=1)
                value = value + w * self.lattice[tuple(((base + corner) % 64).T)]
            total, weight = total + value * 0.5 ** octave, weight + 0.5 ** octave
        return total / weight


def shade(parts, islands, flats):
    """Occlusion from each part itself, with the rockets standing in as cylinders for the rack."""
    import trimesh
    from trimesh.ray.ray_pyembree import RayMeshIntersector
    position = np.zeros((SIZE, SIZE, 3), np.float32)
    normal = np.zeros_like(position)
    material = np.full((SIZE, SIZE), -1, np.int8)
    owner = np.full((SIZE, SIZE), -1, np.int8)
    index = 0
    for number, part in enumerate(parts):
        for points, normals, _, faces, paint in part.islands:
            texels = flats[index]
            index += 1
            for face in faces:
                a, b, c = texels[face]
                area = (b[0] - a[0]) * (c[1] - a[1]) - (c[0] - a[0]) * (b[1] - a[1])
                if abs(area) < 1e-9:
                    continue
                x0, y0 = np.maximum(np.floor(np.minimum(np.minimum(a, b), c)).astype(int) - 1, 0)
                x1, y1 = np.minimum(np.ceil(np.maximum(np.maximum(a, b), c)).astype(int) + 2, SIZE)
                x, y = np.meshgrid(np.arange(x0, x1) + 0.5, np.arange(y0, y1) + 0.5)
                u = ((x - a[0]) * (c[1] - a[1]) - (c[0] - a[0]) * (y - a[1])) / area
                v = ((b[0] - a[0]) * (y - a[1]) - (x - a[0]) * (b[1] - a[1])) / area
                inside = (u >= -1e-4) & (v >= -1e-4) & (u + v <= 1.0001)
                if not inside.any():
                    continue
                weights = np.stack((1 - u - v, u, v), -1)[inside]
                block = slice(y0, y1), slice(x0, x1)
                position[block][inside] = weights @ points[face]
                normal[block][inside] = weights @ normals[face]
                material[block][inside] = paint
                owner[block][inside] = number
    normal /= np.linalg.norm(normal, axis=2, keepdims=True) + 1e-9
    occlusion = np.ones((SIZE, SIZE), np.float32)
    rng = np.random.default_rng(4)
    coarse = np.zeros((SIZE, SIZE), bool)
    coarse[1::3, 1::3] = True
    for number, part in enumerate(parts):
        corners = part.triangles
        scene = [trimesh.Trimesh(corners.reshape(-1, 3), np.arange(3 * len(corners)).reshape(-1, 3), process=False)]
        if number == 0:
            for side in (-1, 1):
                for x in COLUMNS:
                    for y in ROWS:
                        tube = trimesh.creation.cylinder(0.0632, 1.95, sections=24)
                        tube.apply_translation((side * x, y, ROCKET_CENTER))
                        scene.append(tube)
        rays = RayMeshIntersector(trimesh.util.concatenate(scene))
        rows, columns = np.nonzero((owner == number) & coarse)
        start, up = position[rows, columns] + normal[rows, columns] * 0.0008, normal[rows, columns]
        open_sky = np.zeros(len(rows))
        for _ in range(40):
            away = rng.normal(size=up.shape)
            away = away / np.linalg.norm(away, axis=1)[:, None] + up
            away /= np.linalg.norm(away, axis=1)[:, None] + 1e-9
            hit, ray = rays.intersects_location(start, away, multiple_hits=False)[:2]
            free = np.ones(len(rows))
            free[ray] = np.minimum(np.linalg.norm(hit - start[ray], axis=1) / 0.18, 1)
            open_sky += free / 40
        near = cKDTree(position[rows, columns])
        filled = np.nonzero(owner == number)
        distance, nearest = near.query(np.asarray(position[filled], float), k=14, workers=-1)
        same = (up[nearest] * normal[filled][:, None]).sum(2) > 0.7
        weight = same * np.exp(-(distance / 0.007) ** 2) + 1e-6
        occlusion[filled] = (open_sky[nearest] * weight).sum(1) / weight.sum(1)
    known = (material >= 0).astype(np.float32)
    occlusion = gaussian_filter(occlusion * known, 2) / np.maximum(gaussian_filter(known, 2), 1e-3)
    return position, normal, material, owner, occlusion


def paint(parts, islands, flats, density):
    """Greys, gloss and wear measured against the stock airframe's bay, gear and stores. Wear sits on edges, dirt in corners."""
    position, normal, material, owner, occlusion = shade(parts, islands, flats)
    used = material >= 0
    p, n, m, who, ao = position[used].astype(float), normal[used], material[used], owner[used], occlusion[used]
    noise = Noise(7)
    base = np.array(((121, 125, 118), (147, 149, 146), (112, 110, 106), (66, 68, 70), (186, 188, 190), (30, 30, 31)), float)[m]
    metal = np.array((0.0, 0.0, 0.85, 0.0, 1.0, 0.0))[m]
    gloss = np.array((0.36, 0.40, 0.46, 0.44, 0.84, 0.30))[m]
    painted = np.isin(m, (FRAME, ARM, CYLINDER))
    broad, fine = noise(p, 0.11), noise(p, 0.012)
    drag = noise(p, (0.006, 0.006, 0.09))
    base *= (1 + 0.13 * (broad - 0.5) + 0.07 * (fine - 0.5) + 0.05 * (drag - 0.5))[:, None]
    gloss += 0.22 * (broad - 0.5) + 0.12 * (fine - 0.5)

    edge = np.full(len(p), 9.0)
    for number, part in enumerate(parts):
        mine = who == number
        edge[mine] = cKDTree(np.concatenate(part.edges)).query(p[mine], distance_upper_bound=0.03, workers=-1)[0]
    edge = np.minimum(edge, 9.0)
    rub = noise(p + 3.1, 0.035) * 0.65 + noise(p + 9.7, 0.006) * 0.35
    height = np.zeros(len(p))

    def blend(amount, color, shine=None, metallic=None):
        nonlocal base, gloss, metal
        base = base + (np.array(color, float) - base) * amount[:, None]
        if shine is not None:
            gloss = gloss + (shine - gloss) * amount
        if metallic is not None:
            metal = metal + (metallic - metal) * amount

    primer = painted * np.clip((rub - 0.43 - edge / 0.013) * 16, 0, 1)
    bare = painted * np.clip((rub - 0.48 - edge / 0.009) * 18, 0, 1)
    blend(primer * 0.75, (104, 108, 94), 0.30)
    blend(bare, (150, 149, 145), 0.55, 0.8)
    height -= 0.10 * np.maximum(primer, bare)
    polish = (m == STEEL) * np.clip(1 - edge / 0.0025, 0, 1) * np.clip((rub - 0.35) * 5, 0, 1)
    blend(polish * 0.6, (176, 175, 170), 0.62)

    scratch = noise(p, (0.0022, 0.0022, 0.05), 2)
    lines = painted * np.clip((scratch - 0.80) * 14, 0, 1) * np.clip((broad - 0.45) * 5, 0, 1)
    blend(lines * 0.55, (170, 171, 167), 0.48)
    height -= 0.12 * lines

    corner = np.clip((0.80 - ao) * 1.7, 0, 1)
    dirt = corner * (0.45 + 0.75 * noise(p + 5.5, 0.028))
    blend(np.clip(dirt, 0, 0.72) * (m != CHROME), (43, 40, 36), 0.20)
    film = np.clip((noise(p + 1.7, (0.07, 0.02, 0.16)) - 0.50) * 3.2, 0, 1)
    blend(film * 0.55 * (m != CHROME), (70, 66, 60), 0.26)

    joints = {0: [(s * ARM_X, PIN_Y, z - ARM_LENGTH) for s in (-1, 1) for z in PIVOTS] + [(0, *RAM_PIN)],
              1: [(0, 0, 0), (0, 0, -ARM_LENGTH)], 2: [(s * ARM_X, PIN_Y, z) for s in (-1, 1) for z in PIVOTS] + [(0, *RAM_ANCHOR)],
              3: [(0, 0, 0), (0, 0, 0.42)], 4: [(0, 0, 0)]}
    for number, centers in joints.items():
        mine = who == number
        gap = cKDTree(np.array(centers)).query(p[mine])[0]
        grease = np.zeros(len(p))
        grease[mine] = np.clip(1.25 - gap / 0.05, 0, 1) * np.clip((noise(p[mine] + 2.2, 0.018) - 0.34) * 3, 0, 1)
        blend(grease * 0.62, (36, 32, 27), 0.58)
    soot = (who == 0) * np.clip((-p[:, 2] - 1.0) / 0.7, 0, 1) * np.clip(0.35 + n[:, 2], 0, 1) * (0.5 + noise(p + 8.8, 0.06))
    blend(np.clip(soot, 0, 1) * 0.5, (34, 33, 33), 0.18)
    runs = np.clip((noise(p + 6.4, (0.016, 0.05, 0.016)) - 0.52) * 4, 0, 1) * (0.4 + broad)
    blend(np.clip(runs, 0, 1) * 0.45 * painted, (52, 47, 40), 0.24)
    rings = (m == CHROME) * np.clip((noise(p, (1, 1, 0.004), 2) - 0.6) * 3, 0, 1)
    gloss -= rings * 0.14

    def spread(values, fill):
        sheet = np.zeros((SIZE, SIZE) + values.shape[1:], np.float32)
        sheet[used] = values
        nearest = distance_transform_edt(~used, return_indices=True)[1]
        return sheet[tuple(nearest)]

    texel = 1000 / density
    relief = spread(height + 0.035 * (noise(p, 0.004, 2) - 0.5), 0)
    relief = gaussian_filter(relief, 0.6)
    down, across = np.gradient(relief / texel)
    vector = np.stack((-across, -down, np.ones_like(relief)), -1)
    vector /= np.linalg.norm(vector, axis=2, keepdims=True)
    mask = np.stack((metal, 0.25 + 0.75 * ao, np.zeros_like(metal), np.clip(gloss, 0.05, 0.95)), 1)
    as_image = lambda sheet: Image.fromarray(np.clip(sheet * 255 + 0.5, 0, 255).astype('u1'))
    return as_image(spread(np.clip(base, 0, 255) / 255, 0)), as_image(vector / 2 + 0.5), as_image(spread(mask, 0))


def pack(part, flats):
    """Smooth vertices, triangles wound for Unity. Texture rows run downwards, Unity's run upwards."""
    vertices, faces, count = [], [], 0
    for (points, normals, _, triangles, _), texels in zip(part.islands, flats):
        corners = points[triangles]
        facing = np.cross(corners[:, 1] - corners[:, 0], corners[:, 2] - corners[:, 0])
        triangles = triangles[np.linalg.norm(facing, axis=1) > 1e-12].copy()
        facing = facing[np.linalg.norm(facing, axis=1) > 1e-12]
        flip = (facing * normals[triangles].sum(1)).sum(1) < 0
        triangles[flip] = triangles[flip][:, ::-1]
        uv = texels / SIZE
        vertices.append(np.concatenate((points, normals, uv[:, :1], 1 - uv[:, 1:]), 1))
        faces.append(triangles + count)
        count += len(points)
    vertices, faces = np.concatenate(vertices).astype('<f4'), np.concatenate(faces)
    assert count < 65536
    return struct.pack('<2i', count, faces.size) + vertices.tobytes() + faces.astype('<u2').tobytes(), len(faces)


def main():
    parts = [build_rack(), build_arm(), build_brackets(), build_cylinder(), build_rod()]
    islands, flats, density = lay_out(parts)
    data, first, triangles = b'', 0, []
    for part in parts:
        mesh, count = pack(part, flats[first:first + len(part.islands)])
        data += mesh
        first += len(part.islands)
        triangles.append(count)
    print('triangles', triangles, 'texels per metre', round(density))
    for image in paint(parts, islands, flats, density):
        file = io.BytesIO()
        image.save(file, 'PNG', optimize=True)
        data += struct.pack('<i', file.tell()) + file.getvalue()
    Path(__file__).with_name('volley.mesh').write_bytes(data)


if __name__ == '__main__':
    main()

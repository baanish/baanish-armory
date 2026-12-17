"""Small pure-Python mesh builder shared by the Armory's procedural art (Eyeball-XL body, launch rails).

Units are metres in Unity axes: X right, Y up, Z forward (nose). Faces are flat or smooth by the normals passed
in; winding follows the normals, since the game's materials are single-sided. UVs are 0..1 over the part's own
atlas, which the same generator paints.
"""
import json
import math


def sub(a, b):
    return tuple(x - y for x, y in zip(a, b))


def cross(a, b):
    return (a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0])


def dot(a, b):
    return sum(x * y for x, y in zip(a, b))


def unit(v):
    length = math.sqrt(dot(v, v))
    return tuple(x / length for x in v) if length > 1e-12 else (0.0, 0.0, 1.0)


class Mesh:
    def __init__(self, name, submeshes=1):
        self.name = name
        self.vertices, self.normals, self.uv = [], [], []
        self.submeshes = [[] for _ in range(submeshes)]
        self.index = {}

    def triangle(self, points, normals, uvs, submesh=0):
        geometric = cross(sub(points[1], points[0]), sub(points[2], points[0]))
        if dot(geometric, geometric) < 1e-20:
            return
        if dot(geometric, tuple(sum(n[a] for n in normals) for a in range(3))) < 0:
            points, normals, uvs = points[::-1], normals[::-1], uvs[::-1]
        for point, normal, uv in zip(points, normals, uvs):
            normal = unit(normal)
            key = (tuple(round(x, 6) for x in point), tuple(round(x, 4) for x in normal), tuple(round(x, 6) for x in uv))
            if key not in self.index:
                self.index[key] = len(self.vertices)
                self.vertices.append(tuple(point))
                self.normals.append(normal)
                self.uv.append(tuple(uv))
            self.submeshes[submesh].append(self.index[key])

    def polygon(self, points, normal, uvs, submesh=0):
        for i in range(1, len(points) - 1):
            self.triangle([points[0], points[i], points[i + 1]], [normal] * 3, [uvs[0], uvs[i], uvs[i + 1]], submesh)

    def lathe(self, rings, segments, rect, submesh=0, smooth=True, inward=False, roll=0.0, repeats=1):
        """Revolve [(z, r)] rings about Z. U runs round the body over rect's width (repeats times), V along the profile."""
        per = segments // repeats
        lengths = [0.0]
        for (z0, r0), (z1, r1) in zip(rings, rings[1:]):
            lengths.append(lengths[-1] + math.hypot(z1 - z0, r1 - r0))
        total = lengths[-1] or 1.0
        u0, v0, u1, v1 = rect
        for k in range(len(rings) - 1):
            (z0, r0), (z1, r1) = rings[k], rings[k + 1]
            slope = (r1 - r0) / (z1 - z0) if abs(z1 - z0) > 1e-9 else None
            for i in range(segments):
                corners = []
                for z, r, step, length in ((z0, r0, i, lengths[k]), (z0, r0, i + 1, lengths[k]),
                                           (z1, r1, i + 1, lengths[k + 1]), (z1, r1, i, lengths[k + 1])):
                    angle = roll + 2 * math.pi * step / segments
                    if not smooth:
                        angle_n = roll + 2 * math.pi * (i + .5) / segments
                    else:
                        angle_n = angle
                    if slope is None:
                        normal = (0.0, 0.0, 1.0 if r1 < r0 else -1.0)
                    else:
                        normal = unit((math.cos(angle_n), math.sin(angle_n), -slope))
                    if inward:
                        normal = tuple(-n for n in normal)
                    corners.append(((r * math.cos(angle), r * math.sin(angle), z), normal,
                                    (u0 + (u1 - u0) * (step - i // per * per) / per, v0 + (v1 - v0) * length / total)))
                for ids in ((0, 1, 2), (0, 2, 3)):
                    tri = [corners[j] for j in ids]
                    self.triangle([c[0] for c in tri], [c[1] for c in tri], [c[2] for c in tri], submesh)

    def disk(self, z, radius, segments, rect, facing, submesh=0, roll=0.0):
        u0, v0, u1, v1 = rect
        centre = (0.0, 0.0, z)
        for i in range(segments):
            a, b = roll + 2 * math.pi * i / segments, roll + 2 * math.pi * (i + 1) / segments
            points = [centre, (radius * math.cos(a), radius * math.sin(a), z), (radius * math.cos(b), radius * math.sin(b), z)]
            uvs = [((u0 + u1) / 2 + (u1 - u0) / 2 * p[0] / radius, (v0 + v1) / 2 + (v1 - v0) / 2 * p[1] / radius) for p in points]
            self.polygon(points, (0.0, 0.0, facing), uvs, submesh)

    def plate(self, outline, angle, thickness, rect, submesh=0, root_radius=0.0):
        """A flat fin: outline [(z, h)] with h measured outward from root_radius, at roll angle about Z."""
        radial = (math.cos(angle), math.sin(angle), 0.0)
        side = (-math.sin(angle), math.cos(angle), 0.0)
        zs = [p[0] for p in outline]
        hs = [p[1] for p in outline]
        z_min, z_max, h_max = min(zs), max(zs), max(hs) or 1.0
        u0, v0, u1, v1 = rect
        uv = lambda p: (u0 + (u1 - u0) * (p[0] - z_min) / (z_max - z_min), v0 + (v1 - v0) * p[1] / h_max)

        def point(p, s):
            r = root_radius + p[1]
            return tuple(radial[a] * r + side[a] * s * thickness / 2 + (p[0] if a == 2 else 0.0) for a in range(3))

        for s in (1, -1):
            self.polygon([point(p, s) for p in outline], tuple(x * s for x in side), [uv(p) for p in outline], submesh)
        centre = (sum(zs) / len(zs), sum(hs) / len(hs))
        for p, q in zip(outline, outline[1:] + outline[:1]):
            normal = unit(cross(sub(point(q, 1), point(p, 1)), side))
            mid = ((p[0] + q[0]) / 2 - centre[0], (p[1] + q[1]) / 2 - centre[1])
            if dot(normal, tuple(radial[a] * mid[1] + (mid[0] if a == 2 else 0.0) for a in range(3))) < 0:
                normal = tuple(-n for n in normal)
            self.polygon([point(p, 1), point(q, 1), point(q, -1), point(p, -1)], normal,
                         [uv(p), uv(q), uv(q), uv(p)], submesh)

    def loft(self, profile, stations, rect, submesh=0, caps=True):
        """Loft a convex closed profile [(x, y)] through stations [(z, sx, sy, dy)] along Z, flat-shaded.

        U runs round the profile by perimeter over rect's width, V along Z over its height. The end caps take the
        profile itself, squeezed into the rect."""
        def ring(station):
            z, sx, sy, dy = station
            return [(x * sx, y * sy + dy, z) for x, y in profile]
        rings = [ring(s) for s in stations]
        z0, z1 = stations[0][0], stations[-1][0]
        u0, v0, u1, v1 = rect
        perimeter = [0.0]
        for a, b in zip(profile, profile[1:] + profile[:1]):
            perimeter.append(perimeter[-1] + math.hypot(b[0] - a[0], b[1] - a[1]))
        for ra, rb in zip(rings, rings[1:]):
            for k in range(len(profile)):
                j = (k + 1) % len(profile)
                quad = [ra[k], ra[j], rb[j], rb[k]]
                normal = unit(cross(sub(quad[1], quad[0]), sub(quad[3], quad[0])))
                centre = tuple(sum(p[a] for p in quad) / 4 for a in range(3))
                axis = (0.0, sum(p[1] for p in ra + rb) / (2 * len(ra)), centre[2])
                if sum(n * (c - x) for n, c, x in zip(normal, centre, (0.0, axis[1], centre[2]))) < 0:
                    normal = tuple(-n for n in normal)
                us = [perimeter[k] / perimeter[-1], perimeter[k + 1] / perimeter[-1]]
                uvs = [(u0 + (u1 - u0) * us[0], v0 + (v1 - v0) * (ra[k][2] - z0) / (z1 - z0)),
                       (u0 + (u1 - u0) * us[1], v0 + (v1 - v0) * (ra[j][2] - z0) / (z1 - z0)),
                       (u0 + (u1 - u0) * us[1], v0 + (v1 - v0) * (rb[j][2] - z0) / (z1 - z0)),
                       (u0 + (u1 - u0) * us[0], v0 + (v1 - v0) * (rb[k][2] - z0) / (z1 - z0))]
                self.polygon(quad, normal, uvs, submesh)
        if caps:
            xs, ys = [p[0] for p in profile], [p[1] for p in profile]
            span = lambda p: (u0 + (u1 - u0) * (p[0] - min(xs)) / (max(xs) - min(xs) or 1),
                              v0 + (v1 - v0) * 0.1 * (p[1] - min(ys)) / (max(ys) - min(ys) or 1))
            for points, facing in ((rings[0], -1.0), (rings[-1], 1.0)):
                if any(abs(p[0]) > 1e-6 or abs(p[1] - points[0][1]) > 1e-6 for p in points):
                    self.polygon(points, (0.0, 0.0, facing), [span(p) for p in profile], submesh)

    def box(self, lo, hi, rect, submesh=0):
        u0, v0, u1, v1 = rect
        for axis in range(3):
            for sign, value in ((-1, lo[axis]), (1, hi[axis])):
                a, b = [x for x in range(3) if x != axis]
                corners = []
                for ca, cb in ((0, 0), (1, 0), (1, 1), (0, 1)):
                    p = [0.0, 0.0, 0.0]
                    p[axis] = value
                    p[a] = (lo[a], hi[a])[ca]
                    p[b] = (lo[b], hi[b])[cb]
                    corners.append((tuple(p), (u0 + (u1 - u0) * ca, v0 + (v1 - v0) * cb)))
                normal = tuple(float(sign) if x == axis else 0.0 for x in range(3))
                self.polygon([c[0] for c in corners], normal, [c[1] for c in corners], submesh)

    def bounds(self):
        return [(min(p[a] for p in self.vertices), max(p[a] for p in self.vertices)) for a in range(3)]

    def triangles(self):
        return sum(len(s) for s in self.submeshes) // 3

    def write_json(self, path):
        flat = lambda rows, digits: [round(x, digits) for row in rows for x in row]
        model = {"name": self.name, "vertices": flat(self.vertices, 6), "normals": flat(self.normals, 5),
                 "uv": flat(self.uv, 6), "submeshes": [{"indices": s} for s in self.submeshes]}
        with open(path, "w", encoding="utf8", newline="\n") as f:
            json.dump(model, f, separators=(",", ":"))

    def write_obj(self, path, material_names):
        """OBJ in Blender-friendly axes for review renders: X right, Y forward, Z up."""
        with open(path, "w", encoding="utf8", newline="\n") as f:
            f.write(f"o {self.name}\n")
            for x, y, z in self.vertices:
                f.write(f"v {x:.6f} {z:.6f} {y:.6f}\n")
            for x, y, z in self.normals:
                f.write(f"vn {x:.5f} {z:.5f} {y:.5f}\n")
            for u, v in self.uv:
                f.write(f"vt {u:.6f} {v:.6f}\n")
            for name, indices in zip(material_names, self.submeshes):
                f.write(f"usemtl {name}\n")
                for i in range(0, len(indices), 3):
                    a, b, c = (x + 1 for x in indices[i:i + 3])
                    f.write(f"f {a}/{a}/{a} {c}/{c}/{c} {b}/{b}/{b}\n")

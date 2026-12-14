"""Shared silhouette, UV layout and moving surfaces for the Interloper game meshes."""
from math import cos, pi, sin

import bpy
from mathutils import Vector


class Surface:
    def __init__(self):
        self.points = []
        self.index = {}
        self.faces = []
        self.uvs = []

    def face(self, points, uv, reverse=False):
        if isinstance(uv, int):
            uv = [(.045 + .09 * uv + .018 * cos(i * 2 * pi / len(points)),
                   .45 + .018 * sin(i * 2 * pi / len(points))) for i in range(len(points))]
        face = []
        for p in points:
            key = tuple(round(v, 6) for v in p)
            if key not in self.index:
                self.index[key] = len(self.points)
                self.points.append(p)
            face.append(self.index[key])
        self.faces.append(face[::-1] if reverse else face)
        self.uvs.extend(uv[::-1] if reverse else uv)

    def strip(self, a, b, tile, reverse=False):
        for i in range(len(a)):
            j = (i + 1) % len(a)
            self.face([a[i], b[i], b[j], a[j]], tile, reverse)

    def mesh(self, name):
        mesh = bpy.data.meshes.new(name)
        mesh.from_pydata(self.points, [], self.faces)
        assert not mesh.validate(), name
        uv = mesh.uv_layers.new()
        for loop, value in zip(uv.data, self.uvs, strict=True):
            loop.uv = value
        mesh.shade_smooth()
        mesh.set_sharp_from_angle(angle=.72)
        mesh.update()
        return mesh


def bay_uv(point):
    return (.02 + (point[1]-.85)*.25, .01 + (point[2]+.35)*.25)


def bay_detail(m, inside, side):
    tank = m["TANK"]
    stations = [tank["y0"] + (tank["y1"]-tank["y0"])*t for t in (.01,.06,.2,.5,.8,.94,.99)]
    vertices, faces = m["tank_mesh"](**tank, stations=stations, segments=8)
    for face in faces:
        points = [vertices[i] for i in face]
        normal = (Vector(points[1])-Vector(points[0])).cross(Vector(points[2])-Vector(points[0]))
        if len(face) == 4 or normal.y * (points[0][1]-stations[3]) < 0:
            points.reverse()
        uv = [bay_uv(p) for p in points] if len(face) == 4 and normal.x < 0 else 6
        inside.face([(side*x,y,z) for x,y,z in points], uv, side < 0)
    for vertices, faces in m["bay_solids"]:
        for face in faces:
            points = [(side*vertices[i][0], *vertices[i][1:]) for i in face]
            uv = [bay_uv(p) for p in points] if all(i >= 4 for i in face) else 3
            inside.face(points, uv, side < 0)


def airframe(m, lod):
    body, inside = Surface(), Surface()
    parts = {"Body": body, "Interior": inside}
    ys = [
        [.06, .22, .53, .85, 1.2, 2.6, 3.3, 3.6, 3.96, 4.25, 4.43, 4.6, 4.74, 4.88, 4.96, 5.0],
        [.06, .44, .85, 1.2, 3.5, 4.15, 4.6, 4.87, 5.0],
        [.06, .85, 1.2, 3.6, 4.6, 5.0],
    ][lod]
    up, down = m["UP"], m["DOWN"]
    cuts = [-pi / 2, -down, 0, up, pi / 2, pi - up, pi, pi + down, 1.5 * pi]
    counts = [(3, 3, 4, 3), (2, 2, 3, 2), (1, 2, 2, 1)][lod]
    angles = [a + (b - a) * k / n for a, b, n in zip(cuts, cuts[1:], counts + counts[::-1]) for k in range(n)]
    angles.append(cuts[-1])
    rings = []
    for y in ys:
        section = m["section"](y)
        rings.append([Vector((x, y, z)) for x, z in (m["superellipse_point"](t, *section) for t in angles)])
        rings[-1][-1] = rings[-1][0]
    for i, (a, b) in enumerate(zip(rings, rings[1:])):
        for j, (t0, t1) in enumerate(zip(angles, angles[1:])):
            t = (t0 + t1) / 2
            side = "R" if cos(t) > 0 else "L"
            leaf = "Upper" if sin(t) > 0 else "Lower"
            door = ys[i] >= m["BAY"][0] and ys[i+1] <= m["BAY"][1] and -sin(down) < sin(t) < sin(up)
            dst = parts.setdefault("BayDoor" + side + leaf, Surface()) if door else body
            keys = [(i,j), (i+1,j), (i+1,j+1), (i,j+1)]
            uv = [(.02 + .192 * ys[k], .51 + .47 * (angles[l] + pi/2) / (2*pi)) for k,l in keys]
            xyz = [rings[k][l] for k,l in keys]
            if not door:
                dst.face(xyz, uv)
                continue
            parent = bpy.data.objects["BayDoorPivot" + side + leaf].matrix_world.inverted()
            front = []
            for (k,l), p in zip(keys, xyz):
                v = p.copy()
                if ys[k] in m["BAY"]:
                    v.y += .003 if ys[k] == m["BAY"][0] else -.003
                if abs(sin(angles[l])) < 1e-6:
                    v.z += .002 if leaf == "Upper" else -.002
                front.append(parent @ v)
            dst.face(front, uv)
            back = [v - Vector((.009, 0, 0)) for v in front]
            inner_uv = [(.77 + (ys[k]-.85)*.056, .30 + abs(angles[l]-(0 if side == "R" else pi))*.026)
                        for k,l in keys]
            dst.face(back, inner_uv, True)
            for h, boundary in enumerate((t0 in cuts, ys[i+1] == m["BAY"][1], t1 in cuts, ys[i] == m["BAY"][0])):
                if boundary:
                    k = (h + 1) % 4
                    dst.face([front[h], back[h], back[k], front[k]], 3)
    body.face(rings[-1][:-1], 5, True)
    nozzle = [Vector((.21*cos(t), .06, .1+.21*sin(t))) for t in angles[:-1]]
    body.strip(nozzle, rings[0][:-1], 3)
    for side in (1,-1):
        start, end = ((-down, up) if side == 1 else (pi-up, pi+down))
        lo, hi = angles.index(start), angles.index(end)
        edges = []
        for y, ring in zip(ys, rings):
            if not m["BAY"][0] <= y <= m["BAY"][1]:
                continue
            arc = ring[lo:hi+1]
            p, q = arc[0], arc[-1]
            edge = [p, Vector((side*.11,y,p.z)), Vector((side*.11,y,q.z)), q]
            edges.append(edge)
            if y in m["BAY"]:
                inside.face([*arc,edge[2],edge[1]], 2, y == m["BAY"][0])
        for a,b in zip(edges,edges[1:]):
            for j in range(3):
                quad = [a[j], b[j], b[j+1], a[j+1]]
                uv = [bay_uv(p) for p in quad]
                inside.face(quad, uv if j == 1 else 2)
        if lod == 0:
            bay_detail(m, inside, side)
    duct(body, lod)
    exhaust(body, angles[:-1])
    wing_post(body, m, lod)
    return parts


def wing_post(body, m, lod):
    """The pivot post both wings turn on, from the belly down through the stacked wing roots to its retainer."""
    n = (8, 8, 6)[lod]
    y0, z0 = m["WING_PIVOT_Y"], m["belly_z"]
    rings = [[(r*cos(k*2*pi/n), y0 + r*sin(k*2*pi/n), z0 + z) for k in range(n)]
             for r,z in ((.04, .012), (.04, -.092), (.1, -.092), (.1, -.102), (.07, -.11))]
    for a,b in zip(rings, rings[1:]):
        body.strip(a, b, 2)
    body.face(rings[-1], 2, True)


def duct(body, lod):
    source = bpy.data.objects["ChinIntake"].data
    n = (16, 10, 6)[lod]
    path = [(0, 25, 39, 40, 41, 44, 46, 48, 49), (0, 22, 39, 41, 45, 48, 49), (0, 39, 41, 46, 49)][lod]
    rings = [[source.vertices[i*64 + round(j*64/n)].co.copy() for j in range(n)] for i in path]
    body.face(rings[0], 0)
    for a,b,i in zip(rings,rings[1:],path):
        body.strip(a,b,0 if i < 39 else 3 if i < 41 else 1)
    body.face(rings[-1], 1, True)


def exhaust(body, angles):
    """A tail cone in a black tailpipe; its outer ring shares the body's nozzle vertices so no crack opens."""
    rings = [[(r*cos(t), y, .1+r*sin(t)) for t in angles]
             for r,y in ((.075, .3), (.16, .3), (.185, 0), (.2, 0), (.21, .06))]
    n = len(angles)
    for j in range(n):
        body.face([(0, .1, .1), rings[0][j], rings[0][(j+1) % n]], 2)
    for a,b,tile in zip(rings, rings[1:], (1, 1, 4, 5)):
        body.strip(a, b, tile)


def foil(m, name, lod):
    mesh = Surface()
    wing = name.startswith("Wing")
    side = 1 if name.endswith("R") else -1
    spec = m["WING" if wing else "FIN"]
    rows = []
    for k in (0,1):
        chord = spec["tip_chord" if k else "root_chord"]
        le = spec["root_chord"] / 2 - spec["sweep"] * k
        rows.append([(side * k * spec["span"], le+y,z) for y,z in m["airfoil"](chord, spec["thickness"], (6,4,2)[lod])])
    a,b = rows
    for i in range(len(a)):
        j = (i+1) % len(a)
        points = [a[i],a[j],b[j],b[i]]
        top = a[i][2]+a[j][2] > 0
        uv = [((.02 if wing else .55) + abs(x)*.21, (.265 if top else .365) + y*.082) for x,y,z in points]
        mesh.face(points,uv,side<0)
    mesh.face(a,0,side>0)
    mesh.face(b,0,side<0)
    return mesh


def tube(n, radius, length, tile):
    mesh = Surface()
    rows = [[(radius*cos(i*2*pi/n),y,radius*sin(i*2*pi/n)) for i in range(n)] for y in (0,length)]
    mesh.strip(*rows,tile)
    mesh.face(rows[0],tile)
    mesh.face(rows[1],tile,True)
    return mesh


def build(m, lod):
    parts = airframe(m, lod)
    for name in ("WingR", "WingL", "FinR", "FinL"):
        parts[name] = foil(m, name, lod)
    for side, y, barrel, stages, shoe in m["rams"]:
        name = f"Pusher{'R' if side > 0 else 'L'}{'Fwd' if y > 3 else 'Aft'}"
        n = (6,4,3)[lod]
        parts[name+"Barrel"] = tube(n,.038,.075,2)
        for i,r in enumerate((.026,.02,.014)):
            parts[name+f"Stage{i}"] = tube(n,r,1,4)
        v,f = m["box_mesh"](-m["SHOE_RADIUS"]-.015,-m["SHOE_RADIUS"],-.08,.08,-.052,.052)
        pad = Surface()
        for face in f:
            pad.face([(side*v[i][0],*v[i][1:]) for i in face],2,side < 0)
        parts[name+"Shoe"] = pad
    return {name: part.mesh(f"{name}_{lod}") for name, part in parts.items()}

"""Build the USV-4 Sobek meshes and maps: uv run --with numpy,scipy,trimesh,manifold3d,pillow python art/hydrofoil.py"""

from collections import defaultdict
from pathlib import Path
from struct import pack

import numpy as np
import trimesh as tm
from scipy.spatial import cKDTree

import foil_study as study


OUT = Path(__file__).parent
EYES = ((-3.09, 1.32), (3.81, 1.15))
HINGE = (1.29, 0, 1.63)
CELLS = [(x, y, 1.75) for x in (1.18, .74, .30, -.14) for y in (-.22, .22)]
STATIONS = [-4.65, -4.53, -4.26, -3.73, -3.26, -3.08, -2.90, -2.48, -1.92,
            -1.62, -1.32, -.81, -.64, -.58, -.38, -.15, .52, 1.14, 1.42, 1.62,
            1.68, 1.80, 2.12, 2.68, 3.18, 3.51, 3.64, 3.8, 4.02, 4.44, 4.61, 4.65]
FAR = [-4.65, -3.08, -1.62, -.58, -.38, 1.42, 1.62, 1.80, 3.64, 3.8, 4.65]
SCALE = 210
MID = 820


def curve(x, knots, radius):
    a, b = np.array(knots).T
    result = np.interp(x, a, b)
    for i in range(1, len(a)-1):
        distance = abs(x-a[i])
        if distance < radius:
            left = (b[i]-b[i-1])/(a[i]-a[i-1])
            right = (b[i+1]-b[i])/(a[i+1]-a[i])
            result += (right-left)*(radius-distance)**2/(4*radius)
    return result


def section(x, far=False):
    width = curve(x, [(-4.65,.028), (-3.08,.78), (-1.62,1.05), (1.8,1.05),
                      (3.8,.94), (4.65,.78)], .40)
    scale = curve(x, [(-4.65,.035), (-3.08,1), (3.80,1), (4.65,.56)], .30)
    if x > 4.60:
        width -= .031*((x-4.60)/.05)**2
    deck, low = .975+.14*scale, .975-.605*scale
    top = max(deck+.0004, np.interp(x, [-4.65, -.58, 1.62, 3.64, 4.65],
                                   [.9804, 1.75, 1.75, 1.115, 1.0538]))
    cap = np.interp(x, [-4.65, -.58, 1.62, 3.64, 4.65], [.011,.54,.54,.202,.16])
    root = cap+.47*(top-deck)
    keel = min(low-.0005, curve(x, [(-4.65,.954), (-3.11,.415), (-.38,0),
                                    (1.42,0), (3.91,.46), (4.65,.636)], .29))
    floor = min(width-.45*scale-.003, np.interp(x, [-4.65,-3.11,-.38,1.42,3.91,4.65],
                                                 [.007,.135,.44,.44,.17,.12]))
    fair = floor+.415*(low-keel)
    points = np.array([(0,top), (cap,top), (root,deck), (width-.20*scale,deck),
                       (width,.975), (width-.45*scale,low), (fair,low), (floor,keel), (0,keel)])
    if far:
        return points
    result = [points[0]]
    for i, radius in enumerate((.052,.045,.05,.042,.076,.090,.095), 1):
        p = points[i]
        if i == 1 and -.58 <= x <= 1.62:
            radius = .01
        a, b = points[i-1]-p, points[i+1]-p
        a *= min(.44, radius/np.linalg.norm(a))
        b *= min(.44, radius/np.linalg.norm(b))
        if i == 1 and -.58 <= x <= 1.62:
            a[0] = -.01
        for t in ((0,.25,.5,.75,1) if i == 4 else (0,.33,.67,1)):
            q = p+a*(1-t)**2+b*t*t
            if i == 4 and 0 < t < 1:
                q[0] = width + (a if t<.5 else b)[0]*(1-2*t)**2
            result.append(q)
    result.append(points[-1])
    return np.array(result)


def rings(far=False):
    for x in FAR if far else STATIONS:
        half = section(x, far)
        ring = np.vstack((half, half[-2:0:-1]*[-1,1]))
        yield np.column_stack((np.full(len(ring), x), ring))


def body(far=False):
    return study.loft(list(rings(far)))


def atlas(ring):
    arc = np.r_[0, np.cumsum(np.linalg.norm(np.diff(ring, axis=0), axis=1))]
    return MID+SCALE*arc


def shell(parts, far, tubes=None):
    raw = body(far)
    opening = study.box(.52, 0, 1.00, 1.78, 2.20, 1.06)
    wells = study.box(.52, 0, .064, 1.02, 1.76, .88)
    openings = [opening, wells] if tubes is None else tubes
    hull = raw.difference([*openings, *study.recesses()])
    assert hull.is_volume
    anchors, coords = [], []
    for x in FAR if far else STATIONS:
        half = section(x,far)
        arc = atlas(half)
        for sign in (-1, 1):
            anchors.extend((x, sign*y, z) for y,z in half)
            coords.extend(arc)
    tree = cKDTree(anchors)
    coords = np.asarray(coords)
    vertices, faces = hull.vertices, hull.faces
    distance, nearest = cKDTree(raw.vertices).query(vertices)
    normals = raw.vertex_normals[nearest].copy()
    arc = coords[tree.query(raw.vertices)[1]]-MID
    girth = arc[nearest]
    moved = distance>.00001
    closest,distance[moved],source = tm.proximity.closest_point_naive(raw,vertices[moved])
    weights = tm.triangles.points_to_barycentric(raw.triangles[source], closest)
    normals[moved] = (raw.vertex_normals[raw.faces[source]]*weights[:,:,None]).sum(axis=1)
    normals = tm.unitize(normals)
    girth[moved] = (arc[raw.faces[source]]*weights).sum(axis=1)
    for i,(x,y,z) in enumerate(vertices):
        if z>1.115 and abs(y) <= section(x,far)[1,0]+.00001:
            slope = -.189 if x<-.58 else .314 if x>1.62 else 0
            normals[i] = tm.unitize([slope,0,1])
    for tri, n in zip(faces, hull.face_normals):
        v = vertices[tri]
        x, y, z = v.mean(axis=0)
        name = ("bow" if x < -1.92 else "stern" if x > 2.12 else "bridge" if z > 1.01
                else "core" if z < .37 else "portside" if y < 0 else "starboard")
        if distance[tri].max() > .0001 or abs(n[0])>.999 or abs(n[2])<1e-6:
            if tubes is not None and -1.6 < x < 2.36 and abs(y) < .36 and z > .03:
                n = [0,0,-1]
            parts.swatch(name, "well" if abs(x)<4.5 else "paint", v, n)
            continue
        t = np.sign(v[:,1])*girth[tri] if n[2]>.8 else np.sign(y)*girth[tri]
        uv = np.column_stack((1024+v[:,0]*SCALE, MID+t))
        parts.add(name, v, normals[tri], uv)
    return hull


SWATCH = ["paint","edge","well","dark","seal","steel","brush","blue","glass","shine",
          "pad","bolt","grille","boot","stripe","blade"]


class Parts:
    def __init__(self, far):
        self.mesh = defaultdict(list)
        self.far = far

    def add(self, name, points, normals, uv):
        v = np.column_stack((points, normals, uv))
        self.mesh[name].append(v)

    def swatch(self, name, color, points, normals):
        uv = np.array([[32,1680],[55,1680],[32,1703]])+[SWATCH.index(color)*64,0]
        self.add(name,points,np.broadcast_to(normals,(3,3)),uv)

    def put(self, name, mesh, color, smooth=False, mapping=None):
        for f, n in zip(mesh.faces, mesh.face_normals):
            v = mesh.vertices[f]
            ns = mesh.vertex_normals[f] if smooth else np.tile(n, (3,1))
            if mapping and (uv := mapping(v,n)) is not None:
                self.add(name, v, ns, uv)
            else:
                self.swatch(name,color,v,ns)

    def turned(self, name, color, points, normal, axis, centre):
        if abs(normal[axis]) > .99999:
            self.swatch(name,color,points,normal)
            return
        radius = points-centre
        radius[:,axis] = 0
        normals = tm.unitize(radius)*np.sqrt(1-normal[axis]**2)
        normals[:,axis] = normal[axis]
        self.swatch(name,color,points,normals)

    def pin(self, name, color, pos, radius, length, axis=1, sides=12, bore=0, smooth=False):
        if self.far:
            sides = 6
        shape = (tm.creation.annulus(bore, radius, length, sections=sides) if bore else
                 tm.creation.cylinder(radius, length, sections=sides))
        shape.apply_transform(tm.geometry.align_vectors([0,0,1], np.eye(3)[axis]))
        shape.apply_translation(pos)
        if smooth:
            for f,n in zip(shape.faces,shape.face_normals):
                self.turned(name,color,shape.vertices[f],n,axis,pos)
        else:
            self.put(name, shape, color)

    def plate(self, name, color, centre, size, cut=.012, lip=.004, mapping=None):
        a,b,h = np.array(size)/2
        def ring(z, r):
            i,j = a-r,b-r
            k = min(cut,i*.85,j*.85)
            return np.array([(-i+k,-j,z),(i-k,-j,z),(i,-j+k,z),(i,j-k,z),
                             (i-k,j,z),(-i+k,j,z),(-i,j-k,z),(-i,-j+k,z)]) + centre
        loops = [ring(-h,0),ring(h-lip,0),ring(h,lip)] if lip else [ring(-h,0),ring(h,0)]
        self.put(name, study.loft(loops), color, mapping=mapping)

    def write(self, f):
        f.write(pack("<B",len(self.mesh)))
        for name, faces in self.mesh.items():
            rows = np.concatenate(faces)
            rows[:,2] -= .90 if name in WORLD else 0
            rows = rows[:,[1,2,0,4,5,3,6,7]]
            rows[:,[2,5]] *= -1
            rows[:,6:] /= 2048
            rows[:,7] = 1-rows[:,7]
            unique, idx = np.unique(rows.astype("<f4"),axis=0,return_inverse=True)
            f.write(pack("<B",len(name))+name.encode()+pack("<HH",len(unique),len(faces)))
            f.write(unique.tobytes())
            f.write(idx.reshape(-1,3)[:,::-1].astype("<u2").tobytes())


WORLD = {"bow","stern","core","portside","starboard","bridge","clean","vls","jam"}


def hardware(p):
    if p.far:
        return
    for (x,z),name in zip(EYES,("bow","stern")):
        p.plate(name,"pad",(x,0,z-.065),(.218,.196,.066),.031,.009)
        for side in (-1,1):
            p.plate(name,"edge",(x,side*.06,z-.019),(.093,.028,.091),.009,.006)
        p.pin(name,"steel",(x,0,z),.019,.18)
        for side in (-1,1):
            p.pin(name,"bolt",(x,side*.09,z),.026,.012,sides=8)
    x = -2.47
    def bezel(station, w, top, depth):
        z = np.interp(station,[-4.65,-.58],[.9804,1.75])
        return [(station,side*y,z+h) for side in (1,-1) for y,h in
                [(w-.036,top),(w,top-.023),(w+.017,depth)][::side]]
    p.put("bow",study.loft([bezel(x-.142,.178,.078,-.014),bezel(x-.113,.19,.091,-.014),
                            bezel(x+.044,.199,.066,-.014),bezel(x+.36,.174,.008,-.024)]),"paint")
    p.plate("bow","seal",(x-.147,0,1.397),(.019,.273,.069),.005,.003)
    for y,r in ((-.044,.031),(.045,.020)):
        p.pin("bow","brush",(x-.156,y,1.398),r,.006,0,16)
        p.pin("bow","blue",(x-.160,y,1.398),r*.85,.005,0,16)
        p.pin("bow","glass",(x-.163,y,1.398),r*.7,.004,0,16)
        p.pin("bow","shine",(x-.166,y-.004,1.405),.004,.003,0,8)


def strut(i, stage, far):
    size = (1,.81,.63)[stage]
    x, z = study.MASTS[i], study.STOW[i]
    start = z+((.108 if i else .006) if stage<2 else (.078 if i else -.014))
    top = z+.87-stage*.007
    outline = [(-.163,0),(-.151,.036),(-.112,.067),(-.060,.057),(.175,.018),(.204,.009)]
    if far:
        outline = [outline[0],outline[2],outline[-1]]
    def profile(k,h):
        return [(x+dx*k,dy*k,h) for dx,dy in outline+[(dx,-dy) for dx,dy in outline[:0:-1]]]
    shaft = study.loft([profile(size,start),profile(size,top)])
    if stage<2 and not far:
        shaft = shaft.difference(study.loft([profile(size-.11,start-.02),profile(size-.11,top+.02)]))
    return shaft


def foil(i, far):
    x,z = study.MASTS[i],study.STOW[i]-.076
    def chord(y):
        k = 1-.18*abs(y)**2-.29*max(0,(abs(y)-.97)/.06)
        profile = [(-.22,0),(-.21,.021),(-.163,.047),(-.08,.061),(.022,.056),
                   (.143,.024),(.20,.010),(.20,-.008),(.060,-.034),(-.08,-.047),(-.174,-.036),(-.21,-.016)]
        if far:
            profile = profile[::2]
        return [(x+.156*abs(y)+u*k,y,z+h*k) for u,h in profile]
    span = [-1.03,0,1.03] if far else [-1.03,-1.01,-.97,-.81,-.44,-.12,0,.12,.44,.81,.97,1.01,1.03]
    return study.loft([chord(y) for y in span])


def nozzle(far):
    n = 8 if far else 20
    angles = np.arange(n)*np.pi*2/n
    def ring(u,r):
        return [(study.MASTS[1]+u,r*np.cos(a),study.STOW[1]-.076+r*np.sin(a)) for a in angles]
    outer = [(-.39,.087),(-.368,.103),(-.28,.139),(-.19,.155),(-.05,.16),(.19,.154),
             (.34,.133),(.40,.122),(.42,.126),(.46,.126),(.48,.115),(.56,.109),(.60,.109)]
    if far:
        return study.loft([ring(*pt) for pt in outer[::3]])
    shape = study.loft([ring(*pt) for pt in outer])
    inlet = study.loft([ring(-.42,.074),ring(-.39,.074),ring(-.26,.086)])
    outlet = study.loft([ring(.40,.079),ring(.57,.092),ring(.64,.097)])
    return shape.difference([inlet,outlet])


def gear(p):
    for i in range(2):
        x,z = study.MASTS[i],study.STOW[i]
        for j,name in enumerate(("sleeve","slider","post")):
            shaft = strut(i,j,p.far)
            p.put(name+str(i),shaft,["dark","brush","steel"][j], True)
            if not p.far and j<2:
                rim = shaft.copy()
                rim.vertices[:,2] = shaft.bounds[0,2]+(shaft.vertices[:,2]-shaft.bounds[0,2])*.042
                rim.vertices[:,0] = x+(rim.vertices[:,0]-x)*1.025
                rim.vertices[:,1] *= 1.025
                p.put(name+str(i),rim,"boot")
        name = "blade"+str(i)
        p.put(name,foil(i,p.far),"blade",True)
        if not i and not p.far:
            p.plate(name,"pad",(x,0,z-.025),(.32,.114,.056),.049,.016)
    jet = nozzle(p.far)
    p.put("jet",jet,"dark",True)
    if not p.far:
        x,z = study.MASTS[1],study.STOW[1]-.076
        for pos,r,b in [(-.39,.089,.073),(.601,.111,.096)]:
            p.pin("jet","brush",(x+pos,0,z),r,.012,0,20,b)
        p.pin("jet","well",(x+.432,0,z),.080,.008,0,20)
        p.pin("jet","well",(x-.282,0,z),.081,.008,0,20)
        p.pin("jet","steel",(x+.476,0,z),.021,.099,0)


def array_frame(p):
    rings = [np.array([(-z,x,y) for x,y,z in ring]) for ring in study.boat.edge]
    colors = ["seal","paint","paint","paint","paint","dark"]
    loops, finishes = [rings[0]], []
    for i in range(1,len(rings)-1):
        b = rings[i]
        if p.far or i == 1:
            loops.append(b)
            finishes.append(colors[i-1])
            continue
        def inset(a):
            d = a-b
            return b+d*np.minimum(.42,.012/np.linalg.norm(d,axis=1))[:,None]
        start, end = inset(rings[i-1]), inset(rings[i+1])
        for t in (0,.33,.67,1):
            loops.append(start*(1-t)**2+b*(2*t*(1-t))+end*t*t)
            finishes.append(colors[i-1] if t<.5 else colors[i])
    loops.append(rings[-1])
    finishes.append(colors[-1])
    frame = study.loft(loops)
    band = 2*len(rings[0])
    for i,(f,n) in enumerate(zip(frame.faces,frame.face_normals)):
        v = frame.vertices[f]
        if i < band*len(finishes):
            p.swatch("array",finishes[i//band],v,n)
        else:
            u = ((v[:,1]+.445)/.89+(n[2]>0))*.5
            uv = np.column_stack((u,1+(v[:,0]+.26)/1.525))
            p.add("radiator",v,np.tile(n,(3,1)),np.clip(uv,0,1)*2048)


def payload(p):
    def surface(v,n):
        if n[2]>.95:
            return [1320,1856]+(v[:,:2]-[.52,0])*210
    p.plate("clean","paint",(.52,0,1.725),(2.2,1.06,.05),.006,.005,surface)
    tray = study.box(.52,0,1.704,1.746,2.2,1.06)
    if not p.far:
        tray = tray.difference([study.box(x,y,1.69,1.76,.33,.33) for x,y,_ in CELLS])
    p.put("vls",tray,"pad",mapping=surface)
    if not p.far:
        for x,y,_ in CELLS:
            tube = study.box(x,y,.065,1.712,.346,.346).difference(study.box(x,y,.074,1.73,.32,.32))
            p.put("vls",tube,"well")
    p.plate("lid","edge",(0,0,-.012),(.367,.367,.024),.026,.006,
            lambda v,n: [178,1870]+v[:,:2]*755 if n[2]>.98 else None)
    p.plate("jam","well",(.52,0,1.004),(2.2,1.06,.008),.006,0)
    for side in (-1,1):
        p.plate("jam","pad",(.52,side*.522,1.733),(2.20,.016,.034),.002,.002)
    if p.far:
        p.pin("bearing","dark",(0,0,-.36),.268,.50,2,smooth=True)
        p.pin("bearing","brush",(0,0,-.142),.282,.064,2,smooth=True)
    else:
        profile = [(0,-.61),(.268,-.61),(.268,-.195),(.265,-.188),(.253,-.178),
                   (.253,-.174),(.275,-.174),(.282,-.167),(.282,-.117),(.275,-.110),(0,-.110)]
        bearing = tm.creation.revolve(profile,sections=32)
        for f,n in zip(bearing.faces,bearing.face_normals):
            v = bearing.vertices[f]
            p.turned("bearing","brush" if v[:,2].mean()>=-.174 else "dark",v,n,2,(0,0,0))
    for side in (-1,1):
        bracket = study.box(0,side*.192,-.146,.098,.205,.073)
        axle = tm.creation.cylinder(.088,.10,sections=16 if p.far else 32)
        axle.apply_transform(tm.geometry.align_vectors([0,0,1],[0,1,0]))
        axle.apply_translation([0,side*.192,0])
        p.put("bearing",bracket.difference(axle),"pad")
        p.plate("array","edge",(-.151,side*.085,0),(.29,.081,.13),.028,.008)
    p.pin("array","dark",(0,0,0),.085,.54,sides=32,smooth=True)
    if not p.far:
        for side in (-1,1):
            p.pin("array","bolt",(0,side*.272,0),.055,.017,sides=24,smooth=True)
    array_frame(p)


def build(far=False):
    parts = Parts(far)
    hull = shell(parts,far)
    hardware(parts)
    gear(parts)
    payload(parts)
    counts = {name:len(faces) for name,faces in parts.mesh.items()}
    fixed = sum(counts.values())-sum(counts[k] for k in ("vls","lid","clean","jam","bearing","array","radiator"))
    totals = [fixed+counts["clean"],fixed+counts["vls"]+counts["lid"]*8,
              fixed+sum(counts[k] for k in ("jam","bearing","array","radiator"))]
    print("far" if far else "near", totals, hull.extents)
    assert max(totals) < (1500 if far else 9800)
    assert np.allclose(hull.extents[:2],[9.3,2.1],atol=.0005)
    for name,faces in parts.mesh.items():
        rows = np.vstack(faces)
        assert np.isfinite(rows).all(),name
        if name == "radiator":
            assert rows[:,6:].min()>=0 and rows[:,6:].max()<=2048
        else:
            assert rows[:,6:].min()>0 and rows[:,6:].max()<2048,name
    return parts


if __name__ == "__main__":
    from boat_finish import finish

    near, far = build(), build(True)
    with (OUT/"foil.mesh").open("wb") as stream:
        for x,y,z in [HINGE,*CELLS]:
            stream.write(pack("<3f", y,z-.90,-x))
        near.write(stream)
        far.write(stream)
    finish()

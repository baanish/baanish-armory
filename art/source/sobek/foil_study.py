"""Offline shape study. Run with uv run --with trimesh,manifold3d,scipy,numpy art/foil_study.py.

Metres: x aft of midships, y across, z up from the flat bottom.
"""

import numpy as np
import trimesh as tm
from scipy.optimize import root

import boat


DECK = 1.75
BAY = .52
STOW = (.255, .18)
MASTS = (-2.47, 2.68)
LCG = .42
LIFTS = (-3.09, 3.81)


def loft(rings):
    n = len(rings[0])
    faces = []
    for j in range(len(rings)-1):
        for i in range(n):
            a, b = j*n+i, j*n+(i+1)%n
            faces.extend([(a, b, b+n), (b+n, a+n, a)])
    for i in range(1, n-1):
        k = n*(len(rings)-1)
        faces.extend([(0, i+1, i), (k, k+i, k+i+1)])
    mesh = tm.Trimesh(np.vstack(rings), faces)
    if mesh.volume < 0:
        mesh.invert()
    assert mesh.is_volume
    return mesh


def shell():
    def section(x, w, scale):
        half = [(w-.20*scale, .975+.14*scale), (w, .975), (w-.45*scale, .975-.605*scale)]
        return [(x, s*y, z) for s in (1, -1) for y, z in half[::s]]

    blade = loft([section(-4.65, .028, .035), section(-3.08, .78, 1),
                  section(-1.62, 1.05, 1), section(1.8, 1.05, 1),
                  section(3.80, .94, 1), section(4.65, .78, .56)])

    def ridge(stations, base, flare):
        rings = []
        for x, w, z in stations:
            outer = w+flare*abs(z-base)
            rings.append([(x, -w, z), (x, w, z), (x, outer, base), (x, -outer, base)])
        return loft(rings)

    spine = ridge([(-4.62, .023, .982), (BAY-1.10, .54, DECK),
                   (BAY+1.10, .54, DECK), (3.65, .20, 1.11)], .98, .47)
    belly = ridge([(-3.11, .135, .415), (BAY-.90, .44, 0),
                   (BAY+.90, .44, 0), (3.91, .17, .46)], .55, .48)
    return tm.boolean.union([blade, spine, belly])


def box(x, y, low, high, length, width):
    return tm.creation.box([length, width, high-low]).apply_translation([x, y, (low+high)/2])


def shaft(x, size, low, high):
    outline = [(-.17, -.032), (-.11, -.072), (.21, -.019),
               (.21, .019), (-.11, .072), (-.17, .032)]
    return loft([[(x+a*size, b*size, z) for a, b in outline] for z in (low, high)])


def recesses():
    return [shaft(x, 1.10, 0, z+.89) for x, z in zip(MASTS, STOW)] + [
        box(MASTS[1]+.105, 0, 0, STOW[1]+.103, 1.03, .35)]


def existing(name, origin):
    triangles = np.array([f[1:] for f in boat.parts[name]])
    points = triangles.reshape(-1, 3)[:, [2, 0, 1]] * [-1, 1, 1]
    if name == "vls":
        points[:, 2] = np.maximum(points[:, 2]-boat.deck, .065-DECK)
    mesh = tm.Trimesh(points, np.arange(len(points)).reshape(-1, 3))
    return mesh.apply_translation(origin)


def gear(deploy):
    assert 0 <= deploy <= 1
    parts = {}
    for i, (x, z) in enumerate(zip(MASTS, STOW)):
        slide = deploy*(1.414+z)/3
        start = z+(.108 if i else .006)
        for j, (name, size) in enumerate([("sleeve", 1), ("slider", .81)]):
            base = start-(j+1)*slide
            top = z+.87-j*.007-(j+1)*slide
            outer = shaft(x, size, base, top)
            bore = shaft(x, size-.11, base-.01, top+.01)
            parts[f"{name}{i}"] = outer.difference(bore)
        parts[f"post{i}"] = shaft(x, .63, z+(.078 if i else -.014)-3*slide,
                                   z+.856-3*slide)
        foot = (x, 0, z-.076-3*slide)
        parts[f"blade{i}"] = existing("foil", foot)
        if i:
            parts["jet"] = existing("jet", foot)
    return parts


def model(deploy, payload="vls"):
    parts = gear(deploy)
    cuts = recesses()
    if payload == "vls":
        cuts.append(box(BAY, 0, 1.0, DECK+.01, 2.20, 1.06))
        cuts.append(box(BAY, 0, .063, DECK+.01, 1.76, .88))
        parts["vls"] = existing("vls", (BAY, 0, DECK))
        for i, (y, _, z) in enumerate(boat.cells["vls"]):
            parts[f"lid{i}"] = existing("lid", (BAY-z, y, DECK))
    elif payload == "jam":
        cuts.append(box(BAY, 0, DECK-.78, DECK+.01, 2.20, 1.06))
        for name in ("array", "radiator", "bearing"):
            parts[name] = existing(name, (BAY+.77, 0, DECK-.12))
    else:
        assert payload == "clean"
    parts["hull"] = shell().difference(cuts)
    return parts


def balance(deploy, kg=.78):
    import manifold3d as m

    wet = shell().difference(recesses())
    moving = gear(deploy)
    for part in moving.values():
        part.fix_normals()
        assert part.is_volume
    wet = tm.boolean.union([wet, *moving.values()])
    body = m.Manifold(m.Mesh(wet.vertices.astype("f"), wet.faces.astype("uint32")))
    assert body.status() == m.Error.NoError
    target = 7500 / 1025

    def moments(state, heel=0):
        draft, slope = state
        cut = body.trim_by_plane((slope, heel, -1), -draft).to_mesh()
        submerged = tm.Trimesh(cut.vert_properties, cut.tri_verts, process=False)
        x, y, z = submerged.center_mass
        return submerged.volume-target, x-LCG+slope*(z-kg), y+heel*(z-kg)

    def trim(heel):
        sol = root(lambda state: moments(state, heel)[:2], [.79, 0], tol=1e-6, options={"eps": 1e-8})
        assert np.max(np.abs(moments(sol.x, heel)[:2])) < 1e-5
        return sol.x

    state = trim(0)
    heel = np.tan(np.radians(1))
    gm = (moments(state, heel)[2]-moments(state, -heel)[2])/(2*heel)
    arms = []
    for angle in (5, 10, 15):
        heel = np.tan(np.radians(angle))
        arms.append(moments(trim(heel), heel)[2]/np.hypot(1, heel))
    return *state, gm, np.array(arms)


def check_travel():
    hull = shell().difference(recesses())
    keepout = box(BAY, 0, .05, DECK+.01, 2.20, 1.06)
    for deploy in (0, .5, 1):
        moving = gear(deploy)
        for name, part in moving.items():
            part.fix_normals()
            assert part.is_volume
            assert not part.intersection(hull).volume, (name, deploy)
            assert not part.intersection(keepout).volume, (name, deploy)
        for i in (0, 1):
            post = moving[f"post{i}"]
            foot = moving["jet" if i else "blade0"]
            assert post.intersection(foot).volume > 0
            tube = moving[f"sleeve{i}"]
            slider = moving[f"slider{i}"]
            assert tube.bounds[1, 2]-STOW[i] > .25
            for outer, inner in [(tube, slider), (slider, post)]:
                assert not outer.intersection(inner).volume
                assert not outer.intersection(foot).volume
                assert inner.bounds[1, 2]-outer.bounds[0, 2] > .13


if __name__ == "__main__":
    check_travel()
    for payload in ("vls", "jam", "clean"):
        parts = model(0, payload)
        combined = tm.util.concatenate(list(parts.values()))
        print(payload, len(combined.faces), combined.extents)
        assert len(combined.faces) < 1500
        assert np.all(combined.extents < [9.30001, 2.10001, 2.13])
    for deploy in (0, 1):
        print(deploy, "draft, trim, GM, righting arms", balance(deploy))

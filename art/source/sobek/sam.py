"""Build the sloped Sobek magazine with the same dependencies as hydrofoil.py."""

from struct import pack

import numpy as np

import hydrofoil as h
from boat_finish import finish


def magazine(parts):
    cells, holes, ends = [], [], []
    for bank, (x, pitch, slope, setback) in enumerate([
        (-1.354, 34.4, .7696/4.07, .029),
        (2.049, 5.4, .635/2.02, .076),
    ]):
        sign = np.sign(x)
        angle = np.radians(pitch)
        axis = np.array([sign*np.cos(angle), 0, np.sin(angle)])
        up = np.array([-sign*np.sin(angle), 0, np.cos(angle)])
        face = up - axis/np.tan(angle+np.arctan(slope))
        depth = 2.555 + setback + .019
        centre = np.array([x, 0, h.section(x)[0,1]])
        ends.append(centre - (depth+.004)*axis - .122*up)
        if bank == 0:
            front, normal = centre, up

        def ring(edge, r):
            return np.array([a*r*edge + [0,b*r,0] for a,b in ((-1,-1),(-1,1),(1,1),(1,-1))])

        for y in (-.24, 0, .24):
            mouth = centre + [0,y,0]
            start = mouth - (1.36+setback)*axis
            cells.append((mouth,start))
            holes.append(h.study.loft([mouth+ring(face,.118)+.03*axis,
                                       mouth+ring(up,.118)-depth*axis]))

        lid = h.study.loft([ring(face,.118)-.009*axis, ring(face,.118)])
        def cover(v,n):
            if n[2] > .9:
                return [178,1870]+np.column_stack([v[:,0]/abs(face[0]),v[:,1]])*1170
        parts.put("lid"+str(bank),lid,"seal",mapping=cover)

    assert ends[0][2] > .03
    assert (ends[1]-front)@normal-.122 > .015
    return cells, holes


def build(far):
    parts = h.Parts(far)
    cells, holes = magazine(parts)
    hull = h.shell(parts,far,holes)
    h.hardware(parts)
    h.gear(parts)
    assert np.allclose(hull.extents[:2],[9.3,2.1],atol=.0005)
    count = sum(len(v)*(3 if k.startswith("lid") else 1) for k,v in parts.mesh.items())
    print("far" if far else "near",count)
    assert count < (1500 if far else 9800)
    return parts, cells


if __name__ == "__main__":
    near, cells = build(False)
    far, _ = build(True)
    with (h.OUT/"sam.mesh").open("wb") as stream:
        for pair in cells:
            for x,y,z in pair:
                stream.write(pack("<3f",y,z-.90,-x))
        near.write(stream)
        far.write(stream)
    finish(sam=True)

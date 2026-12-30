from collections import defaultdict
from pathlib import Path
from struct import pack


parts = defaultdict(list)
cells = {}
deck = 0.98
hinge = (0, 0.86, -0.77)
shorten = 9.3 / 11.2


def face(part, color, *points):
    for i in range(1, len(points) - 1):
        parts[part].append((color, points[0], points[i], points[i + 1]))


def plate(part, color, x, y, z, width, length):
    a, b = width / 2, length / 2
    face(part, color, (x-a, y, z-b), (x-a, y, z+b), (x+a, y, z+b), (x+a, y, z-b))


def section(z, beam, crown, shoulder, chine, bottom, flat):
    side = [(0, crown), (flat, crown), (beam*.81, shoulder), (beam, chine),
            (beam*.91, max(chine-.12, bottom+(chine-bottom)*.68)), (beam*.65, bottom+(chine-bottom)*.32),
            (beam*.42, bottom), (0, bottom)]
    return [(x, y, z if abs(z) == 1.1 else z*shorten) for x, y in side]


stations = [
    (-5.60, .38, .36, .29, .17, -.19, .15),
    (-5.08, .59, .49, .38, .21, -.38, .27),
    (-3.55, .94, .79, .55, .30, -.74, .45),
    (-2.40, 1.03, .92, .63, .34, -.87, .51),
    (-1.10, 1.05, deck, .66, .35, -.90, .53),
    ( 1.10, 1.05, deck, .66, .35, -.90, .53),
    ( 2.26, .99, .93, .64, .35, -.79, .49),
    ( 2.95, .90, .85, .60, .35, -.64, .44),
    ( 3.82, .73, .72, .53, .34, -.36, .35),
    ( 4.53, .51, .58, .46, .33, -.08, .25),
    ( 5.30, .20, .39, .35, .31, .16, .09),
    ( 5.60, .05, .31, .30, .28, .24, .02),
]
for sign, side in [(-1, "portside"), (1, "starboard")]:
    rings = [[(sign*x, y, z) for x, y, z in section(*s)] for s in stations]
    for i, (a, b) in enumerate(zip(rings, rings[1:])):
        for j in range(7):
            if i == 4 and j == 0:
                continue
            part = "stern" if i < 3 else "bow" if i >= 6 else (
                "bridge" if j <= 1 else side if j <= 4 else "core")
            color = [8, 8, 9, 1, 0, 1, 0][j]
            face(part, color, *[a[j], b[j], b[j+1], a[j+1]][::sign])
    face("stern", 1, *rings[0][::sign])
    face("bow", 1, *rings[-1][::-sign])

    def cheek(x, y, z):
        return (sign*x, y, z)

    for scale, color in [(1, 1), (.81, 5), (.58, 6)]:
        points = []
        for u, v in [(-.19, 0), (-.10, .092), (.10, .092), (.19, 0), (.10, -.092), (-.10, -.092)]:
            z = 3.28*shorten + u*scale
            y = .46 + v*scale
            x = .767 - .21*(z/shorten-3.28) - .71*(y-.46) + .014*(1-scale)
            points.append(cheek(x, y, z))
        face("bow", color, *points[::sign])

plate("clean", 8, 0, deck, 0, 1.06, 2.20)
plate("lid", 10, 0, -.008, 0, .344, .344)


def launcher(part, rows, pitch, bore):
    assert bore > .222
    assert deck - (-.90) > 1.62 + .14
    assert pitch / 2 + bore / 2 < 1.05 * .42
    cells[part] = []
    for end in (-1, 1):
        plate(part, 3, 0, deck, end*(1.10+rows*pitch/2)/2, 1.06, 1.10-rows*pitch/2)
        plate(part, 3, end*(.53+pitch)/2, deck, 0, .53-pitch, rows*pitch)
    for row in range(rows):
        for s in (-1, 1):
            x, z = s*pitch/2, (row-(rows-1)/2)*pitch
            cells[part].append((x, deck, z))
            for width, inside, color, y, low in [(pitch, bore+.05, 2, deck, deck),
                                                  (bore+.05, bore, 4, deck, deck-.024),
                                                  (bore, bore, 5, deck-.024, -.83)]:
                def ring(size, level):
                    return [(x+i*size/2, level, z+j*size/2) for i, j in [(-1,-1),(-1,1),(1,1),(1,-1)]]
                a, b = ring(width, y), ring(inside, low)
                for j in range(4):
                    face(part, color, a[j-1], a[j], b[j], b[j-1])
            plate(part, 5, x, -.83, z, bore, bore)

launcher("vls", 4, .44, .32)
plate("jam", 1, 0, .48, 0, 1.06, 2.2)
for side in (-1, 1):
    plate("jam", 2, side*.5225, deck, 0, .015, 2.20)
    x, z = side*.515, side*1.10
    face("jam", 0, *[(x,.48,-1.1), (x,.48,1.1), (x,deck,1.1), (x,deck,-1.1)][::side])
    face("jam", 0, *[(.515,.48,z), (-.515,.48,z), (-.515,deck,z), (.515,deck,z)][::side])


def bezel(width, y, cut):
    x, a, b = width/2, .205+(.5-width/2), 1.84-(.5-width/2)
    return [(u, y, v) for u, v in [(-x,a+cut), (-x,b-cut), (-x+cut,b), (x-cut,b),
                                   (x,b-cut), (x,a+cut), (x-cut,a), (-x+cut,a)]]


edge = [bezel(.89, -.086, .033), bezel(.91, -.11, .04), bezel(.97, -.11, .06),
        bezel(1, -.094, .07), bezel(1, .07, .07), bezel(.94, .108, .05), bezel(.89, .085, .033)]
for a, b, color in zip(edge, edge[1:], (0, 4, 3, 2, 3, 1)):
    for j in range(8):
        face("array", color, a[j-1], a[j], b[j], b[j-1])
face("radiator", 0, *edge[0][::-1])
face("radiator", 1, *edge[-1])


def loft(name, rings, color):
    face(name, 1, *rings[0][::-1])
    face(name, 1, *rings[-1])
    for a, b in zip(rings, rings[1:]):
        for i in range(len(a)):
            face(name, color, a[i-1], a[i], b[i], b[i-1])


octagon = [(1,0), (.707,.707), (0,1), (-.707,.707), (-1,0), (-.707,-.707), (0,-1), (.707,-.707)]
loft("bearing", [[(x*r, y, -z*r) for x, z in octagon]
                 for y, r in [(-.64,.30), (-.27,.30), (-.23,.27), (-.18,.27), (-.145,.31), (-.10,.31)]], 2)
for side in (-1, 1):
    loft("bearing", [[(x*side,y,z*side) for y,z in [(-.14,-.16), (.055,-.075), (.055,.075), (-.14,.16)]]
                     for x in [.16,.285]], 3)
    loft("array", [[(x*side,y,z) for y,z in [(-.065,.02), (.065,.02), (.08,.24), (-.08,.24)][::side]]
                   for x in [.04,.15]], 2)
loft("array", [[(x,y*r,z*r) for y,z in octagon]
               for x,r in [(-.34,.074),(-.30,.11),(.30,.11),(.34,.074)]], 1)


for sign in (-1, 1):
    loft("core", [[(x, y, z+2.35*shorten*sign) for x, y in [(-.14,-.98), (-.09,-1.07), (.09,-1.07),
                                                    (.14,-.98), (.14,-.46), (-.14,-.46)]]
                  for z in [-.22, .22]], 1)
loft("strut", [[(x, y*scale, z) for x, y in [(-.08,-.07), (.08,-.07), (.10,0),
                                              (.04,.18), (-.04,.18), (-.10,0)]]
               for z, scale in [(0, 1.5), (1.40, 1)]], 2)
loft("foil", [[(x, y, z - .16*abs(x)) for y, z in [(0,.22), (-.05,.08), (-.018,-.20),
                                                     (.02,-.20), (.067,.08)]]
              for x in [-1.03, 0, 1.03]], 3)
loft("jet", [[(x*r, y*r, z) for x, y in [(1,0), (.7,.7), (0,1), (-.7,.7),
                                           (-1,0), (-.7,-.7), (0,-1), (.7,-.7)]]
             for z, r in [(-.60,.12), (-.27,.16), (.19,.16), (.39,.09)]], 1)

if __name__ == "__main__":
    with Path(__file__).with_suffix(".mesh").open("wb") as out:
        out.write(pack("<3fB", *hinge, len(parts)))
        for name, triangles in parts.items():
            print(name, len(triangles))
            out.write(pack("<B", len(name)) + name.encode() + pack("<H", len(triangles)))
            for color, a, b, c in triangles:
                out.write(pack("<B9f", color, *a, *b, *c))
            out.write(pack("<B", len(cells.get(name, []))))
            for p in cells.get(name, []):
                out.write(pack("<3f", *p))

from math import cos, pi, sin, tau
from pathlib import Path
from struct import pack

import numpy as np
from PIL import Image, ImageDraw, ImageFilter


folder = Path(__file__).parent
gores = 24
radius = 3.62
paint = Image.new("RGB", (512, 1024), "#acb0ad")
height = Image.new("L", paint.size, 128)
cloth = ImageDraw.Draw(paint)
relief = ImageDraw.Draw(height)


def tape(box, shade, depth):
    cloth.rectangle(box, shade)
    relief.rectangle(box, depth)


for left, base in [(0, 0), (256, 7)]:
    for x in range(256):
        luma = int(68 + base + 16 * sin(pi*x/255)**.45)
        cloth.line((left+x, 0, left+x, 959), (luma-6, luma, luma+6))
    for y in (212, 465, 717):
        tape((left, y, left+255, y+4), "#384049", 101)
        tape((left, y+5, left+255, y+6), "#666e72", 155)
    for x in (left, left+255):
        tape((x-6, 0, x+6, 959), "#262d35", 162)
        for y in range(5, 959, 6):
            for dx in (-4, 4):
                cloth.line((x+dx, y, x+dx, y+2), "#969b9a")
        cloth.polygon([(x-34, 945), (x, 841), (x+34, 945)], "#303842")
        tape((x-7, 866, x+7, 959), "#74797a", 174)
for y in (0, 938):
    tape((0, y, 511, y+21), "#242a32", 171)
    for offset in (3, 17):
        tape((0, y+offset, 511, y+offset+1), "#828688", 149)
for x in (0, 256, 511):
    tape((x-7, 0, x+7, 22), "#767d82", 184)

rng = np.random.default_rng(701)
y, x = np.mgrid[:1024, :512]
folds = np.sin(x*.21 + np.sin(y*.028)*2 + y*.03) * np.sin(y*.015)
grain = rng.normal(0, 1.6, y.shape) + (x%9 == 0) + (y%9 == 0)
dy, dx = np.gradient(np.asarray(height.filter(ImageFilter.GaussianBlur(1))) + folds*5 + grain*.6)
normal = np.dstack((-dx, dy, np.full_like(dx, 31)))
normal /= np.linalg.norm(normal, axis=2, keepdims=True)
Image.fromarray(np.clip(np.asarray(paint) + (folds*4+grain)[:,:,None], 0, 255).astype("uint8")).save(folder/"chute.png")
Image.fromarray(np.rint(127.5*(normal+1)).astype("uint8")).save(folder/"chute-normal.png")


def mesh(file, vertices, indices):
    file.write(pack("<HH", len(vertices), len(indices)))
    for vertex in vertices:
        file.write(pack("<5f", *vertex))
    file.write(pack(f"<{len(indices)}H", *indices))


with (folder/"chute.mesh").open("wb") as file:
    cloth, lines, shell, cords = [], [], [], []
    ring = gores*6
    for row in range(13):
        t = row/12
        slope = .105 + 1.54*t
        for column in range(ring):
            a = tau*column/ring
            billow = sin(pi*(column%6)/6)**.65
            r = radius*sin(slope)/sin(1.645) + .19*billow*sin(pi*t*.85)
            z = -3.12*(cos(slope)-cos(1.645)) - .23*billow*sin(pi*t*.8)
            u = 1-abs(column%24-12)/12
            i = len(cloth)
            j = row*ring+(column+1)%ring
            cloth.append((r*cos(a), r*sin(a), z, u, 1-(1+t*958)/1024))
            if row:
                shell.extend((i-ring, j, i, j, i-ring, j-ring))
    for gore in range(gores):
        a = tau*gore/gores
        for angle in (a, a+pi/2):
            i = len(lines)
            for z in (0, 1):
                for w in (-.011, .011):
                    lines.append((radius*z*cos(a)+w*cos(angle), radius*z*sin(a)+w*sin(angle), z,
                                  .5+w, .018+z*.014))
            cords.extend((i, i+1, i+2, i+2, i+1, i+3))
    mesh(file, cloth, shell)
    mesh(file, lines, cords)

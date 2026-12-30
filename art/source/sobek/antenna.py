from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw, ImageFilter


out = Path(__file__).parent
paint = Image.new("RGB", (1024, 896), "#19222f")
relief = Image.new("L", paint.size, 30)
rgb = ImageDraw.Draw(paint)
height = ImageDraw.Draw(relief)


def rect(box, color, level, radius=0):
    rgb.rounded_rectangle(box, radius, color)
    height.rounded_rectangle(box, radius, level)


def bolt(x, y):
    rect((x-5, y-5, x+5, y+5), "#121c23", 35, 5)
    rect((x-3, y-3, x+3, y+3), "#8997a4", 90, 3)


for x in [0, 512]:
    rect((x+3, 4, x+508, 891), "#52616c", 90, 19)
    rect((x+23, 23, x+488, 872), "#101d27", 40, 8)
    for y in range(40, 868, 116):
        for u in [12, 499]:
            bolt(x+u, y)

for row in range(6):
    for col in range(4):
        x, y = 29+col*114, 32+row*139
        rect((x, y, x+111, y+135), "#374650", 65, 4)
        rect((x+3, y+3, x+108, y+132), "#25333a", 60, 3)
        for j in range(6):
            for i in range(5):
                u, v = x+6+i*21, y+6+j*21
                rect((u, v, u+16, v+16), "#111b23", 20, 3)
                rect((u+2, v+2, u+14, v+14), "#c6a168", 118, 2)
                rect((u+4, v+4, u+12, v+12), "#a98352", 111)
                rect((u+7, v+7, u+9, v+9), "#413726", 75)

for x in (547, 793):
    for y in (36, 289, 542):
        rect((x, y, x+195, y+238), "#465664", 95, 5)
        rect((x+11, y+12, x+184, y+226), "#15202a", 65)
        for u in range(x+14, x+182, 10):
            rect((u, y+15, u+4, y+223), "#748494", 165, 2)
        for v in (y+7, y+231):
            for u in (x+7, x+188):
                bolt(u, v)
    rect((x, 795, x+195, 858), "#394956", 103, 10)
    rect((x+25, 814, x+121, 835), "#1d2a37", 90, 3)
    for i in range(5):
        rect((x+33+i*17, 818, x+42+i*17, 831), "#8c9ca5", 125)

for sign in (-1, 1):
    for j in range(3):
        x = 768 + sign*(5+6*j)
        v = 145+j*253
        path = [(x, 860), (x, v+22), (x+sign*5, v+8), (x+sign*15, v), (x+sign*25, v)]
        rgb.line(path, ("#1c2e36", "#c67c3e", "#9dabb0")[j], 5, joint="curve")
        height.line(path, 122, 5, joint="curve")
for y in range(80, 851, 93):
    rect((747, y, 789, y+9), "#697886", 140, 2)

dy, dx = np.gradient(np.asarray(relief.filter(ImageFilter.GaussianBlur(1)), dtype=float))
normals = np.dstack((-dx, dy, np.full_like(dx, 43)))
normals /= np.linalg.norm(normals, axis=2, keepdims=True)
paint.save(out / "array.png")
Image.fromarray(np.rint(127.5 * (normals + 1)).astype("uint8")).save(out / "array-normal.png")

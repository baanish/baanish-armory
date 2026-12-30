"""Bake three Sobek paint patches: uv run --with numpy,pillow python art/trefoil.py"""

from pathlib import Path

import numpy as np
from PIL import Image


def trefoil(diameter, seed):
    rng = np.random.default_rng(seed)
    n = diameter * 4
    y, x = (np.indices((n, n), dtype="f") + .5) * (2 / n) - 1
    radius = np.hypot(x, y)
    angle = np.degrees(np.arctan2(-y, x))
    blades = (angle % 120 < 60) & (radius > .196) & (radius < .79)
    black = blades | (radius < .132) | (radius > .94)
    paint = np.where(black[:,:,None], [29,30,28], [190,150,64])

    def noise(w, h):
        field = Image.fromarray(rng.standard_normal((h,w), dtype="f"))
        return np.asarray(field.resize((n,n), Image.Resampling.BICUBIC))

    salt = noise(diameter//3, diameter//3)
    grain = noise(diameter, diameter)
    wash = noise(7, 6)
    scuffs = noise(diameter//9, diameter)
    relief = 3.4*wash + 2.8*salt + 1.6*grain + 1.8*scuffs
    rgb = paint + relief[:,:,None]
    wear = .38*grain + .74*salt + .38*scuffs + .22*wash
    chips = np.clip((wear - 1.88 + .84*(radius > .88))*2.4, 0, 1)
    scratches = np.clip((scuffs + .25*grain - 1.55)*.5, 0, .62)
    opacity = (radius < 1) * (1 - chips) * (.83 - .034*wash - scratches)
    rgba = np.dstack((rgb, opacity*255))
    return Image.fromarray(np.clip(rgba+.5,0,255).astype("uint8")).resize(
        (diameter, diameter), Image.Resampling.LANCZOS)


if __name__ == "__main__":
    out = Path(__file__).parent
    hull = Image.open(out/"foil.png")
    tile = Image.new("RGB", (232,304))
    for x,y,size,corner,orientation in [
        (1282,639,116,(0,0),Image.Transpose.FLIP_TOP_BOTTOM),
        (1282,1001,116,(116,0),Image.Transpose.FLIP_LEFT_RIGHT),
        (1320,1856,188,(0,116),Image.Transpose.TRANSPOSE),
    ]:
        r = size//2
        patch = hull.crop((x-r,y-r,x+r,y+r))
        ink = trefoil(size,y).transpose(orientation)
        patch.paste(ink, mask=ink)
        tile.paste(patch,corner)
    tile.save(out/"foil-trefoil.png")

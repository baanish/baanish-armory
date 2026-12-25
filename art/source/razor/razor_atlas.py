"""Where each part of the Razor airframe sits in its 4096 px atlas, shared by paint_razor.py and export_razor.py.

paint_razor.py draws each region on its own sheet at SHEET px per metre; the atlas holds the used part of the sheet at
0.8 of that. Plain parts take a flat swatch.
"""

SIZE = 4096
SHEET = 1024
SCALE = 0.8

# Region: the crop of its sheet (left, top, right, bottom) in sheet px, and its top left corner in the atlas.
REGIONS = {
    'sideR': ((0, 142, 5120, 862), (0, 0)),
    'sideL': ((0, 142, 5120, 862), (0, 576)),
    'top': ((0, 32, 5120, 992), (0, 1152)),
    'bottom': ((0, 32, 5120, 992), (0, 1920)),
    'Cover': ((600, 202, 2380, 822), (0, 2688)),
    'Wing': ((25, 226, 1995, 806), (1432, 2688)),
    'Fin': ((0, 0, 360, 450), (3016, 2688)),
}

# Swatch: colour and roughness. Neutral swatches lose their tint with the coating.
SWATCHES = {
    'grey': ('414951', 0.85),
    'edge': ('2d353c', 0.80),
    'lining': ('2b3237', 0.85),
    'metal': ('393f45', 0.68),
    'intake': ('313a41', 0.80),
    'seal': ('1b2126', 0.85),
    'glass': ('08202f', 0.15),
    'bezel': ('14191c', 0.53),
    'shadow': ('303338', 0.73),
    'hot': ('625f5d', 0.48),
    'aft': ('49494b', 0.55),
    'rod': ('a4a9ad', 0.45),
    'rib': ('929da3', 0.67),
    'tank': ('9a9b7e', 0.64),
    'tube': ('b7bec1', 0.46),
    'band': ('ba965e', 0.55),
}
NEUTRAL = ('grey', 'edge', 'lining', 'metal', 'intake', 'seal')
SWATCH_TOP, SWATCH_STEP, SWATCH_SIZE = 3216, 128, 112

BAY_TILES = {
    'wall': (16, 3352, 3160, 448),
    'door': (16, 3824, 3160, 248),
    'deck': (3200, 3352, 420, 400),
    'end': (3648, 3352, 424, 480),
    'lid': (3200, 3792, 384, 216),
    'shoe': (3648, 3864, 224, 160),
    'flange': (3896, 3864, 176, 176),
}


def swatch_corner(name):
    return list(SWATCHES).index(name) * SWATCH_STEP, SWATCH_TOP


def region_point(name, x, y, z, side):
    """Atlas px for a point of the folded airframe. Both wings and both fins share one sheet; side is 1 on the right."""
    column, row = {
        'sideR': (y, 0.55 - z),
        'sideL': (5 - y, 0.55 - z),
        'top': (y, 0.5 - x),
        'bottom': (y, 0.5 - x),
        'Cover': (y, 0.5 - x),
        'Wing': (2.6 - y, 0.5 - side * x),
        'Fin': (0.348 - side * x, 0.5 - y),
    }[name]
    (left, top, right, bottom), (u, v) = REGIONS[name]
    # The hinge edge of a fin and its bearings reach 5 mm past the sheet and take its edge.
    column, row = min(max(column * SHEET, left), right), min(max(row * SHEET, top), bottom)
    return u + (column - left) * SCALE, v + (row - top) * SCALE


def swatch_point(name, a, b):
    """Atlas px inside a swatch. Two of the point's coordinates spread it out, so the triangle keeps a tangent."""
    u, v = swatch_corner(name)
    return u + SWATCH_SIZE / 2 + a * 8, v + SWATCH_SIZE / 2 + b * 8

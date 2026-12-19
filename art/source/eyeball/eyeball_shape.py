"""The Eyeball-XL's shape, shared by the Blender model and the loadout icon.

Pure Python so scripts outside Blender can use it. Unity axes: Z runs tail to nose, distances and radii in metres.
"""
TAIL, NOSE, TIP = -2.205, 1.40, 2.12
R = 0.13
JOINTS = (-1.70, -0.10, 0.95)
WARHEAD_BAND = 1.28


def nose_radius(z):
    """The nose curve: tangent to the body at NOSE, closing to a point on the axis at TIP."""
    t = min(max((z - NOSE) / (TIP - NOSE), 0.0), 1.0)
    return R * max(1 - t ** 2.4, 0.0)


# The body's (z, radius) profile from the open tail to the sensor tip.
OUTLINE = ([(TAIL, 0.109), (TAIL, 0.112), (TAIL + 0.012, 0.12), (TAIL + 0.03, 0.127), (TAIL + 0.05, R)] +
           [(NOSE + (TIP - NOSE) * t, nose_radius(NOSE + (TIP - NOSE) * t)) for t in [1 - (1 - i / 20) ** 1.5 for i in range(20)]] +
           [(TIP, 0.0)])
# (z, height) outlines of the four strakes and four tail fins, each standing out from FIN_ROOT at 45 degrees.
STRAKE = [(0.62, 0.0), (0.50, 0.078), (-0.64, 0.078), (-0.80, 0.216), (-1.56, 0.216), (-1.66, 0.0)]
TAIL_FIN = [(TAIL + 0.03, 0.0), (TAIL + 0.50, 0.0), (TAIL + 0.205, 0.235), (TAIL + 0.04, 0.235)]
FIN_ROOT = R - 0.003

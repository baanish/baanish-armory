"""Draw the stencil images the Blender models project onto their flanks (bake.Decal).

Run: python art/source/stencils.py <output_dir>
Each image is the text alone on a transparent ground, tightly cropped, so a decal's width and height in metres set
its size on the model.
"""
import os
import sys

from PIL import Image, ImageDraw, ImageFont

STENCILS = {
    "pod_main": ("AGK-4 x4", (24, 24, 26), 160),
    "pod_data": ("ROCKET POD 4 TUBE  LOT 07", (30, 30, 32), 90),
    "eyeball_main": ("EYEBALL-XL", (205, 207, 204), 160),
    "karambit_main": ("SAAM-18", (24, 24, 26), 160),
    "rail_data": ("LAU-K2 LAUNCHER  LOT 03", (40, 42, 44), 90),
    "eyeball_data": ("OPTICAL RECONNAISSANCE ROUND", (190, 192, 190), 90),
}


def draw(text, colour, px):
    font = ImageFont.load_default(px)
    bounds = ImageDraw.Draw(Image.new("L", (1, 1))).textbbox((0, 0), text, font=font)
    image = Image.new("RGBA", (bounds[2] - bounds[0] + 8, bounds[3] - bounds[1] + 8), colour + (0,))
    ImageDraw.Draw(image).text((4 - bounds[0], 4 - bounds[1]), text, font=font, fill=colour + (255,))
    return image


def main(out):
    os.makedirs(out, exist_ok=True)
    for name, (text, colour, px) in STENCILS.items():
        draw(text, colour, px).save(os.path.join(out, name + ".png"))


if __name__ == "__main__":
    main(sys.argv[1])

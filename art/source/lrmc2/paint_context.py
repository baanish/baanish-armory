"""Prepare the two ordered paint guides from interloper.json. Run shell first, then foils."""
import argparse
import json
from pathlib import Path

from PIL import Image, ImageDraw


SIZE = 1254
BOUNDS = {"shell": (.02, .51, .98, .98), "foils": (.01, .21, .75, .42)}


def context(folder, name):
    source = json.loads((folder / "interloper.json").read_text())
    left, bottom, right, top = BOUNDS[name]
    guide = Image.new("RGB", (SIZE, SIZE), "#282b30")
    draw = ImageDraw.Draw(guide)
    parts = []
    for node in source["nodes"]:
        part = node["name"]
        if node["lod"] != 0 or part.endswith("L"):
            continue
        if name == "shell":
            if part != "Body" and not part.startswith("BayDoor"):
                continue
        elif part not in ("WingR", "FinR"):
            continue
        parts.append(part)
        uv = list(zip(node["uv"][::2], node["uv"][1::2]))
        indices = node["indices"]
        for i in range(0, len(indices), 3):
            triangle = [uv[j] for j in indices[i:i + 3]]
            if all(abs(v - .45) < .019 for u, v in triangle):
                continue
            pixels = [((u-left)/(right-left), (top-v)/(top-bottom)) for u, v in triangle]
            assert all(-1e-6 <= x <= 1.000001 and -1e-6 <= y <= 1.000001 for x, y in pixels), part
            color = "#b5bab8" if part.endswith("Lower") else "#c5cac7"
            draw.polygon([(round(x*(SIZE-1)), round(y*(SIZE-1))) for x, y in pixels], fill=color)
    assert len(parts) == (5 if name == "shell" else 2)
    prompt = (
        "Create a 1254x1254 flat base color texture for a fictional game vehicle. "
        "Use no perspective, lighting, shadows or borders. Paint cool light grey "
        "matte ceramic enamel, very subtle broad cloudy spray variation, fine grain and sparse wear. "
        "No lettering, symbols, seams, scratches, fasteners, hardware or decals. "
    )
    if name == "shell":
        prompt += (
            "Fill EVERY pixel of the square with the same light enamel, including all corners and the center. "
            "The entire square is one continuous sheet. No charcoal, no background, no rectangles, no cutouts. "
            "Ignore the guide's faint rectangular variations. Target RGB (176,185,186) throughout. "
            "Match the top and bottom edges seamlessly."
        )
    else:
        with Image.open(folder / "shell.png") as shell:
            assert shell.size == (SIZE, SIZE)
            shell.crop((500, 565, 754, 689)).save(folder / "shell-edge.png")
        prompt += ("Keep the charcoal background outside the four pale islands in the UV guide. "
                   "Match the separate shell-edge reference for tone and grain on all four islands.")
    guide.save(folder / f"{name}-guide.png")
    (folder / f"{name}-prompt.txt").write_text(prompt + "\n", encoding="utf8")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("folder", type=Path)
    parser.add_argument("--name", required=True, choices=BOUNDS)
    args = parser.parse_args()
    context(args.folder, args.name)

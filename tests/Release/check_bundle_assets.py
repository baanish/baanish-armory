"""Fail if a built Armory bundle ships game art or paints its weapons with it.

Run: python -I tests/Release/check_bundle_assets.py <bundle.nobp> <Nuclear Option folder>
Needs UnityPy 1.25 (python -m pip install UnityPy==1.25.4).

NOMNOM's policy 3.2 bars assets ripped from the game, reshaped or not. The bundle is compared with the
installed game's own meshes and textures, so nothing from the game is needed in this repository.

A shipped mesh fails when it matches a game mesh by name, by its vertex positions (a copy), by its triangle
list (a reshaped copy keeps its topology), or by sharing at least 5% of its distinct vertex positions or of
its UV triangles with one game mesh (a copy edited in part). Box-sized meshes are too simple to compare by
topology. A shipped texture fails when it matches a game
texture by name or by its decoded pixels. Our own materials may not sample game textures, a renderer
drawing our own mesh may not use a game material, and the only game meshes a renderer may draw are the
game's single rail and twin adapter (STOCK_MOUNTS), referenced unmodified as the game's own racks carry
weapons. Particle effects, audio and HUD sprites stay runtime references to the installed game, like
every Blueprinter weapon's.
"""
import collections
import hashlib
import json
import os
import sys
import warnings

import UnityPy
from UnityPy.helpers.MeshHelper import MeshHandler

SHARED_SHARE = 0.05
SHARED_MINIMUM = 32
TOPOLOGY_MINIMUM = 48
POSITION_GRID = 1e-4
UV_GRID = 1 / 1024
STOCK_MOUNTS = {"launchpylon1", "pylon_double1"}


def load_meshes(env):
    for obj in env.objects:
        if obj.type.name != "Mesh":
            continue
        mesh = obj.read()
        handler = MeshHandler(mesh)
        handler.process()
        positions = handler.m_Vertices or []
        uvs = [tuple(round(c / UV_GRID) for c in p) for p in handler.m_UV0 or []]
        triangles = [t for submesh in handler.get_triangles() for t in submesh]
        yield {
            "name": mesh.m_Name,
            "positions": hashlib.sha256(repr([tuple(round(c, 5) for c in p) for p in positions]).encode()).hexdigest(),
            "topology": hashlib.sha256(repr((len(positions), triangles)).encode()).hexdigest()
            if len(triangles) >= TOPOLOGY_MINIMUM else None,
            "grid": {tuple(round(c / POSITION_GRID) for c in p) for p in positions},
            "uv": {tuple(sorted(uvs[i] for i in t)) for t in triangles} if uvs else set(),
        }


def pixels(texture):
    image = texture.image
    return hashlib.sha256(image.size.__repr__().encode() + image.convert("RGBA").tobytes()).hexdigest()


def game_mesh_owners(bundle):
    """Game meshes the bundle draws, by the GameObject that draws them.

    A bundle refers to game assets through Blueprinter's placeholders, which Blueprinter swaps for the game's
    own assets by name at load. Its embedded patch_manifest names each swap and where it lands.
    """
    script = next(obj.read().m_Script for obj in bundle.objects
                  if obj.type.name == "TextAsset" and obj.read().m_Name == "patch_manifest")
    text = script.decode("utf-8") if isinstance(script, bytes) else script
    manifest = json.loads(text.lstrip("\ufeff"))
    owners = {}
    for patch in manifest["Patches"]:
        asset = patch["GameAsset"]["asset"]
        if asset["type"].startswith("UnityEngine.Mesh,"):
            for location in patch["PatchLocations"]:
                owners[location["hierarchyPath"].split("/")[-1]] = asset["name"]
    return owners


def shared(cells, index, minimum):
    counts = collections.Counter()
    for cell in cells:
        counts.update(index.get(cell, ()))
    if not counts:
        return None
    name, count = counts.most_common(1)[0]
    if count >= minimum and count >= SHARED_SHARE * len(cells):
        return f"{name} ({count} of {len(cells)})"
    return None


def main(bundle_path, game_dir):
    warnings.filterwarnings("ignore")
    UnityPy.config.FALLBACK_UNITY_VERSION = "2022.3.62f1"
    data = os.path.join(game_dir, "NuclearOption_Data")
    if not os.path.isdir(data):
        raise SystemExit(f"Not a Nuclear Option folder: {game_dir}")
    game = UnityPy.load(data)
    bundle = UnityPy.load(open(bundle_path, "rb").read())

    game_meshes = list(load_meshes(game))
    if len(game_meshes) < 1000:
        raise SystemExit(f"Read only {len(game_meshes)} game meshes from {data}; the game files did not load.")
    mesh_names = {m["name"].lower() for m in game_meshes}
    positions = {m["positions"]: m["name"] for m in game_meshes}
    topologies = {m["topology"]: m["name"] for m in game_meshes if m["topology"]}
    grid_index, uv_index = collections.defaultdict(set), collections.defaultdict(set)
    for mesh in game_meshes:
        for cell in mesh["grid"]:
            grid_index[cell].add(mesh["name"])
        for cell in mesh["uv"]:
            uv_index[cell].add(mesh["name"])

    failures = []
    shipped = list(load_meshes(bundle))
    for mesh in shipped:
        name = mesh["name"]
        if name.lower() in mesh_names:
            failures.append(f"mesh {name}: named like a game mesh")
        if mesh["positions"] in positions:
            failures.append(f"mesh {name}: same vertex positions as {positions[mesh['positions']]}")
        if mesh["topology"] in topologies:
            failures.append(f"mesh {name}: same triangle list as {topologies[mesh['topology']]}")
        hit = shared(mesh["grid"], grid_index, SHARED_MINIMUM)
        if hit:
            failures.append(f"mesh {name}: shares vertex positions with {hit}")
        hit = shared(mesh["uv"], uv_index, SHARED_MINIMUM)
        if hit:
            failures.append(f"mesh {name}: shares UV triangles with {hit}")

    textures = [obj.read() for obj in bundle.objects if obj.type.name == "Texture2D"]
    sizes = {(t.m_Width, t.m_Height) for t in textures}
    game_textures = [obj.read() for obj in game.objects if obj.type.name == "Texture2D"]
    texture_names = {t.m_Name.lower() for t in game_textures}
    game_pixels = {}
    for texture in game_textures:
        if (texture.m_Width, texture.m_Height) in sizes:
            try:
                game_pixels[pixels(texture)] = texture.m_Name
            except Exception:
                continue
    for texture in textures:
        if texture.m_Name.lower() in texture_names:
            failures.append(f"texture {texture.m_Name}: named like a game texture")
        digest = pixels(texture)
        if digest in game_pixels:
            failures.append(f"texture {texture.m_Name}: same pixels as {game_pixels[digest]}")

    drawn = game_mesh_owners(bundle)
    for obj in bundle.objects:
        if obj.type.name == "Material":
            material = obj.read()
            for slot, entry in material.m_SavedProperties.m_TexEnvs:
                if entry.m_Texture.m_FileID != 0 and entry.m_Texture.m_PathID != 0:
                    failures.append(f"material {material.m_Name}: {slot} samples a game texture")
        elif obj.type.name == "MeshFilter":
            mesh_filter = obj.read()
            if mesh_filter.m_Mesh.m_PathID == 0:
                continue
            owner = mesh_filter.m_GameObject.read()
            renderers = [c.component.read() for c in owner.m_Component if c.component.type.name == "MeshRenderer"]
            if not renderers:
                continue
            if mesh_filter.m_Mesh.m_FileID != 0:
                name = drawn.get(owner.m_Name, "an unnamed game mesh")
                if name not in STOCK_MOUNTS:
                    failures.append(f"renderer {owner.m_Name}: draws the game mesh {name}")
            elif any(m.m_FileID != 0 and m.m_PathID != 0 for r in renderers for m in r.m_Materials):
                failures.append(f"renderer {owner.m_Name}: paints our mesh with a game material")

    print(f"Checked {len(shipped)} meshes and {len(textures)} textures against {len(game_meshes)} game meshes "
          f"and {len(game_textures)} game textures.")
    for failure in sorted(set(failures)):
        print("FAIL " + failure)
    if failures:
        raise SystemExit(f"{len(set(failures))} shipped asset problems.")
    print("No game mesh or texture is shipped or drawn.")


if __name__ == "__main__":
    if len(sys.argv) != 3:
        raise SystemExit(__doc__)
    main(sys.argv[1], sys.argv[2])

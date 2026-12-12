"""Render the LRMC-2 Interloper's moving parts as a video: wings and fins deploy, the bay doors open, the ejector
rams push both Scythes clear, the rams retract and the doors close.

Runs build_lrmc2.py up to its stills, so the model, skin and lighting are the reviewed renders', then renders one
frame per step into <output_dir>/frames (frames already there are kept, so a stopped run resumes) and encodes
<output_dir>/lrmc2-interloper.mp4 with ffmpeg.

Run: blender --background --factory-startup --python art/source/lrmc2/animate_lrmc2.py -- <output_dir> [samples] [scale percent]
"""
import os
import subprocess
import sys

import bpy
from mathutils import Matrix, Vector

HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.abspath(sys.argv[sys.argv.index("--") + 1])
BUILD = os.path.join(HERE, "build_lrmc2.py")
source = open(BUILD, encoding="utf-8").read()
model = {"__file__": BUILD, "__name__": "lrmc2_build"}
exec(compile(source[:source.index("# ---- Stills")], BUILD, "exec"), model)
scene, smoothstep, lerp = model["scene"], model["smoothstep"], model["lerp"]

FPS, RELEASE_S = model["FPS"], model["RELEASE_S"]
GRAVITY, DRAG = 9.81, 4.0


def pose(t):
    model["pose_at"](t)
    fall = t - RELEASE_S
    for side, obj in model["scythes"].items():
        if fall > 0:
            obj.matrix_world = Matrix.Translation((
                side * (model["SCYTHE_X"] + model["RAM_STROKE"] + 1.8 * fall),
                model["SCYTHE_TAIL_Y"] - 0.5 * DRAG * fall ** 2,
                model["SCYTHE_TAIL_Z"] - 0.5 * GRAVITY * fall ** 2)) @ Matrix.Rotation(-0.25 * fall, 4, "X")
        for part in (obj, *obj.children):
            part.hide_render = fall > 2.5
    camera.location = BELOW.lerp(BESIDE, smoothstep(2.6, 3.6, t)) + Vector((0, -0.12 * t, 0))
    camera.rotation_euler = (TARGET - camera.location).to_track_quat("-Z", "Y").to_euler()


TARGET = Vector((0, 2.4, -0.1))
BELOW, BESIDE = Vector((-4.6, 7.4, -4.2)), Vector((-7.0, 5.0, -0.9))   # the wings and fins unfold under the body
camera = model["look"]("cam_anim", (0, 0, 0), (0, 1, 0), lens=40)
model["backdrop"]((0.42, 0.5, 0.6), 0.9)
scene.render.resolution_x, scene.render.resolution_y = 1920, 1080
scene.render.use_persistent_data = True
frames = os.path.join(OUT, "frames")
os.makedirs(frames, exist_ok=True)
for f in range(model["FRAME_COUNT"]):
    path = os.path.join(frames, f"{f:04d}.png")
    if os.path.exists(path):
        continue
    pose(f / FPS)
    scene.render.filepath = path
    bpy.ops.render.render(write_still=True)
subprocess.run(["ffmpeg", "-y", "-loglevel", "error", "-framerate", str(FPS), "-i", os.path.join(frames, "%04d.png"),
                "-vf", "scale=trunc(iw/2)*2:trunc(ih/2)*2", "-c:v", "libx264", "-pix_fmt", "yuv420p", "-crf", "20",
                os.path.join(OUT, "lrmc2-interloper.mp4")], check=True)
print(f"interloper: video in {OUT}")

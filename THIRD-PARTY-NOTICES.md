# Asset and dependency notices

The MIT license in `LICENSE` covers original code and documentation in this repository. It does not cover Nuclear Option content or third-party material.

Eyeball-XL adapts the ARAD-116 body geometry and flight settings and the Eyeball optical guidance settings. AGK-4 Lance adapts the AGR-24 Kingpin prefabs, flight settings, and pod mesh, and maps its surfaces onto the stock Kingpin texture atlas (`Missiles4`) and optics material (`Weapons5`). SAAM-18 Karambit adapts AAM-29 Scythe flight settings, mounting rails, and rack adapters, and uses the stock `Weapons4` and `Missiles1` materials at runtime. Authored meshes and prefabs contain geometry and serialized values derived from those game assets. Stock materials, textures, audio, and other game objects are referenced at runtime and are not distributed in this repository. That content belongs to its respective owners, and a purchased copy of Nuclear Option is required to use or build this mod.

The Lance pod's `AGK-4` stencil (`art/source/lance/lance_stencil.py`) is original artwork that covers the stock `AGR-24` marking. No modified game texture ships with this mod.

The Blueprinter Unity template is copyright 2026 Nikkorap and is provided under its MIT license in `unity/LICENSE`. Blueprinter Editor is pinned as a Unity package dependency in `unity/Packages/manifest.json`. BepInEx, the Blueprinter runtime, and Unity packages are separate dependencies and are not included in the manual-install package.

I used AI for all the custom art because I don't have the skills to make the models and artwork myself. GPT-6 Astra made the Eyeball-XL's art and Claude Opus 5.5 made the Lance's. Karambit's art is generated procedurally using supplied references. The reused game assets were made by their original creators. I'm open to discussing contributions of human-made models and art.

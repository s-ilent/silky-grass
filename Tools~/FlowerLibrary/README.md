# Flower and groundcover library source

The editable organ recipes below generate the 13 checked-in `Editor/Flower Library/*.sgplant` templates. Unity imports those files directly; regeneration is optional and only needed to modify the procedural source recipes. No external tools are needed to import, author or bake grass. The native brush dependency is the small, unmodified source subset from [ProcThreeTree](https://github.com/SamG-Coder/ProcThreeTree) with its MIT notice in `vendor/treegen/LICENSE`. The source archive fingerprint is `6a6ae16b7b88a48522baaf072f650b5763a9bfeb52785e74d5f8e55c21f7703f`. Three.js is pinned in `package-lock.json`.

## Reproduce the checked-in assets

From the repository root, use Node 22 and Python 3 with the optional tools dependencies installed. The lockfile pins the Three.js release used to author the plants. Use a scratch output directory first.

```sh
npm ci --prefix 'Tools~/FlowerLibrary'
python -m pip install -r 'Tools~/FlowerLibrary/requirements.txt'
node 'Tools~/FlowerLibrary/generate_basic_flowers.mjs' flower-output
node 'Tools~/FlowerLibrary/generate_mixed_flowers.mjs' flower-output
node 'Tools~/FlowerLibrary/generate_groundcover.mjs' flower-output
python 'Tools~/FlowerLibrary/compact.py' flower-output
python 'Tools~/FlowerLibrary/simplify_hero.py' flower-output
python 'Tools~/FlowerLibrary/refine_lavender.py' flower-output
python 'Tools~/FlowerLibrary/refine_attachments.py' flower-output
python 'Tools~/FlowerLibrary/refine_groundcover.py' flower-output
python 'Tools~/FlowerLibrary/refine_broadleaf.py' flower-output
```

The first three scripts author organs and LOD meshes. The remaining stages compact exact duplicate attributes, simplify hero plant topology, then refine lavender, attachments, groundcover and broadleaf morphology. Several stages check indexed attribute hashes in `Checks~` to prevent accidental modification of a different input mesh. Run in the stated order. Preserve existing `.meta` files when intentionally replacing generated assets. Re-evaluate the reference hashes when changing geometry deliberately; do not disable their checks merely to get a successful build.

`render.py` renders orthographic CPU previews with NumPy and Pillow. `compare_*.py` and `review_morphology.py` compare selected historical Git revisions. `evaluate_mixtures.py` is an optional CPU planting study (Numba recommended). These are analysis tools, not asset generation prerequisites or Unity rendering tests.

```sh
python 'Tools~/FlowerLibrary/render.py' flower-output flower-library.png
python 'Tools~/FlowerLibrary/render.py' flower-output flower-library-02.png --second
python 'Tools~/FlowerLibrary/render.py' flower-output groundcover-library.png --third
```

The staged sequence was run during the repository relocation using the exact recovered Three.js tarball (SHA-256 `ff540832ded0cfe919764d24a3d88f3e2a05f23303f876423e4f893841e90728`); all 13 generated `.sgplant` files matched the checked-in bytes.

# Flower and groundcover library — source recipes

Thirteen hand-authored procedural botanical recipes for the public `sgplant` v1 asset format. Uses Plant Lab's native upstream TreeGen `makeBrush` surface, blade, bead and stem primitives. No stock plant geometry, texture cards or generated image data are copied. All generated meshes are editable/importable via the same public format as third-party plants.

## Reproduce

Dependencies are the existing Plant Lab source inputs, not installed in Unity:

- `ProcThreeTree-main.zip`, SHA-256 `6a6ae16b7b88a48522baaf072f650b5763a9bfeb52785e74d5f8e55c21f7703f`.
- `three-0.187.0.tgz`, SHA-256 `ff540832ded0cfe919764d24a3d88f3e2a05f23303f876423e4f893841e90728`.

Extract the former, unpack the latter inside its `node_modules/three` with `tar --strip-components=1`. Run from repository root:

```
node Tools/FlowerLibrary/generate.mjs /path/to/ProcThreeTree-main 'Packages/com.silent.silky-grass/Editor/Flower Library'
node Tools/FlowerLibrary/generate2.mjs /path/to/ProcThreeTree-main 'Packages/com.silent.silky-grass/Editor/Flower Library'
node Tools/FlowerLibrary/generate3.mjs /path/to/ProcThreeTree-main 'Packages/com.silent.silky-grass/Editor/Flower Library'
python Tools/FlowerLibrary/compact.py 'Packages/com.silent.silky-grass/Editor/Flower Library'
python Tools/FlowerLibrary/simplify_hero.py 'Packages/com.silent.silky-grass/Editor/Flower Library'
python Tools/FlowerLibrary/refine_lavender.py 'Packages/com.silent.silky-grass/Editor/Flower Library'
python Tools/FlowerLibrary/refine_attachments.py 'Packages/com.silent.silky-grass/Editor/Flower Library'
python Tools/FlowerLibrary/refine_groundcover.py 'Packages/com.silent.silky-grass/Editor/Flower Library'
python Tools/FlowerLibrary/refine_broadleaf.py 'Packages/com.silent.silky-grass/Editor/Flower Library'
python Tools/FlowerLibrary/render.py 'Packages/com.silent.silky-grass/Editor/Flower Library' flower-library.png
python Tools/FlowerLibrary/render.py 'Packages/com.silent.silky-grass/Editor/Flower Library' flower-library-02.png --second
python Tools/FlowerLibrary/render.py 'Packages/com.silent.silky-grass/Editor/Flower Library' groundcover-library.png --third
```

`render.py` uses NumPy and Pillow, a simple orthographic CPU depth-buffer renderer with interpolated normals and vertex colours. It is not a Unity capture. The source can be regenerated without changing asset GUIDs; leave the existing `.meta` files intact. The procedural dependency is used offline only; the package contains complete generated geometry. See the upstream license in this folder.

All plants are stylized low-poly interpretations, not measured botanical replicas. LODs resample the native parametric surfaces, preserving root, main silhouette, organ positions and colour wherever feasible. Daisy reduces the ray petal count only at LOD 2. At distant bands some leaves are removed. Fine organ motion, independent flower-head shading and measured VR performance are not implemented here.

The compaction step is required for the shipped preview 13 lavender and spider lily vertex counts. It merges only identical complete vertex attributes and remaps indices in place; it is idempotent and preserves triangle order.

Preview 14 applies organ-aware topology reduction after compaction. It checks the preview 13 indexed attribute hashes and accepts already simplified outputs unchanged. No procedural dependencies are needed for the reduction itself. `Checks/hero_plant_triangle_sha256.json` retains the original input hashes; `Checks/hero_plant_simplified_sha256.json` records the new output.

From the repository root, `python Tools/FlowerLibrary/compare_hero.py comparison.png --metrics comparison.json` compares preview 14 against preview 13 using six CPU-rendered views for each of the six LOD meshes. This measures static silhouette overlap and RGB error, not GPU time or wind.

Preview 15 refines the optimized lavender geometry with alternating opposite leaf pairs, deterministic node spacing, size and inclination variation, and roots attached to each LOD’s actual stem centerline. The final morphology step is required after the historical generator, compaction and simplification; it changes no topology and is idempotent. The output hashes are in `Checks/lavender_refined_sha256.json`.

Preview 16 adds the deterministic attachment and cosmos node correction after the earlier morphology stages. Run `python Tools/FlowerLibrary/review_morphology.py /path/to/output` from the repository root for the library contact sheet and matched before/after images (uses Git baseline c685184). Attachment correction needs NumPy, and rendering also needs Pillow.

Preview 17 replaces the cotton heads, violet leaf blades and clover leaflets/florets with dependency-free parametric meshes. Run `python Tools/FlowerLibrary/refine_groundcover.py 'Packages/com.silent.silky-grass/Editor/Flower Library'` after the preview 16 step and before rendering. The new step is hash-guarded and idempotent. `python Tools/FlowerLibrary/compare_groundcover.py comparison.png` renders matched views from baseline 84eb9b5.

Preview 18 is a hash-guarded, idempotent postprocess of preview 17 assets using NumPy. Run `python Tools/FlowerLibrary/refine_broadleaf.py` with the library path after earlier stages. `python Tools/FlowerLibrary/compare_broadleaf.py comparison.png` renders matched full plants and foliage detail against Git baseline baae0de.

Preview 19 evaluates the six actual planting presets using flat-plot CPU proxies and a counterfactual species clustering study. Run `python Tools/FlowerLibrary/evaluate_mixtures.py /path/to/output` (NumPy, Pillow and Numba recommended). See `Validation/PREVIEW_19.md` for assumptions and results.

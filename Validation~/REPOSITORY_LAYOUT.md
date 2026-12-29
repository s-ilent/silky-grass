# Repository relocation validation

Baseline: `5403d51`. Structural changes preserve the package name, three assembly identities, serialized settings, data formats, renderer defaults and historical Git references. No Unity or VRChat run was performed for this relocation.

## Static package and source checks

- All 125 original `.meta` files were retained byte-for-byte with their GUIDs, including the historical sample recipe metadata now under `Tools~`. New source files, folders and sample documents have new GUIDs. No duplicate GUIDs were found.
- The root `package.json` names `com.silent.silky-grass` and targets Unity 2022.3. All three sample roots and the icon exist. `SilkyGrass.Editor`, `SilkyGrass.Authoring` and `SilkyGrass.Editor.Tests` are unchanged.
- All pre-existing serialized scene, material, prefab, plant JSON, PNG, asset and assembly-definition files are byte-identical to the baseline. Two engine-provided GUIDs and two external references in the optional UdonSharp program asset are retained. One is its SDK script reference; the other is the compiled Udon program asset reference, which is not shipped and must be regenerated/verified in an SDK project. All internal references resolve. No core asset depends on these optional GUIDs.
- All 60 checked-in shader include occurrences resolve locally or refer to known Unity built-in headers. Optional LV wrapper generation resolves new shared program includes through the package's virtual asset path.
- Reconstructed partial-class member source in the baker, surface field and inspector exactly matches the ordered baseline lines after whitespace and partial-class modifiers are normalized. Removed one unused diagnostic colour-readback helper and corrected an unclosed regression-test CSV stream. No renderer math changed.
- Four additional offline checks validate root layout, metadata, serialized references and shader includes.
- All 355 existing offline regressions and all four new package-layout checks passed (359 checks in total, executed in separate runs).

## Shader equivalence

All five forward programs and shadow vertex bodies were checked against the original text. The shadow pass excludes lighting keywords, as before. Standalone DXC compilation with the existing Unity interface stubs produced 39 matching before/after SPIR-V pairs (78 successful compiles), covering forward vertices/fragments and ShadowCaster vertices, including representative field lightmap, sparse dispatch, pairing, custom-plant and aggregate transmission configurations. The resulting digests are in [shader comparison](relocation_shader_equivalence.csv). These are compiler equivalence checks, not Unity's D3D11 compiler, actual rendering, LV runtime integration, stereo or GPU timings.

## Optional generators

The three flower recipe entry points use a small exact upstream source subset and a pinned Three.js dependency. The full staged recipe and refinement sequence regenerated all 13 bundled templates byte-for-byte using the recovered dependency archive. A clean offline `npm ci` using the cached exact dependency also succeeded. The sample study recipe and its recovered adapter are retained as reference; its original export context is not fully reproducible. The three actual sample fixtures remain checked in and unchanged. Normal Unity import and grass baking are designed not to require an external tool. The obsolete shadow generator is removed; the shared HLSL and handwritten ShaderLab passes are the editable source.

## Private history review

The baseline includes 109 reachable commits across six branches and 52 tags. A targeted scan of 1,348 historical text blobs found 18 containing local paths, 40 containing workstation-identifying hardware details and 38 containing conversation-derived attribution (categories may overlap). Author and committer metadata contain 13 distinct identities. No matching patterns remain in the scanned current documentation/source files after sanitization. Historical benchmark numerical results are retained; identifying details have been removed from the current reports. The scan was pattern-based, not a guarantee of complete privacy or credential clearance. A full public-release review is still required. No history was rewritten or published.

## Outstanding verification

Unity is not installed in the validation environment. Fresh import, C# compilation, actual package/sample import, asset serialization, bake lifecycle, upload stripping and target runtime/visual tests remain open. See [publication checklist](PUBLICATION_CHECKLIST.md) and [development instructions](../Documentation~/Development.md).

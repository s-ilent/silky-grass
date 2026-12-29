# Preview.29 — Production triangle shader compiler fix

Apply the exact identifier rename from the preview.28 RGA audit: `shared` is an HLSL reserved word, so the triangle layout selector is now `sharedLayout`. All four references are renamed. No changes to shader logic, placement formats, materials or authoring controls. Existing grass assets do not require rebaking.

All 32 offline check scripts passed, including an updated triangle source contract rejecting the reserved declaration. Recompiled the production shader using the preview.28 RGA v13 DXC/LLPC harness (ten triangle stage/feature combinations, gfx1100, gfx1151 and gfx1201; 30 native compilations). All succeeded; every reported metric matches the corresponding corrected preview.28 benchmark row. The same Unity compatibility stubs and FP32/default precision path were used, so this does not establish native Unity, Light Volumes, stereo or actual GPU runtime correctness.

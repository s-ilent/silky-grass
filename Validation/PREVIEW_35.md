# Silky Grass preview.35 — Depth-guided screen-space shadow resolve

Baseline: preview.34 (`bd4e89a`). MSAA-dependent grass artifacts motivated investigation of bgolus's nearest-depth screen-shadow technique. Reference: https://discussions.unity.com/t/fixing-screen-space-directional-shadows-and-anti-aliasing/612794

## Implementation

- All five forward shaders use `GrassScreenShadows.cginc` after Unity AutoLight. Only the D3D11 `SHADOWS_SCREEN` variant with actual screen-space shadows uses the correction; other variants use the original `SHADOW_ATTENUATION` macro. This is not an MSAA-only keyword: the depth check runs whenever the supported screen-shadow path is active. No reliable Unity per-camera MSAA flag is assumed.
- Compare the fragment's raw D3D11 device depth (`SV_POSITION.z`) against resolved camera depth at the existing projected shadow UV. This works with normal and reversed Z. When the difference exceeds 1e-5, evaluate the four cardinal neighbours and keep the closest raw depth. Ties retain the centre or earlier best tap. Invalid depth texture dimensions skip the search. No sample-frequency shading, derivatives, fragment depth writes, extra varying, shader variant, setting or runtime script.
- Use Unity's depth declarations and explicit LOD sampling macros and `unitySampleShadow` rather than redeclaring the screen shadow sampler. Packed stereo clamps neighbour taps to the active eye rectangle; array stereo uses Unity's active-eye sampling. The fragment setup initializes the eye index before the resolve.
- Valid centre: one extra depth fetch. Mismatch: five total depth fetches. Exactly one screen shadow sample in either case. Dense grass silhouettes may frequently take the expensive path; hardware timing is required. The centre tolerance and nearest-neighbour heuristic can miss the true surface, especially for distant, very thin or steeply sloped triangles.
- Lighting, wind, placement, and all generated caster includes are otherwise unchanged. The optional Light Volumes generator rewrites the new include path. Refresh previously generated LV shaders; no rebake needed.

## Verification

Six new CPU tests cover the centre match, all four offsets, normal/reversed depth, no-improvement case, target bounds, packed-eye isolation and integration. All existing 33 offline check modules/scripts were exercised, with modules without a script entry point run via unittest. No observed failures. The five generated shadow files match their canonical forward geometry and are byte-for-byte unchanged from preview.34.

`benchmarks/screen-shadow-resolve/run.py` extracts the actual five forward fragment programs, compiles basic and feature-enabled forms under mono, stereo array, packed stereo, direct-shadow fallback and unshadowed interface shims (50 native gfx1100 compiles). See summary.csv. All passed; maximum 32 VGPRs and zero scratch. Six static image operations in corrected variants (five depth + one shadow); one in direct-shadow fallback, zero in unshadowed. These are static instruction counts, not measured GPU timing. The interface shims model resource types and eye selection but are not Unity's installed includes or actual stereo rendering.

## Live acceptance (outstanding)

Use Unity 2022.3 Built-in D3D11; compare identical scene camera, sun/shadow settings and grass recipe at 1x/off, 2x, 4x and 8x MSAA. Inspect near blades against brightly lit and shadowed backgrounds, plant silhouettes, LOD edges, both VR eyes and mirrors. Compare GPU fragment time, especially in dense fields, and inspect the camera depth texture if artifacts remain. This fix addresses receiver-side screen-space shadow depth mismatch; it cannot repair unrelated sky, postprocessing, or camera-depth geometry errors. The cause of unrelated sky bands was not established. Native Unity compilation and visual validation remain open.

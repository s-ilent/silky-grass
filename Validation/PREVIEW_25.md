# Preview.25 — inherited ground roughness (WG-05)

Base: preview.24 / f1ce596. Inheritance is automatic with ground-colour inheritance. No user-facing settings or menu commands.

## Implementation

- Mesh adapters recognise Standard, Standard (Specular setup), and URP Lit. Read active gloss-map or albedo-alpha channels at the transformed UV0, applying the appropriate smoothness scale; reject metallic or high-reflectance samples. Unrecognised shader conventions, missing UVs/textures and unreadable maps use vegetation defaults. No source material changes.
- Native Terrain uses painted layer-weighted scalar roughness, falling back for unsupported mask-mapped or metallic layers. Texture-dependent terrain smoothness is not evaluated; this is an approximation, not a terrain material interpreter.
- All three placement formats store an optional R8 payload: zero is invalid; 1..255 map to perceptual roughness 0..1. The exact source surface index is shared with the lightmap lookup in procedural backends. No allocation if all samples are invalid. Unknown individual samples preserve the existing filtered response. Supported textures are sampled at the existing bake resolution (triangle mapped attributes subdivide to nominal 1 m). Paint previews do not sample reflectance maps. Source fingerprints include relevant properties/map data.
- Near leaf reflectance stays dielectric (F0=.04); the filtered lobe converges toward inherited roughness with a floor rising from .4 to .85 as filtering increases. This is a conservative artistic heuristic, not a measured normal-variance filter or exact source BRDF. Extra storage is 1 byte per field sample/root/triangle record before texture padding; one optional vertex load plus arithmetic. No additional runtime script, varyings or passes. Shadow/depth code unchanged.
- Unity lightmap and Light Volumes priority unchanged. Existing materials without the reflectance keyword retain the old shader path. Regenerate optional LV shaders before rebuilding.

## Validation

All 33 offline check scripts passed (see preview25_offline_tests.txt). New reference checks cover quantization, missing-data fallback, roughness bounds, weighted layers, source wiring and shadow isolation. Four Unity EditMode cases added for all three placement backends, rebuild after switching to metallic material, and map alpha/metallic sample handling. Unity compilation, actual light response, VR and GPU timing not tested here.

References for shader material conventions: Unity Standard smoothness documentation https://docs.unity.cn/Components/StandardShaderMaterialParameterSmoothness.html ; URP Lit documentation https://docs.unity.cn/Packages/com.unity.render-pipelines.universal%407.5/manual/lit-shader.html .

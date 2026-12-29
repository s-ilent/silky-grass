# Preview.44 — BC-compressed surface colour/AO

## Implementation

- Surface field only. The uniform-colour constant fast path remains first. For varying encoded colour, choose DXT1/BC1 if every occupied alpha (AO) byte equals 255; otherwise BC7. Empty cells do not force BC7. If BC1 is unavailable, BC7 can also store opaque colour. Retain RGBA32 if the selected compressed format is unsupported, not smaller, the padded dimensions exceed hardware limits or the compression result fails format/layout checks.
- Use Unity 2022.3 `EditorUtility.CompressTexture` with `TextureCompressionQuality.Best`, no mipmaps and linear UNorm interpretation (already in the project's working colour space). Check resulting texture format, graphics format, dimensions, mip count and raw payload size. On exception or unexpected result destroy the transient candidate before using the existing uncompressed path. Do not modify source textures or their importer settings.
- Pad only the colour image, not the field, to the next multiple of four in each dimension. Fill empty and padding texels from the closest occupied texel within the same block, or opaque black for blocks with no occupied texels. This avoids transparent/black padding influencing BC endpoints. Occupied staging bytes unchanged. The shader's existing `_FieldColor.Load(int3(cell,0))` still indexes original coordinates; field bounds, density, normal data, masks, mixture IDs and lightmap addresses remain unchanged. Point/clamp and serialization handling shared with existing field textures.
- Report actual accepted colour payload, including block padding, in the bake log. The prebuild estimate remains uncompacted. No shader files, keywords, texture fetch counts, new settings or runtime scripts.

## Calculated payload, not measured Unity build size

600 x 600 m at 0.25 m spacing (5,760,000 cells); aligned 2400 x 2400. No meshes, paint, mixture overhead, atlas dependencies or bundle compression.

| Storage | RGBA32 | BC1 | BC7 |
|---|---:|---:|---:|
| Colour/AO only | 21.97 MiB | 2.75 MiB | 5.49 MiB |
| Full varying slope/attribute field | 87.89 MiB | 68.66 MiB | 71.41 MiB |
| Uniform slopes, varying attributes | 65.92 MiB | 46.69 MiB | 49.44 MiB |
| Uniform slopes and attributes | 43.95 MiB | 24.72 MiB | 27.47 MiB |

Uniform colour/AO fields still omit their shading texture entirely. BC1/BC7 are lossy, not additional exact compaction. BC7 preserves a separate AO channel but can introduce quantization error; BC1 is limited to opaque colour. Large-field Best compression may increase editor bake time and staging memory. Actual errors and time are not measured here.

## Validation scope

All 311 offline unittest cases passed, along with the standalone precision check and five generated shadow-pass comparisons. New checks cover 500 randomized rectangular sparse fields, occupied-byte preservation in staging, block-local hole/padding fill, all AO alpha values, payload calculations and source contracts. Three Unity regression cases cover classification/padding, small-image fallback, BC1 and BC7 end-to-end bakes, material grid/addressing, serialized texture format and readability, GPU blit/readback and scene reload. Unity is not installed in the working environment; the Unity cases have not been run. In particular this does not establish Unity's actual encoder behaviour or D3D11 vertex `Load` on BC resources. Shader sources are byte-for-byte unchanged from preview.43; the previous native compiler evidence still applies to their instruction stream. Actual GPU bandwidth, visual error, Unity serialization and VRChat bundle savings are unverified.

References: https://docs.unity3d.com/2022.3/Documentation/ScriptReference/EditorUtility.CompressTexture.html ; https://learn.microsoft.com/en-us/windows/win32/direct3d11/texture-block-compression-in-direct3d-11 ; https://learn.microsoft.com/en-us/windows/win32/direct3d10/d3d10-graphics-programming-guide-resources-block-compression

# Whole-plant geometry preview

Additional species can select Ribbon, Folded Blade, Tuft, Seed Head, Flower or Rosette geometry. The original ribbon path is unchanged when WG_PLANT is disabled. New families use shared indexed templates with per-vertex normalized XYZ, bloom role and normal. The existing packed root records, species ID, orientation and palette are reused. Palette texel 3 (previously reserved) holds flower/seed pigment. White and pink flowers batch together. No new runtime scripts, alpha textures, draw passes or per-root records are required. WG_PLANT is vertex-only; it doubles the theoretical local vertex-variant combinations (768 to 1,536 before Unity stripping). The disabled shader branch is source-identical to the previous release.

| Family | Vertices/root | Triangles/root |
|---|---:|---:|
| Ribbon (near/mid/far) | 7/5/3 | 5/3/1 |
| Folded blade | 10 | 10 |
| Tuft | 25 | 20 |
| Seed head | 48 | 40 |
| Flower | 60 | 52 |
| Rosette | 25 | 20 |

Template topology is fixed across the three LOD bands to avoid changes in organ count and rotation at boundaries. Stable root thinning, width fade and projected-size filtering still apply. Whole-plant width compensation is limited to 1.5× and skips ribbon edge-on compensation. Whole-plant normals use the inverse transpose of the width/height scale and quadratic wind shear. The same template drives static editor previews and the four renderer backends. Baked carriers retain local rest positions, but the plant variant evaluates the animated template directly.

Each family uses a separate set of homogeneous blocks and carriers. Camera lists and native maps are family-specific, but use a single atlas and palette. Carrier capacity calculations use the actual vertices per root, with 16-bit mesh indices. The 60-vertex flower still fits 1,024 roots per carrier (61,440 vertices). This costs more vertex storage and work than grass: the procedural plant stream adds 28 bytes per vertex (float4 position/colour role + float3 normal) before any engine-side vertex format conversion. The pre-build placement payload estimate deliberately excludes carrier meshes.

New plants are stylized starter templates, not botanical replicas. For pure beds use a lower root density than the normal 512/m² grass default. Additional weight settings divide roots among species; they do not add roots. Exclusions, texture/vertex masks, painted density and root offset are unchanged. Wind bends each entire plant coherently; petals do not have independent flutter. The aggregate canopy is rejected when a non-ribbon species is enabled. Existing recipes with additional species can show a one-time stale recipe indication because of the new serialized fields.

## Verification

Open `Samples~/TestRange/World Grass Test Range.unity` after importing the sample; the new `10 Plant geometry` station contains six individual preset plots and a mixed meadow. Bake normally. Inspect each at close range and through each distance band; verify bloom colour is not ground-tinted, stems remain rooted, and no organ count change occurs at a band boundary. Compare all four backends with the same recipe. Check lighting, interaction, shadows and stereo in actual Unity and VRChat before releasing. The included shader compilation matrix is HLSL-to-SPIR-V using Unity interface shims and real LV3 includes, not the installed Unity D3D11 compiler. Runtime rendering, CPU/GPU cost and visual quality still require Unity tests.

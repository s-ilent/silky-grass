# Preview.43 — Exact field storage specialization

## Implementation
- Verify every occupied field cell's encoded gradient pair. If identical, use RG16 UNorm for original height and packed coverage/clump, with normalized gradient values supplied by material vector. Varying slopes or unsupported RG16 retain RGBA16. A second planar variant also omits the attribute texture only if every occupied cell has identical encoded normal, height scale and orientation. Empty cells are rejected before either attribute or colour reads.
- Uniform encoded RGBA colour/AO uses a material vector, not `SetColor` (avoids a colour-space conversion). Varying colours remain RGBA8. Height and slope precision unchanged; no new random streams, root IDs, masks, clump or visibility behaviour. Existing shaders/texture formats remain compatible. Generated shadow/depth passes share the same decoder. No new user controls. Extra local shader feature variants are selected only for eligible bakes; actual Unity variant stripping remains to be tested.
- A single occupied mixture has conditional species acceptance 1 for every active lattice (including independent absolute densities). Omit both mixture lookup textures and the associated shader path; per-species paint remains independent. Multiple mixtures use R8 IDs for occupied IDs <=255, RG8 for larger IDs, RGBA8 fallback. Weights use R32_SFloat when supported, RGBA32 float fallback. Shader already loads only RG and R respectively. Direct lightmap address and affine fitting continue to use the original encoded CPU arrays.
- Actual bake log reports packed base texture bytes plus paint and lightmap addresses; Inspector prebuild estimate is explicitly uncompacted. No runtime C# or Udon.

## Modelled payload
600 x 600 m, 0.25 m spacing, 5,760,000 cells; no lightmap address or paint overhead, meshes, materials, atlas dependencies or bundle compression.

| Occupied data | Previous bytes/cell | New bytes/cell | Previous MiB | New MiB |
|---|---:|---:|---:|---:|
| Varying slopes and colour | 16 | 16 | 87.89 | 87.89 |
| Varying slopes, constant colour | 16 | 12 | 87.89 | 65.92 |
| Constant slopes, varying colour and attrs | 16 | 12 | 87.89 | 65.92 |
| Constant slopes and colour, varying attrs | 16 | 8 | 87.89 | 43.95 |
| Constant slopes, colour and attrs | 16 | 4 | 87.89 | 21.97 |
| Constant mixture, varying other channels | 20 | 16 | 109.86 | 87.89 |
| Multiple mixtures (<=256 IDs), varying other channels | 20 | 17 | 109.86 | 93.38 |

Default clump orientation may vary even on a flat lawn, so the 4-byte case is conditional, not a default guarantee. Multiple mixtures also have a small weight table (4 instead of 16 bytes per entry). Exact channels preserved; CPU staging arrays remain full precision during baking and compact serialization can need an additional temporary buffer. Lossy BC colour compression, variable slope compression and sparse fields are not implemented.

## Validation
306 unittest cases passed (discovery across 38 check modules, including six new reference/source cases), standalone precision check and all five generated shadow passes match. Three additional Unity regression tests cover exact classification, packed formats and serialized material/texture state, and nonuniform mixture fallback; Unity is not installed and they are unexecuted.

90 DXC/LLPC native vertex compilations (30 configurations across RDNA3, 3.5 and 4) passed; zero scratch. Compare `benchmarks/field-compaction/summary.csv`. RDNA3 static nonmemory weighted costs and texture instruction counts:

| Configuration | Legacy cost / texture ops / VGPR | Compact cost / texture ops / VGPR |
|---|---|---|
| Basic, uniform slopes/attrs/colour | 6078 / 3 / 42 | 6115 / 1 / 38 |
| Specular + affine lightmap, same | 7449 / 5 / 46 | 7473 / 3 / 46 |
| Custom plant + paint + reference lightmap, uniform mixture (only mixture specialized) | 8512 / 9 / 47 | 8183 / 7 / 47 |
| Shadow, uniform slopes/attrs/colour | 4520 / 2 / 30 | 4523 / 1 / 28 |

Static weights are not timings. Other modes have small register changes (combined compact custom mixed configurations may use up to 3 extra VGPR on RDNA3); no additional texture fetches on the full legacy path. Real Unity D3D11 format support, vertex sampling, asset serialization/reload, variant stripping, visual parity, bundle sizes and GPU timings remain unverified. Rebuild and save to apply; regenerate optional Light Volumes shaders when using that integration. No changes to lightmap sampling, specular model or MSAA correction.

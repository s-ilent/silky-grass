# Preview 18 — broadleaf morphology

Baseline baae0de. Replaced leaf surfaces for five species at all three LODs. No shader, C# runtime, bake, GUID or placement changes. All other species unchanged.

- Common daisy: spoon-shaped rosette with tapered petiole-like bases and rounded distal laminae.
- Broadleaf plantain: seven attached oval leaves with longitudinal rib samples and pigment, retaining the foliage-only habit.
- Baby blue eyes: opposite leaves at two alternating nodes (one far), each with a single continuous pinnately lobed blade rather than two simple blades on a petiole. The leaf outline is a stylized approximation, not the full 9–11-lobed botanical form.
- Meadow buttercup: single palmately incised blades at each petiole, retaining stem and flower.
- Field poppy: deeply notched pinnate laminae with forward-pointing lobes; far tiers simplify lobe count.

| Species | Near vertices before / after | Near triangles before / after | Mid triangles before / after | Far triangles before / after |
|---|---:|---:|---:|---:|
| Common Daisy | 352 / 346 | 388 / 388 | 208 / 208 | 86 / 86 |
| Broadleaf Plantain | 266 / 210 | 322 / 266 | 154 / 126 | 126 / 98 |
| Baby Blue Eyes | 343 / 327 | 400 / 400 | 168 / 168 | 106 / 106 |
| Meadow Buttercup | 323 / 269 | 374 / 314 | 170 / 128 | 122 / 94 |
| Field Poppy | 269 / 266 | 352 / 352 | 96 / 90 | 70 / 66 |

Botanical references: NSW PlantNET Bellis perennis (spoon-shaped basal rosette); Virginia Tech Weed Identification Plantago major (oval ribbed leaves); Royal Botanic Gardens Victoria HortFlora Nemophila menziesii and Ranunculus acris; VicFlora Papaver rhoeas (pinnately lobed). The models remain low-poly stylizations; fine serrations, hairs, full leaf venation and species-specific floral detail are omitted.

221 offline tests pass, including exact output hashes, all 15 geometry ceilings, leaf attachment and opposite node axes, mesh attributes, bounds and shader isolation. Byte-for-byte replay from preview 17 and second-run idempotence passed. CPU matched views inspected. Unity compilation, wind/lighting behavior and measured GPU costs remain unverified. Upstream procedural dependencies are still required to regenerate the original historical source meshes; preview 18 itself needs only NumPy and the baseline payloads.

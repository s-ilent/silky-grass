# Preview 16 — vegetation morphology review

Baseline `915e51e`. Reviewed all 13 shipped templates and the three generator recipes, including component topology across each LOD, and rendered the current near meshes. This is a targeted morphology/attachment pass, not a comprehensive botanical certification. Six species changed; the other seven remain byte-identical.

## Corrected

| Species | Largest original leaf/petiole root-to-parent centreline target error (mm), near/mid/far | Action |
|---|---|---|
| Field poppy | 0.35 / 1.14 / 4.57 | Attach cauline leaves to actual mesh stem |
| Baby blue eyes | 0.21 / 0.64 / 1.77 | Translate petiole and attached segments as one unit |
| Meadow buttercup | 0.31 / 0.97 / 3.93 | Translate petiole and divided leaf together |
| Woodland fern | 5.00 / 14.22 / 33.15 | Attach all pinnae and terminal leaflets to each actual rachis |
| Meadow foxtail | 0.30 / 1.12 / 3.83 | Attach cauline leaves to actual culms |
| Garden cosmos | n/a | Two opposite compound-leaf nodes (near/mid), one node (far), alternating azimuth by 90 degrees |

The error metric is displacement to the intended parent centerline sample, not measured distance to the nearest triangle. Leaf anchor targets use the existing recipe's parameter values interpolated between actual indexed sweep rings. Slight horizontal envelope corrections on lower LODs of blue eyes, buttercup and fern (under 4%) keep the public importer bounds contract. Normals are inverse-scaled and renormalized. No added geometry except cosmos: 547/275/208 to 562/328/208 vertices and 634/254/188 to 656/300/188 triangles. To pay for a complete opposite pair, the near compound leaves have two segment pairs rather than three. The flower head remains unchanged; both near meshes use the same 64-root carrier capacity. The original grass rendering, baking and shader code is untouched.

Cosmos botanical cross-check: Royal Botanic Gardens Sydney, PlantNET genus Cosmos (opposite, pinnately dissected leaves) https://plantnet.rbgsyd.nsw.gov.au/cgi-bin/NSWfl.pl?lvl=gn&name=Cosmos&page=nswfl ; species description (bipinnatifid foliage) https://plantnet.rbgsyd.nsw.gov.au/cgi-bin/NSWfl.pl?lvl=sp&name=Cosmos~bipinnatus&page=nswfl . The 90-degree alternation is an authored arrangement rather than a measured species-specific angle.

## Remaining visual review observations

- Baby blue eyes: detached segments corrected at the stem; corolla is represented by individual overlapping lobes instead of a continuous fused surface; leaf morphology remains generic.
- Broadleaf plantain: seven basal leaves and petioles are present; rounded broad blade outlines and pronounced longitudinal veins could read better.
- Common daisy: basal rosette and ray/disk form present; leaf silhouettes are too angular and ray count deliberately stylized.
- Cotton grass: three terminal heads are supported by culms; opaque tufts look more like compact white petals than fluffy fibre masses. Improve the shape before topology reduction.
- English lavender: prior decussate attachment correction preserved; individual floret form is stylized. Flower spike morphology not quantitatively validated in this pass.
- Field poppy: attached leaves and four cup petals; leaf lobing and seed capsule detail simplified.
- Garden cosmos: corrected opposite leaves; narrow terminal segments still simplified rather than fully bipinnate.
- Meadow buttercup: attached divided leaves; leaf outlines too angular and flower lacks detailed reproductive structures.
- Meadow foxtail: attached leaf blades; tapering spike and spikelets retained; sheaths/ligules are not detailed.
- Red spider lily: leafless scape, six tepals per bloom and long filaments retained; lower LODs omit some stamens. Tepal attachment and floral centers not quantitatively validated.
- Sweet violet: asymmetric five-lobed corolla retained; leaves are not convincingly cordate, so improve the blade shape before optimization.
- White clover: trifoliate groups retained; leaflets need better rounded contours and the dense florets could read more naturally.
- Woodland fern: corrected all pinna attachment; coarse far pinnae remain visibly polygonal. Species is a generic pinnate fern, not a specified botanical taxon.

## Verification

217 offline checks pass, including exact corrected attachment-center equality (240 attachments over 18 meshes), opposite and perpendicular cosmos leaf axes, canonical output hashes, LOD envelopes and existing shader hashes. The original upstream modelling dependencies and Unity are unavailable, so full upstream regeneration, runtime wind, lighting, import and actual GPU timing remain unverified. CPU previews are neutral-light mesh inspection, not Unity captures. The post-process is replayable directly from the preview 15 assets and idempotent.

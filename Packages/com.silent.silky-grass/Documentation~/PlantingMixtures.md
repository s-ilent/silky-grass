# Curated planting mixtures (preview 21)

In either the Grass System or editable Grass Patch inspector, choose **Species > Replace with planting mixture…**. Confirm the replacement, edit the individual profiles if desired, then preview and explicitly rebuild. This replaces the editable species list, sets the default grass density to zero, uses independent absolute candidate densities, and clears previous species masks. The global mask remains unchanged. Each profile is independently resolved from the bundled library. Missing templates abort the replacement before modifying settings.

The target candidate counts below are expected values per square metre of fully eligible surface, before thinning, masks, exclusions and clumping. They are not fixed quotas; species selection is probabilistic. Vertex totals are nominal sums of roots × source template vertex counts at each LOD, **before distance thinning or carrier padding**. They are not measured GPU invocations, memory usage or frame timings.

| Mixture | Candidates/m² | Species and nominal roots/m² | Nominal vertices/m² (LOD 0/1/2) |
|---|---:|---|---:|
| Flowering meadow | 282 | Lush meadow: 220, Long verge grass: 48, Common Daisy: 5, Meadow Buttercup: 4, White Clover: 3, Field Poppy: 2 | 6,771 / 3,863 / 2,291 |
| Roadside verge | 234 | Long verge grass: 125, Dry golden grass: 60, Fine lawn: 40, Meadow Foxtail: 4, Broadleaf Plantain: 3, Common Daisy: 2 | 5,213 / 3,018 / 1,889 |
| Woodland floor | 70 | Fine lawn: 44, Broadleaf Plantain: 12, Sweet Violet: 8, Woodland Fern: 3, White Clover: 3 | 9,944 / 5,295 / 3,877 |
| Wet meadow | 163 | Broad sedge: 90, Lush meadow: 60, Meadow Foxtail: 5, Cotton Grass: 5, Meadow Buttercup: 3 | 8,217 / 4,428 / 2,739 |
| Blue and white flower bed | 74 | Baby Blue Eyes: 32, Common Daisy: 24, Sweet Violet: 12, White Clover: 6 | 26,598 / 14,036 / 8,300 |
| Ornamental border | 32 | English Lavender: 6, Garden Cosmos: 5, Red Spider Lily: 3, Sweet Violet: 12, Broadleaf Plantain: 6 | 14,858 / 7,700 / 5,111 |

These are artistic starting points rather than botanical habitat simulations. Woodland floor is intentionally sparse; use a suitable underlying ground material. The two pure flower mixtures are intended for limited beds, not a whole world. The mixed custom plants remain more expensive than ribbon grass, even where candidate density is lower. Preview in context and measure the actual renderer before increasing density or LOD ranges.

## Whole-bed evaluation

The offline mixture study in `Validation/PREVIEW_19.md` uses the current templates, size ranges, approximate static bend, shared density field and species-specific block grouping. In a uniform flat plot the existing species selection is independent between candidates; global clump controls do not create species-specific colonies. Select a species and paint its local mask for deliberate groupings. Clear that species mask before painting to restrict it to selected areas. The experimental spatial-preference study is not part of the baker.

All six mixtures lose projected ground coverage at the far tier in the controlled CPU study. A ground material with compatible colour and texture is important. Do not increase global density simply to compensate for far coverage. Sparse custom species retain at least one root per nonempty block, so their proportions shift with distance. The actual camera carriers also depend on visibility and adaptive capacity; nominal vertex totals are not submitted vertex counts.

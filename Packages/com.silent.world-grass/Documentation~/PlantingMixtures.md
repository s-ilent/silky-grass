# Curated planting mixtures (preview 13)

In either the Grass System or editable Grass Patch inspector, choose **Species > Replace with planting mixture…**. Confirm the replacement, edit the individual profiles if desired, then preview and explicitly rebuild. This changes only global candidate density, the default grass weight (set to zero), and the editable species list. Each profile is independently resolved from the bundled library. Missing templates abort the replacement before modifying settings.

The target candidate counts below are expected values per square metre of fully eligible surface, before thinning, masks, exclusions and clumping. They are not fixed quotas; species selection is probabilistic. Vertex totals are nominal sums of roots × source template vertex counts at each LOD, **before distance thinning or carrier padding**. They are not measured GPU invocations, memory usage or frame timings.

| Mixture | Candidates/m² | Species and nominal roots/m² | Nominal vertices/m² (LOD 0/1/2) |
|---|---:|---|---:|
| Flowering meadow | 282 | Lush meadow: 220, Long verge grass: 48, Common Daisy: 5, Meadow Buttercup: 4, White Clover: 3, Field Poppy: 2 | 7,230 / 4,223 / 2,525 |
| Roadside verge | 234 | Long verge grass: 125, Dry golden grass: 60, Fine lawn: 40, Meadow Foxtail: 4, Broadleaf Plantain: 3, Common Daisy: 2 | 5,393 / 3,114 / 1,981 |
| Woodland floor | 70 | Fine lawn: 44, Broadleaf Plantain: 12, Sweet Violet: 8, Woodland Fern: 3, White Clover: 3 | 10,943 / 5,807 / 4,303 |
| Wet meadow | 163 | Broad sedge: 90, Lush meadow: 60, Meadow Foxtail: 5, Cotton Grass: 5, Meadow Buttercup: 3 | 8,679 / 4,908 / 3,009 |
| Blue and white flower bed | 74 | Baby Blue Eyes: 32, Common Daisy: 24, Sweet Violet: 12, White Clover: 6 | 27,848 / 15,028 / 8,832 |
| Ornamental border | 32 | English Lavender: 6, Garden Cosmos: 5, Red Spider Lily: 3, Sweet Violet: 12, Broadleaf Plantain: 6 | 18,401 / 9,127 / 6,179 |

These are artistic starting points rather than botanical habitat simulations. Woodland floor is intentionally sparse; use a suitable underlying ground material. The two pure flower mixtures are intended for limited beds, not a whole world. The mixed custom plants remain more expensive than ribbon grass, even where candidate density is lower. Preview in context and measure the actual renderer before increasing density or LOD ranges.

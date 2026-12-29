# Preview.21 — Species authoring first pass

Baseline: merged preview.20, 8c09260. No terrain shader modifications, no lighting/BRDF changes. Independent density and species paint now integrated into explicit, field and triangle placement. The existing 4096 stamp limit is per mask. R8 crop only stores changed field cells' bounding rectangle; disjoint islands can waste space. Field and triangle masks are sampled at their representation resolution. Independent legacy conversion preserves unfiltered density but deliberately no longer redistributes material-restricted species. Legacy programmatic recipes remain supported. Unity editor, shader compiler, stereo and actual GPU timings still required. See the package architecture ledger for outstanding work, including WG-18 ground lightmaps.

Offline validation: all 29 check scripts completed successfully (including the four new species-paint reference tests); generated shadow pass check passed. Unity EditMode cases added but not executed.

# Preview 66 — terrain attribute orientation preparation

Baseline: d809f900c2266f05daca8aa3392e0f8961e6032c (preview.65). The main branch at review contained the Inspector caching track through preview.60, the incremental field work through preview.64 and the preview.65 material-template persistence fix.

## Executed host-side experiment

600 x 600 m reference grid, 0.5 m cell centres (1,440,000 samples), clump size 1.2 m, seed 46, origin (-300,-300), 32,768-sample batches and 4,096-sample ranges. A standalone C++ float32 model of the orientation kernel (GCC -O2 -ffp-contract=off), seven serial trials, compared scalar corner calculation with per-range corner reuse. All output orientation bytes matched in each trial. Corner evaluations fell from 5,760,000 to 1,203,562 (79.1% fewer). Median orientation-kernel time fell from 501.515 ms to 252.678 ms on the host (49.6% less). This is a reference microbenchmark, not a Unity or full-bake measurement.

Production uses the same shared corner calculation and final direction quantisation as the scalar path, preserving Vector2.Lerp order, with no cross-thread cache. The cache is scoped to each attribute worker range. Scalar raster and other backends remain on the existing path.

## Outstanding Unity gates

- Unity 2022.3 and Unity 6 compilation and Edit Mode tests, including the existing IncrementalFieldRetainsPackedTexturesAcrossReloadAndDispatchChanges test, and the added CachedFieldOrientationMatchesScalarAcrossCellBoundaries test.
- Reproduce the reported material-template failure on the pre-fix version, confirm preview.65+ on the original scene, save/reopen, rebuild, cancellation and discard. No Unity executable was available to this session.
- Profile actual first bake, unchanged full rebuild, dispatch-only rebuild and source-edited rebuild on the existing benchmark fixtures and a 600 x 600 m native terrain. Record the existing timing breakdown for source analysis, raster, texture packing (including encoder timing), carriers and save. Verify packed texture bytes and ownership, and identify the dominant wall-clock stage before claiming an end-to-end speedup.
- The current result does not establish that orientation calculation is the largest remaining Unity bake bottleneck.

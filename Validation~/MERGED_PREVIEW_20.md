# Merged preview.20

Integrated the rendering branch at `9f3ff04` and the vegetation branch at `35cfa2a` (common ancestor `5ba69a2`). These are divergent histories with independent preview numbering. The merge preserves the two parent commits and all their tracked source and validation changes. Package version bumped to 0.31.0-preview.20. Git merged without textual conflicts.

The shader tree is identical to the rendering parent; the bundled Flower Library tree is identical to the vegetation parent. The inspector contains the curated planting mixtures and the explicit source-estimate refresh and benchmark controls from the rendering branch.

All 28 `Checks~/check_*.py` scripts passed on the merged tree (before the metadata-only version bump). See `merged_preview20_offline_tests.txt`. Unity Editor compilation, asset importing, live scene testing, and GPU timings were not executed in this environment. Historical reports are retained as branch-specific evidence, not fresh validation of this merge.

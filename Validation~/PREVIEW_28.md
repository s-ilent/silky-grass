# Preview.28 — Triangle occupancy-aware carrier planning

WG-09 (partial). The triangle baker previously allocated each tile at its bucket's peak work-block count. Separate high-occupancy tiles or spatially disconnected islands where the modeled allocation justifies it. Evaluate at most six candidate two-way partitions per original bucket, retain baseline unless the savings and draw/atlas guards pass. Invalid baseline layouts may use a valid split. Window selection is shared between the cost model and actual allocation. Shader data format, work references, tile ownership and LOD ranks are unchanged. Existing baked assets do not require migration, but must be rebuilt to benefit.

## Synthetic allocation counts

64-root work blocks, 7/5/3 vertices per root, 12/24/48 m rings. Includes all generated carrier mesh vertices and renderer counts, not per-frame visible geometry or GPU timings.

| Fixture | Old vertices | New vertices | Old carriers | New carriers |
|---|---:|---:|---:|---:|
| 40x40 tiles, 128 blocks in one tile, 1 elsewhere | 11,175,936 | 156,432 | 172 | 9 |
| Two distant 3x3 islands, 4 blocks per tile | 308,464 | 38,880 | 7 | 6 |

All 32 offline check scripts passed. Two Unity EditMode planner tests added (not run). No shader source changes. No additional user settings. Surface-field carriers are unchanged; actual GPU, Unity compilation and VR testing remain open.

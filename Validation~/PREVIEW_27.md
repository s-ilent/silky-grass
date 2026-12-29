# Preview.27 — shared triangle placement records (WG-08)

Before: each occupied triangle/species pair used 64 bytes of surface data, plus an optional 8-byte lightmap record. After: the baker collects each occupied subtriangle once and a 16-byte descriptor for each populated profile. The descriptor contains the surface index, root count and packed phase/seed. The original profile index remains the work reference and hash identity, preserving deterministic roots and LOD subsets on an otherwise identical bake. The original surface attachment, mask sampling, density, orientation and lightmap validity semantics are unchanged.

If sharing saves raw atlas payload, both tables are appended into a single RGBAFloat atlas. Negative `_FieldLattice.x` selects the descriptor offset on triangle materials only; old materials and new inline records retain the original decode and no additional texture fetch. Shared candidates have one additional dependent read (potentially cheaper rejection for padded ranks). Both paths use the same geometry loader in forward and ShadowCaster. Actual instruction/register costs and GPU timings have not been measured.

| Profiles covering identical geometry | Old bytes/triangle | Shared bytes/triangle | Saving |
|---:|---:|---:|---:|
| 1 | 64 | 64 (inline) | 0% |
| 2 | 128 | 96 | 25% |
| 4 | 256 | 128 | 50% |
| 6 | 384 | 160 | 58.3% |

Table excludes work references, tile headers, optional lightmap and atlas padding. Shared lightmaps store one 8-byte sample per surface instead of one per profile. Candidate and renderer counts are unchanged. Surface-field and explicit-root shader paths are unchanged. No new controls. Rebuild to apply the new format; old bakes do not require migration to continue rendering.

Validation: 32 offline scripts passed; reference checks verify rank, hash, barycentric and lightmap-index equivalence; added Unity EditMode lifecycle test for two profiles sharing one atlas and returning to inline records on rebuild. Unity compilation and live tests not executed. WG-06/09 are separate work items.

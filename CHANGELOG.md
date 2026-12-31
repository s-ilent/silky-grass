# Changelog

## 0.31.0-preview.74

- Refine opt-in thin-leaf energy budgeting using a fitted directional hemispherical albedo of the actual filtered GGX lobe. Reflection and transmission retain more light at grazing incidence on rough blades, while sharing the non-specular budget. Use the same filtered normal, effective roughness, strength and fade as the specular evaluation; use a fitted cosine-weighted mean for indirect lighting. The visible specular lobe, legacy shading, placement, textures, varyings and shadow passes are unchanged.

## 0.31.0-preview.73

- Filter optional blade surface detail using the actual raster footprint in addition to the stereo-stable nominal-width and distance fade. Fine contrast fades to its mean before disappearing; thicker midrib transmission uses the same filtered profile. Add subtle paired longitudinal veins only on fully resolved blades. No extra texture access, varying, geometry, draw or shadow changes.

## 0.31.0-preview.72

- Revise experimental energy-balanced lighting to a thin-leaf reflection/transmission model. Transmission Strength spans the full non-specular split, with a broad transmitted component and a bounded forward-scattering peak, angular Fresnel reservation and normalized front/back diffuse response.
- Apply coloured, viewer-facing reflection/transmission weights to Unity SH and optional Light Volumes, retaining one SH expansion and smoothly recovering the ground-normal proxy at distance. Preserve inherited ground-lightmap replacement and legacy lighting.
- Fine ribbon detail can reduce direct transmission through the thicker midrib; reuse the existing detail interpolant. No extra texture samples, placement changes or shadow passes.

## 0.31.0-preview.71

- Extend experimental energy-balanced lighting to directional Unity ambient and scene-probe SH: average the two blade hemispheres, then blend toward the existing ground-facing response using the normal-detail fade. Combine SH basis weights before evaluation to avoid extra coefficient evaluations or texture reads. Legacy lighting, inherited lightmaps and Light Volumes mode selection are unchanged.
- Add numerical lighting regression coverage and extend paired-field material tests to verify independent blade detail strengths.

## 0.31.0-preview.70

- Add experimental opt-in energy-balanced lighting across all representations. Normalize wrapped diffuse to preserve the unwrapped angular mean, bound the shared diffuse/transmission budget, reserve an approximate dielectric specular budget, and average the two-sided Light Volumes response. No sun-intensity compensation or shadow/placement changes; legacy shading remains the default. Appearance settings persist on rebuild and can be copied to canopy.
- Strip fine blade detail from non-near explicit camera carrier materials as well as procedural field/triangle materials.

## 0.31.0-preview.69

- Add optional species-authored fine ribbon blade detail: longitudinal midrib contrast and edge shading, with near-LOD and projected-width fade. No extra texture fetch, root storage, shadow pass changes or work in disabled shader variants. Surface-field detail-only rebuilds reuse packed placement.

## 0.31.0-preview.68

- Add optional scene Light Probe reception using Unity's per-renderer BlendProbes mode. Default ambient lighting and existing recipes remain unchanged; toggling the option permits packed-field reuse. No shader, placement or runtime-script changes. Rename Ambient brightness to Indirect lighting strength for clarity.

## 0.31.0-preview.67

- Keep live appearance tuning available during Play Mode without scene ID resolution, source diagnostics, or scene/prefab dirty operations. Resume ordinary authoring and ownership verification after exiting Play Mode.

## 0.31.0-preview.66

- Reuse deterministic orientation-noise corner vectors within each bounded terrain attribute worker. Adjacent field samples retain their original interpolation and quantization; no placement, texture layout or shader changes.

## 0.31.0-preview.65

- Store the incremental field material template as a normal sub-asset; exclude it from appearance editing by reference rather than hierarchy hide flags.
- Use the Unity 6 graphics format capability API when available and modern object lookup APIs on Unity 2022.3 and newer.

## 0.31.0-preview.64

- Directly address native terrain cells from coarse surface-field sample centres and evaluate their candidate faces in bounded worker batches. Preserve inclusive edge ordering and fall back to triangle traversal on fine or ambiguous grids.

## 0.31.0-preview.63

- Bulk-query interpolated heights for eligible terrain fields (one height query for a flat terrain), evaluate candidate coverage in bounded workers and avoid native normal queries for constant height neighbourhoods. Retain ordered placement writes and scalar fallback.

## 0.31.0-preview.62

- Prepare terrain surface attributes and BC block staging on bounded workers using captured source arrays. Preserve editor-thread terrain API calls, placement order and texture creation. Reuse terrain control-map sampling coordinates across layers.

## 0.31.0-preview.61

- Reuse verified packed surface fields across dispatch-only rebuilds. Preserve placement texture references and scene-save recovery; fully rebuild when placement or source data changes.

## 0.31.0-preview.60

- Reuse validated ownership across passive Inspector events; refresh on input, link changes and editor invalidation. Consolidate generated asset and material diagnostics in a single cached traversal.
- Avoid serializing placement and paint data to draw appearance previews. Cache pending-generation output validation on passive events, retaining validation on input and invalidation. Index material properties and memoize keyword queries within each draw.
- Cache Scene view bounds target references and read live bounds when drawing. Avoid redundant Scene view repaints when stopping an already idle brush.

## 0.31.0-preview.59

- Avoid GlobalObjectId lookups when displaying an unbuilt grass component, reuse scene-open state within the Inspector GUI pass, and bypass passive Scene view callbacks when no authoring tool is enabled. Add profiling markers for Inspector GUI, ownership resolution and active Scene tools.
- Preserve output diagnostics for standalone generated data and batch the fallback picking scan.

## 0.31.0-preview.58

- Cache Inspector recipe/status and source-count diagnostics with change invalidation and bounded refresh; resolve the owned patch once per GUI event instead of per label. Add profiler markers for these diagnostics.
- Register newly built carriers immediately for selection suppression. Add explicit Scene-view-only Hide/Show built grass controls without changing generated materials, renderer enabled state, or runtime output.

## 0.31.0-preview.57

- Analyze native terrain snapshots by row bands, reusing horizontal-cell geometry and bounded editor-side parallel work. Preserve full source fingerprinting and placement traversal.

## 0.31.0-preview.56

- Restore the species preset inspector and eliminate the duplicate grass patch inspector override introduced by the source split.

## 0.31.0-preview.55

- Suppress Scene view picking and selection highlighting on procedural carrier meshes without altering rendering.
- Reject masked, zero-weight and duplicate field samples before evaluating surface shading attributes; remove per-triangle capturing delegates.
- Report evaluated and skipped raster attribute samples in the bake log.

## 0.31.0-preview.54

- Adopt the MIT License and retain third-party attribution.
- Prepare a privacy-reviewed development history while preserving branches, tags and engineering evidence.
- Update historical comparison tools and references for the relocated repository.
- No changes to renderer behaviour or generated data formats.

## 0.31.0-preview.53

- Relocate the UPM package to the repository root, preserving existing asset and assembly identities.
- Organize authoring, baking, placement, dispatch, lighting and plant sources by responsibility.
- Share forward and shadow geometry programs; keep the handwritten ShaderLab passes.
- Separate optional generation tools and historical validation evidence from user documentation.
- No intentional changes to placement, rendering or baked data formats.

## 0.31.0-preview.52

- Allocate sparse field raster staging on demand, with dense fallback.
- Preserve occupied tile ordering, placement identities and inherited lightmap coordinates.

Earlier development changes and comparison evidence are retained in Git history and `Validation~`.

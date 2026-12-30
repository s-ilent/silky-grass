# Changelog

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

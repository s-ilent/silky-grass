# Terrain authoring — 0.31.0-preview.13

Implemented native TerrainData placement with height/normal sampling, holes, slope filtering, layer-weight density filtering, approximate diffuse colour inheritance, source fingerprints, collider-free grid brush picking, and support for mixed terrain/mesh sources in both authoring workflows. No shader or renderer data-format change.

## Validation

All 19 `Checks~/check_*.py` scripts passed in the supplied source checkout (offline CPU/reference and source-contract checks). `git diff --check` passed. Three new Unity EditMode tests in GrassAuthoringLifecycleTests cover mixed-source bake/preview and reload, height/hole/slope fingerprint and collider-free brush behaviour, and painted layer weights and diffuse colour. They were added but not executed: Unity Editor is not installed in this environment. Existing Unity XML results are historical and do not establish validation of this revision.

## Remaining editor acceptance

Run the three terrain tests and the complete EditMode suite on Unity 2022.3 with a graphics backend. Test a sculpted terrain with a steep edge, holes and two layers, then inspect root contact at several terrain LODs, layer transitions, brush picking, rebuild after sculpting, and mixed source output. Measure analysis/bake times for large terrain assets; source snapshots are full resolution. Terrain brush and slope classification use full-resolution heightfield triangles; root placement uses Unity's interpolated height. Terrain layer colour is an approximation of diffuse texture blending, not a custom shader evaluation. The existing grass shader and runtime data formats are unchanged. No claim of measured VR runtime performance or successful SDK upload is made.

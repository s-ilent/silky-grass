# Performance and validation

Silky Grass has two different kinds of evidence: measured Unity desktop benchmarks from an earlier renderer revision and current offline/modelled comparisons. They should not be treated as interchangeable.

## Measured desktop baseline

The historical measurements are from a single desktop test configuration; identifying hardware details are omitted.

On this earlier explicit-root renderer, the camera-relative backend averaged 0.090 ms of main-thread delta and 0.110 ms of GPU whole-frame delta across the six workloads. The conventional instanced comparison backend averaged 0.842 ms and 0.180 ms respectively. In a dense-field RenderDoc capture the camera-relative path submitted 38 grass draws (1,575,752 triangles) against 259 draws (126,896 triangles) for native instancing.

These results illustrate a deliberate trade-off: substantially fewer draw submissions can be preferable even when more geometry is submitted. They do **not** predict timings on other GPUs or prove the current surface-field implementation is faster.

The measured report and underlying data are in [Validation~/benchmarks](../Validation~/benchmarks/PERFORMANCE_REPORT.md).

## Current procedural placement

The current production path prioritises camera-relative indexed carriers, compact surface fields, triangle records for unsupported surface layouts and reuse of immutable compatible carrier meshes. It does not depend on conventional GPU instancing.

Sparse texture storage illustrates why the placement representation matters. For a 600×600 m logical field with 0.5 m cells, the modelled base field texture payload is:

| Planting distribution | Dense field | Sparse atlas |
|---|---:|---:|
| Four isolated 32 m square beds | 8.93 MiB | 0.11 MiB |
| Four isolated 128 m square fields | 8.93 MiB | 1.64 MiB |
| 8 m perimeter verge | 8.93 MiB | 0.52 MiB |
| Full field | 8.93 MiB | 8.93 MiB |

These are modelled texture payloads using BC5/RG16/BC7/BC1. They exclude carrier meshes, paint, mixture weights, lightmap address data, serialized overhead and bundle compression. Dense fields retain the normal shader path; sparse atlases add a lookup. Texture savings do not themselves mean fewer submitted vertices or faster frame times.

The development evidence is recorded in [Validation](../Validation~/README.md).

## What to measure on your own scene

1. Keep scene, camera, quality settings and lighting unchanged; record a grass-disabled baseline.
2. Enable the grass and measure CPU main/render thread and GPU frame time.
3. Separate grass draw submissions and shadow passes from unrelated scene draws. Submitted indices are not hardware vertex-shader invocation counts.
4. Vary density, distances, species geometry and cast shadows independently.
5. Save the scene and measure the actual built world bundle. Editor asset size and modelled texture payload are not upload size.
6. Repeat for desktop and headset views on representative hardware.

## Preview status

Standalone desktop results and offline compiler/reference checks exist, but current real-world VRChat build and stereo/mirror behaviour, frame timings, upload size and interactive/Light Volumes runtime behaviour need further qualification. No universal frame-rate or bundle-size promise is made.

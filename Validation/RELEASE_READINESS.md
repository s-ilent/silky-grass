# World Grass v0.30.1 — release readiness assessment

## Verdict

**Core renderer: strong validation progress, but not yet sign-off-ready for a public release under the original acceptance criteria.**

The renderer compiles, bakes, renders and performs consistently in a clean Unity 2022.3 Built-in RP desktop project on the tested NVIDIA GPU. Two concrete implementation/packaging defects were found and fixed: missing stable package `.meta` files and near-black blades in the mixed-precision path. The supplied visual stations and six-workload/four-backend benchmark matrix now have real Unity evidence. However, the VRChat build/upload/in-client/headset gates were not completed (world build was explicitly skipped when the user withdrew authorization), and there is no validation on a second GPU, lower-end hardware, real stereo or a real VRChat client session.

## Issue classification

| ID | Classification | Status | Summary |
|---|---|---|---|
| I-01 | Significant packaging defect | **Fixed in da07084** | Archive omitted 38 Unity `.meta` files for package scripts, shaders, asmdefs, folders and notices. Unity hid this by regenerating GUIDs on import, but GUID stability was not guaranteed across installs. All package metas and test metas are committed. |
| I-02 | Release blocker when mixed precision is used; significant defect overall | **Fixed in 1de21b5** | `WG_MIXED_PRECISION` rendered blade geometry near-black at every world offset including 0 m on Unity 2022.3 D3D11. Chained `min16float` tint arithmetic was the trigger. Tint factors now evaluate in FP32 before one mixed-precision cast. GPU regression test shows FP32/mixed/mixed-relative brightness ratio 1.000. |
| I-03 | Significant optional-sample packaging defect | **Fixed in 45e3b44** | The Interactive Grass sample shipped `WorldGrassInteraction.cs` without its paired `UdonSharpProgramAsset`. Adding the component through UdonSharp 3.10.4 failed until the paired asset was created. The paired asset and stable metas are now included with the sample. |
| I-04 | Minor documentation staleness | **Fixed in docs** | `EditorAcceptance.md` still carried a 0.29.0 title and several validation docs said tests had never run in Unity. Updated to reflect executed tests and remaining gates. |
| I-05 | Minor visual/artistic limitation | **Open, non-blocking** | At the supplied sun/camera geometry, specular highlights are very subtle (max +11/255, 0.62% pixels >2/255). They are not unstable or blown out, and disabling specular gave no measurable speedup; treating specular as a major visual selling point requires further grazing-angle/art validation. |
| I-06 | Compatibility caveat (optional integration) | **Open / documented** | Upstream VRC Light Volumes 3.0.1 Udon scripts require `VRCCameraSettings`; VRCSDK 3.7.5 lacks it, while VRCSDK 3.10.4 compiles with 0 UdonSharp errors. Document compatible SDK floor in optional setup guidance. |
| I-07 | Validation gap / release gate | **Open** | No VRChat scene build, upload, in-client desktop run, stereo/VR headset run, mirror/secondary-camera validation, multiplayer interaction or vehicle-contact test was performed. World build was explicitly revoked by the user; no VRChat upload credentials or headset session were supplied. Do not claim these pass. |
| I-08 | Validation gap | **Open** | Benchmarks cover one GPU/CPU at 1600x900 Gamma with one Unity 2022.3 version. Lower-end hardware, different resolutions, Linear color space, HDRP/URP (out of scope) and real long sessions were not measured. |
| I-09 | Coverage gap / future work | **Open, out of scope** | Brush painting, masks/exclusion volumes, live preview, canonical recipe persistence, new plant families, flowers/seed heads, terrain integration and further BRDF work were not implemented or tested. Root/canopy evidence is limited to supplied samples. |

## What is established

- Clean Unity 2022.3.22f1 import/compile, 164/164 offline checks, 6/6 original Edit Mode lifecycle tests, 3/3 baseline scene reference tests, 9/9 extended authoring/lifecycle tests and the new GPU mixed-precision regression all pass after fixes.
- Real built-in RP renders cover all nine Test Range stations and 44 supplied cameras, with extra same-patch lighting/precision sweeps, 48-frame LOD sweeps, same-strip canopy A/B and 60-frame Play Mode wind-shelter sequences.
- Real standalone Windows players cover 6 workloads x 4 backends x 4 precision configurations (24 runs, 10,800 timing records each), plus targeted lighting-feature runs. RenderDoc captures quantify actual grass draw submissions and submitted indexed geometry for all four backends and all six workloads.
- No release blocker is known in the pure renderer path itself on the tested configuration. The remaining sign-off blockers are missing target-platform/runtime verification and hardware breadth, not a known unresolved rendering crash or visible regression.

## Required before public sign-off

1. Build and run a VRChat test world through the authorized SDK path, verify authoring-component stripping, retained generated assets and rendering on desktop, then in stereo/VR with mirrors and secondary cameras (only with explicit user authorization).
2. Verify optional UdonSharp player/vehicle interaction in a real VRChat client on at least one PC and one headset target; check Light Volumes runtime visuals against actual upstream volume data.
3. Repeat the benchmark matrix on representative lower-end and AMD GPUs at target resolutions; confirm memory/asset budgets and choose any platform-specific defaults.
4. Re-check the subtle specular response and aggregate canopy in a production-like open scene with an art owner.
5. Review and adopt the compatibility note for upstream Light Volumes / VRCSDK versions, and remove/ignore the temporary validation harness appropriately when publishing the package.

## Evidence index

- [Test ledger](TEST_LEDGER.md)
- [Visual assessment](visuals/test-range/ASSESSMENT.md) and rendered references under [Validation/visuals/test-range](visuals/test-range)
- [Standalone performance report](benchmarks/PERFORMANCE_REPORT.md), [summary_all.csv](benchmarks/summary_all.csv), [renderdocs_metrics.csv](benchmarks/renderdocs_metrics.csv), and raw per-run CSVs under [Validation/benchmarks](benchmarks)
- [Recommended production defaults](PRODUCTION_DEFAULTS.md)
- [VRChat compile/integration probe output](vrchat_validation.txt)

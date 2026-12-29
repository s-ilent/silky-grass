# Preview.39 review fixes — vertex compilation checks

22 extracted vertex programs compiled via DXC/SPIR-V and AMD LLPC for gfx1100, gfx1151 and gfx1201. All 66 native runs succeeded without scratch spills. The harness uses simplified Unity interfaces and promotes half to float. These are static cost weights, not GPU timings or native Unity compilation. Preview.38 comparison uses only matching jobs from its archived result.

From the repository root, run `python Validation/benchmarks/review-fixes/harness/run.py Packages/com.silent.silky-grass/Shaders /path/to/rga-min` with cost lab v13. Outputs are written alongside the harness.

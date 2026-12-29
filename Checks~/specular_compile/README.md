Standalone compiler reproduction (not Unity). Requires the previously supplied RGA minimal Linux bundle, Python 3, and upstream VRC Light Volumes 3.0.1. Put LightVolumes.cginc and LightVolumesBuildConfig.cginc in `upstream/` beside this README (not distributed here). Run:

    python 'Checks~/specular_compile/run.py' --tools /path/to/rga-min/tools --baseline /path/to/SilkyGrass-0.25.0.zip --out specular-analysis --jobs 4

Omit --baseline to compile only the current source. The output includes ISA, SPIR-V, liveness, report JSON and CSV. The Unity shim models mono directional light, SH and a world-shadow coordinate with uniform stand-in attenuation; not actual Unity stereo, fog or shadow sampling. Native FP16 enabled for the mixed + relative paths. Upstream light stripping restricts the LV configurations to voxel volumes. See rga_specular.csv for the checked matrix.

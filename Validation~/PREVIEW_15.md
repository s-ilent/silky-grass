# Preview 15 — lavender morphology

Baseline `01b30bd`. The original source placed successive opposite leaf pairs at the same azimuth. The final morphology pass rotates successive nodes by 90°, varies initial shoot phase, internode spacing, leaf length and rise, and attaches each leaf root to its own LOD's interpolated stem centerline. Lower LOD stems are coarser, so attachment positions differ slightly across LODs; the directions and node-height fractions match. No extra geometry, shader or runtime code.

- All 18/18/12 leaves retained in LOD 0/1/2; 579/306/168 vertices and 744/336/174 triangles unchanged. Non-leaf vertex attributes, all colours and all indices exactly unchanged against the preview 14 asset.
- Regression checks measure shared roots, opposite horizontal leaf directions, perpendicular successive node axes, attachment to stem centerline, and matching directions across LODs. All 215 offline tests passed.
- The morphology pass replayed from the original preview 14 asset reproduces the shipped geometry. Compaction, simplification and morphology steps accept the final asset unchanged. Full original generator replay remains untested (upstream dependencies not included).
- `python Tools/FlowerLibrary/compare_lavender.py lavender-morphology.png` makes a matching-scale CPU preview of the before/after near LOD from three angles. Not a Unity capture or a GPU performance measurement.
- Unity import, wind and VR testing remain outstanding. Existing GUID and asset path preserved.

# Preview.24 — inherited ground lightmaps

Baseline: 6935bb9 (preview.23).

- Optional HDR irradiance stored separately from albedo, using RGBAHalf. Alpha 0 means unavailable; 1 means valid; 2 means valid with a known subtractive mixed main directional light. Pure black is valid lighting.
- Native desktop HDR atlas sampling via a GPU blit and readback without importer changes. Mesh UV2 is interpolated on the source triangle, then transformed to atlas UV. Terrain uses normalized UV. Directional decode uses source-surface normal. Source fingerprint includes atlas references/content hashes and atlas transform.
- Explicit roots, field samples and triangle record IDs index separate illumination textures. Extra forward texture loads only on materials with inherited data. Full replacement Light Volumes skip this load. No generated caster shader changes. Existing tint, LOD, geometry, and specular remain intact when the feature is absent.
- Subtractive lighting suppression is conservative: only one eligible live directional light with baked mixed/subtractive metadata. This does not fully reproduce Unity mixed-light shadowmask or multi-light semantics. Realtime specular is not in the baked diffuse map and is retained. The aggregate canopy remains unsupported.
- Source snapshots use the existing surface texture size cap. The default field resolution and point sampling limit lighting fidelity; triangle attributes are sampled at the centroid, with a maximum 1 m edge for lightmapped surfaces. RGBM/dLDR and unknown custom encodings fall back rather than assuming native HDR.
- Optional data costs 8 bytes/sample or record. At 25 cm spacing on a 361,196 m² approximately square field that adds ~44.1 MiB; no data is allocated when all sampled lightmaps are missing. No terrain material changes or menu entries.

Validation: all 32 offline check scripts passed across sequential runs. New check_ground_lightmap.py covers HDR half precision, valid black vs missing, UV scale/offset, directional response, LV precedence and shader/data source contracts. Historical disabled shader comparisons pass. Generated shadow passes match byte-for-byte. Three parameterized Unity HDR bake/removal regression cases and a directional sampling case added; Unity not installed here, so no shader compilation or visual/GPU/VR claim.

Manual acceptance: test a native HDR lightmapped terrain mesh with bright and shadowed sections; build grass with/without LV; compare ground-to-grass transition. Re-bake lighting and rebuild the grass. Test native terrain, dark samples, directional maps, two stacked surfaces, and no-lightmap scenes. Compare GPU costs with and without inheritance. Do not close WG-18 until tested.

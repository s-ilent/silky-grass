# Preview.26 — Independent vegetation reflectance

Reverts the surface roughness inheritance added in preview.25. Vegetation is a distinct material from its substrate, including at distance. Removes the roughness payload, optional texture fetch and keyword; preserves filtered vegetation specular, ground colour, ambient occlusion and baked lightmap inheritance. No new settings. Rebuild preview.25 assets to remove obsolete generated texture data.

Validation: all 32 offline check scripts passed. All production shader, runtime and editor source files match preview.24 exactly. Unity compilation and live VR validation not performed.

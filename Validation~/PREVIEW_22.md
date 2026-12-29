# Preview.22 — specular filtering experiment (WG-04)

Baseline: preview.21 (`b41238a`). No placement, geometry, terrain, shadow/depth, light volume sampling or diffuse/transmission changes. No change to existing material strength, roughness or enablement; filtered is the new shader property default. Refresh generated Light Volumes shaders via the existing generation command before testing those variants.

## Historical comparison (menu removed in preview.23)

The preview.22 menu exposed the following three modes. In preview.23 the menu is removed; the hidden material property `_SpecularModel` remains available for automated comparisons.

- A - Legacy: existing direct GGX, vertex sampled, original projected-detail heuristic and fade.
- B - Filtered (default): sign-stable blade/ground normal mixing, increasingly coherent at distance or subpixel width. The ground normal is the common proxy; does not add a clump attribute or a texture fetch. The same original GGX evaluator broadens the lobe; root darkening and baked AO now attenuate specular.
- C - Ground-aligned: full common ground normal with stronger minimum roughness broadening. Intended as a stylized comparison, not a claimed reproduction of BotW.

The historical comparison changed live materials without a rebake; a rebuild could restore saved appearance. Keep the specular toggle enabled and Highlight filtering at 1 for the initial comparison. Mode A ignores the new occlusion/filtering; mode B at filtering 0 retains the blade axis and original roughness, but still applies root/AO attenuation. C always uses the ground normal; roughness broadening follows the filtering setting. All modes keep the original far fade. Ground material reflectance inheritance remains WG-05; the source material and terrain are not edited.

## Test protocol

Compare identical cameras, sun angle, wind settings and time (pause animation or set wind speed to 0 for stills). At low sun angle (5–15°), inspect near blades, moving across middle LOD, and grass/ground boundary. Repeat on slopes and with shadows, mirrors, Light Volumes, and VR stereo. Capture slow camera motion and wind animation separately to evaluate sparkle. Record GPU time and vertex shader ISA/VGPRs for all three modes and specular disabled. Use identical density, placement and shadow configuration. The RGA compiler bundle was not present in this runtime. The benchmark selector is a uniform branch in the existing specular variant, not a separate keyword; report cost for the full shader, including potential branch/register cost.

## Validation

The CPU reference tests cover sign invariance, finite outputs, legacy equation parity, unresolved normal convergence, silhouette sign crossing and AO endpoints. Historical shader hash checks reverse only the marked specular revision; additional preview.21 hashes verify the projection against all four original forward shaders and shared lighting include. Shadow source regeneration must remain identical. Three Unity rendering regression cases were added for the three placement modes; Unity and VR were not available here. No raster image, measured GPU cost or visual sparkle reduction is claimed.

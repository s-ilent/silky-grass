# Preview.72 — thin-leaf optical split

The opt-in balanced shader now uses Transmission Strength as a 0–1 share of non-specular scattering. It is not an extra light. Pigment and transmission tint absorb channels; the remaining dielectric budget is approximated using a mean Fresnel reserve for indirect/ground-proxy lighting and incident-angle Schlick for resolved direct lighting. The broad transmitted component has an artistic floor of .35 of its forward peak. This is a bounded approximation, not a measured BRDF/BTDF or a claim of exact hemispherical GGX integration.

## Executed host checks

- 10,000 randomized double-precision SH comparisons against explicit weighted front/back expansions: max error 3.5527e-15. Normal reversal 0; white isotropic error 0; ground endpoint error 0.
- 10,000 randomized direct scattering cases: largest excess over the blended non-specular envelope 0; normal reversal error 0; no negative coefficients.
- Example normalized direct coefficients (resolved leaf, |cos incident|=.8, wrap .35, specular strength .8, front reflection vs aligned backlight, before albedo/tint/shadow):
  
| Transmission share | Front reflection | Back transmission |
|---:|---:|---:|
| 0.00 | 0.6547 | 0.0000 |
| 0.25 | 0.4910 | 0.1637 |
| 0.50 | 0.3273 | 0.3273 |
| 0.75 | 0.1637 | 0.4910 |
| 1.00 | 0.0000 | 0.6547 |

The shader retains six SH dot products plus extra basis arithmetic, and the existing Light Volumes ground/front/back evaluations. No new texture read, interpolator, draw call or shadow caster changes; the energy-balance keyword now specializes both forward stages for transmission tint and the optional fine-detail midrib. The latter attenuates direct transmission only, not the separately evaluated indirect SH. The ground-normal proxy, inherited lightmaps and artistic shadow attenuation remain approximations.

## Not executed

Actual Unity import, rendering regression, VRChat stereo validation and GPU timing were not available. The repository numerical regression and Unity rendering fixture are included for future repeatable execution. The host double-precision oracle is not an HLSL or half-precision execution test.

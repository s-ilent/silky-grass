# Preview.73 — raster-footprint filtered blade detail

The previous nominal projection estimate did not describe the local raster width at a tapered/foreshortened blade or at a different render scale. The optional fragment detail now uses one derivative footprint of its existing signed side coordinate, in addition to the unchanged stereo-stable vertex fade. Narrow triangular profiles fade toward their cross-section means (1/16); the two lateral veins only emerge beyond a local width of 32 pixels. All modulation fades to identity by four local pixels. These thresholds are conservative authoring choices, not measured VR display requirements.

The central midrib absorption and tint share a single filtered profile. No additional texture access, varying, shader keyword, draw or shadow work. The detail-on near fragment performs more arithmetic and a derivative pair; exact GPU cost is unknown. Native/baked mixed-LOD materials retain their existing keyword policy. Lighting is unchanged when detail is disabled.

## Executed host numerical checks

- 13364 width/position/strength combinations: factors stay in [0,1], exact normal-coordinate symmetry and identity at zero strength or <=4 pixels.
- Seven derivative-width cases, 8192 midpoint samples each: maximum error of filtered narrow-feature means 1.1782e-14.
- 256 uniformly spaced subpixel phases per integer-width strip, at unit incoming detail strength. Table gives standard deviation of mean cross-blade factor; this is a 1D sampling model, not temporal GPU data. Large local widths intentionally expose new lateral detail, so not every wide-strip value is lower.

| Local width (px) | Prior tint SD | New tint SD | Prior transmission SD | New transmission SD |
|---:|---:|---:|---:|---:|
| 3 | 1.777e-2 | 0.000e+0 | 1.998e-2 | 0.000e+0 |
| 4 | 4.531e-3 | 0.000e+0 | 1.614e-2 | 0.000e+0 |
| 6 | 5.265e-3 | 1.039e-4 | 1.102e-2 | 8.882e-16 |
| 8 | 3.874e-3 | 2.007e-4 | 7.217e-3 | 1.776e-15 |
| 10 | 1.801e-3 | 1.541e-4 | 3.969e-3 | 6.237e-4 |
| 12 | 8.387e-4 | 3.055e-4 | 1.793e-3 | 7.220e-4 |
| 16 | 3.010e-5 | 3.010e-5 | 4.574e-15 | 4.984e-15 |
| 24 | 3.882e-4 | 3.745e-4 | 8.019e-4 | 7.744e-4 |
| 32 | 4.154e-6 | 4.154e-6 | 4.597e-15 | 4.597e-15 |
| 48 | 1.755e-6 | 1.022e-4 | 4.540e-15 | 4.540e-15 |
| 64 | 7.414e-7 | 7.414e-7 | 4.574e-15 | 4.574e-15 |

Unity shader compilation, actual rendered close-up/distance images, MSAA/stereo behaviour, and GPU performance remain unverified. Numerical checks are independent host equations and the repository Python test is supplied for repeatability.

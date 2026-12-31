# Preview.74 — rough-surface reflection budget

Preview.72 used smooth-interface Schlick Fresnel at the geometric blade normal to reserve diffuse/transmitted energy. At grazing incidence this could reserve almost 100% even on rough grass, and the reserve did not follow the filtered normal and roughness used for the actual visible specular lobe.

The new opt-in budget estimates directional hemispherical reflectance of the existing single-scatter GGX shader. It does not replace or brighten the visible specular lobe. The estimate is evaluated using the existing effective perceptual roughness and either-side incidence of the filtered specular normal, multiplied by the existing specular strength and lobe fade. Occlusion absorbs rather than reallocates reflection. The cosine-weighted mean controls the indirect reserve. The canopy and specular-disabled variants retain a reserve of 1 (no specular allocation). No additional texture, varying, runtime component or draw.

## Numerical derivation and executed evidence

NDF importance quadrature in Python/NumPy/SciPy, integrating the exact D, fast correlated visibility, F0=.04 Schlick and visibility denominator clamp used in GrassSpecular. Sample h using the GGX inverse CDF and evaluate v=reflect(-l,h); invalid lower-hemisphere reflections contribute zero. Under p(h)=D*NoH, the solid-angle Jacobian is 4*LoH, and the integrand simplifies to 4*V*F*NoV*LoH/NoH. At incidence zero this is a limiting directional-albedo calculation, not a nonzero incident flux.

Training grid: 31 roughness values .4–1, 81 incidence cosines 0–1, 180-point Gauss-Legendre CDF quadrature and 360 azimuth midpoints. Fit the rational function in GrassGGXDirectionalAlbedo by nonlinear least squares, weighting near-grazing residuals by 1+2 exp(-20 mu). The quadratic mean fit uses trapezoidal cosine-weighted integration of the training grid.

Independent shifted/near-grazing validation: 32 roughness values (.4, .41–.99 in .02 increments, 1), 85 incidence values (0, .001, .003, .007, 80 midpoint cosines, 1), 256 CDF quadrature nodes and 512 azimuth samples. 2,720 cases. Unbiased fit error: min -0.009563, max +0.014264, RMS 0.002272. Adding .011 yields observed over-reservation +0.001437 to +0.025264; this is not a mathematical upper bound beyond the sampled grid. Mean fit with .001 margin: observed error +0.000793 to +0.001184 against the training mean integral.

Example: roughness .6, incidence cosine .05, full-strength specular. Smooth Schlick reserve for reflection = .78283; GGX reference = .13132; fitted conservative reflection allocation = .14437. Remaining budget increases from .21717 to .85563 before the existing diffuse/transmission angular response.

The fit approximates the single-scatter lobe, not multiple scattering, and the full shader still uses artistic wrap, normal blending, albedo/tint, inherited lightmaps and shadow override. Strict energy conservation of the combined shader is not established. No new texture or varying, but the balanced vertex variant adds arithmetic and a reciprocal. Legacy specular expression is unchanged. Real shader instruction count and GPU timings are not measured.

## Remaining verification

The committed standard-library quadrature regression is intended as a repeatable lower-resolution check. Unity compilation and rendering, optional Light Volumes integration, stereo/VR profiling, and visual assessment of the canopy transition have not been executed in this host.

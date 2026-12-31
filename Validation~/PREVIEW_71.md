# Preview.71 — balanced probe directionality

## Executed in the host

- Double-precision numerical oracle: 10,000 random signed SH coefficient sets, normal pairs and blend weights; maximum absolute error 3.5527e-15 against three independent SH expansions. Blade-normal reversal error 0; ground endpoint error 0.
- 25 analytic wrap-mean and 243 direct diffuse/transmission budget cases passed.
- Source inspection: six RGB SH coefficient dots, no extra texture access or extra ShadeSH9 evaluation in the new helper. The optimized basis represents one linear combination before clamping and gamma conversion.

## Not executed

The Unity Editor, actual shader compilation, rendering comparisons, GPU instruction counts and VR headset tests were not available in the host. The added Python check and paired-field Unity regression are included for repeatable testing; the host oracle above is independent of Python and does not substitute for shader execution.

The change is restricted to the experimental energy-balanced variant. It does not rebake or modify incident probes, enable LPPV, scale illumination by sun intensity, or change the inherited lightmap data. L2 is retained (not an isotropic ambient approximation). It is a symmetric thin-leaf approximation, not a measured BTDF. Artistic ambient gain and shadow bypass remain nonphysical by choice.

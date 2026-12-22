#ifndef WG_LIGHTING
#define WG_LIGHTING
// GrassCommon (and therefore UnityCG) must precede this include.
#if defined(WG_LIGHT_VOLUMES)
float _LVInfluence, _LVSampleHeight, _LVBladeDirectionality, _LVMode;
#endif

// Adapted from Crispy Foliage, FoliageUtils.hlsl:getSubsurfaceScatteringLight
// Copyright (c) 2021 s-ilent, MIT. See Third Party Notices/Crispy Foliage.txt.
#if defined(WG_TRANSMISSION)
float _TransmissionStrength, _TransmissionDistortion, _TransmissionPower, _TransmissionShadowStrength;
float4 _TransmissionColor;
float3 GrassTransmissionView(float3 perspectiveView)
{
    // Unity's view matrix row 2 points toward the camera (view-space forward is -Z).
    return unity_OrthoParams.w > .5 ? UNITY_MATRIX_V[2].xyz : perspectiveView;
}
float GrassTransmission(float3 viewDir, float3 lightDir, float3 normal, float detail)
{
    // Distort towards the viewing hemisphere; the sign of an opaque two-sided
    // procedural blade's arbitrary width axis must not affect its transmission.
    // Equivalent to dot(V, -(L - distortion*Nf)), with Nf facing the viewer.
    float phase=saturate(-dot(viewDir,lightDir)
        +saturate(_TransmissionDistortion)*saturate(detail)*abs(dot(viewDir,normal)));
    return saturate(_TransmissionStrength)*pow(phase,clamp(_TransmissionPower,.1,10));
}
#endif

// Legacy SH is deliberately unchanged for disabled / unavailable Light Volumes.
// Full mode replaces probe lighting; additive mode preserves it. The grass
// ForwardBase direct light and Unity shadow attenuation are handled separately.
float3 GrassAmbient(float3 root, float height, float3 groundNormal,
                    float3 bladeNormal, float detail, float ao)
{
    float3 probe = max(0, ShadeSH9(half4(groundNormal,1)));
    float3 irradiance = probe;
    #if defined(WG_LIGHT_VOLUMES)
    float influence = saturate(_LVInfluence);
    UNITY_BRANCH if (influence > 0 && LightVolumesEnabled() > 0)
    {
        // Same stable world-space sample for every vertex of a blade / canopy.
        // Raise the sample slightly to avoid sampling inside the planting mesh.
        float3 samplePosition = root + float3(0, max(0,height)*saturate(_LVSampleHeight), 0);
        float3 L0, L1r, L1g, L1b;
        // No extra point-light normal shaping: use the shared vegetation
        // response below instead, including a two-sided blade response.
        // KeywordEnum specializes the sampling API. Keywordless legacy materials
        // retain the dynamic mode; no external library internals are used.
        #if defined(_LVMODE_ADDITIVEONLY)
        const bool additiveMode = true;
        #elif defined(_LVMODE_REPLACEAMBIENT)
        const bool additiveMode = false;
        #else
        bool additiveMode = _LVMode > .5;
        #endif
        UNITY_BRANCH if (additiveMode)
            LightVolumeAdditiveSH(samplePosition,L0,L1r,L1g,L1b,0,groundNormal,0);
        else
            LightVolumeSH(samplePosition,L0,L1r,L1g,L1b,0,groundNormal,0);
        float3 volume = max(0,LightVolumeEvaluate(groundNormal,L0,L1r,L1g,L1b));
        float directionality = saturate(_LVBladeDirectionality)*saturate(detail);
        UNITY_BRANCH if (directionality > 0)
        {
            // Symmetric two-sided approximation, not energy-conserving BTDF.
            float3 front = LightVolumeEvaluate(bladeNormal,L0,L1r,L1g,L1b);
            float3 back = LightVolumeEvaluate(-bladeNormal,L0,L1r,L1g,L1b);
            volume = lerp(volume,max(0,max(front,back)),directionality);
        }
        irradiance = additiveMode ? probe + volume*influence : lerp(probe,volume,influence);
    }
    #endif
    return irradiance*_Ambient*lerp(1,ao,saturate(_BakedAOInfluence));
}
#endif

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

#if defined(WG_SPECULAR)
// Adapted from Crispy Foliage's F_Schlick, D_GGX and V_SmithGGXCorrelatedFast.
// Use FP32 for the small GGX denominator and half-vector normalization even in mixed mode.
float _SpecularStrength, _SpecularRoughness, _SpecularFiltering;
float3 GrassSpecularView(float3 world)
{
    float3 v=_WorldSpaceCameraPos-world;
    return unity_OrthoParams.w>.5 ? UNITY_MATRIX_V[2].xyz : v*rsqrt(max(dot(v,v),1e-8));
}
// WG_GROUND_REFLECTANCE_SHARED_BEGIN
#if defined(WG_GROUND_REFLECTANCE)
Texture2D<float> _GroundReflectance;
float _GroundReflectanceWidth;
float GrassLoadGroundReflectance(uint index)
{
    uint w=(uint)_GroundReflectanceWidth;
    return _GroundReflectance.Load(int3(index%w,index/w,0));
}
#endif
// WG_GROUND_REFLECTANCE_SHARED_END
float GrassSpecular(float3 v, float3 l, float3 n, float screenDetail, float distanceFade
    // WG_GROUND_REFLECTANCE_ARGS_BEGIN
    #if defined(WG_GROUND_REFLECTANCE)
    ,float inheritedRoughness
    #endif
    // WG_GROUND_REFLECTANCE_ARGS_END
    )
{
    // Face the viewing hemisphere. Reflection must not light the opposite side;
    // that is handled separately by transmission. Invariant to the authored normal sign.
    float nv=dot(n,v);
    n=(nv<0 || (nv==0 && dot(n,l)<0)) ? -n : n;
    float NoV=saturate(abs(nv)), NoL=saturate(dot(n,l));
    float3 hv=v+l;
    float3 h=hv*rsqrt(max(dot(hv,hv),1e-8));
    float NoH=saturate(dot(n,h)), VoH=saturate(dot(v,h));
    // Perceptual roughness floor bounds vertex-sampled peaks. Broaden the lobe
    // for subpixel blades, then remove it at the aggregate handoff. This is a
    // conservative projected-size heuristic, not derivative-based NDF filtering.
    float filter=saturate(_SpecularFiltering)*(1-saturate(screenDetail));
    float r=lerp(clamp(_SpecularRoughness,.4,1),1,filter);
    // WG_GROUND_REFLECTANCE_LOBE_BEGIN
    #if defined(WG_GROUND_REFLECTANCE)
    // 0 = unknown; [1,255] encode perceptual roughness [0,1].
    // Keep a conservative broadening floor even for glossy ground.
    if(inheritedRoughness>0)
    {
        float ground=clamp((inheritedRoughness*255-1)/254,.4,1);
        r=max(lerp(clamp(_SpecularRoughness,.4,1),ground,filter),lerp(.4,.85,filter));
    }
    #endif
    // WG_GROUND_REFLECTANCE_LOBE_END
    float a=r*r, a2=a*a;
    float denom=(1-NoH*NoH)+NoH*NoH*a2;
    float D=a2/(3.14159265*denom*denom);
    float V=.5/max(NoL*(NoV*(1-a)+a)+NoV*(NoL*(1-a)+a),1e-4);
    float f=1-VoH, f2=f*f;
    float F=.04+.96*f2*f2*f;
    // Untinted dielectric direct reflectance; artistic strength. Existing wrapped
    // diffuse is unchanged, so this is not a fully energy-conserving material BRDF.
    return D*V*F*NoL*saturate(_SpecularStrength)*saturate(distanceFade);
}
// WG_SPECULAR_FILTERED_BEGIN
// A/B/C benchmark selector, uniform per material. No additional keyword variants.
float _SpecularModel;
float GrassVegetationSpecular(float3 v, float3 l, float3 n, float3 ground,
                             float projectedWidth, float legacyScreenDetail,
                             float distanceToRoot, float fade, float ao, float bladeT
                             #if defined(WG_GROUND_REFLECTANCE)
                             ,float inheritedRoughness
                             #endif
                             )
{
    // The original lobe is deliberately retained as an exact comparison path.
    UNITY_BRANCH if (_SpecularModel < .5)
        return GrassSpecular(v,l,n,legacyScreenDetail,fade
            #if defined(WG_GROUND_REFLECTANCE)
            ,0
            #endif
            );

    // Independent of the density LOD toggle. Use the existing stereo-stable
    // nominal projected width; no derivatives or extra texture fetches.
    float unresolved=1-smoothstep(1,4,projectedWidth);
    float distant=smoothstep(_Distances.x*.35,max(_Distances.x*.35+.01,_Distances.y),distanceToRoot);
    float variance=max(unresolved,distant);
    float filter=saturate(_SpecularFiltering);
    // Orient both normal axes consistently before mixing. Suppress the blade
    // component continuously at its silhouette, where the sign flips.
    float nv=dot(n,v), gv=dot(ground,v);
    n=(nv<0 || (nv==0 && dot(n,l)<0)) ? -n : n;
    ground=(gv<0 || (gv==0 && dot(ground,l)<0)) ? -ground : ground;
    float retain=lerp(1,(1-variance)*smoothstep(0,.2,abs(nv)),filter);
    // C: purely terrain-aligned broad sheen, to isolate aggregate response.
    // B: detailed near normals converge to a common local ground normal.
    bool aggregate=_SpecularModel>1.5;
    retain=aggregate?0:retain;
    float3 blended=lerp(ground,n,retain);
    blended*=rsqrt(max(dot(blended,blended),1e-8));
    // Perceptual roughness is broadened by unresolved variation, with a small
    // baseline broadening for vertex-sampled highlights. The original control
    // still scales the amount of filtering inside GrassSpecular.
    float roughnessVariance=max(variance,aggregate?.65:.22);
    // Specular occlusion follows the root darkening and inherited AO rather
    // than tinting dielectric reflection by diffuse albedo.
    float root=1-saturate(bladeT);
    float occlusion=lerp(1,saturate(ao),saturate(_BakedAOInfluence))
                   *(1-saturate(_RootAO)*root*root);
    return GrassSpecular(v,l,blended,1-roughnessVariance,fade
        #if defined(WG_GROUND_REFLECTANCE)
        ,inheritedRoughness
        #endif
        )*occlusion;
}
// WG_SPECULAR_FILTERED_END
#endif

// WG_BAKED_LIGHT_SHARED_BEGIN
#if defined(WG_GROUND_LIGHTMAP)
Texture2D<float4> _GroundLightmap;
float _GroundLightmapWidth;
float4 GrassLoadGroundLightmap(uint index)
{
    // Full replacement Light Volumes need no inherited sample. Additive mode
    // deliberately uses the baked base, and partial replacement blends from it.
    #if defined(WG_LIGHT_VOLUMES)
    #if defined(_LVMODE_REPLACEAMBIENT)
    if(_LVInfluence>=1 && LightVolumesEnabled()>0)return 0;
    #elif !defined(_LVMODE_ADDITIVEONLY)
    if(_LVMode<=.5 && _LVInfluence>=1 && LightVolumesEnabled()>0)return 0;
    #endif
    #endif
    uint width=(uint)_GroundLightmapWidth;
    return _GroundLightmap.Load(int3(index%width,index/width,0));
}
#endif
// WG_BAKED_LIGHT_SHARED_END
// Legacy SH is deliberately unchanged for disabled / unavailable Light Volumes.
// Full mode replaces probe lighting; additive mode preserves it. The grass
// ForwardBase direct light and Unity shadow attenuation are handled separately.
float3 GrassAmbient(float3 root, float height, float3 groundNormal,
                    float3 bladeNormal, float detail, float ao
                    // WG_BAKED_LIGHT_ARGS_BEGIN
                    #if defined(WG_GROUND_LIGHTMAP)
                    ,float4 bakedLight,out float directScale
                    #endif
                    // WG_BAKED_LIGHT_ARGS_END
                    )
{
    float3 probe = max(0, ShadeSH9(half4(groundNormal,1)));
    // WG_BAKED_LIGHT_BASE_BEGIN
    #if defined(WG_GROUND_LIGHTMAP)
    if(bakedLight.a>.5)probe=bakedLight.rgb;
    // Subtractive maps already include diffuse from the mixed main light.
    // Keep view-dependent specular separate: it is not stored in a lightmap.
    directScale=bakedLight.a>1.5?0:1;
    #endif
    // WG_BAKED_LIGHT_BASE_END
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
        // WG_BAKED_LIGHT_LV_BEGIN
        #if defined(WG_GROUND_LIGHTMAP)
        if(!additiveMode)directScale=lerp(directScale,1,influence);
        #endif
        // WG_BAKED_LIGHT_LV_END
    }
    #endif
    return irradiance*_Ambient*lerp(1,ao,saturate(_BakedAOInfluence));
}
#endif

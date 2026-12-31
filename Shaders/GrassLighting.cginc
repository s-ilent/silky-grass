#ifndef SG_LIGHTING
#define SG_LIGHTING
// GrassCommon (and therefore UnityCG) must precede this include.
#if defined(SG_LIGHT_VOLUMES)
float _LVInfluence, _LVSampleHeight, _LVBladeDirectionality, _LVMode;
#endif

// Adapted from Crispy Foliage, FoliageUtils.hlsl:getSubsurfaceScatteringLight
// Copyright (c) 2021 s-ilent, MIT. See Third Party Notices/Crispy Foliage.txt.
#if defined(WG_TRANSMISSION)
float _TransmissionStrength, _TransmissionDistortion, _TransmissionPower, _TransmissionShadowStrength;
float4 _TransmissionColor;
float3 GrassTransmissionTint()
{
    #if defined(WG_ENERGY_BALANCED)
    return saturate(_TransmissionColor.rgb);
    #else
    return _TransmissionColor.rgb;
    #endif
}
#endif
#if defined(WG_TRANSMISSION) || defined(WG_ENERGY_BALANCED)
float3 GrassTransmissionView(float3 perspectiveView)
{
    // Unity's view matrix row 2 points toward the camera (view-space forward is -Z).
    return unity_OrthoParams.w > .5 ? UNITY_MATRIX_V[2].xyz : perspectiveView;
}
#endif
#if defined(WG_TRANSMISSION)
float GrassTransmission(float3 viewDir, float3 lightDir, float3 normal, float detail)
{
    // Distort towards the viewing hemisphere; the sign of an opaque two-sided
    // procedural blade's arbitrary width axis must not affect its transmission.
    // Equivalent to dot(V, -(L - distortion*Nf)), with Nf facing the viewer.
    float phase=saturate(-dot(viewDir,lightDir)
        +saturate(_TransmissionDistortion)*saturate(detail)*abs(dot(viewDir,normal)));
    #if defined(WG_ENERGY_BALANCED)
    // Broad transmitted diffuse plus a forward-scattering peak. The caller
    // supplies the incident irradiance and material transmission allocation.
    // Modulate, never add a second independent source of light.
    return lerp(.35,1,pow(phase,clamp(_TransmissionPower,.1,10)));
    #else
    return saturate(_TransmissionStrength)*pow(phase,clamp(_TransmissionPower,.1,10));
    #endif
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
#if defined(WG_ENERGY_BALANCED)
// Directional hemispherical albedo of our actual single-scatter GGX lobe
// (F0=.04, fast correlated visibility, the existing perceptual roughness).
// Fitted against NDF importance quadrature in Validation~/PREVIEW_74.md.
// Unlike smooth-interface Schlick, this does not reserve 100% of light
// at grazing incidence on a rough surface. The small .011 margin covers
// the observed fit undershoot; it is not a proof of a global upper bound.
float GrassGGXDirectionalAlbedo(float roughness,float incidence)
{
    float x=saturate((roughness-.4)*(1/.6));
    float mu=saturate(incidence),grazing=1-mu;
    float baseAlbedo=.039171+x*(-.033732+x*.010745);
    float denominator=(1+x*(2.537599+x*.690599))*(1+(3.895793+x*.220655)*mu);
    return saturate(baseAlbedo+.266154*grazing*grazing/denominator+.011);
}
float GrassGGXMeanAlbedo(float roughness)
{
    float x=saturate((roughness-.4)*(1/.6));
    // Cosine-weighted incident average of the same reference integral,
    // with .001 margin (not the average of the biased directional fit).
    return saturate(.0557573+x*(-.05277748+x*.01621233)+.001);
}
#endif
float GrassSpecular(float3 v, float3 l, float3 n, float screenDetail, float distanceFade
    #if defined(WG_ENERGY_BALANCED)
    ,out float2 leafReserve
    #endif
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
    #if defined(WG_ENERGY_BALANCED)
    // Compute the budget from the SAME filtered normal and roughness that
    // produce the visible sheen. Incidence uses either physical leaf face,
    // even when that face cannot reflect directly towards the camera.
    float scale=saturate(_SpecularStrength)*saturate(distanceFade);
    leafReserve=1-scale*float2(GrassGGXDirectionalAlbedo(r,abs(dot(n,l))),GrassGGXMeanAlbedo(r));
    #endif
    float a=r*r, a2=a*a;
    float denom=(1-NoH*NoH)+NoH*NoH*a2;
    float D=a2/(3.14159265*denom*denom);
    float V=.5/max(NoL*(NoV*(1-a)+a)+NoV*(NoL*(1-a)+a),1e-4);
    float f=1-VoH, f2=f*f;
    float F=.04+.96*f2*f2*f;
    // Untinted dielectric direct reflectance; leave the visible lobe itself
    // unchanged. The optional balanced path budgets its directional albedo.
    return D*V*F*NoL*saturate(_SpecularStrength)*saturate(distanceFade);
}
// SG_SPECULAR_FILTERED_BEGIN
// Production filtered vegetation response. Retire the unused A/B/C branches.
float GrassVegetationSpecular(float3 v, float3 l, float3 n, float3 ground,
                             float projectedWidth,
                             float distanceToRoot, float fade, float ao, float bladeT
                             #if defined(WG_ENERGY_BALANCED)
                             ,out float2 leafReserve
                             #endif
                             )
{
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
    // Detailed near normals converge to a common local ground normal.
    float3 blended=lerp(ground,n,retain);
    blended*=rsqrt(max(dot(blended,blended),1e-8));
    // Whole-plant meshes keep their existing organ-level filtering. Ribbon grass
    // already removes unresolved normal variation by converging to the aggregate
    // normal above. Driving roughness to 1 as well erases the coherent sheen.
    // Retain the existing near-blade vertex-sampling broadening at every LOD;
    // grass coverage already fades geometrically, so do not fade radiance twice.
    #if defined(WG_PLANT)
    float roughnessVariance=max(variance,.22);
    #else
    const float roughnessVariance=.22;
    fade=1;
    #endif
    // Specular occlusion follows the root darkening and inherited AO rather
    // than tinting dielectric reflection by diffuse albedo.
    float root=1-saturate(bladeT);
    float occlusion=lerp(1,saturate(ao),saturate(_BakedAOInfluence))
                   *(1-saturate(_RootAO)*root*root);
    // AO can absorb specular energy; do not reallocate occluded reflection
    // into an artificially brighter transmission lobe.
    return GrassSpecular(v,l,blended,1-roughnessVariance,fade
        #if defined(WG_ENERGY_BALANCED)
        ,leafReserve
        #endif
        )*occlusion;
}
// SG_SPECULAR_FILTERED_END
#endif

#if defined(WG_ENERGY_BALANCED)
// The strength is now a genuine split of non-specular scattering, not
// an additive intensity or an arbitrary 50% ceiling.
float GrassTransmissionShare()
{
    #if defined(WG_TRANSMISSION)
    return saturate(_TransmissionStrength);
    #else
    return 0;
    #endif
}
half3 GrassLeafTransmissionTint()
{
    #if defined(WG_TRANSMISSION)
    return GrassTransmissionTint();
    #else
    return 1;
    #endif
}
// Signed, continuous face orientation. Reversing the arbitrary authored
// normal reverses both this sign and the odd basis. At a silhouette, average
// the two faces rather than flip brightness discontinuously between VR eyes.
float GrassLeafFacing(float3 blade,float3 viewDir)
{
    return clamp(dot(blade,viewDir)*10,-1,1);
}
void GrassLeafWeights(half3 tint,out half3 evenWeight,out half3 oddWeight)
{
    half share=(half)GrassTransmissionShare();
    half3 transmitted=share*tint;
    half reflected=1-share;
    evenWeight=reflected+transmitted;
    oddWeight=reflected-transmitted;
}
// One RGB SH expansion, with per-channel reflection/transmission weights.
// L0/L2 receive R+T, L1 receives R-T on the viewer-facing blade; the
// unresolved/ground endpoint uses the total scattering weight R+T.
half3 GrassBalancedSceneProbe(half3 ground,half3 blade,half detail,half facing)
{
    half3 tint=GrassLeafTransmissionTint();
    #if defined(UNITY_COLORSPACE_GAMMA)
    tint=GammaToLinearSpace(tint);
    #endif
    half3 evenWeight,oddWeight;
    GrassLeafWeights(tint,evenWeight,oddWeight);
    half w=saturate(detail);
    half3 groundBasis=ground*(1-w);
    half3 bladeBasis=blade*(w*facing);
    half4 linearR=half4(groundBasis*evenWeight.r+bladeBasis*oddWeight.r,evenWeight.r);
    half4 linearG=half4(groundBasis*evenWeight.g+bladeBasis*oddWeight.g,evenWeight.g);
    half4 linearB=half4(groundBasis*evenWeight.b+bladeBasis*oddWeight.b,evenWeight.b);
    half4 quadraticBasis=lerp(ground.xyzz*ground.yzzx,blade.xyzz*blade.yzzx,w);
    half anisotropy=lerp(ground.x*ground.x-ground.y*ground.y,
                         blade.x*blade.x-blade.y*blade.y,w);
    half3 sh=half3(dot(unity_SHAr,linearR),dot(unity_SHAg,linearG),dot(unity_SHAb,linearB))
            +evenWeight*(half3(dot(unity_SHBr,quadraticBasis),dot(unity_SHBg,quadraticBasis),dot(unity_SHBb,quadraticBasis))
            +unity_SHC.rgb*anisotropy);
    sh=max(0,sh);
    #if defined(UNITY_COLORSPACE_GAMMA)
    sh=LinearToGammaSpace(sh);
    #endif
    return sh;
}
// Separate normalized ground and blade responses; split the visible blade
// into front reflection and back transmission. Their angular means remain
// bounded under wrap. Blend toward the shared ground proxy as detail fades.
float2 GrassBalancedDirect(float groundCos,float bladeCos,float detail,float facing,float nonSpecular)
{
    float w=saturate(detail),wrap=saturate(_Wrap);
    float ground=(saturate(groundCos)+wrap)/(1+4*wrap);
    float blade=(saturate(abs(bladeCos))+wrap)/(1+2*wrap);
    float front=.5+.5*facing*clamp(bladeCos*10,-1,1);
    float share=GrassTransmissionShare();
    // Direct reserve already follows the filtered specular response. Do not
    // use a second, independently fading smooth-interface Fresnel estimate.
    float common=ground*nonSpecular;
    float resolved=blade*nonSpecular;
    return float2((1-share)*lerp(common,resolved*front,w),
                        share*lerp(common,resolved*(1-front),w));
}
#endif

// Optional optical blade detail. Contrast only, never an emissive term or
// additional BRDF lobe. The central ridge is brighter relative to its flanks.
#if defined(WG_BLADE_DETAIL)
float _BladeDetail;
float _FieldPairBladeDetail;
half2 GrassBladeDetailVertex(float side,float t,float projected,float facing,float d,uint lod,float strength)
{
    // Independent of projected-density controls. Use nominal (not width-
    // compensated) width, stereo-stable view, and fade before the near LOD ends.
    float fade=smoothstep(5,14,projected*saturate(facing))
        *(1-smoothstep(_Distances.x*.45,_Distances.x*.9,d))
        *(1-smoothstep(.65,.95,t));
    return half2(side,lod==0u?saturate(strength)*fade:0);
}
// Fragment-only optical contrast. The nominal vertex fade handles distance
// and LOD; the actual raster footprint also handles taper, foreshortening,
// dynamic resolution and each rendering eye. Derive it from the signed
// coordinate BEFORE abs(), which would fold a quad crossing the midrib.
half2 GrassBladeDetailFactors(half2 detail)
{
    float footprint=fwidth((float)detail.x);
    half x=abs(detail.x);
    // Full blade coordinate spans [-1,1]. Suppress even the broad contrast
    // at <=4 local pixels, independent of the nominal vertex width.
    half strength=detail.y*(1-smoothstep(.125,.5,footprint));
    // Fade unresolved narrow features to their cross-blade mean, not zero.
    // Each triangular midrib/paired-vein profile has a mean of 1/16.
    half midrib=lerp(.0625,saturate(1-x*8),1-smoothstep(.0625,.25,footprint));
    half lateral=(saturate(1-abs(x-.5)*16)-.0625)
                  *(1-smoothstep(.03125,.0625,footprint));
    half edge=smoothstep(.68,1,x);
    half tint=saturate(1-strength*(.10*(1-midrib)+.075*edge-.035*lateral));
    // Use exactly the same filtered midrib for absorption. No extra
    // interpolator, texture or added specular lobe; disabled variants strip it.
    #if defined(WG_ENERGY_BALANCED) && defined(WG_TRANSMISSION)
    half transmission=1-.2*strength*midrib;
    #else
    const half transmission=1;
    #endif
    return half2(tint,transmission);
}
#endif

// SG_BAKED_LIGHT_SHARED_BEGIN
#if defined(WG_GROUND_LIGHTMAP_REF32)
#define SG_GROUND_LIGHTMAP_SLOTS 32
#elif defined(WG_GROUND_LIGHTMAP_REF16)
#define SG_GROUND_LIGHTMAP_SLOTS 16
#elif defined(WG_GROUND_LIGHTMAP_REF4)
#define SG_GROUND_LIGHTMAP_SLOTS 4
#elif defined(WG_GROUND_LIGHTMAP_REF) || defined(WG_GROUND_LIGHTMAP_AFFINE)
#define SG_GROUND_LIGHTMAP_SLOTS 1
#endif
#if defined(SG_GROUND_LIGHTMAP_SLOTS)
#define WG_GROUND_LIGHTMAP 1
float4 _GroundLightmapRefInfo; // wide addresses, validity/subtractive tag, directional mask halves
SamplerState sg_lightmap_linear_clamp_sampler;
#define SG_LM_DECLARE(n) Texture2D<float4> _GroundLightColor##n, _GroundLightDir##n;
SG_LM_DECLARE(0)
#if SG_GROUND_LIGHTMAP_SLOTS >= 4
SG_LM_DECLARE(1)
SG_LM_DECLARE(2)
SG_LM_DECLARE(3)
#endif
#if SG_GROUND_LIGHTMAP_SLOTS >= 16
SG_LM_DECLARE(4)
SG_LM_DECLARE(5)
SG_LM_DECLARE(6)
SG_LM_DECLARE(7)
SG_LM_DECLARE(8)
SG_LM_DECLARE(9)
SG_LM_DECLARE(10)
SG_LM_DECLARE(11)
SG_LM_DECLARE(12)
SG_LM_DECLARE(13)
SG_LM_DECLARE(14)
SG_LM_DECLARE(15)
#endif
#if SG_GROUND_LIGHTMAP_SLOTS >= 32
SG_LM_DECLARE(16)
SG_LM_DECLARE(17)
SG_LM_DECLARE(18)
SG_LM_DECLARE(19)
SG_LM_DECLARE(20)
SG_LM_DECLARE(21)
SG_LM_DECLARE(22)
SG_LM_DECLARE(23)
SG_LM_DECLARE(24)
SG_LM_DECLARE(25)
SG_LM_DECLARE(26)
SG_LM_DECLARE(27)
SG_LM_DECLARE(28)
SG_LM_DECLARE(29)
SG_LM_DECLARE(30)
SG_LM_DECLARE(31)
#endif
#undef SG_LM_DECLARE
// Static resource bindings with dynamic selection, not nonuniform descriptor
// indexing (unsupported on D3D11). Single-atlas shaders need no atlas switch.
float4 GrassSampleSourceAtlas(uint atlas,float2 uv,float2 normalEncoded)
{
    uint mask=(uint)_GroundLightmapRefInfo.z|((uint)_GroundLightmapRefInfo.w<<16);
    bool directional=(mask&(1u<<atlas))!=0;
    float3 c=0;float4 d=0;
    #if SG_GROUND_LIGHTMAP_SLOTS == 1
    c=_GroundLightColor0.SampleLevel(sg_lightmap_linear_clamp_sampler,uv,0).rgb;
    UNITY_BRANCH if(directional)d=_GroundLightDir0.SampleLevel(sg_lightmap_linear_clamp_sampler,uv,0);
    #else
    #define SG_LM_CASE(n) case n: c=_GroundLightColor##n.SampleLevel(sg_lightmap_linear_clamp_sampler,uv,0).rgb; UNITY_BRANCH if(directional)d=_GroundLightDir##n.SampleLevel(sg_lightmap_linear_clamp_sampler,uv,0); break;
    [forcecase] switch(atlas)
    {
        SG_LM_CASE(0)
        SG_LM_CASE(1)
        SG_LM_CASE(2)
        SG_LM_CASE(3)
    #if SG_GROUND_LIGHTMAP_SLOTS >= 16
        SG_LM_CASE(4)
        SG_LM_CASE(5)
        SG_LM_CASE(6)
        SG_LM_CASE(7)
        SG_LM_CASE(8)
        SG_LM_CASE(9)
        SG_LM_CASE(10)
        SG_LM_CASE(11)
        SG_LM_CASE(12)
        SG_LM_CASE(13)
        SG_LM_CASE(14)
        SG_LM_CASE(15)
    #endif
    #if SG_GROUND_LIGHTMAP_SLOTS >= 32
        SG_LM_CASE(16)
        SG_LM_CASE(17)
        SG_LM_CASE(18)
        SG_LM_CASE(19)
        SG_LM_CASE(20)
        SG_LM_CASE(21)
        SG_LM_CASE(22)
        SG_LM_CASE(23)
        SG_LM_CASE(24)
        SG_LM_CASE(25)
        SG_LM_CASE(26)
        SG_LM_CASE(27)
        SG_LM_CASE(28)
        SG_LM_CASE(29)
        SG_LM_CASE(30)
        SG_LM_CASE(31)
    #endif
        default:return 0;
    }
    #undef SG_LM_CASE
    #endif
    UNITY_BRANCH if(directional)
    {
        float3 normal=DecodeSurfaceNormal(normalEncoded);
        c*=max(0,dot(normal,d.rgb-.5)+.5)/max(d.a,1e-4);
    }
    return float4(clamp(c,0,65504),_GroundLightmapRefInfo.y);
}
float4 GrassResolveLightmapAddress(float4 data,float2 normalEncoded)
{
    uint slot;float2 uv;
    if(_GroundLightmapRefInfo.x>.5)
    {
        uint4 words=(uint4)round(data*65535.0);
        slot=words.a;uv=words.rg*(1.0/65535.0);
        normalEncoded=float2(words.b&255u,words.b>>8)*(1.0/255.0);
    }
    else
    {
        uint4 bytes=(uint4)round(data*255.0);
        uint packed=bytes.r|(bytes.g<<8)|(bytes.b<<16)|(bytes.a<<24);
        slot=packed>>28;uv=float2(packed&16383u,(packed>>14)&16383u)*(1.0/16383.0);
    }
    if(slot==0u || slot>SG_GROUND_LIGHTMAP_SLOTS)return 0;
    return GrassSampleSourceAtlas(slot-1u,uv,normalEncoded);
}
#endif
#if defined(WG_GROUND_LIGHTMAP)
Texture2D<float4> _GroundLightmap;
float _GroundLightmapWidth;
float4 GrassLoadGroundLightmap(int2 cell,float2 normalEncoded)
{
    // Full replacement Light Volumes need no inherited sample. Additive mode
    // deliberately uses the baked base, and partial replacement blends from it.
    #if defined(SG_LIGHT_VOLUMES)
    #if defined(_LVMODE_REPLACEAMBIENT)
    if(_LVInfluence>=1 && LightVolumesEnabled()>0)return 0;
    #elif !defined(_LVMODE_ADDITIVEONLY)
    if(_LVMode<=.5 && _LVInfluence>=1 && LightVolumesEnabled()>0)return 0;
    #endif
    #endif
    #if defined(SG_GROUND_LIGHTMAP_SLOTS)
    return GrassResolveLightmapAddress(_GroundLightmap.Load(int3(cell,0)),normalEncoded);
    #else
    // Existing generated assets contain decoded irradiance. Keep them working
    // until rebuilt; new bakes never generate this legacy format.
    return _GroundLightmap.Load(int3(cell,0));
    #endif
}
float4 GrassLoadGroundLightmap(int2 cell)
{
    return GrassLoadGroundLightmap(cell,float2(.5,.5));
}
#if defined(WG_GROUND_LIGHTMAP_AFFINE)
float4 _GroundLightmapAffineU,_GroundLightmapAffineV;
float4 GrassLoadGroundLightmapAffine(int2 cell,float2 normalEncoded)
{
    #if defined(SG_LIGHT_VOLUMES)
    #if defined(_LVMODE_REPLACEAMBIENT)
    if(_LVInfluence>=1 && LightVolumesEnabled()>0)return 0;
    #elif !defined(_LVMODE_ADDITIVEONLY)
    if(_LVMode<=.5 && _LVInfluence>=1 && LightVolumesEnabled()>0)return 0;
    #endif
    #endif
    float2 delta=(float2)cell-float2(_GroundLightmapAffineU.w,_GroundLightmapAffineV.w);
    float2 uv=float2(dot(delta,_GroundLightmapAffineU.xy)+_GroundLightmapAffineU.z,
                     dot(delta,_GroundLightmapAffineV.xy)+_GroundLightmapAffineV.z);
    return GrassSampleSourceAtlas(0u,uv,normalEncoded);
}
#endif
float4 GrassLoadFieldGroundLightmap(int2 cell,float2 normalEncoded)
{
    #if defined(WG_GROUND_LIGHTMAP_AFFINE)
    return GrassLoadGroundLightmapAffine(cell,normalEncoded);
    #else
    return GrassLoadGroundLightmap(cell,normalEncoded);
    #endif
}
float4 GrassLoadGroundLightmap(uint index)
{
    // Explicit roots and triangle geometry use power-of-two atlas widths.
    // Surface fields instead pass the original (potentially non-power-of-two) cell.
    uint width=(uint)_GroundLightmapWidth;
    return GrassLoadGroundLightmap(int2(index & (width-1u),index >> (uint)firstbithigh(width)));
}
#endif
// SG_BAKED_LIGHT_SHARED_END
// Legacy SH remains unchanged unless the energy-balanced variant is enabled.
// Full mode replaces probe lighting; additive mode preserves it. The grass
// ForwardBase direct light and Unity shadow attenuation are handled separately.
float3 GrassAmbient(float3 root, float height, float3 groundNormal,
                    float3 bladeNormal, float detail, float ao, float facing, float indirectReserve
                    // SG_BAKED_LIGHT_ARGS_BEGIN
                    #if defined(WG_GROUND_LIGHTMAP)
                    ,float4 bakedLight,out float directScale
                    #endif
                    // SG_BAKED_LIGHT_ARGS_END
                    )
{
    #if defined(WG_ENERGY_BALANCED)
    float3 probe = GrassBalancedSceneProbe(groundNormal,bladeNormal,detail,facing);
    #else
    float3 probe = max(0, ShadeSH9(half4(groundNormal,1)));
    #endif
    // SG_BAKED_LIGHT_BASE_BEGIN
    #if defined(WG_GROUND_LIGHTMAP)
    if(bakedLight.a>.5)probe=bakedLight.rgb;
    // Subtractive maps already include diffuse from the mixed main light.
    // Keep view-dependent specular separate: it is not stored in a lightmap.
    directScale=bakedLight.a>1.5?0:1;
    #endif
    // SG_BAKED_LIGHT_BASE_END
    float3 irradiance = probe;
    #if defined(SG_LIGHT_VOLUMES)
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
        #if defined(WG_ENERGY_BALANCED)
        half3 evenWeight,oddWeight;
        GrassLeafWeights(GrassLeafTransmissionTint(),evenWeight,oddWeight);
        volume*=evenWeight;
        #endif
        float directionality = saturate(_LVBladeDirectionality)*saturate(detail);
        UNITY_BRANCH if (directionality > 0)
        {
            // Evaluate both sides at the same sample; the balanced mode weights them by the visible-face optical split.
            float3 front = LightVolumeEvaluate(bladeNormal,L0,L1r,L1g,L1b);
            float3 back = LightVolumeEvaluate(-bladeNormal,L0,L1r,L1g,L1b);
            #if defined(WG_ENERGY_BALANCED)
            // Front/back are evaluations along the authored axis. Combine
            // their even and odd parts using the same visible-face split as SH.
            float3 transmittedResponse=.5*((front+back)*evenWeight+(front-back)*(facing*oddWeight));
            volume = lerp(volume,max(0,transmittedResponse),directionality);
            #else
            volume = lerp(volume,max(0,max(front,back)),directionality);
            #endif
        }
        irradiance = additiveMode ? probe + volume*influence : lerp(probe,volume,influence);
        // SG_BAKED_LIGHT_LV_BEGIN
        #if defined(WG_GROUND_LIGHTMAP)
        if(!additiveMode)directScale=lerp(directScale,1,influence);
        #endif
        // SG_BAKED_LIGHT_LV_END
    }
    #endif
    #if defined(WG_ENERGY_BALANCED)
    irradiance*=indirectReserve;
    #endif
    return irradiance*_Ambient*lerp(1,ao,saturate(_BakedAOInfluence));
}
#endif

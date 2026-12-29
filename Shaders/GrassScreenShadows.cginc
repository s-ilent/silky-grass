#ifndef SG_SCREEN_SHADOWS_INCLUDED
#define SG_SCREEN_SHADOWS_INCLUDED

// Depth-guided screen-shadow resolve, based on bgolus's technique:
// https://discussions.unity.com/t/fixing-screen-space-directional-shadows-and-anti-aliasing/612794
// AutoLight must be included first. Only the desktop D3D11 screen-space
// directional shadow path has the resolved camera depth and raw device Z
// assumed here. Do not touch direct shadow-map or unshadowed variants.
#if defined(SHADOWS_SCREEN) && !defined(UNITY_NO_SCREENSPACE_SHADOWS) && defined(SHADER_API_D3D11)
UNITY_DECLARE_DEPTH_TEXTURE(_CameraDepthTexture);
float4 _CameraDepthTexture_TexelSize;

float GrassScreenDepth(float2 uv)
{
    return SAMPLE_DEPTH_TEXTURE_LOD(_CameraDepthTexture,float4(uv,0,0));
}

void GrassCloserShadowDepth(float2 uv,float fragmentDepth,inout float bestError,inout float2 bestUV)
{
    float error=abs(fragmentDepth-GrassScreenDepth(uv));
    bool closer=error<bestError;
    bestError=closer?error:bestError;
    bestUV=closer?uv:bestUV;
}

half GrassScreenShadow(float4 shadowCoord,float fragmentDepth)
{
    float2 texel=abs(_CameraDepthTexture_TexelSize.xy);
    float2 uv=shadowCoord.xy/shadowCoord.w;
    float2 bestUV=uv;
    // Invalid/missing texture metadata: keep the original UV and skip depth taps.
    UNITY_BRANCH
    if(all(texel>0.0)&&all(texel<=0.5)&&all(_CameraDepthTexture_TexelSize.zw>=2.0))
    {
        float bestError=abs(fragmentDepth-GrassScreenDepth(uv));
        // Raw device-depth comparison is valid for both normal and reversed Z.
        // Match the original method's threshold. No derivatives or sample-frequency
        // shading; the centre match avoids the extra four depth fetches.
        UNITY_BRANCH
        if(bestError>1e-5)
        {
            float2 lower=texel*0.5;
            float2 upper=1.0-lower;
            #if defined(UNITY_SINGLE_PASS_STEREO) && !defined(UNITY_STEREO_INSTANCING_ENABLED) && !defined(UNITY_STEREO_MULTIVIEW_ENABLED)
                // ComputeScreenPos already applies the packed-eye transform.
                // Clamp neighbour taps to the current eye, not the full atlas.
                float4 eye=unity_StereoScaleOffset[unity_StereoEyeIndex];
                lower=eye.zw+texel*0.5;
                upper=eye.zw+eye.xy-texel*0.5;
            #endif
            GrassCloserShadowDepth(clamp(uv+float2(texel.x,0),lower,upper),fragmentDepth,bestError,bestUV);
            GrassCloserShadowDepth(clamp(uv-float2(texel.x,0),lower,upper),fragmentDepth,bestError,bestUV);
            GrassCloserShadowDepth(clamp(uv+float2(0,texel.y),lower,upper),fragmentDepth,bestError,bestUV);
            GrassCloserShadowDepth(clamp(uv-float2(0,texel.y),lower,upper),fragmentDepth,bestError,bestUV);
        }
    }
    // Unity's helper selects the correct texture-array eye in SPI/multiview.
    // Exactly one shadow lookup, even when the four-neighbour search runs.
    return unitySampleShadow(float4(bestUV,0,1));
}
#define SG_SHADOW_ATTENUATION(i) GrassScreenShadow((i)._ShadowCoord,(i).pos.z)
#else
#define SG_SHADOW_ATTENUATION(i) SHADOW_ATTENUATION(i)
#endif
#endif

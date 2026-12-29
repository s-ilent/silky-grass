// Standalone interface shim for the D3D11 screen shadow path. Not Unity's includes.
#if defined(UNITY_STEREO_INSTANCING_ENABLED) || defined(UNITY_STEREO_MULTIVIEW_ENABLED)
#define UNITY_DECLARE_DEPTH_TEXTURE(t) Texture2DArray<float> t; SamplerState sampler##t
#define SAMPLE_DEPTH_TEXTURE_LOD(t,uv) t.SampleLevel(sampler##t,float3((uv).xy,unity_StereoEyeIndex),(uv).w)
Texture2DArray<float> _ShadowMapTexture;
SamplerState sampler_ShadowMapTexture;
half unitySampleShadow(float4 c){return _ShadowMapTexture.Sample(sampler_ShadowMapTexture,float3(c.xy/c.w,unity_StereoEyeIndex));}
#else
#define UNITY_DECLARE_DEPTH_TEXTURE(t) Texture2D<float> t; SamplerState sampler##t
#define SAMPLE_DEPTH_TEXTURE_LOD(t,uv) t.SampleLevel(sampler##t,(uv).xy,(uv).w)
Texture2D<float> _ShadowMapTexture;
SamplerState sampler_ShadowMapTexture;
half unitySampleShadow(float4 c){return _ShadowMapTexture.Sample(sampler_ShadowMapTexture,c.xy/c.w);}
#endif
#if defined(SHADOWS_SCREEN) && !defined(UNITY_NO_SCREENSPACE_SHADOWS)
#define SHADOW_COORDS(n) float4 _ShadowCoord:TEXCOORD##n;
#define TRANSFER_SHADOW(o) o._ShadowCoord=float4(o.pos.xy*0.5+o.pos.w*0.5,o.pos.zw)
#define SHADOW_ATTENUATION(i) unitySampleShadow(i._ShadowCoord)
#elif defined(UNITY_NO_SCREENSPACE_SHADOWS)
#define SHADOW_COORDS(n) float4 _ShadowCoord:TEXCOORD##n;
#define TRANSFER_SHADOW(o) o._ShadowCoord=o.pos
#define SHADOW_ATTENUATION(i) unitySampleShadow(i._ShadowCoord)
#else
#define SHADOW_COORDS(n)
#define TRANSFER_SHADOW(o)
#define SHADOW_ATTENUATION(i) 1.0h
#endif

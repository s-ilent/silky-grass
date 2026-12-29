#ifndef SG_PRECISION
#define SG_PRECISION
// D3D11 minimum precision; native 16-bit is explicitly requested only in the offline harness.
#if !defined(WG_BAKED) && (defined(SHADER_API_D3D11) || defined(SG_NATIVE_FP16))
    #if defined(WG_MIXED_PRECISION)
        #define SG_HALF_SHAPE
        #define SG_HALF_CURVE
        #define SG_HALF_NORMAL
        #define SG_HALF_LIGHT
    #endif
    #if defined(SG_HALF_SHAPE)
        #define SG_USE_HALF_SHAPE
    #endif
    #if defined(SG_HALF_CURVE)
        #define SG_USE_HALF_CURVE
    #endif
    #if defined(SG_HALF_NORMAL)
        #define SG_USE_HALF_NORMAL
    #endif
    #if defined(SG_HALF_LIGHT)
        #define SG_USE_HALF_LIGHT
    #endif
#endif
#if defined(SG_USE_HALF_SHAPE)
#define SG_SHAPE min16float
#define SG_SHAPE2 min16float2
#define SG_SHAPE3 min16float3
#else
#define SG_SHAPE float
#define SG_SHAPE2 float2
#define SG_SHAPE3 float3
#endif
#if defined(SG_USE_HALF_CURVE)
#define SG_CURVE min16float
#define SG_CURVE2 min16float2
#define SG_CURVE3 min16float3
#else
#define SG_CURVE float
#define SG_CURVE2 float2
#define SG_CURVE3 float3
#endif
#if defined(SG_USE_HALF_NORMAL)
#define SG_NORMAL min16float
#define SG_NORMAL2 min16float2
#define SG_NORMAL3 min16float3
#else
#define SG_NORMAL float
#define SG_NORMAL2 float2
#define SG_NORMAL3 float3
#endif
#if defined(SG_USE_HALF_LIGHT)
#define SG_LIGHT min16float
#define SG_LIGHT2 min16float2
#define SG_LIGHT3 min16float3
#else
#define SG_LIGHT float
#define SG_LIGHT2 float2
#define SG_LIGHT3 float3
#endif
#endif

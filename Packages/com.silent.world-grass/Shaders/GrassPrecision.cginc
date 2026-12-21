#ifndef WG_PRECISION
#define WG_PRECISION
// D3D11 minimum precision; native 16-bit is explicitly requested only in the offline harness.
#if !defined(WG_BAKED) && (defined(SHADER_API_D3D11) || defined(WG_NATIVE_FP16))
    #if defined(WG_MIXED_PRECISION)
        #define WG_HALF_SHAPE
        #define WG_HALF_CURVE
        #define WG_HALF_NORMAL
        #define WG_HALF_LIGHT
    #endif
    #if defined(WG_HALF_SHAPE)
        #define WG_USE_HALF_SHAPE
    #endif
    #if defined(WG_HALF_CURVE)
        #define WG_USE_HALF_CURVE
    #endif
    #if defined(WG_HALF_NORMAL)
        #define WG_USE_HALF_NORMAL
    #endif
    #if defined(WG_HALF_LIGHT)
        #define WG_USE_HALF_LIGHT
    #endif
#endif
#if defined(WG_USE_HALF_SHAPE)
#define WG_SHAPE min16float
#define WG_SHAPE2 min16float2
#define WG_SHAPE3 min16float3
#else
#define WG_SHAPE float
#define WG_SHAPE2 float2
#define WG_SHAPE3 float3
#endif
#if defined(WG_USE_HALF_CURVE)
#define WG_CURVE min16float
#define WG_CURVE2 min16float2
#define WG_CURVE3 min16float3
#else
#define WG_CURVE float
#define WG_CURVE2 float2
#define WG_CURVE3 float3
#endif
#if defined(WG_USE_HALF_NORMAL)
#define WG_NORMAL min16float
#define WG_NORMAL2 min16float2
#define WG_NORMAL3 min16float3
#else
#define WG_NORMAL float
#define WG_NORMAL2 float2
#define WG_NORMAL3 float3
#endif
#if defined(WG_USE_HALF_LIGHT)
#define WG_LIGHT min16float
#define WG_LIGHT2 min16float2
#define WG_LIGHT3 min16float3
#else
#define WG_LIGHT float
#define WG_LIGHT2 float2
#define WG_LIGHT3 float3
#endif
#endif

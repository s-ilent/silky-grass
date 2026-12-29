// Standalone shadow interface approximations, not Unity's installed includes.
#if defined(WG_TEST_SHADOW_SCREEN)
#define SHADOW_COORDS(n) float4 _ShadowCoord:TEXCOORD##n;
#define TRANSFER_SHADOW(o) o._ShadowCoord=float4(o.pos.xy*0.5+o.pos.w*0.5,o.pos.zw)
#elif defined(WG_TEST_SHADOW_WORLD)
float4x4 unity_WorldToShadow[4];
#define SHADOW_COORDS(n) float4 _ShadowCoord:TEXCOORD##n;
#define TRANSFER_SHADOW(o) o._ShadowCoord=mul(unity_WorldToShadow[0],mul(unity_ObjectToWorld,v.vertex))
#else
#define SHADOW_COORDS(n)
#define TRANSFER_SHADOW(o)
#endif
float _WGTestShadow;
#define SHADOW_ATTENUATION(i) _WGTestShadow

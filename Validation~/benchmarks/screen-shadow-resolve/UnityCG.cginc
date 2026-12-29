// Standalone Unity interface approximation: mono, non-instanced matrix bindings,
// directional main light, SH9 linear ambient, no fog or shadow varying.
float4x4 unity_ObjectToWorld, unity_WorldToObject, UNITY_MATRIX_VP;
float3 _WorldSpaceCameraPos;
float4 _Time;
float4 unity_SHAr,unity_SHAg,unity_SHAb,unity_SHBr,unity_SHBg,unity_SHBb,unity_SHC;
float3 ShadeSH9(float4 n){float3 a=float3(dot(unity_SHAr,n),dot(unity_SHAg,n),dot(unity_SHAb,n));float4 v=n.xyzz*n.yzzx;return a+float3(dot(unity_SHBr,v),dot(unity_SHBg,v),dot(unity_SHBb,v))+unity_SHC.rgb*(n.x*n.x-n.y*n.y);}
float4 UnityObjectToClipPos(float4 v){return mul(UNITY_MATRIX_VP,mul(unity_ObjectToWorld,v));}
#define UNITY_VERTEX_INPUT_INSTANCE_ID
#define UNITY_VERTEX_OUTPUT_STEREO
#define UNITY_SETUP_INSTANCE_ID(v)
#define UNITY_INITIALIZE_OUTPUT(type,o) o=(type)0
#define UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o)
#define UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i)
#define UNITY_BRANCH [branch]
#define UNITY_FOG_COORDS(n)
#define UNITY_TRANSFER_FOG(o,p)
#define UNITY_APPLY_FOG(f,c)
float3 UnityObjectToWorldNormal(float3 n){return normalize(mul(n,(float3x3)unity_WorldToObject));}

float4 unity_OrthoParams;
float4x4 UNITY_MATRIX_V;
#define V2F_SHADOW_CASTER float4 pos:SV_POSITION
#define SHADOW_CASTER_FRAGMENT(i) return 0;
float4 unity_LightShadowBias;
float4 UnityApplyLinearShadowBias(float4 pos){pos.z+=unity_LightShadowBias.x;return pos;}
// Exercise dynamic eye selection and the packed-eye clamp in fragment tests.
#if defined(UNITY_SINGLE_PASS_STEREO) || defined(UNITY_STEREO_INSTANCING_ENABLED) || defined(UNITY_STEREO_MULTIVIEW_ENABLED)
static uint unity_StereoEyeIndex;
float4 unity_StereoScaleOffset[2];
#undef UNITY_VERTEX_OUTPUT_STEREO
#define UNITY_VERTEX_OUTPUT_STEREO nointerpolation uint testEye:TEXCOORD15;
#undef UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX
#define UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i) unity_StereoEyeIndex=i.testEye
#endif

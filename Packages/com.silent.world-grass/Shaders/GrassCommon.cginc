#ifndef WG_COMMON
#define WG_COMMON
#include "UnityCG.cginc"
float3 _VRChatMirrorCameraPos, _VRChatPhotoCameraPos;
float _VRChatMirrorMode, _VRChatCameraMode;
float4 _Distances, _WidthRange, _WindDirection;
float _HeightMax, _Bend, _WindStrength, _WindFrequency, _WindSpeed, _Flutter, _WidthCompensation, _MaxWidthScale, _Transition;
float4 _RootColor, _TipColor;
float _Variation, _Wrap, _Ambient, _RootAO, _NormalFade;
float _GroundColorInfluence, _TipGroundInfluence, _BakedAOInfluence, _SurfaceNormalInfluence;
float _WindTurbulence, _LengthPreservation;
float3 DecodeSurfaceNormal(float2 encoded)
{
    float2 p=encoded*2-1;
    float3 n=float3(p.x,1-abs(p.x)-abs(p.y),p.y);
    float k=saturate(-n.y);
    n.x += n.x>=0 ? -k : k;
    n.z += n.z>=0 ? -k : k;
    return normalize(n);
}
float3 ReferenceCamera()
{
    if (_VRChatMirrorMode > 0.5) return _VRChatMirrorCameraPos;
    if (_VRChatCameraMode > 0.5 && _VRChatCameraMode < 2.5) return _VRChatPhotoCameraPos;
    #if defined(USING_STEREO_MATRICES)
    return (unity_StereoWorldSpaceCameraPos[0] + unity_StereoWorldSpaceCameraPos[1]) * .5;
    #else
    return _WorldSpaceCameraPos;
    #endif
}
uint Hash(uint x) { x ^= x >> 16; x *= 0x7feb352du; x ^= x >> 15; x *= 0x846ca68bu; return x ^ (x >> 16); }
float Rand(uint x) { return (Hash(x) & 0xffffffu) * (1.0 / 16777216.0); }
uint Stride(uint lod) { return 1u << (2u * lod); }
float FadeBefore(float d, float boundary) { return smoothstep(boundary * (1 - clamp(_Transition,.01,.45)), boundary, d); }
bool LODWeight(float d, uint lod, uint rank, out float weight, out float widthScale)
{
    uint chosen = d < _Distances.x ? 0u : d < _Distances.y ? 1u : 2u;
    weight = 0; widthScale = 1;
    if (d >= _Distances.z || chosen != lod) return false;
    if ((rank % Stride(lod)) != 0u) return false;
    float a = FadeBefore(d,_Distances.x), b = FadeBefore(d,_Distances.y);
    if (lod == 0u) weight = rank % 4u == 0u ? 1 : 1-a;
    if (lod == 1u) weight = rank % 16u == 0u ? 1 : 1-b;
    if (lod == 2u) weight = 1-FadeBefore(d,_Distances.z);
    float density = lerp(1,.25,a) * lerp(1,.25,b);
    widthScale = min(clamp(_MaxWidthScale,1,4),pow(rcp(density),saturate(_WidthCompensation)));
    return weight > 0;
}
struct BladeShape { float2 side, lean, wind; float width; float random; };
BladeShape Shape(float3 root, uint id)
{
    BladeShape s;
    float r = Rand(id), r2 = Rand(id ^ 0x9e3779b9u);
    float sn,cs; sincos(r * 6.28318530718,sn,cs);
    s.side=float2(-sn,cs);
    s.lean=float2(cs,sn)*clamp(_Bend,0,.45)*lerp(.4,1,r2);
    float2 dir=_WindDirection.xy*rsqrt(max(dot(_WindDirection.xy,_WindDirection.xy),1e-6));
    float phase=dot(root.xz,dir)*_WindFrequency-_Time.y*_WindSpeed;
    float gust=.55+.45*sin(phase+.7*sin(phase*.43+root.z*.11));
    float2 perpendicular=float2(-dir.y,dir.x);
    float turbulence=sin(dot(root.xz,dir*.37+perpendicular*1.7)*_WindFrequency-_Time.y*_WindSpeed*1.31);
    // Convex blend bounds macro displacement to the same .5h budget as v0.3.
    float mixWeight=saturate(_WindTurbulence);
    float2 field=lerp(dir*gust,perpendicular*turbulence,mixWeight);
    s.wind=field*clamp(_WindStrength,0,.5)+s.side*clamp(_Flutter,0,.05)*sin(_Time.y*_WindSpeed*3.1+r2*6.2831853);
    s.width=lerp(_WidthRange.x,_WidthRange.y,r2); s.random=r2;
    return s;
}
float3 RestPosition(float3 root,float h,BladeShape s,float t,float side)
{
    float2 xz=h*s.lean*t*t+s.side*(side*s.width*.5*(1-t*t));
    return root+float3(xz.x,h*t,xz.y);
}
float3 DeformPosition(float3 rest,float h,BladeShape s,float t,float side,float widthScale)
{
    float2 bend=s.lean+s.wind;
    // Two-point Gauss-Legendre estimate of integral sqrt(1+4*|bend|^2*t^2) dt.
    // Scale the centreline, not the width. Root and rest-control equivalence are preserved.
    float b2=dot(bend,bend);
    float arc=.5*(sqrt(1+.178632795*b2)+sqrt(1+2.488033872*b2));
    float lengthScale=lerp(1,rcp(arc),saturate(_LengthPreservation));
    float2 xz=h*(lengthScale*bend-s.lean)*t*t+s.side*(side*s.width*.5*(1-t*t)*(widthScale-1));
    return rest+float3(xz.x,h*t*(lengthScale-1),xz.y);
}
float3 BladeNormal(BladeShape s,float t)
{
    float2 bend=s.lean+s.wind;
    float3 n=normalize(cross(float3(s.side.x,0,s.side.y),float3(2*bend.x*t,1,2*bend.y*t)));
    return n;
}
#endif

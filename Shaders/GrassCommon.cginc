#ifndef SG_COMMON
#define SG_COMMON
#include "UnityCG.cginc"
#include "GrassPrecision.cginc"
float3 _VRChatMirrorCameraPos, _VRChatPhotoCameraPos;
float _VRChatMirrorMode, _VRChatCameraMode;
float4 _Distances, _WidthRange, _WindDirection;
float _HeightMax, _Bend, _WindStrength, _WindFrequency, _WindSpeed, _Flutter, _WidthCompensation, _MaxWidthScale, _Transition;
float4 _RootColor, _TipColor;
float _Variation, _Wrap, _Ambient, _RootAO, _NormalFade;
float _GroundColorInfluence, _TipGroundInfluence, _BakedAOInfluence, _SurfaceNormalInfluence;
float _WindTurbulence, _LengthPreservation;
float _ProjectedLOD, _ReferenceFocalPixels, _MinProjectedWidth, _FullProjectedWidth;
float _ProjectedDensityFloor, _EdgeWidthCompensation, _TopologyMorph;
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
// SG_VERTICAL_VISIBILITY_BEGIN
// Keep the baked XZ annuli and rank selection intact. Only fade when the
// camera is vertically approaching the outer visibility limit.
float GrassHeightVisibility(float deltaY,float boundary)
{
    return 1-FadeBefore(abs(deltaY),boundary);
}
// SG_VERTICAL_VISIBILITY_END
// The active annulus owns its topology. Prior boundaries are fully faded;
// a future boundary can overlap the near fade when distances are tightly spaced.
bool LODWeight(float d, uint lod, uint rank, out float weight, out float density, out float bandFade)
{
    uint chosen = d < _Distances.x ? 0u : d < _Distances.y ? 1u : 2u;
    weight = 0; density = 1; bandFade = 0;
    if (d >= _Distances.z || chosen != lod) return false;
    if ((rank & (Stride(lod)-1u)) != 0u) return false;
    bandFade = FadeBefore(d,_Distances[lod]);
    if (lod == 0u)
    {
        weight = (rank & 3u) == 0u ? 1 : 1-bandFade;
        // Preserve the original overlapping-transition behavior.
        density = lerp(1,.25,bandFade) * lerp(1,.25,FadeBefore(d,_Distances.y));
    }
    else if (lod == 1u)
    {
        weight = (rank & 15u) == 0u ? 1 : 1-bandFade;
        density = .25 * lerp(1,.25,bandFade);
    }
    else
    {
        weight = 1-bandFade;
        density = .0625;
    }
    return weight > 0;
}
// Legacy generated shader compatibility. Regenerate Light Volumes to use the new path.
bool LODWeight(float d, uint lod, uint rank, out float weight, out float density)
{
    float bandFade;
    return LODWeight(d,lod,rank,weight,density,bandFade);
}
// Nominal projection, using an eye-independent reference and fixed focal length.
// This is deliberately not a per-eye raster-space measurement (or a dynamic-resolution signal).
float ProjectedWidth(float width, float3 toCamera)
{
    return width * max(1,_ReferenceFocalPixels) * rsqrt(max(dot(toCamera,toCamera),.01));
}
float ProjectedWidthFromInverse(float width, float invDistance)
{
    return width * max(1,_ReferenceFocalPixels) * min(10.0,invDistance);
}
bool ApplyProjectedLOD(float projected, uint id, inout float weight, inout float density, out float detail)
{
    float low=max(.01,_MinProjectedWidth);
    float high=max(low+.01,_FullProjectedWidth);
    detail=lerp(1,smoothstep(low,high,projected),saturate(_ProjectedLOD));
    float projectedDensity=lerp(clamp(_ProjectedDensityFloor,.25,1),1,detail);
    // Stable independent gate, shared across all distance-LOD carriers. Width fade precedes removal.
    // Adapt the fade near the endpoints to keep the transition within [0,1].
    // For uniform hash priorities the expected summed width weight equals density.
    if(projectedDensity<1)
    {
        float priority=Rand(id^0xa511e9b3u);
        float fade=max(1e-6,min(.15,2*min(projectedDensity,1-projectedDensity)));
        weight*=saturate((projectedDensity-priority)/fade+.5);
        // One final rejection gate below; rejected density is never consumed.
    }
    density*=projectedDensity;
    return weight>0;
}
float CompensateProjectedWidthFromInverse(float projected,float3 toCamera,float2 side,float widthScale,float invDistance)
{
    // Project the width axis perpendicular to the reference viewing ray. This is a
    // cheap silhouette-width proxy, not exact projected area for a curved blade.
    float axisDot=dot(toCamera.xz,side)*invDistance;
    float facing=sqrt(max(0,1-axisDot*axisDot));
    float target=max(widthScale,max(.01,_MinProjectedWidth)/max(projected*facing,.01));
    return min(clamp(_MaxWidthScale,1,4),lerp(widthScale,target,saturate(_EdgeWidthCompensation)));
}
float CompensateProjectedWidth(float projected,float3 toCamera,float2 side,float widthScale)
{
    return CompensateProjectedWidthFromInverse(projected,toCamera,side,widthScale,rsqrt(max(dot(toCamera,toCamera),1e-6)));
}
float MorphBladeTWithFade(float t,uint lod,float bandFade)
{
    if(lod>=2u || t<=0 || t>=1) return t;
    return lerp(t,lod==0u?.5:1.0,bandFade*saturate(_TopologyMorph));
}
float MorphBladeT(float t,uint lod,float d)
{
    if(lod>=2u || t<=0 || t>=1) return t;
    return MorphBladeTWithFade(t,lod,FadeBefore(d,_Distances[lod]));
}
float _WindExposureInfluence;
float WindExposure(float4 exposure,float2 direction)
{
    // RGBA = flow +X, -X, +Z, -Z; sample rays face upstream.
    float2 w=abs(direction);float sum=w.x+w.y;
    float2 cardinal=float2(direction.x>=0?exposure.r:exposure.g,direction.y>=0?exposure.b:exposure.a);
    float value=sum>1e-6?dot(w,cardinal)/sum:1;
    return lerp(1,saturate(value),saturate(_WindExposureInfluence));
}
// The optional interaction field is world-anchored, independent of the drawing camera.
#if defined(WG_INTERACTION)
Texture2D<float4> _UdonWGInteractionField;
SamplerState sampler_UdonWGInteractionField;
float4 _UdonWGFieldRect; // min XZ, size XZ
float4 _UdonWGFieldBand; // minimum Y, maximum Y, border fade in metres, active
float _InteractionInfluence;
float3 SampleGrassInteraction(float3 root)
{
    if (_UdonWGFieldBand.w < .5 || _InteractionInfluence <= 0 ||
        root.y < _UdonWGFieldBand.x || root.y > _UdonWGFieldBand.y) return 0;
    float2 size=max(_UdonWGFieldRect.zw,.001);
    float2 uv=(root.xz-_UdonWGFieldRect.xy)/size;
    if(any(uv<=0)||any(uv>=1)) return 0;
    float2 edge=min(uv,1-uv)*size;
    float fade=saturate(min(edge.x,edge.y)/max(.01,_UdonWGFieldBand.z));
    float3 field=_UdonWGInteractionField.SampleLevel(sampler_UdonWGInteractionField,uv,0).rgb;
    return float3(field.xy,saturate(field.z))*fade*saturate(_InteractionInfluence);
}
#endif
struct BladeShape { SG_SHAPE2 side, lean, wind; float width; float random; SG_SHAPE compression; };
#if defined(WG_INTERACTION)
void ApplyGrassInteraction(inout BladeShape s,float3 root)
{
    float3 field=SampleGrassInteraction(root);
    float amount=field.z;
    // The target centreline bend is bounded to .9h; normal bend <= 1h.
    // Direction may cancel when stamps overlap; compression is independent.
    float2 direction=field.xy/max(amount,1e-5);
    direction*=rsqrt(max(1,dot(direction,direction)));
    #if defined(SG_USE_HALF_SHAPE)
    SG_SHAPE2 target=(SG_SHAPE2)(.9*direction)-s.lean;
    s.wind=s.wind+(target-s.wind)*(SG_SHAPE)amount;
    #else
    s.wind=(SG_SHAPE2)lerp((float2)s.wind,.9*direction-(float2)s.lean,amount);
    #endif
    s.compression=(SG_SHAPE)amount;
}
#endif
BladeShape Shape(float3 root, float angle01, float r2, float4 profile,float exposure)
{
    BladeShape s;
    float r = angle01;
    float sn,cs; sincos(r * 6.28318530718,sn,cs);
    #if defined(SG_USE_HALF_SHAPE)
    s.side=(SG_SHAPE2)float2(-sn,cs);
    s.lean=(SG_SHAPE2)float2(cs,sn)*(SG_SHAPE)(clamp(profile.z,0,.45)*lerp(.4,1,r2));
    #else
    s.side=float2(-sn,cs);
    s.lean=float2(cs,sn)*clamp(profile.z,0,.45)*lerp(.4,1,r2);
    #endif
    float2 dir=_WindDirection.xy*rsqrt(max(dot(_WindDirection.xy,_WindDirection.xy),1e-6));
    float phase=dot(root.xz,dir)*_WindFrequency-_Time.y*_WindSpeed;
    float gust=.55+.45*sin(phase+.7*sin(phase*.43+root.z*.11));
    float2 perpendicular=float2(-dir.y,dir.x);
    float turbulence=sin(dot(root.xz,dir*.37+perpendicular*1.7)*_WindFrequency-_Time.y*_WindSpeed*1.31);
    // Convex blend bounds macro displacement to the same .5h budget as v0.3.
    float mixWeight=saturate(_WindTurbulence);
    #if defined(SG_USE_HALF_SHAPE)
    SG_SHAPE2 a=(SG_SHAPE2)(dir*gust), b=(SG_SHAPE2)(perpendicular*turbulence);
    SG_SHAPE2 field=a+(b-a)*(SG_SHAPE)mixWeight;
    s.wind=field*(SG_SHAPE)clamp(_WindStrength*profile.w,0,.5)+s.side*(SG_SHAPE)(clamp(_Flutter*profile.w,0,.05)*sin(_Time.y*_WindSpeed*3.1+r2*6.2831853));
    s.wind*=(SG_SHAPE)saturate(exposure);
    #else
    float2 field=lerp(dir*gust,perpendicular*turbulence,mixWeight);
    s.wind=field*clamp(_WindStrength*profile.w,0,.5)+s.side*clamp(_Flutter*profile.w,0,.05)*sin(_Time.y*_WindSpeed*3.1+r2*6.2831853);
    s.wind*=saturate(exposure);
    #endif
    s.width=lerp(profile.x,profile.y,r2); s.random=r2; s.compression=(SG_SHAPE)0.0;
    return s;
}
BladeShape Shape(float3 root,float angle01,float r2,float4 profile)
{
    return Shape(root,angle01,r2,profile,1);
}
// Compatibility with generated v0.7 Light Volumes shader sources until regenerated.
BladeShape Shape(float3 root,uint id,float r2)
{
    return Shape(root,Rand(id),r2,float4(_WidthRange.xy,_Bend,1));
}
float3 RestPosition(float3 root,float h,BladeShape s,float t,float side)
{
    float2 xz=h*s.lean*t*t+s.side*(side*s.width*.5*(1-t*t));
    return root+float3(xz.x,h*t,xz.y);
}
float BladeLengthScale(float2 bend)
{
    // Two-point Gauss-Legendre estimate of integral sqrt(1+4*|bend|^2*t^2) dt.
    float b2=dot(bend,bend);
    float arc=.5*(sqrt(1+.178632795*b2)+sqrt(1+2.488033872*b2));
    return lerp(1,rcp(arc),saturate(_LengthPreservation));
}
float3 DeformPosition(float3 rest,float h,BladeShape s,float t,float side,float widthScale)
{
    float2 bend=(float2)s.lean+(float2)s.wind;
    float lengthScale=BladeLengthScale(bend);
    float2 xz=h*(lengthScale*bend-s.lean)*t*t+s.side*(side*s.width*.5*(1-t*t)*(widthScale-1));
    return rest+float3(xz.x,h*t*(lengthScale*(1-.55*s.compression)-1),xz.y);
}
// Procedural carriers need no rest vertex. Evaluate the final curve directly,
// rather than adding the rest shape and then subtracting it again.
float3 EvaluateDeformedOffset(float h,BladeShape s,float t,float side,float widthScale)
{
    #if defined(SG_USE_HALF_CURVE)
    // Bounded unit-height coefficients; metric height, width and fade stay FP32.
    SG_CURVE2 bend=(SG_CURVE2)s.lean+(SG_CURVE2)s.wind;
    SG_CURVE b2=bend.x*bend.x+bend.y*bend.y;
    // Fit to inverse analytic arc length for squared bend in [0,1].
    // Half rounding may slightly exceed 1; sampled bound includes that margin.
    SG_CURVE inverseArc=(SG_CURVE)(1.0)+b2*((SG_CURVE)(-.65122171)+b2*((SG_CURVE)(.64974720)+b2*((SG_CURVE)(-.47921715)+b2*(SG_CURVE)(.15712820))));
    SG_CURVE lengthScale=(SG_CURVE)(1.0)+(inverseArc-(SG_CURVE)(1.0))*(SG_CURVE)saturate(_LengthPreservation);
    SG_CURVE2 curve=lengthScale*bend;
    SG_CURVE rise=lengthScale*((SG_CURVE)(1.0)-(SG_CURVE)(0.55)*(SG_CURVE)s.compression);
    float t2=t*t;
    float2 xz=h*(float2)curve*t2+(float2)s.side*(side*s.width*.5*(1-t2)*widthScale);
    return float3(xz.x,h*t*(float)rise,xz.y);
    #else
    float2 bend=(float2)s.lean+(float2)s.wind;
    float lengthScale=BladeLengthScale(bend);
    float t2=t*t;
    float2 xz=h*lengthScale*bend*t2+s.side*(side*s.width*.5*(1-t2)*widthScale);
    return float3(xz.x,h*t*lengthScale*(1-.55*s.compression),xz.y);
    #endif
}
float3 EvaluateDeformedBlade(float3 root,float h,BladeShape s,float t,float side,float widthScale)
{
    return root+EvaluateDeformedOffset(h,s,t,side,widthScale);
}
float3 BladeNormal(BladeShape s,float t)
{
    #if defined(SG_USE_HALF_NORMAL)
    SG_NORMAL2 bend=(SG_NORMAL2)s.lean+(SG_NORMAL2)s.wind;
    SG_NORMAL2 axis=(SG_NORMAL2)s.side;
    SG_NORMAL up=(SG_NORMAL)(1.0)-(SG_NORMAL)(0.55)*(SG_NORMAL)s.compression;
    SG_NORMAL slope=(SG_NORMAL)(2.0)*(SG_NORMAL)t*(bend.x*axis.y-bend.y*axis.x);
    SG_NORMAL3 n=SG_NORMAL3(-axis.y*up,slope,axis.x*up);
    n*=(SG_NORMAL)rsqrt((float)(n.x*n.x+n.y*n.y+n.z*n.z));
    return (float3)n;
    #else
    float2 bend=(float2)s.lean+(float2)s.wind;
    float3 n=normalize(cross(float3(s.side.x,0,s.side.y),float3(2*bend.x*t,1-.55*s.compression,2*bend.y*t)));
    return n;
    #endif
}
#endif

#ifndef WG_DATA
#define WG_DATA
Texture2D<float4> _Roots, _Blocks, _Lookup, _NativeMap, _Surface, _Normals;
float _SurfaceWidth, _NormalsWidth, _BoundsWidthMax;
#if defined(WG_TRAITS)
Texture2D<float4> _Traits, _SpeciesPalette;
float _TraitsWidth;
#endif
#if defined(WG_WIND_EXPOSURE) && !defined(WG_BAKED)
Texture2D<float4> _WindExposure;
float _WindExposureWidth;
#endif
float _RootWide, _PackedNormalTraits, _PackedSurfaceExposure;
float _RootsWidth, _BlocksWidth, _LookupWidth, _NativeMapWidth;
float4 _Grid; // camera grid origin x,z and cell size, width
float4 _GridInfo; // height, header count, slots offset, unused
float4 _NativeOrigin; // integer tile coordinates xyz, unused
float4 _TileSize; // x,y,z, unused
float4 Fetch(Texture2D<float4> tex,float width,uint index)
{
    uint w=(uint)width;
    // All baked atlas widths are powers of two; avoid runtime integer division.
    return tex.Load(int3(index & (w-1u),index >> (uint)firstbithigh(w),0));
}
struct Block { float3 origin; uint first; uint count; };
Block LoadBlock(uint id)
{
    float4 a=Fetch(_Blocks,_BlocksWidth,id);
    // Integer-valued float, including negative tile coordinates; floor is required.
    float tileY=floor(a.y*(1.0/2048.0));
    Block block; block.origin=float3(a.x,tileY*_TileSize.y,a.z);
    block.first=(uint)a.w; block.count=(uint)(a.y-tileY*2048.0); return block;
}
uint Decode16(uint a,uint b) { return a | (b<<8); }
void LoadRootLocal(Block block,uint rank,out float3 local,out float h,out uint id)
{
    id=block.first+rank;
    float4 q;
    #if defined(WG_MODERN_DATA)
    q=Fetch(_Roots,_RootsWidth,id);
    #else
    [branch] if(_RootWide>0.5) q=Fetch(_Roots,_RootsWidth,id);
    else {
    uint4 a=(uint4)round(Fetch(_Roots,_RootsWidth,id*2u)*255);
    uint4 b=(uint4)round(Fetch(_Roots,_RootsWidth,id*2u+1u)*255);
    q=float4(Decode16(a.x,a.y),Decode16(a.z,a.w),Decode16(b.x,b.y),Decode16(b.z,b.w)) / 65535.0;
    }
    #endif
    local=q.xyz*_TileSize.xyz; h=q.w*_HeightMax;
}
void LoadRoot(Block block,uint rank,out float3 root,out float h,out uint id)
{
    float3 local; LoadRootLocal(block,rank,local,h,id); root=block.origin+local;
}
bool CameraBlock(float3 camera,uint slot,out uint blockID)
{
    blockID=0;
    int2 cell=(int2)floor((camera.xz-_Grid.xy)/_Grid.z);
    if(any(cell<0) || cell.x >= (int)_Grid.w || cell.y >= (int)_GridInfo.x) return false;
    uint address=(uint)(cell.y*(int)_Grid.w+cell.x);
    float4 header=Fetch(_Lookup,_LookupWidth,address);
    if(slot >= (uint)header.y) return false;
    // New single-entry headers carry the one-based block ID directly.
    // Legacy headers have Z=0 and retain the original packed stream lookup.
    if(header.z>0.0){blockID=(uint)header.z-1u;return true;}
    uint entry=(uint)header.x+slot;
    blockID=(uint)Fetch(_Lookup,_LookupWidth,(uint)_GridInfo.y+entry/4u)[entry%4u];
    return true;
}
bool NativeBlock(out uint id)
{
    float3 pivot=mul(unity_ObjectToWorld,float4(0,0,0,1)).xyz;
    int3 cell=(int3)floor(pivot/_TileSize.xyz)-(int3)_NativeOrigin.xyz;
    id=0;
    if(any(cell<0) || any(cell>=8)) return false;
    uint x=(uint)(cell.x+8*(cell.z+8*cell.y));
    uint v=(uint)Fetch(_NativeMap,_NativeMapWidth,x).x;
    if(v==0u) return false;
    id=v-1u; return true;
}
bool OutsidePlane(float4 plane,float3 center,float3 extent)
{
    return dot(plane.xyz,center)+plane.w+dot(abs(plane.xyz),extent)<0;
}
bool BlockOutsideView(Block block)
{
    float3 center=block.origin+_TileSize.xyz*.5;
    float pad=_HeightMax+2*max(_WidthRange.y,_BoundsWidthMax)+.025;
    float3 extent=_TileSize.xyz*.5+float3(pad,_HeightMax+.025,pad);
    float4x4 vp=UNITY_MATRIX_VP;
    // Actual rendering eye; only reject if the entire deformed block is outside.
    return OutsidePlane(vp[3]+vp[0],center,extent) || OutsidePlane(vp[3]-vp[0],center,extent)
        || OutsidePlane(vp[3]+vp[1],center,extent) || OutsidePlane(vp[3]-vp[1],center,extent);
}
#endif

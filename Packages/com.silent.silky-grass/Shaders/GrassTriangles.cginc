#ifndef SG_TRIANGLE_DATA
#define SG_TRIANGLE_DATA
// RGBAFloat atlases. A four-texel triangle record contains origin, edges,
// count/phase/seed and sampled surface attributes (legacy inline layout), or
// an appended descriptor table when multiple species share the same surface.
// Work blocks contain only
// a triangle ID and aligned rank start. No per-root storage.
Texture2D<float4> _TriRecords, _TriHeaders, _TriWork;
float4 _TriGrid;    // region tile origin XZ, width, height
float4 _TriAtlas;   // record, header and work atlas widths; peak work blocks/tile
float4 _TriWindow;  // relative tile rectangle XZ, width, draw slot offset
float4 _TriDispatch; // window offset atlas width (0 = rectangle), total slots (0 = old bake)
Texture2D<float4> _TriWindowMap;
float4 _TriControl; // work block capacity, root offset, clump size, clump density
float4 _FieldLattice; // negative descriptor offset (0 = legacy), global seed halves, minimum height
float4 _FieldClump;
float _FieldWindResponse;
float4 _FieldBloom;
float4 TriLoad(Texture2D<float4> tex,uint width,uint i)
{
    // The baker has always allocated power-of-two atlas widths (1..1024).
    return tex.Load(int3(i & (width-1u), i >> (uint)firstbithigh(width), 0));
}
float TriClump(float2 p,uint seed)
{
    float2 coord=p/_TriControl.z;
    int2 c=(int2)floor(coord);float2 f=frac(coord);f=f*f*(3-2*f);
    uint x=asuint(c.x),z=asuint(c.y);
    uint a=x*0x9e3779b9u,b=(x+1u)*0x9e3779b9u;
    uint k=z*0x85ebca6bu^seed,l=(z+1u)*0x85ebca6bu^seed;
    return lerp(lerp(Rand(a^k),Rand(b^k),f.x),lerp(Rand(a^l),Rand(b^l),f.x),f.y);
}
bool FieldRoot(float3 camera,uint slot,uint lod,out float3 root,out float h,out uint id,out uint rank,out float angle,out float2 normal,out float4 color
#if defined(WG_GROUND_LIGHTMAP)
    ,out uint bakedLightIndex
#endif
)
{
    #if defined(WG_GROUND_LIGHTMAP)
    bakedLightIndex=0;
    #endif
    root=0;h=0;id=0;rank=0;angle=0;normal=.5;color=float4(_RootColor.rgb,1);
    // All centroid tiles fit a fixed camera-relative window; the one-tile
    // apron covers the longest permitted triangle edge and camera snap residual.
    const float tile=4;
    float2 local=camera.xz-_TriGrid.xy*tile;
    float2 delta=max(max(-local,local-_TriGrid.zw*tile),0);
    float outer=_Distances[lod];
    if(dot(delta,delta)>(outer+tile*1.415)*(outer+tile*1.415))return false;
    uint index=slot+(uint)_TriWindow.w;
    if(_TriDispatch.y>0 && index>=(uint)_TriDispatch.y)return false;
    uint lodShift=2u*lod;
    uint stride=1u<<lodShift,blockShift=(uint)firstbithigh((uint)_TriControl.x)-lodShift;
    uint perBlock=1u<<blockShift,peak=(uint)_TriAtlas.w;
    uint linearBlock=index>>blockShift;
    uint tileSlot=linearBlock/peak,width=(uint)abs(_TriWindow.z);
    int2 cell;
    UNITY_BRANCH if(_TriDispatch.x>0)
        cell=(int2)floor(local/tile)+(int2)TriLoad(_TriWindowMap,(uint)_TriDispatch.x,tileSlot).xy;
    else
    {
        cell=int2(tileSlot%width,tileSlot/width);
        if(_TriWindow.z>0)cell+=(int2)floor(local/tile)+(int2)_TriWindow.xy;
    }
    if(any(cell<0)||any(cell>=(int2)_TriGrid.zw))return false;
    // Coherent rejection of a tile expanded by one tile on either side.
    float2 low=float2(cell)*tile-local-tile,high=low+3*tile;
    float2 nearest=max(max(low,-high),0);
    if(dot(nearest,nearest)>outer*outer)return false;
    if(lod>0u){float inner=_Distances[lod-1u];float2 farthest=max(abs(low),abs(high));if(dot(farthest,farthest)<inner*inner)return false;}
    uint blockSlot=linearBlock-tileSlot*peak;
    float4 header=TriLoad(_TriHeaders,(uint)_TriAtlas.y,(uint)cell.y*(uint)_TriGrid.z+(uint)cell.x);
    if(blockSlot>=(uint)header.y)return false;
    float4 work=TriLoad(_TriWork,(uint)_TriAtlas.z,(uint)header.x+blockSlot);
    uint triId=(uint)work.x,geometryId=triId;
    rank=(uint)work.y+(index & (perBlock-1u))*stride;
    uint atlasWidth=(uint)_TriAtlas.x;
    uint count=0,phase=0,profileSeed=0;
    bool sharedLayout=_FieldLattice.x<0;
    UNITY_BRANCH if(sharedLayout)
    {
        float4 desc=TriLoad(_TriRecords,atlasWidth,(uint)(-_FieldLattice.x)+triId);
        geometryId=(uint)desc.x;count=(uint)desc.y;
        uint bits=(uint)desc.z;phase=bits&15u;profileSeed=bits>>4;
        if(rank<phase || rank-phase>=count)return false;
    }
    uint baseIndex=geometryId*4u;
    // Four-texel records are aligned; a nonempty record atlas is at least
    // four texels wide, so the record cannot cross an atlas row.
    int2 recordCoord=int2(baseIndex & (atlasWidth-1u), baseIndex >> (uint)firstbithigh(atlasWidth));
    float4 a=_TriRecords.Load(int3(recordCoord,0)),e=_TriRecords.Load(int3(recordCoord+int2(1,0),0));
    UNITY_BRANCH if(!sharedLayout)
    {
        phase=(uint)e.w;
        if(rank<phase || rank-phase>=(uint)a.w)return false;
    }
    float4 f=_TriRecords.Load(int3(recordCoord+int2(2,0),0));
    if(!sharedLayout)profileSeed=(uint)f.w;
    uint seed=(uint)_FieldLattice.y|((uint)_FieldLattice.z<<16);
    id=Hash(triId*0x9e3779b9u ^ rank*0x85ebca6bu ^ profileSeed ^ seed);
    float2 bary=float2(Rand(id^0x85ebca6bu),Rand(id^0xc2b2ae35u));
    if(bary.x+bary.y>1)bary=1-bary;
    root=a.xyz+e.xyz*bary.x+f.xyz*bary.y;
    root.y+=_TriControl.y;
    if(abs(root.y-camera.y)>=_Distances.z)return false;
    float2 offset=root.xz-camera.xz;float d2=dot(offset,offset);
    if(d2>=outer*outer)return false;
    if(lod>0u){float inner=_Distances[lod-1u];if(d2<inner*inner)return false;}
    float pad=_HeightMax+2*max(_WidthRange.y,_BoundsWidthMax)+.025;
    float3 extent=float3(pad,_HeightMax+.025,pad);
    float4x4 vp=UNITY_MATRIX_VP;
    if(OutsidePlane(vp[3]+vp[0],root,extent)||OutsidePlane(vp[3]-vp[0],root,extent)||
       OutsidePlane(vp[3]+vp[1],root,extent)||OutsidePlane(vp[3]-vp[1],root,extent))return false;
    float clump=TriClump(root.xz,seed);
    if(Rand(id^0x27d4eb2fu)>=lerp(1,clump,_TriControl.w))return false;
    #if defined(WG_GROUND_LIGHTMAP)
    bakedLightIndex=geometryId;
    #endif
    float4 attr=_TriRecords.Load(int3(recordCoord+int2(3,0),0));
    uint2 packed=(uint2)attr.xy;
    h=lerp(_FieldLattice.w,_HeightMax,lerp(Rand(id^0x165667b1u),clump,_FieldClump.x))*((packed.y&255u)*(1.0/255.0));
    angle=Rand(id);float orientation=(packed.y>>8)*(1.0/256.0);
    angle=frac(angle+(frac(orientation-angle+.5)-.5)*_FieldClump.y);
    normal=float2(packed.x&255u,packed.x>>8)*(1.0/255.0);
    #if defined(WG_SURFACE)
    uint2 rgba=(uint2)attr.zw;
    color=float4(rgba.x&255u,rgba.x>>8,rgba.y&255u,rgba.y>>8)*(1.0/255.0);
    #endif
    return true;
}
#endif

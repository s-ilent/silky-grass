#ifndef SG_FIELD_DATA
#define SG_FIELD_DATA
// One texel per surface sample, independent of grass density. Geometry RGBA16
// UNorm: relative height, X/Z gradients, packed 8-bit coverage and clump value.
// Planar fields store only height and coverage/clump (RG16); constant gradients
// and optional constant attributes/colour use the exact encoded material values.
Texture2D<float4> _FieldGeom, _FieldAttr, _FieldColor;
float4 _FieldGrid; // world origin XZ, sample spacing, inverse spacing
float4 _FieldSize; // logical dimensions
#if defined(WG_FIELD_SPARSE)
Texture2D<float4> _FieldTileMap;
float _FieldTileShift;
#endif
#if defined(WG_FIELD_WORK)
Texture2D<uint> _FieldWork;
float4 _FieldWorkGrid, _FieldWorkInfo;
uint FieldWorkLoad(uint i)
{
    uint shift=(uint)_FieldWorkInfo.z;
    return _FieldWork.Load(int3(i&((1u<<shift)-1u),i>>shift,0));
}
#endif
float4 _FieldPlane, _FieldUniformAttr, _FieldUniformColor;
#if defined(WG_FIELD_GRADIENT_BC5)
Texture2D<float4> _FieldGradient;
float4 _FieldGradientRange; // world gradient offset XY, scale ZW
#endif
float4 _FieldAttributePair;
float4 _FieldHeight; // base Y, range Y, max gradient, root offset
float4 _FieldLattice; // fine lattice spacing, seed low/high, minimum height
float4 _FieldClump; // height and orientation correlations
float _FieldWindResponse;
float4 _FieldBloom;
#if defined(WG_FIELD_MIXTURE)
Texture2D<float4> _FieldMixture, _FieldWeights;
float _FieldSpecies;
#endif
#if defined(WG_FIELD_PAINT)
Texture2D<float4> _FieldPaint;
float4 _FieldPaintRect;
float _FieldPaintInitial;
#endif
float4 _FieldWindow; // camera-relative coarse grid rectangle origin, width, draw start
float4 _FieldDispatch; // ring edge, ring hole, total logical slots (0 = old bake), reserved
#if defined(WG_FIELD_PAIR)
float4 _FieldPairLattice, _FieldPairWindow, _FieldPairDispatch;
float4 _FieldPairInfo; // max height, species ID, first range length, reserved
float4 _FieldPairProfile; // width range, bend, wind response
float4 _FieldPairRootColor, _FieldPairTipColor;
bool FieldSecondary(uint slot){return slot>=(uint)_FieldPairInfo.z;}
#endif
uint FieldHash(int2 coord,uint seed)
{
    return Hash(asuint(coord.x)*0x9e3779b9u ^ asuint(coord.y)*0x85ebca6bu ^ seed);
}
bool FieldRoot(float3 camera,uint slot,uint lod,out float3 root,out float h,out uint id,out uint rank,out float angle,out float2 normal,out float4 color
#if defined(WG_GROUND_LIGHTMAP)
    ,out int2 bakedLightCell
#endif
)
{
    #if defined(WG_GROUND_LIGHTMAP)
    bakedLightCell=0;
    #endif
    root=0;h=0;id=0;rank=0;angle=0;normal=.5;color=float4(_RootColor.rgb,1);
    #if defined(WG_FIELD_PAIR)
    float4 lattice=_FieldLattice,window=_FieldWindow,dispatch=_FieldDispatch;
    float heightMax=_HeightMax,widthMax=_WidthRange.y;
    #if defined(WG_FIELD_MIXTURE)
    uint speciesIndex=(uint)_FieldSpecies;
    #endif
    bool secondary=FieldSecondary(slot);
    if(secondary)
    {
        slot-=(uint)_FieldPairInfo.z;
        lattice=_FieldPairLattice;window=_FieldPairWindow;dispatch=_FieldPairDispatch;
        heightMax=_FieldPairInfo.x;widthMax=_FieldPairProfile.y;
        #if defined(WG_FIELD_MIXTURE)
        speciesIndex=(uint)_FieldPairInfo.y;
        #endif
    }
    #define FIELD_LATTICE lattice
    #define FIELD_WINDOW window
    #define FIELD_DISPATCH dispatch
    #define FIELD_HEIGHT_MAX heightMax
    #define FIELD_WIDTH_MAX widthMax
    #define FIELD_SPECIES speciesIndex
    #else
    // Preserve the original single-profile expressions exactly; no selection
    // code, extra locals or extra uniform references in the ordinary variant.
    #define FIELD_LATTICE _FieldLattice
    #define FIELD_WINDOW _FieldWindow
    #define FIELD_DISPATCH _FieldDispatch
    #define FIELD_HEIGHT_MAX _HeightMax
    #define FIELD_WIDTH_MAX _WidthRange.y
    #define FIELD_SPECIES (uint)_FieldSpecies
    #endif
    float spacing=FIELD_LATTICE.x;
    int step=1<<lod;
    float2 localCamera=camera.xz-_FieldGrid.xy;
    // Far outside the field: reject before any integer coordinate conversion.
    float2 delta=max(max(-localCamera,localCamera-_FieldSize.xy*_FieldGrid.z),0);
    if(dot(delta,delta)>_Distances.z*_Distances.z)return false;
    #if defined(WG_FIELD_WORK)
    uint index=slot+(uint)FIELD_WINDOW.w;
    if(index>=(uint)FIELD_DISPATCH.z)return false;
    uint workShift=(uint)_FieldWorkInfo.w;
    uint block=index>>(2u*workShift),workOffset=index&((1u<<(2u*workShift))-1u);
    uint start=0;
    UNITY_BRANCH if(_FieldWorkInfo.x>0)
    {
        int2 bin=(int2)floor(localCamera*_FieldWorkGrid.z)-(int2)_FieldWorkGrid.xy;
        if(any(bin<0)||any(bin>=(int2)_FieldWorkInfo.xy))return false;
        uint header=FieldWorkLoad((uint)bin.y*(uint)_FieldWorkInfo.x+(uint)bin.x);
        if(block>=(header>>17))return false;
        start=header&131071u;
    }
    uint blockWord=FieldWorkLoad(start+block);
    int2 blockCell=int2(blockWord&65535u,blockWord>>16);
    int2 logical=((blockCell<<workShift)+int2(workOffset&((1u<<workShift)-1u),workOffset>>workShift))*step;
    #else
    // Negative width selects a fixed field-local lattice (small plots).
    // Existing materials use a positive width and retain camera-relative addressing.
    int2 cameraCell=0;
    if(FIELD_WINDOW.z>0)cameraCell=(int2)floor(localCamera/(spacing*step));
    uint index=slot+(uint)FIELD_WINDOW.w, width=(uint)abs(FIELD_WINDOW.z);
    if(FIELD_DISPATCH.z>0 && index>=(uint)FIELD_DISPATCH.z)return false;
    int2 origin=(int2)FIELD_WINDOW.xy;
    // All four disjoint strips in one draw range. Choose the rectangle
    // before division; each index addresses exactly the old logical cell.
    UNITY_BRANCH if(FIELD_DISPATCH.x>0)
    {
        uint edge=(uint)FIELD_DISPATCH.x,hole=(uint)FIELD_DISPATCH.y;
        uint strip=width*edge;
        bool wide=index<2u*strip;
        uint offset=wide?index:index-2u*strip;
        uint span=wide?strip:edge*hole;
        bool second=offset>=span;
        index=second?offset-span:offset;
        uint gap=edge+hole;
        origin+=int2(!wide && second?gap:0,wide?(second?gap:0):edge);
        width=wide?width:edge;
    }
    int2 logical=(cameraCell+origin+int2(index%width,index/width))*step;
    #endif
    uint seed=(uint)FIELD_LATTICE.y | ((uint)FIELD_LATTICE.z<<16);
    // A deterministic XOR permutation within each 4x4 fine-cell group preserves
    // all 16 near roots, 4 middle roots and 1 far root, with identical positions.
    uint perm=FieldHash(logical>>2,seed^0x4cf5ad43u);
    int2 physical=logical ^ int2(perm&3u,(perm>>2)&3u);
    uint2 bits=(uint2)logical&3u;
    rank=(bits.x&1u)|((bits.y&1u)<<1)|((bits.x&2u)<<1)|((bits.y&2u)<<2);
    id=FieldHash(logical,seed);
    float2 local=(float2(physical)+float2(Rand(id^0x85ebca6bu),Rand(id^0xc2b2ae35u)))*spacing;
    float2 offset=local-localCamera;
    float d2=dot(offset,offset),outer=_Distances[lod];
    if(d2>=outer*outer)return false;
    if(lod>0u){float inner=_Distances[lod-1u];if(d2<inner*inner)return false;}
    int2 cell=(int2)floor(local*_FieldGrid.w);
    if(any(cell<0)||any(cell>=(int2)_FieldSize.xy))return false;
    int2 texel=cell;
    #if defined(WG_FIELD_SPARSE)
    uint tile=(uint)round(_FieldTileMap.Load(int3(cell>>4,0)).r*65535.0);
    if(tile==0u)return false;
    tile--;
    uint shift=(uint)_FieldTileShift;
    texel=int2(tile&((1u<<shift)-1u),tile>>shift)*16+(cell&15);
    #endif
    float4 data=_FieldGeom.Load(int3(texel,0));
    #if defined(WG_FIELD_PLANAR) || defined(WG_FIELD_PLANAR_UNIFORM) || defined(WG_FIELD_GRADIENT_BC5)
    uint packed=(uint)round(data.y*65535.0);
    #else
    uint packed=(uint)round(data.w*65535.0);
    #endif
    uint density=packed&255u;
    if(density==0u || Rand(id^0x27d4eb2fu)>=density*(1.0/255.0))return false;
    #if defined(WG_FIELD_MIXTURE)
    uint2 mixtureBytes=(uint2)round(_FieldMixture.Load(int3(texel,0)).rg*255.0);
    uint mixture=mixtureBytes.x|(mixtureBytes.y<<8);
    float share=_FieldWeights.Load(int3(FIELD_SPECIES,mixture,0)).r;
    if(share<=0 || Rand(id^0x165667b9u)>=share)return false;
    #endif
    #if defined(WG_FIELD_PAINT)
    int2 paintCell=cell-(int2)_FieldPaintRect.xy;
    float paint=_FieldPaintInitial;
    if(all(paintCell>=0) && all(paintCell<(int2)_FieldPaintRect.zw))paint=_FieldPaint.Load(int3(paintCell,0)).r;
    if(paint<=0 || Rand(id^0x8427b61du)>=paint)return false;
    #endif
    float2 rel=local-(float2(cell)+.5)*_FieldGrid.z;
    #if defined(WG_FIELD_PLANAR) || defined(WG_FIELD_PLANAR_UNIFORM)
    float2 gradient=(_FieldPlane.xy*2-1)*_FieldHeight.z;
    #elif defined(WG_FIELD_GRADIENT_BC5)
    float2 gradient=_FieldGradient.Load(int3(texel,0)).rg*_FieldGradientRange.zw+_FieldGradientRange.xy;
    #else
    float2 gradient=(data.yz*2-1)*_FieldHeight.z;
    #endif
    root=float3(_FieldGrid.x+local.x,_FieldHeight.x+data.x*_FieldHeight.y+dot(rel,gradient)+_FieldHeight.w,_FieldGrid.y+local.y);
    if(abs(root.y-camera.y)>=_Distances.z)return false;
    // Conservative per-root view rejection, including wind, height and width.
    float pad=FIELD_HEIGHT_MAX+2*max(FIELD_WIDTH_MAX,_BoundsWidthMax)+.025;
    float3 extent=float3(pad,FIELD_HEIGHT_MAX+.025,pad);
    float4x4 vp=UNITY_MATRIX_VP;
    if(OutsidePlane(vp[3]+vp[0],root,extent)||OutsidePlane(vp[3]-vp[0],root,extent)||
       OutsidePlane(vp[3]+vp[1],root,extent)||OutsidePlane(vp[3]-vp[1],root,extent))return false;
    #if defined(WG_GROUND_LIGHTMAP)
    #if defined(WG_GROUND_LIGHTMAP_AFFINE)
    bakedLightCell=cell;
    #else
    bakedLightCell=texel;
    #endif
    #endif
    #if defined(WG_FIELD_PLANAR_UNIFORM)
    float4 attr=_FieldUniformAttr;
    #else
    float4 attr=_FieldAttr.Load(int3(texel,0));
    #if defined(WG_FIELD_NORMAL_CONSTANT)
    attr=float4(_FieldAttributePair.xy,attr.rg);
    #elif defined(WG_FIELD_NORMAL_BC5)
    attr=float4(attr.rg,_FieldAttributePair.xy);
    #endif
    #endif
    float clump=(packed>>8)*(1.0/255.0);
    h=lerp(FIELD_LATTICE.w,FIELD_HEIGHT_MAX,lerp(Rand(id^0x165667b1u),clump,_FieldClump.x))*attr.b;
    angle=Rand(id);
    float target=attr.a*(255.0/256.0);
    angle=frac(angle+(frac(target-angle+.5)-.5)*_FieldClump.y);
    normal=attr.rg;
    #if defined(WG_FIELD_CONSTANT_COLOR)
    color=_FieldUniformColor;
    #elif defined(WG_SURFACE)
    color=_FieldColor.Load(int3(texel,0));
    #endif
    #undef FIELD_LATTICE
    #undef FIELD_WINDOW
    #undef FIELD_DISPATCH
    #undef FIELD_HEIGHT_MAX
    #undef FIELD_WIDTH_MAX
    #undef FIELD_SPECIES
    return true;
}
#endif

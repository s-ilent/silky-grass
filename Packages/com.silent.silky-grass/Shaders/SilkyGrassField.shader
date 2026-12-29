// Dedicated landscape variant of SilkyGrass.shader. Keep common shading in the shared includes.
Shader "Silky Grass/Opaque Surface Field"
{
    Properties
    {
        // SG_BAKED_LIGHT_PROPERTIES_BEGIN
        [HideInInspector] _GroundLightmap("Ground lightmap data (legacy or atlas address)",2D)="black"{}
        [HideInInspector] _GroundLightmapWidth("Baked illumination width",Float)=1
        [HideInInspector] _GroundLightmapRefInfo("Ground atlas reference format",Vector)=(0,1,0,0)
        [HideInInspector][NoScaleOffset] _GroundLightColor0("Source lightmap 0",2D)="black"{}
        [HideInInspector][NoScaleOffset] _GroundLightDir0("Source lightmap direction 0",2D)="black"{}
        [HideInInspector][NoScaleOffset] _GroundLightColor1("Source lightmap 1",2D)="black"{}
        [HideInInspector][NoScaleOffset] _GroundLightDir1("Source lightmap direction 1",2D)="black"{}
        [HideInInspector][NoScaleOffset] _GroundLightColor2("Source lightmap 2",2D)="black"{}
        [HideInInspector][NoScaleOffset] _GroundLightDir2("Source lightmap direction 2",2D)="black"{}
        [HideInInspector][NoScaleOffset] _GroundLightColor3("Source lightmap 3",2D)="black"{}
        [HideInInspector][NoScaleOffset] _GroundLightDir3("Source lightmap direction 3",2D)="black"{}
        [HideInInspector][NoScaleOffset] _GroundLightColor4("Source lightmap 4",2D)="black"{}
        [HideInInspector][NoScaleOffset] _GroundLightDir4("Source lightmap direction 4",2D)="black"{}
        [HideInInspector][NoScaleOffset] _GroundLightColor5("Source lightmap 5",2D)="black"{}
        [HideInInspector][NoScaleOffset] _GroundLightDir5("Source lightmap direction 5",2D)="black"{}
        [HideInInspector][NoScaleOffset] _GroundLightColor6("Source lightmap 6",2D)="black"{}
        [HideInInspector][NoScaleOffset] _GroundLightDir6("Source lightmap direction 6",2D)="black"{}
        [HideInInspector][NoScaleOffset] _GroundLightColor7("Source lightmap 7",2D)="black"{}
        [HideInInspector][NoScaleOffset] _GroundLightDir7("Source lightmap direction 7",2D)="black"{}
        [HideInInspector][NoScaleOffset] _GroundLightColor8("Source lightmap 8",2D)="black"{}
        [HideInInspector][NoScaleOffset] _GroundLightDir8("Source lightmap direction 8",2D)="black"{}
        [HideInInspector][NoScaleOffset] _GroundLightColor9("Source lightmap 9",2D)="black"{}
        [HideInInspector][NoScaleOffset] _GroundLightDir9("Source lightmap direction 9",2D)="black"{}
        [HideInInspector][NoScaleOffset] _GroundLightColor10("Source lightmap 10",2D)="black"{}
        [HideInInspector][NoScaleOffset] _GroundLightDir10("Source lightmap direction 10",2D)="black"{}
        [HideInInspector][NoScaleOffset] _GroundLightColor11("Source lightmap 11",2D)="black"{}
        [HideInInspector][NoScaleOffset] _GroundLightDir11("Source lightmap direction 11",2D)="black"{}
        [HideInInspector][NoScaleOffset] _GroundLightColor12("Source lightmap 12",2D)="black"{}
        [HideInInspector][NoScaleOffset] _GroundLightDir12("Source lightmap direction 12",2D)="black"{}
        [HideInInspector][NoScaleOffset] _GroundLightColor13("Source lightmap 13",2D)="black"{}
        [HideInInspector][NoScaleOffset] _GroundLightDir13("Source lightmap direction 13",2D)="black"{}
        [HideInInspector][NoScaleOffset] _GroundLightColor14("Source lightmap 14",2D)="black"{}
        [HideInInspector][NoScaleOffset] _GroundLightDir14("Source lightmap direction 14",2D)="black"{}
        [HideInInspector][NoScaleOffset] _GroundLightColor15("Source lightmap 15",2D)="black"{}
        [HideInInspector][NoScaleOffset] _GroundLightDir15("Source lightmap direction 15",2D)="black"{}
        [HideInInspector][NoScaleOffset] _GroundLightColor16("Source lightmap 16",2D)="black"{}
        [HideInInspector][NoScaleOffset] _GroundLightDir16("Source lightmap direction 16",2D)="black"{}
        [HideInInspector][NoScaleOffset] _GroundLightColor17("Source lightmap 17",2D)="black"{}
        [HideInInspector][NoScaleOffset] _GroundLightDir17("Source lightmap direction 17",2D)="black"{}
        [HideInInspector][NoScaleOffset] _GroundLightColor18("Source lightmap 18",2D)="black"{}
        [HideInInspector][NoScaleOffset] _GroundLightDir18("Source lightmap direction 18",2D)="black"{}
        [HideInInspector][NoScaleOffset] _GroundLightColor19("Source lightmap 19",2D)="black"{}
        [HideInInspector][NoScaleOffset] _GroundLightDir19("Source lightmap direction 19",2D)="black"{}
        [HideInInspector][NoScaleOffset] _GroundLightColor20("Source lightmap 20",2D)="black"{}
        [HideInInspector][NoScaleOffset] _GroundLightDir20("Source lightmap direction 20",2D)="black"{}
        [HideInInspector][NoScaleOffset] _GroundLightColor21("Source lightmap 21",2D)="black"{}
        [HideInInspector][NoScaleOffset] _GroundLightDir21("Source lightmap direction 21",2D)="black"{}
        [HideInInspector][NoScaleOffset] _GroundLightColor22("Source lightmap 22",2D)="black"{}
        [HideInInspector][NoScaleOffset] _GroundLightDir22("Source lightmap direction 22",2D)="black"{}
        [HideInInspector][NoScaleOffset] _GroundLightColor23("Source lightmap 23",2D)="black"{}
        [HideInInspector][NoScaleOffset] _GroundLightDir23("Source lightmap direction 23",2D)="black"{}
        [HideInInspector][NoScaleOffset] _GroundLightColor24("Source lightmap 24",2D)="black"{}
        [HideInInspector][NoScaleOffset] _GroundLightDir24("Source lightmap direction 24",2D)="black"{}
        [HideInInspector][NoScaleOffset] _GroundLightColor25("Source lightmap 25",2D)="black"{}
        [HideInInspector][NoScaleOffset] _GroundLightDir25("Source lightmap direction 25",2D)="black"{}
        [HideInInspector][NoScaleOffset] _GroundLightColor26("Source lightmap 26",2D)="black"{}
        [HideInInspector][NoScaleOffset] _GroundLightDir26("Source lightmap direction 26",2D)="black"{}
        [HideInInspector][NoScaleOffset] _GroundLightColor27("Source lightmap 27",2D)="black"{}
        [HideInInspector][NoScaleOffset] _GroundLightDir27("Source lightmap direction 27",2D)="black"{}
        [HideInInspector][NoScaleOffset] _GroundLightColor28("Source lightmap 28",2D)="black"{}
        [HideInInspector][NoScaleOffset] _GroundLightDir28("Source lightmap direction 28",2D)="black"{}
        [HideInInspector][NoScaleOffset] _GroundLightColor29("Source lightmap 29",2D)="black"{}
        [HideInInspector][NoScaleOffset] _GroundLightDir29("Source lightmap direction 29",2D)="black"{}
        [HideInInspector][NoScaleOffset] _GroundLightColor30("Source lightmap 30",2D)="black"{}
        [HideInInspector][NoScaleOffset] _GroundLightDir30("Source lightmap direction 30",2D)="black"{}
        [HideInInspector][NoScaleOffset] _GroundLightColor31("Source lightmap 31",2D)="black"{}
        [HideInInspector][NoScaleOffset] _GroundLightDir31("Source lightmap direction 31",2D)="black"{}
        [HideInInspector] _GroundLightmapAffineU("Ground atlas U transform",Vector)=(0,0,0,0)
        [HideInInspector] _GroundLightmapAffineV("Ground atlas V transform",Vector)=(0,0,0,0)
        // SG_BAKED_LIGHT_PROPERTIES_END
        // SG_OPTIONAL_LIGHT_VOLUME_PROPERTIES
        [Toggle(WG_SPECULAR)] _Specular("Specular highlights",Float)=0
        _SpecularStrength("Specular strength",Range(0,1))=.8
        _SpecularRoughness("Specular roughness",Range(.4,1))=.48
        _SpecularFiltering("Distant highlight filtering",Range(0,1))=1
        [Toggle(WG_TRANSMISSION)] _Transmission("Transmission",Float)=0
        _TransmissionStrength("Transmission strength",Range(0,1))=.5
        _TransmissionColor("Transmission colour",Color)=(1,.85,.45,1)
        _TransmissionDistortion("Transmission distortion",Range(0,1))=.2
        _TransmissionPower("Transmission power",Range(.1,10))=2
        _TransmissionShadowStrength("Transmission shadow strength",Range(0,1))=1
        [Toggle(WG_MIXED_PRECISION)] _MixedPrecision("Mixed precision (experimental, D3D11)",Float)=0
        [Toggle(WG_RELATIVE_GEOMETRY)] _RelativeGeometry("Camera-relative projection (experimental)",Float)=0
        _InteractionInfluence("Interactive deformation",Range(0,1))=1
        [HideInInspector] _Roots("Roots",2D)="black"{}
        [HideInInspector] _FieldGeom("Field geometry",2D)="black"{}
        [HideInInspector] _FieldAttr("Field attributes",2D)="black"{}
        [HideInInspector] _FieldColor("Field surface",2D)="white"{}
        [HideInInspector] _FieldGradient("Field gradients",2D)="black"{}
        [HideInInspector] _FieldGradientRange("Field gradient range",Vector)=(0,0,0,0)
        [HideInInspector] _FieldAttributePair("Field attribute pair",Vector)=(.5,.5,0,0)
        [HideInInspector] _FieldPlane("Encoded field plane",Vector)=(.5,.5,0,0)
        [HideInInspector] _FieldUniformAttr("Uniform field attributes",Vector)=(.5,.5,1,0)
        [HideInInspector] _FieldUniformColor("Uniform field colour",Vector)=(1,1,1,1)
        [HideInInspector] _FieldGrid("Field grid",Vector)=(0,0,.25,4)
        [HideInInspector] _FieldTileMap("Sparse tile addresses",2D)="black" {}
        [HideInInspector] _FieldWork("Sparse work ranges",2D)="black" {}
        [HideInInspector] _FieldWorkGrid("Work camera bin",Vector)=(0,0,0,0)
        [HideInInspector] _FieldWorkInfo("Work dimensions",Vector)=(0,0,0,0)
        [HideInInspector] _FieldTileShift("Sparse atlas column shift",Float)=0
        [HideInInspector] _FieldSize("Field size",Vector)=(1,1,0,0)
        [HideInInspector] _FieldHeight("Field height",Vector)=(0,1,1,0)
        [HideInInspector] _FieldLattice("Field lattice",Vector)=(.05,0,0,.09)
        [HideInInspector] _FieldClump("Field clump",Vector)=(0,0,0,0)
        [HideInInspector] _FieldPaint("Species paint",2D)="white"{}
        [HideInInspector] _FieldPaintRect("Species paint rectangle",Vector)=(0,0,0,0)
        [HideInInspector] _FieldPaintInitial("Species paint outside",Float)=1
        [HideInInspector] _FieldMixture("Field mixture IDs",2D)="black"{}
        [HideInInspector] _FieldWeights("Field species weights",2D)="white"{}
        [HideInInspector] _FieldSpecies("Field species index",Float)=0
        [HideInInspector] _FieldWindResponse("Field wind response",Float)=1
        [HideInInspector] _FieldBloom("Field bloom",Color)=(.95,.85,.55,1)
        [HideInInspector] _FieldWindow("Field window",Vector)=(0,0,1,0)
        [HideInInspector] _FieldDispatch("Field dispatch",Vector)=(0,0,0,0)
        // SG_FIELD_PAIR_PROPERTIES_BEGIN
        [HideInInspector] _FieldPairLattice("Second lattice",Vector)=(.05,0,0,.09)
        [HideInInspector] _FieldPairWindow("Second window",Vector)=(0,0,1,0)
        [HideInInspector] _FieldPairDispatch("Second dispatch",Vector)=(0,0,0,0)
        [HideInInspector] _FieldPairInfo("Second profile range",Vector)=(.4,0,0,0)
        [HideInInspector] _FieldPairProfile("Second shape",Vector)=(.008,.02,.22,1)
        [HideInInspector] _FieldPairRootColor("Second root colour",Color)=(.18,.27,.07,1)
        [HideInInspector] _FieldPairTipColor("Second tip colour",Color)=(.53,.64,.22,1)
        // SG_FIELD_PAIR_PROPERTIES_END
        [HideInInspector] _PackedNormalTraits("Packed normals and traits",Float)=0
        [HideInInspector] _PackedSurfaceExposure("Packed surface and exposure",Float)=0
        [HideInInspector] _WindExposure("Wind exposure",2D)="white"{}
        [HideInInspector] _WindExposureWidth("Exposure atlas width",Float)=1
        _WindExposureInfluence("Baked wind shelter influence",Range(0,1))=1
        [HideInInspector] _Blocks("Blocks",2D)="black"{}
        [HideInInspector] _Lookup("Camera lists",2D)="black"{}
        [HideInInspector] _NativeMap("Native lookup",2D)="black"{}
        [HideInInspector] _Surface("Surface albedo and AO",2D)="white"{}
        [HideInInspector] _Normals("Surface normals",2D)="gray"{}
        [HideInInspector] _Traits("Species and orientation",2D)="black"{}
        [HideInInspector] _SpeciesPalette("Species palette",2D)="black"{}
        [HideInInspector] _TraitsWidth("Traits width",Float)=1
        [HideInInspector] _BoundsWidthMax("Baked maximum width",Float)=0
        [HideInInspector] _SurfaceWidth("Surface width",Float)=1
        [HideInInspector] _NormalsWidth("Normals width",Float)=1
        [HideInInspector] _RootWide("Root format",Float)=0
        [HideInInspector] _RootsWidth("Root width",Float)=1
        [HideInInspector] _BlocksWidth("Block width",Float)=1
        [HideInInspector] _LookupWidth("Lookup width",Float)=1
        [HideInInspector] _NativeMapWidth("Native map width",Float)=1
        [HideInInspector] _Grid("Camera grid",Vector)=(0,0,8,1)
        [HideInInspector] _GridInfo("Grid info",Vector)=(1,0,0,0)
        [HideInInspector] _NativeOrigin("Native origin",Vector)=(0,0,0,0)
        [HideInInspector] _TileSize("Tile size",Vector)=(2,2,2,0)
        [HideInInspector] _BlockCapacity("Block capacity",Float)=256
        [HideInInspector] _Distances("Baked LOD distances",Vector)=(12,24,48,0)
        [HideInInspector] _HeightMax("Baked maximum height",Float)=.4
        [HideInInspector] _WidthRange("Baked width range",Vector)=(.008,.02,0,0)
        _RootColor("Root color",Color)=(.18,.27,.07,1)
        _TipColor("Tip color",Color)=(.53,.64,.22,1)
        _GroundColorInfluence("Ground color at roots",Range(0,1))=.85
        _TipGroundInfluence("Ground color at tips",Range(0,1))=.15
        _BakedAOInfluence("Baked ambient occlusion",Range(0,1))=1
        _SurfaceNormalInfluence("Surface normal influence",Range(0,1))=1
        _Variation("Color variation",Range(0,.5))=.18
        [HideInInspector] _Bend("Natural lean",Float)=.22
        _WindDirection("Wind direction XZ",Vector)=(1,.35,0,0)
        _WindStrength("Wind strength",Range(0,.5))=.24
        _WindSpeed("Wind speed",Range(0,8))=1.7
        _WindFrequency("Wind frequency",Range(.01,3))=.32
        _WindTurbulence("Crosswind turbulence",Range(0,1))=.2
        _LengthPreservation("Preserve blade length",Range(0,1))=1
        _Flutter("Flutter",Range(0,.05))=.018
        _WidthCompensation("Width compensation",Range(0,1))=.65
        _MaxWidthScale("Maximum width compensation",Range(1,4))=3
        _Transition("Density transition fraction",Range(.01,.45))=.2
        _ProjectedLOD("Projected size LOD influence",Range(0,1))=1
        _ReferenceFocalPixels("Reference focal length (pixels)",Range(400,4000))=1600
        _MinProjectedWidth("Target minimum blade width (pixels)",Range(.1,2))=.8
        _FullProjectedWidth("Full detail width (pixels)",Range(.2,4))=1.6
        _ProjectedDensityFloor("Minimum projected density multiplier",Range(.25,1))=.5
        _EdgeWidthCompensation("View-dependent width compensation",Range(0,1))=.65
        _TopologyMorph("Topology transition morph",Range(0,1))=1
        _Wrap("Diffuse wrap",Range(0,1))=.35
        _Ambient("Ambient intensity",Range(0,2))=1
        _RootAO("Root occlusion",Range(0,1))=.25
        _NormalFade("Distant normal convergence",Range(0,1))=.7
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" "DisableBatching"="True" }
        Cull Off ZWrite On
        Pass
        {
            Tags { "LightMode"="ForwardBase" }
            CGPROGRAM
            #pragma target 4.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma shader_feature_local_vertex _ WG_GROUND_LIGHTMAP WG_GROUND_LIGHTMAP_REF WG_GROUND_LIGHTMAP_REF4 WG_GROUND_LIGHTMAP_REF16 WG_GROUND_LIGHTMAP_REF32 WG_GROUND_LIGHTMAP_AFFINE
            #pragma shader_feature_local _ WG_SPECULAR
            #pragma shader_feature_local _ WG_TRANSMISSION
            #define SG_FIELD 1
            #pragma shader_feature_local_vertex _ WG_PLANT WG_FIELD_CUSTOM
            #pragma shader_feature_local_vertex _ WG_FIELD_MIXTURE
            #pragma shader_feature_local_vertex _ WG_FIELD_PAINT
            #pragma shader_feature_local_vertex _ WG_FIELD_PAIR
            #pragma shader_feature_local_vertex _ WG_FIELD_SPARSE
            #pragma shader_feature_local_vertex _ WG_FIELD_WORK
            #if defined(WG_FIELD_CUSTOM)
                #define WG_PLANT 1
            #endif
            #pragma shader_feature_local_vertex _ WG_SURFACE WG_FIELD_CONSTANT_COLOR
            #pragma shader_feature_local_vertex _ WG_FIELD_PLANAR WG_FIELD_PLANAR_UNIFORM WG_FIELD_GRADIENT_BC5
            #pragma shader_feature_local_vertex _ WG_FIELD_NORMAL_CONSTANT WG_FIELD_NORMAL_BC5
            #pragma shader_feature_local_vertex _ WG_NORMALS
            #pragma shader_feature_local_vertex _ WG_INTERACTION
            #pragma shader_feature_local_vertex _ WG_MIXED_PRECISION
            #pragma shader_feature_local_vertex _ WG_RELATIVE_GEOMETRY
            #pragma multi_compile_instancing
            #pragma instancing_options assumeuniformscaling nolightprobe nolightmap nolodfade
            #pragma multi_compile_fwdbase nolightmap nodirlightmap nodynlightmap novertexlight
            #pragma multi_compile_fog
            #if defined(WG_FIELD_CONSTANT_COLOR)
                #define WG_SURFACE 1
            #endif
            #include "GrassCommon.cginc"
            // SG_OPTIONAL_LIGHT_VOLUME_DEFINE
            #include "GrassLighting.cginc"
            #include "GrassData.cginc"
            #if defined(SG_FIELD)
            #include "GrassField.cginc"
            #endif
            #include "Lighting.cginc"
            #include "AutoLight.cginc"
            #include "GrassScreenShadows.cginc"
            float _BlockCapacity;
            struct appdata {
                float4 vertex:POSITION;
                float4 data:TEXCOORD0; // slot or rank, t, side, lod
                float4 root:TEXCOORD1; // baked local xyz, height
                float2 id:TEXCOORD2; // baked global id
                #if defined(WG_BAKED) && defined(WG_SURFACE)
                float4 surface:COLOR;
                #endif
                #if defined(WG_BAKED) && defined(WG_NORMALS)
                float2 surfaceNormal:TEXCOORD3;
                #endif
                #if defined(WG_BAKED) && defined(WG_WIND_EXPOSURE)
                float4 exposure:TEXCOORD4;
                #endif
                #if defined(WG_PLANT)
                float4 plant:TEXCOORD5; // normalized xyz, bloom role
                float3 plantNormal:TEXCOORD6;
                #if defined(WG_FIELD_CUSTOM)
                float4 plantColor:TEXCOORD7;
                #endif
                #endif
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct v2f {
                float4 pos:SV_POSITION;
                half3 tint:TEXCOORD0;
                half3 direct:TEXCOORD1;
                half3 ambient:TEXCOORD2;
                SHADOW_COORDS(3)
                UNITY_FOG_COORDS(4)
                #if defined(WG_TRANSMISSION)
                half transmission:TEXCOORD5;
                #endif
                #if defined(WG_SPECULAR)
                half specular:TEXCOORD6;
                #endif
                UNITY_VERTEX_OUTPUT_STEREO
            };
            v2f vert(appdata v)
            {
                UNITY_SETUP_INSTANCE_ID(v);
                v2f o; UNITY_INITIALIZE_OUTPUT(v2f,o); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                // All vertices of rejected blades take the same finite outside-clip position.
                o.pos=float4(2,2,2,1);
                float3 camera=ReferenceCamera();
                uint rank=0, id=0, lod;
                float t,side,h=0,weight,density,bandFade;
                #if defined(WG_BAKED)
                    lod=(uint)v.data.w; t=v.data.y; side=v.data.z;
                #else
                    uint code=(uint)round(v.vertex.z*32.0);
                    lod=code/8u;
                    uint vertexCode=code%8u, sections=3u-lod;
                    bool tip=vertexCode==sections*2u;
                    t=tip?1.0:(vertexCode/2u)/(float)sections;
                    side=tip?0.0:((vertexCode&1u)!=0u?1.0:-1.0);
                #endif
                #if defined(WG_PLANT)
                t=v.plant.y; side=0;
                #endif
                float3 root=0, rest=0;
                #if defined(WG_RELATIVE_GEOMETRY) && !defined(WG_BAKED)
                float3 rootLocal=0, blockOrigin=0;
                #endif
                #if defined(SG_FIELD)
                    float fieldAngle;float2 fieldNormal;float4 fieldColor;
                    uint slot=(uint)round(v.vertex.x*256.0)+256u*(uint)round(v.vertex.y*256.0);
                    // SG_BAKED_LIGHT_INDEX_BEGIN
                    #if defined(WG_GROUND_LIGHTMAP)
                    int2 bakedLightCell;
                    if(!FieldRoot(camera,slot,lod,root,h,id,rank,fieldAngle,fieldNormal,fieldColor,bakedLightCell))return o;
                    #else
                    if(!FieldRoot(camera,slot,lod,root,h,id,rank,fieldAngle,fieldNormal,fieldColor))return o;
                    #endif
                    // SG_BAKED_LIGHT_INDEX_END
                    #if defined(WG_RELATIVE_GEOMETRY)
                    blockOrigin=root;rootLocal=0;
                    #endif
                #elif defined(WG_BAKED)
                    root=mul(unity_ObjectToWorld,float4(v.root.xyz,1)).xyz;
                    rank=(uint)v.data.x; id=(uint)v.id.x; h=v.root.w;
                    rest=mul(unity_ObjectToWorld,v.vertex).xyz;
                #else
                    uint blockID=0;
                    uint stride=Stride(lod);
                    uint slot=(uint)round(v.vertex.x*256.0)+256u*(uint)round(v.vertex.y*256.0);
                    #if defined(WG_NATIVE)
                        if(!NativeBlock(blockID)) return o;
                        // Each native mesh is exactly one block. No quotient or modulo.
                        rank=slot*stride;
                    #else
                        uint slots=(uint)_BlockCapacity >> (2u*lod);
                        // Carriers have <= 21845 slots (65535 vertices / 3).
                        // Half-slot bias keeps truncation away from integer boundaries;
                        // slots is 1..1024, so FP32 reciprocal error is safely below the bias.
                        uint blockSlot=(uint)((float(slot)+0.5)*rcp(float(slots)));
                        if(!CameraBlock(camera,blockSlot+(uint)_GridInfo.z,blockID)) return o;
                        rank=(slot-blockSlot*slots)*stride;
                    #endif
                    Block block=LoadBlock(blockID);
                    if(rank>=block.count) return o;
                    // Coherent conservative XZ block rejection before root fetch.
                    #if defined(WG_RELATIVE_GEOMETRY)
                    float2 relBlock=block.origin.xz-camera.xz;
                    float2 offset=max(max(relBlock,-relBlock-_TileSize.xz),0);
                    #else
                    float2 offset=max(max(block.origin.xz-camera.xz,camera.xz-block.origin.xz-_TileSize.xz),0);
                    #endif
                    float outer=_Distances[lod];
                    if(dot(offset,offset)>outer*outer+max(1e-4,outer*outer*1e-6)) return o;
                    if(lod>0u)
                    {
                        float inner=_Distances[lod-1u];
                        #if defined(WG_RELATIVE_GEOMETRY)
                        float2 farOffset=max(abs(relBlock),abs(relBlock+_TileSize.xz));
                        #else
                        float2 farOffset=max(abs(block.origin.xz-camera.xz),abs(block.origin.xz+_TileSize.xz-camera.xz));
                        #endif
                        if(dot(farOffset,farOffset)<inner*inner-max(1e-4,inner*inner*1e-6)) return o;
                    }
                    if(BlockOutsideView(block)) return o;
                    #if defined(WG_RELATIVE_GEOMETRY)
                    LoadRootLocal(block,rank,rootLocal,h,id);
                    blockOrigin=block.origin;
                    root=blockOrigin+rootLocal;
                    #else
                    LoadRoot(block,rank,root,h,id);
                    #endif
                #endif
                #if defined(WG_RELATIVE_GEOMETRY) && !defined(WG_BAKED)
                float3 toCamera=(camera-blockOrigin)-rootLocal;
                float d=length(toCamera.xz);
                #else
                float3 toCamera=camera-root;
                float d=length(root.xz-camera.xz);
                #endif
                if(!LODWeight(d,lod,rank,weight,density,bandFade)) return o;
                // SG_VERTICAL_VISIBILITY_BEGIN
                weight*=GrassHeightVisibility(toCamera.y,_Distances.z);
                if(weight<=0)return o;
                // SG_VERTICAL_VISIBILITY_END
                // The baked annuli still own topology. Projected size only thins within
                // those lists, so no new root can appear outside its conservative list.
                float r2=Rand(id^0x9e3779b9u);
                float4 profile=float4(_WidthRange.xy,_Bend,_FieldWindResponse);
                // SG_FIELD_PAIR_SHAPE_BEGIN
                #if defined(WG_FIELD_PAIR)
                bool fieldSecondary=FieldSecondary(slot);
                if(fieldSecondary)profile=_FieldPairProfile;
                #endif
                // SG_FIELD_PAIR_SHAPE_END
                float angle=Rand(id);
                #if defined(SG_FIELD)
                    angle=fieldAngle;
                #endif
                uint species=0;
                #if !defined(WG_BAKED) && defined(WG_TRAITS) && defined(WG_NORMALS)
                    float2 traitNormal=0;
                #endif
                #if defined(WG_TRAITS)
                    #if defined(WG_BAKED)
                        uint packed=(uint)round(v.id.y);
                        species=packed&255u; angle=(packed>>8u)/256.0;
                    #else
                        float4 traitRecord=Fetch(_Traits,_TraitsWidth,id);
                        uint2 traits=(uint2)round(traitRecord.rg*255.0);
                        #if defined(WG_NORMALS)
                            traitNormal=traitRecord.ba;
                        #endif
                        species=traits.x; angle=traits.y/256.0;
                    #endif
                    [branch] if(species!=0u) profile=_SpeciesPalette.Load(int3(0,species,0));
                #endif
                float invDistance=rsqrt(max(dot(toCamera,toCamera),1e-6));
                float projected=ProjectedWidthFromInverse(lerp(profile.x,profile.y,r2),invDistance);
                float screenDetail;
                if(!ApplyProjectedLOD(projected,id,weight,density,screenDetail)) return o;
                float scale=min(clamp(_MaxWidthScale,1,4),pow(rcp(density),saturate(_WidthCompensation)));
                float exposure=1;
                #if !defined(WG_BAKED) && defined(WG_WIND_EXPOSURE) && defined(WG_SURFACE)
                    float4 packedSurface=0;
                #endif
                #if defined(WG_WIND_EXPOSURE)
                    #if defined(WG_BAKED)
                        float4 shelter=v.exposure;
                    #else
                        float4 shelter=Fetch(_WindExposure,_WindExposureWidth,id);
                        #if defined(WG_SURFACE)
                            #if !defined(WG_MODERN_DATA)
                            [branch] if(_PackedSurfaceExposure>0.5)
                            #endif
                            {
                                uint4 words=(uint4)round(shelter*65535.0);
                                packedSurface=(float4)(words&255u)*(1.0/255.0);
                                shelter=(float4)(words>>8u)*(1.0/255.0);
                            }
                        #endif
                    #endif
                    exposure=WindExposure(shelter,_WindDirection.xy);
                #endif
                BladeShape s=Shape(root,angle,r2,profile,exposure);
                #if defined(WG_INTERACTION)
                ApplyGrassInteraction(s,root);
                #endif
                #if defined(WG_PLANT)
                // Whole-plant geometry: shared root/shape, no per-leaf records. Limit
                // widening so distant flowers do not turn into large flat discs.
                float spread=max(s.width*min(scale,1.5)*weight,1e-5);
                float2 axis=(float2)s.side, forward=float2(axis.y,-axis.x);
                float2 bend=(float2)s.lean+(float2)s.wind;
                float lengthScale=BladeLengthScale(bend);
                float rise=max(h*lengthScale*(1-.55*s.compression),1e-5);
                float2 radial=spread*(forward*v.plant.x+axis*v.plant.z);
                float2 center=h*lengthScale*bend*t*t;
                float3 bladeOffset=float3(center.x+radial.x,rise*t,center.y+radial.y);
                float3 world=root+bladeOffset;
                // Inverse transpose of width/height scaling and quadratic wind shear.
                float2 normalXZ=(forward*v.plantNormal.x+axis*v.plantNormal.z)/spread;
                float normalY=(v.plantNormal.y-dot(normalXZ,2*h*lengthScale*bend*t))/rise;
                float3 plantWorldNormal=normalize(float3(normalXZ.x,normalY,normalXZ.y));
                #else
                if(_EdgeWidthCompensation>0 && scale<clamp(_MaxWidthScale,1,4)) scale=CompensateProjectedWidthFromInverse(projected,toCamera,s.side,scale,invDistance);
                #if defined(WG_BAKED)
                    float oldT=t;
                #endif
                t=MorphBladeTWithFade(t,lod,bandFade);
                #if defined(WG_BAKED)
                    // Rest vertex is authored at oldT. Correct only the morph offset.
                    if(t!=oldT) rest+=RestPosition(root,h,s,t,side)-RestPosition(root,h,s,oldT,side);
                    float3 world=DeformPosition(rest,h,s,t,side,scale*weight);
                #else
                    #if defined(WG_RELATIVE_GEOMETRY)
                    float3 bladeOffset=EvaluateDeformedOffset(h,s,t,side,scale*weight);
                    float3 world=root+bladeOffset;
                    #else
                    float3 world=EvaluateDeformedBlade(root,h,s,t,side,scale*weight);
                    #endif
                #endif
                #endif // WG_PLANT
                #if defined(WG_BAKED)
                    // Retain the control path: direct projection raised VGPR use in RGA.
                    v.vertex=mul(unity_WorldToObject,float4(world,1));
                    o.pos=UnityObjectToClipPos(v.vertex);
                #endif
                float3 groundNormal=float3(0,1,0);
                float4 surface=float4(_RootColor.rgb,1);
                #if defined(WG_SURFACE)
                    #if defined(SG_FIELD)
                    surface=fieldColor;
                    #elif defined(WG_BAKED)
                    surface=v.surface;
                    #else
                    #if defined(WG_WIND_EXPOSURE)
                        #if defined(WG_MODERN_DATA)
                        surface=packedSurface;
                        #else
                        [branch] if(_PackedSurfaceExposure>0.5) surface=packedSurface;
                        else surface=Fetch(_Surface,_SurfaceWidth,id);
                        #endif
                        #else
                        surface=Fetch(_Surface,_SurfaceWidth,id);
                        #endif
                    #endif
                #endif
                #if defined(WG_NORMALS)
                    #if defined(SG_FIELD)
                    float2 encodedNormal=fieldNormal;
                    #elif defined(WG_BAKED)
                    float2 encodedNormal=v.surfaceNormal;
                    #else
                    float2 encodedNormal;
                        #if defined(WG_TRAITS)
                        #if defined(WG_MODERN_DATA)
                        encodedNormal=traitNormal;
                        #else
                        [branch] if(_PackedNormalTraits>0.5) encodedNormal=traitNormal;
                        else encodedNormal=Fetch(_Normals,_NormalsWidth,id).rg;
                        #endif
                        #else
                        encodedNormal=Fetch(_Normals,_NormalsWidth,id).rg;
                        #endif
                    #endif
                    groundNormal=normalize(lerp(groundNormal,DecodeSurfaceNormal(encodedNormal),saturate(_SurfaceNormalInfluence)));
                #endif
                float detail=min(1-saturate(d/_Distances.z)*saturate(_NormalFade),lerp(1,screenDetail,saturate(_NormalFade)));
                #if defined(WG_PLANT)
                float3 n=plantWorldNormal;
                #else
                float3 n=BladeNormal(s,t);
                #endif
                float3 lightDir=normalize(UnityWorldSpaceLightDir(world));
                #if defined(SG_USE_HALF_LIGHT)
                SG_LIGHT3 l=(SG_LIGHT3)lightDir;
                SG_LIGHT3 g=(SG_LIGHT3)groundNormal*l;
                SG_LIGHT3 b=(SG_LIGHT3)n*l;
                SG_LIGHT gDot=(SG_LIGHT)saturate((float)(g.x+g.y+g.z));
                SG_LIGHT bDot=(SG_LIGHT)abs((float)(b.x+b.y+b.z));
                SG_LIGHT ndl=gDot+(bDot-gDot)*(SG_LIGHT)detail;
                SG_LIGHT wrap=(SG_LIGHT)saturate(_Wrap);
                SG_LIGHT diffuse=(SG_LIGHT)saturate((float)((ndl+wrap)/((SG_LIGHT)(1.0)+wrap)));
                #else
                half ndl=lerp(saturate(dot(groundNormal,lightDir)),abs(dot(n,lightDir)),detail);
                half diffuse=saturate((ndl+_Wrap)/(1+_Wrap));
                #endif
                o.direct=_LightColor0.rgb*diffuse;
                #if defined(WG_TRANSMISSION)
                // Reuse the stereo-stable root-to-reference-camera direction. Orthographic
                // views instead use the actual rendering camera's constant view direction.
                float3 transmissionView=GrassTransmissionView(toCamera*invDistance);
                // At the canopy handoff remove blade-specific distortion; the distant
                // approximation uses the same pure forward-scattering lobe.
                float transmissionDetail=detail*(1-FadeBefore(d,_Distances.z));
                o.transmission=GrassTransmission(transmissionView,lightDir,n,transmissionDetail);
                #endif
                #if defined(WG_SPECULAR)
                // SG_SPECULAR_FILTERED_BEGIN
                // Use the actual rendering eye for reflections, but stable root-based
                // width/distance for filtering. No change to geometry or coverage.
                float specularFade=1-smoothstep(_Distances.x,_Distances.z,d);
                o.specular=GrassVegetationSpecular(GrassSpecularView(world),lightDir,n,groundNormal,
                    projected,d,specularFade,surface.a,t);
                // SG_SPECULAR_FILTERED_END
                #endif
                // SG_BAKED_LIGHT_VERTEX_BEGIN
                #if defined(WG_GROUND_LIGHTMAP)
                float directScale;
                float4 bakedLight=GrassLoadFieldGroundLightmap(bakedLightCell,fieldNormal);
                o.ambient=GrassAmbient(root,h,groundNormal,n,detail,surface.a,bakedLight,directScale);
                o.direct*=directScale;
                #if defined(WG_TRANSMISSION)
                o.transmission*=directScale;
                #endif
                #else
                o.ambient=GrassAmbient(root,h,groundNormal,n,detail,surface.a);
                #endif
                // SG_BAKED_LIGHT_VERTEX_END
                float3 baseTint=lerp(_RootColor.rgb,_TipColor.rgb,t);
                // SG_FIELD_PAIR_TINT_BEGIN
                #if defined(WG_FIELD_PAIR)
                if(fieldSecondary)baseTint=lerp(_FieldPairRootColor.rgb,_FieldPairTipColor.rgb,t);
                #endif
                // SG_FIELD_PAIR_TINT_END
                #if defined(WG_TRAITS)
                    [branch] if(species!=0u) baseTint=lerp(_SpeciesPalette.Load(int3(1,species,0)).rgb,_SpeciesPalette.Load(int3(2,species,0)).rgb,t);
                    #if !defined(WG_SURFACE)
                        surface.rgb=baseTint;
                    #endif
                #endif
                float inherit=0;
                #if defined(WG_SURFACE)
                inherit=lerp(saturate(_GroundColorInfluence),saturate(_TipGroundInfluence)*saturate(_GroundColorInfluence),t);
                #endif
                #if defined(WG_PLANT)
                // Keep petals and seed heads independent of the colour of the ground.
                #if defined(WG_FIELD_CUSTOM)
                if(v.plant.w>.5){baseTint=v.plantColor.rgb;
                    #if defined(WG_SURFACE)
                    inherit=saturate(_GroundColorInfluence)*saturate(v.plantColor.a);
                    #else
                    inherit=0;
                    #endif
                }
                #else
                if(v.plant.w>.5){baseTint=v.plant.w>1.5?float3(.9,.57,.045):_FieldBloom.rgb;inherit=0;}
                #endif
                #endif
                #if defined(SG_USE_HALF_LIGHT)
                // Unity 2022.3 D3D11 miscompiled chained min16float tint factors into near-black blades.
                // Evaluate each factor in FP32, then quantise it once to the mixed-precision factor type.
                SG_LIGHT variation=(SG_LIGHT)(1.0+(s.random*2.0-1.0)*_Variation*(1.0-inherit));
                SG_LIGHT aoFactor=(SG_LIGHT)(1.0-_RootAO*(1.0-t)*(1.0-t));
                o.tint=lerp(baseTint,surface.rgb,inherit)*(variation*aoFactor);
                #else
                o.tint=lerp(baseTint,surface.rgb,inherit)*(1+(s.random*2-1)*_Variation*(1-inherit))*(1-_RootAO*(1-t)*(1-t));
                #endif
                #if !defined(WG_BAKED)
                    // Project the final world position using the actual rendering eye.
                    #if defined(WG_RELATIVE_GEOMETRY)
                    // Stable LOD reference is not the rendering eye. Preserve eye residual.
                    float3 eye=_WorldSpaceCameraPos;
                    float3 relative=(blockOrigin-eye)+rootLocal+bladeOffset;
                    o.pos=mul(UNITY_MATRIX_VP,float4(eye,1))+mul(UNITY_MATRIX_VP,float4(relative,0));
                    #else
                    o.pos=mul(UNITY_MATRIX_VP,float4(world,1));
                    #endif
                    // AutoLight variants may still consume v.vertex (object space).
                    // The compiler removes this assignment where they do not.
                    v.vertex=mul(unity_WorldToObject,float4(world,1));
                #endif
                TRANSFER_SHADOW(o);
                UNITY_TRANSFER_FOG(o,o.pos);
                return o;
            }
            half4 frag(v2f i):SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                #if defined(WG_SPECULAR)
                half shadow=SG_SHADOW_ATTENUATION(i);
                half3 lighting=i.ambient+i.direct*shadow;
                #if defined(WG_TRANSMISSION)
                lighting+=_LightColor0.rgb*_TransmissionColor.rgb*i.transmission
                    *lerp(1,shadow,saturate(_TransmissionShadowStrength));
                #endif
                // Untinted dielectric reflection, attenuated by the main-light shadow.
                half4 col=half4(i.tint*lighting+_LightColor0.rgb*i.specular*shadow,1);
                #else
                #if defined(WG_TRANSMISSION)
                half shadow=SG_SHADOW_ATTENUATION(i);
                half3 transmitted=_LightColor0.rgb*_TransmissionColor.rgb*i.transmission
                    *lerp(1,shadow,saturate(_TransmissionShadowStrength));
                half4 col=half4(i.tint*(i.ambient+i.direct*shadow+transmitted),1);
                #else
                half4 col=half4(i.tint*(i.ambient+i.direct*SG_SHADOW_ATTENUATION(i)),1);
                #endif
                #endif
                UNITY_APPLY_FOG(i.fogCoord,col);
                return col;
            }
            ENDCG
        }
        // SG_GENERATED_SHADOW_BEGIN
        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode"="ShadowCaster" }
            Cull Off ZWrite On ZTest LEqual
            CGPROGRAM
            #pragma target 4.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_shadowcaster
            #pragma shader_feature_local_vertex _ WG_PLANT WG_FIELD_CUSTOM
            #pragma shader_feature_local_vertex _ WG_FIELD_MIXTURE
            #pragma shader_feature_local_vertex _ WG_FIELD_PAINT
            #pragma shader_feature_local_vertex _ WG_FIELD_PAIR
            #pragma shader_feature_local_vertex _ WG_FIELD_SPARSE
            #pragma shader_feature_local_vertex _ WG_FIELD_WORK
            #pragma shader_feature_local_vertex _ WG_SURFACE WG_FIELD_CONSTANT_COLOR
            #pragma shader_feature_local_vertex _ WG_FIELD_PLANAR WG_FIELD_PLANAR_UNIFORM WG_FIELD_GRADIENT_BC5
            #pragma shader_feature_local_vertex _ WG_FIELD_NORMAL_CONSTANT WG_FIELD_NORMAL_BC5
            #pragma shader_feature_local_vertex _ WG_INTERACTION
            #pragma shader_feature_local_vertex _ WG_MIXED_PRECISION
            #pragma shader_feature_local_vertex _ WG_RELATIVE_GEOMETRY
            #pragma multi_compile_instancing
            #pragma instancing_options assumeuniformscaling nolightprobe nolightmap nolodfade
            #include "Packages/com.silent.silky-grass/Shaders/SilkyGrassFieldShadow.cginc"
            ENDCG
        }
        // SG_GENERATED_SHADOW_END
    }
    CustomEditor "SilkyGrass.Editor.GrassMaterialGUI"
    Fallback Off
}

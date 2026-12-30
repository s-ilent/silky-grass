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
        [HideInInspector] _FieldPairBladeDetail("Second blade detail",Range(0,1))=0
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
        [HideInInspector] _BladeDetail("Fine blade detail",Range(0,1))=0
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
        [Toggle(WG_ENERGY_BALANCED)] _EnergyBalance("Energy-balanced lighting (experimental)",Float)=0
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
            #pragma shader_feature_local_vertex _ WG_ENERGY_BALANCED
            #pragma shader_feature_local _ WG_BLADE_DETAIL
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
            #include "SilkyGrassFieldProgram.cginc"
            ENDCG
        }
        // SG_SHADOW_PASS_BEGIN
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
        // SG_SHADOW_PASS_END
    }
    CustomEditor "SilkyGrass.Editor.GrassMaterialGUI"
    Fallback Off
}

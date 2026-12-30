Shader "Silky Grass/Opaque Aggregate"
{
    Properties
    {
        // SG_OPTIONAL_LIGHT_VOLUME_PROPERTIES
        [Toggle(WG_TRANSMISSION)] _Transmission("Transmission",Float)=0
        _TransmissionStrength("Transmission strength",Range(0,1))=.5
        _TransmissionColor("Transmission colour",Color)=(1,.85,.45,1)
        _TransmissionDistortion("Transmission distortion",Range(0,1))=.2
        _TransmissionPower("Transmission power",Range(.1,10))=2
        _TransmissionShadowStrength("Transmission shadow strength",Range(0,1))=1
        _InteractionInfluence("Interactive deformation",Range(0,1))=1
        [HideInInspector] _Distances("Baked distances",Vector)=(12,24,48,96)
        _Transition("Blade transition fraction (match blade material)",Range(.01,.45))=.2
        _AggregateEndFade("Outer fade fraction",Range(.01,.45))=.2
        _RootColor("Root color",Color)=(.18,.27,.07,1)
        _TipColor("Tip color",Color)=(.53,.64,.22,1)
        _GroundColorInfluence("Ground color influence",Range(0,1))=.85
        _BakedAOInfluence("Baked ambient occlusion",Range(0,1))=1
        _Ambient("Ambient intensity",Range(0,2))=1
        [Toggle(WG_ENERGY_BALANCED)] _EnergyBalance("Energy-balanced lighting (experimental)",Float)=0
        _Wrap("Diffuse wrap",Range(0,1))=.35
        _WindDirection("Wind direction XZ",Vector)=(1,.35,0,0)
        _WindSpeed("Wind speed",Range(0,8))=1.7
        _WindFrequency("Wind frequency",Range(.01,3))=.32
        _AggregateWind("Canopy height variation",Range(0,.12))=.08
        _WindExposureInfluence("Baked wind shelter influence",Range(0,1))=1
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
            #pragma shader_feature_local _ WG_TRANSMISSION
            #pragma shader_feature_local_vertex _ WG_ENERGY_BALANCED
            #pragma multi_compile_instancing
            #pragma shader_feature_local_vertex _ WG_AGGREGATE_SPECIES
            #pragma shader_feature_local_vertex _ WG_WIND_EXPOSURE
            #pragma shader_feature_local_vertex _ WG_INTERACTION
            #pragma multi_compile_fwdbase nolightmap nodirlightmap nodynlightmap novertexlight
            #pragma multi_compile_fog
            #include "GrassCommon.cginc"
            // SG_OPTIONAL_LIGHT_VOLUME_DEFINE
            #include "GrassLighting.cginc"
            #include "Lighting.cginc"
            #include "AutoLight.cginc"
            #include "GrassScreenShadows.cginc"
            #include "SilkyGrassAggregateProgram.cginc"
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
            #pragma multi_compile_instancing
            #pragma shader_feature_local_vertex _ WG_WIND_EXPOSURE
            #pragma shader_feature_local_vertex _ WG_INTERACTION
            #include "Packages/com.silent.silky-grass/Shaders/SilkyGrassAggregateShadow.cginc"
            ENDCG
        }
        // SG_SHADOW_PASS_END
    }
    CustomEditor "SilkyGrass.Editor.GrassMaterialGUI"
    Fallback Off
}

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
            float _AggregateEndFade, _AggregateWind;
            struct appdata {
                float4 vertex:POSITION;
                float3 normal:NORMAL;
                float4 color:COLOR;
                float4 anchor:TEXCOORD0;
                float2 height:TEXCOORD1;
                #if defined(WG_AGGREGATE_SPECIES)
                float4 rootTint:TEXCOORD2;
                float4 tipTint:TEXCOORD3;
                #endif
                #if defined(WG_WIND_EXPOSURE)
                float4 exposure:TEXCOORD4;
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
                UNITY_VERTEX_OUTPUT_STEREO
            };
            v2f vert(appdata v)
            {
                UNITY_SETUP_INSTANCE_ID(v);
                v2f o;UNITY_INITIALIZE_OUTPUT(v2f,o);UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos=float4(2,2,2,1);
                float3 anchor=mul(unity_ObjectToWorld,float4(v.anchor.xyz,1)).xyz;
                float d=length(anchor.xz-ReferenceCamera().xz);
                float inner=FadeBefore(d,_Distances.z);
                float outer=1-smoothstep(max(_Distances.z,_Distances.w*(1-clamp(_AggregateEndFade,.01,.45))),_Distances.w,d);
                float weight=inner*outer;
                // SG_VERTICAL_VISIBILITY_BEGIN
                weight*=GrassHeightVisibility(ReferenceCamera().y-anchor.y,_Distances.w);
                // SG_VERTICAL_VISIBILITY_END
                if(weight<=0)return o;
                // Scale the footprint about the same anchor for every vertex. Area
                // approximately follows weight, while height rises with weight.
                float3 world=lerp(anchor,mul(unity_ObjectToWorld,v.vertex).xyz,sqrt(weight));
                float2 dir=_WindDirection.xy*rsqrt(max(dot(_WindDirection.xy,_WindDirection.xy),1e-6));
                float phase=dot(anchor.xz,dir)*_WindFrequency-_Time.y*_WindSpeed;
                float gust=sin(phase+.7*sin(phase*.43+anchor.z*.11));
                #if defined(WG_WIND_EXPOSURE)
                gust*=WindExposure(v.exposure,_WindDirection.xy);
                #endif
                float compression=0;
                #if defined(WG_INTERACTION)
                compression=SampleGrassInteraction(anchor).z;
                #endif
                world.y+=v.height.x*weight*(1+clamp(_AggregateWind,0,.12)*gust)*(1-.55*compression);
                v.vertex=mul(unity_WorldToObject,float4(world,1));
                o.pos=UnityObjectToClipPos(v.vertex);
                float3 normal=UnityObjectToWorldNormal(v.normal);
                float3 lightDir=normalize(UnityWorldSpaceLightDir(world));
                float ndl=saturate(dot(normal,lightDir));
                o.direct=_LightColor0.rgb*saturate((ndl+_Wrap)/(1+_Wrap));
                #if defined(WG_TRANSMISSION)
                float3 toViewer=ReferenceCamera()-anchor;
                float3 transmissionView=GrassTransmissionView(toViewer*rsqrt(max(dot(toViewer,toViewer),1e-6)));
                // An aggregate represents many blade orientations, not a solid leaf.
                o.transmission=GrassTransmission(transmissionView,lightDir,normal,0);
                #endif
                o.ambient=GrassAmbient(anchor,v.height.y,normal,normal,0,v.color.a);
                float tip=saturate(v.height.x/max(v.height.y,.001));
                float3 baseTint=lerp(_RootColor.rgb,_TipColor.rgb,lerp(.25,.7,tip));
                #if defined(WG_AGGREGATE_SPECIES)
                baseTint=lerp(v.rootTint.rgb,v.tipTint.rgb,lerp(.25,.7,tip));
                #endif
                o.tint=lerp(baseTint,v.color.rgb,saturate(_GroundColorInfluence)*lerp(1,.55,tip));
                TRANSFER_SHADOW(o);UNITY_TRANSFER_FOG(o,o.pos);
                return o;
            }
            half4 frag(v2f i):SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                #if defined(WG_TRANSMISSION)
                half shadow=SG_SHADOW_ATTENUATION(i);
                half3 transmitted=_LightColor0.rgb*_TransmissionColor.rgb*i.transmission
                    *lerp(1,shadow,saturate(_TransmissionShadowStrength));
                half4 col=half4(i.tint*(i.ambient+i.direct*shadow+transmitted),1);
                #else
                half4 col=half4(i.tint*(i.ambient+i.direct*SG_SHADOW_ATTENUATION(i)),1);
                #endif
                UNITY_APPLY_FOG(i.fogCoord,col);return col;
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
            #pragma multi_compile_instancing
            #pragma shader_feature_local_vertex _ WG_WIND_EXPOSURE
            #pragma shader_feature_local_vertex _ WG_INTERACTION
            #include "Packages/com.silent.silky-grass/Shaders/SilkyGrassAggregateShadow.cginc"
            ENDCG
        }
        // SG_GENERATED_SHADOW_END
    }
    CustomEditor "SilkyGrass.Editor.GrassMaterialGUI"
    Fallback Off
}

Shader "World Grass/Opaque Instanced"
{
    Properties
    {
        [HideInInspector] _Placement ("Blade records", 2D) = "black" {}
        [HideInInspector] _CellLookup ("Cell row lookup", 2D) = "black" {}
        [HideInInspector] _Grid ("Grid origin and reciprocals", Vector) = (0,0,.5,.0625)
        _RootColor ("Root colour", Color) = (.18,.27,.07,1)
        _TipColor ("Tip colour", Color) = (.53,.64,.22,1)
        _Variation ("Blade colour variation", Range(0,.5)) = .18
        _WidthRange ("Width range (m)", Vector) = (.022,.045,0,0)
        [HideInInspector] _MaxWidth ("Baked maximum width", Float) = .045
        _Bend ("Natural lean", Range(0,.45)) = .22
        _WindDirection ("Wind direction XZ", Vector) = (1,.35,0,0)
        _WindStrength ("Wind strength", Range(0,.5)) = .24
        _WindSpeed ("Wind speed", Range(0,8)) = 1.7
        _WindFrequency ("Wind spatial frequency", Range(.01,3)) = .32
        _Flutter ("Small-scale flutter", Range(0,.05)) = .018
        _Wrap ("Diffuse wrap", Range(0,1)) = .35
        _Ambient ("Ambient intensity", Range(0,2)) = 1
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" "DisableBatching"="True" }
        Cull Off
        ZWrite On
        CGINCLUDE
        #include "UnityCG.cginc"
        sampler2D _Placement, _CellLookup;
        float4 _Placement_TexelSize, _Grid, _WidthRange, _WindDirection;
        half4 _RootColor, _TipColor;
        float _MaxWidth, _Bend, _WindStrength, _WindSpeed, _WindFrequency, _Flutter;
        half _Variation, _Wrap, _Ambient;
        struct appdata
        {
            float4 vertex : POSITION;
            float2 texcoord : TEXCOORD0;
            float3 normal : NORMAL;
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };
        // No time-varying seed: identical blade across LODs, eyes and cameras.
        float Hash(float2 p)
        {
            float3 q = frac(p.xyx * float3(.1031,.1030,.0973));
            q += dot(q,q.yzx+33.33);
            return frac((q.x+q.y)*q.z);
        }
        void Deform(inout appdata v, out half3 tint)
        {
            float3 pivot = mul(unity_ObjectToWorld,float4(0,0,0,1)).xyz;
            float2 cell = floor((pivot.xz - _Grid.xy)*_Grid.z);
            float4 entry = tex2Dlod(_CellLookup,float4((cell+.5)*_Grid.w,0,0));
            float row = floor(entry.r*255+.5);
            float4 data = tex2Dlod(_Placement,float4((float2(v.texcoord.x,row)+.5)*_Placement_TexelSize.xy,0,0));
            float h = max(0,data.w) * step(.5,entry.a);
            float3 rootWS = mul(unity_ObjectToWorld,float4(data.xyz,1)).xyz;
            float random = Hash(rootWS.xz + float2(v.texcoord.x*.137,rootWS.y*.73));
            float random2 = Hash(rootWS.zx + float2(19.17+rootWS.y, v.texcoord.x*.091));
            float a = random*6.2831853;
            float sn, cs; sincos(a,sn,cs);
            float2 lean = float2(cs,sn);
            float2 side = float2(-sn,cs);
            float2 windDir = _WindDirection.xy * rsqrt(max(dot(_WindDirection.xy,_WindDirection.xy),1e-6));
            float phase = dot(rootWS.xz,windDir)*_WindFrequency - _Time.y*_WindSpeed;
            float gust = .55 + .45*sin(phase + .7*sin(phase*.43 + rootWS.z*.11));
            float flutter = sin(_Time.y*_WindSpeed*3.1 + random2*6.2831853);
            float2 bend = lean * clamp(_Bend,0,.45) * lerp(.4,1,random2)
                + windDir * clamp(_WindStrength,0,.5)*gust
                + side * clamp(_Flutter,0,.05)*flutter;
            float t = v.texcoord.y;
            float width = min(max(0,lerp(_WidthRange.x,_WidthRange.y,random2)),_MaxWidth)*step(.00001,h);
            float taper = 1-t*t;
            float2 offset = h*bend*t*t + side*(v.vertex.x*width*.5*taper);
            v.vertex = float4(data.xyz + float3(offset.x,h*t,offset.y),1);
            float3 tangent = float3(2*bend.x*t,1,2*bend.y*t);
            v.normal = normalize(cross(float3(side.x,0,side.y),tangent));
            tint = lerp(_RootColor.rgb,_TipColor.rgb,saturate(t)) * (1 + (random2*2-1)*_Variation);
        }
        ENDCG
        Pass
        {
            Tags { "LightMode"="ForwardBase" }
            CGPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma instancing_options assumeuniformscaling nolightprobe nolightmap nolodfade
            #pragma multi_compile_fwdbase nolightmap nodirlightmap nodynlightmap novertexlight
            #pragma multi_compile_fog
            #include "Lighting.cginc"
            #include "AutoLight.cginc"
            struct v2f
            {
                float4 pos : SV_POSITION;
                half3 tint : TEXCOORD0;
                half3 direct : TEXCOORD1;
                half3 ambient : TEXCOORD2;
                SHADOW_COORDS(3)
                UNITY_FOG_COORDS(4)
                UNITY_VERTEX_OUTPUT_STEREO
            };
            v2f vert(appdata v)
            {
                UNITY_SETUP_INSTANCE_ID(v);
                v2f o; UNITY_INITIALIZE_OUTPUT(v2f,o); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                Deform(v,o.tint);
                o.pos = UnityObjectToClipPos(v.vertex);
                float3 worldNormal = UnityObjectToWorldNormal(v.normal);
                float3 worldPos = mul(unity_ObjectToWorld,v.vertex).xyz;
                float3 lightDir = normalize(UnityWorldSpaceLightDir(worldPos));
                half ndl = abs(dot(worldNormal,lightDir));
                half diffuse = saturate((ndl+_Wrap)/(1+_Wrap));
                o.direct = _LightColor0.rgb*diffuse;
                o.ambient = max(0,ShadeSH9(half4(0,1,0,1)))*_Ambient;
                TRANSFER_SHADOW(o);
                UNITY_TRANSFER_FOG(o,o.pos);
                return o;
            }
            half4 frag(v2f i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                half shadow = SHADOW_ATTENUATION(i);
                half4 col=half4(i.tint*(i.ambient+i.direct*shadow),1);
                UNITY_APPLY_FOG(i.fogCoord,col);
                return col;
            }
            ENDCG
        }
        Pass
        {
            Tags { "LightMode"="ShadowCaster" }
            CGPROGRAM
            #pragma target 3.5
            #pragma vertex vertShadow
            #pragma fragment fragShadow
            #pragma multi_compile_shadowcaster
            #pragma multi_compile_instancing
            #pragma instancing_options assumeuniformscaling nolightprobe nolightmap nolodfade
            struct shadow_v2f { V2F_SHADOW_CASTER; UNITY_VERTEX_OUTPUT_STEREO };
            shadow_v2f vertShadow(appdata v)
            {
                UNITY_SETUP_INSTANCE_ID(v);
                shadow_v2f o; UNITY_INITIALIZE_OUTPUT(shadow_v2f,o); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                half3 unused; Deform(v,unused);
                TRANSFER_SHADOW_CASTER_NORMALOFFSET(o)
                return o;
            }
            float4 fragShadow(shadow_v2f i) : SV_Target { SHADOW_CASTER_FRAGMENT(i) }
            ENDCG
        }
    }
    Fallback Off
}

Shader "World Grass/Interaction Field Update"
{
    Properties { _MainTex("Previous field",2D)="black"{} }
    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        Pass
        {
            CGPROGRAM
            #pragma target 4.5
            #pragma vertex vert_img
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            float4 _UdonWGUpdateRect, _UdonWGPreviousRect;
            float4 _UdonWGUpdateParams; // count, decay, reset, unused
            float4 _UdonWGStampStart[32]; // start XZ, radius, strength
            float4 _UdonWGStampEnd[32]; // end XZ
            float4 frag(v2f_img i):SV_Target
            {
                if(_UdonWGUpdateParams.z>.5) return 0;
                float2 world=_UdonWGUpdateRect.xy+i.uv*_UdonWGUpdateRect.zw;
                float2 oldUV=(world-_UdonWGPreviousRect.xy)/max(_UdonWGPreviousRect.zw,.001);
                float3 result=0;
                if(all(oldUV>=0)&&all(oldUV<=1))
                    result=tex2D(_MainTex,oldUV).rgb*saturate(_UdonWGUpdateParams.y);
                if(result.z<.001) result=0;
                [loop] for(int n=0;n<(int)_UdonWGUpdateParams.x;n++)
                {
                    float4 stamp=_UdonWGStampStart[n];
                    float2 end=_UdonWGStampEnd[n].xy;
                    float radius=max(.001,stamp.z);
                    [branch] if(any(world<min(stamp.xy,end)-radius)||any(world>max(stamp.xy,end)+radius))continue;
                    float2 segment=end-stamp.xy;
                    float length2=dot(segment,segment);
                    float t=saturate(dot(world-stamp.xy,segment)/max(length2,1e-8));
                    float2 radial=world-stamp.xy-segment*t;
                    float radial2=dot(radial,radial);
                    if(radial2>=radius*radius)continue;
                    float d=sqrt(radial2)/radius;
                    float strength=(1-smoothstep(.25,1,d))*saturate(stamp.w);
                    if(strength<=0||strength<result.z)continue;
                    float2 direction=length2>.0001?segment*rsqrt(length2):radial*rsqrt(max(dot(radial,radial),1e-8));
                    // Strongest stamp wins. No unbounded accumulation or energy gain.
                    result=float3(direction*strength,strength);
                }
                return float4(result,0);
            }
            ENDCG
        }
    }
    Fallback Off
}

float4 _LightColor0, _WorldSpaceLightPos0;
float3 UnityWorldSpaceLightDir(float3 w){return _WorldSpaceLightPos0.xyz-w*_WorldSpaceLightPos0.w;}

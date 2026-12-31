// Shared vertex program and pass-specific lighting / depth output.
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
#if defined(SG_SHADOW_PASS)
            struct v2f {
                V2F_SHADOW_CASTER;
                UNITY_VERTEX_OUTPUT_STEREO
            };
#else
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
                #if defined(WG_BLADE_DETAIL)
                half2 bladeDetail:TEXCOORD7;
                #endif
                UNITY_VERTEX_OUTPUT_STEREO
            };
#endif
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
#if !defined(SG_SHADOW_PASS)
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
                float leafFacing=0;
                float2 leafReserve=1;
                #if defined(WG_ENERGY_BALANCED)
                leafFacing=GrassLeafFacing(n,GrassTransmissionView(toCamera*invDistance));
                #else
                o.direct=_LightColor0.rgb*diffuse;
                #endif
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
                    projected,d,specularFade,surface.a,t
                    #if defined(WG_ENERGY_BALANCED)
                    ,leafReserve
                    #endif
                    );
                // SG_SPECULAR_FILTERED_END
                #endif
                #if defined(WG_ENERGY_BALANCED)
                float2 leafDirect=GrassBalancedDirect(dot(groundNormal,lightDir),dot(n,lightDir),detail,leafFacing,leafReserve.x);
                o.direct=_LightColor0.rgb*leafDirect.x;
                #if defined(WG_TRANSMISSION)
                o.transmission*=leafDirect.y;
                #endif
                #endif
                // SG_BAKED_LIGHT_VERTEX_BEGIN
                #if defined(WG_GROUND_LIGHTMAP)
                float directScale;
                float4 bakedLight=GrassLoadFieldGroundLightmap(bakedLightCell,fieldNormal);
                o.ambient=GrassAmbient(root,h,groundNormal,n,detail,surface.a,leafFacing,leafReserve.y,bakedLight,directScale);
                o.direct*=directScale;
                #if defined(WG_TRANSMISSION)
                o.transmission*=directScale;
                #endif
                #else
                o.ambient=GrassAmbient(root,h,groundNormal,n,detail,surface.a,leafFacing,leafReserve.y);
                #endif
                // SG_BAKED_LIGHT_VERTEX_END
                float3 baseTint=lerp(_RootColor.rgb,_TipColor.rgb,t);
                #if defined(WG_BLADE_DETAIL)
                float bladeDetailStrength=_BladeDetail;
                #endif
                // SG_FIELD_PAIR_TINT_BEGIN
                #if defined(WG_FIELD_PAIR)
                if(fieldSecondary)baseTint=lerp(_FieldPairRootColor.rgb,_FieldPairTipColor.rgb,t);
                #if defined(WG_BLADE_DETAIL)
                if(fieldSecondary)bladeDetailStrength=_FieldPairBladeDetail;
                #endif
                #endif
                // SG_FIELD_PAIR_TINT_END
                #if defined(WG_TRAITS)
                    [branch] if(species!=0u)
                    {
                        float4 rootTint=_SpeciesPalette.Load(int3(1,species,0));
                        baseTint=lerp(rootTint.rgb,_SpeciesPalette.Load(int3(2,species,0)).rgb,t);
                        #if defined(WG_BLADE_DETAIL)
                        bladeDetailStrength=rootTint.a;
                        #endif
                    }
                    #if !defined(WG_SURFACE)
                        surface.rgb=baseTint;
                    #endif
                #endif
                #if defined(WG_BLADE_DETAIL)
                o.bladeDetail=GrassBladeDetailVertex(side,t,projected,abs(dot(n,toCamera*invDistance)),d,lod,bladeDetailStrength);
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
#if defined(SG_SHADOW_PASS)
                // Point-light colour cubemaps require radial depth, not projected Z.
                // Depth targets use Unity's linear bias; no normal offset for thin,
                // double-sided geometry. The camera depth pass uses zero shadow bias.
                #if defined(SHADOWS_CUBE) && !defined(SHADOWS_CUBE_IN_DEPTH_TEX)
                    o.vec=world-_LightPositionRange.xyz;
                #else
                    o.pos=UnityApplyLinearShadowBias(o.pos);
                #endif
                return o;
            }
            float4 frag(v2f i):SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                SHADOW_CASTER_FRAGMENT(i)
            }
#else
                TRANSFER_SHADOW(o);
                UNITY_TRANSFER_FOG(o,o.pos);
                return o;
            }
            half4 frag(v2f i):SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                #if defined(WG_BLADE_DETAIL)
                half2 detailFactors=GrassBladeDetailFactors(i.bladeDetail);
                i.tint*=detailFactors.x;
                #if defined(WG_ENERGY_BALANCED) && defined(WG_TRANSMISSION)
                i.transmission*=detailFactors.y;
                #endif
                #endif
                #if defined(WG_SPECULAR)
                half shadow=SG_SHADOW_ATTENUATION(i);
                half3 lighting=i.ambient+i.direct*shadow;
                #if defined(WG_TRANSMISSION)
                lighting+=_LightColor0.rgb*GrassTransmissionTint()*i.transmission
                    *lerp(1,shadow,saturate(_TransmissionShadowStrength));
                #endif
                // Untinted dielectric reflection, attenuated by the main-light shadow.
                half4 col=half4(i.tint*lighting+_LightColor0.rgb*i.specular*shadow,1);
                #else
                #if defined(WG_TRANSMISSION)
                half shadow=SG_SHADOW_ATTENUATION(i);
                half3 transmitted=_LightColor0.rgb*GrassTransmissionTint()*i.transmission
                    *lerp(1,shadow,saturate(_TransmissionShadowStrength));
                half4 col=half4(i.tint*(i.ambient+i.direct*shadow+transmitted),1);
                #else
                half4 col=half4(i.tint*(i.ambient+i.direct*SG_SHADOW_ATTENUATION(i)),1);
                #endif
                #endif
                UNITY_APPLY_FOG(i.fogCoord,col);
                return col;
            }
#endif

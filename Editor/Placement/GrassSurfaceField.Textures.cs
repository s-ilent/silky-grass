using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using Object=UnityEngine.Object;

namespace SilkyGrass.Editor
{
    internal sealed partial class GrassSurfaceField
    {
        internal Texture2D[] Textures(List<Object> pending)
        {
            Texture2D Save(Texture2D tex,string name){tex.name=name;tex.filterMode=FilterMode.Point;tex.wrapMode=TextureWrapMode.Clamp;pending.Add(tex);return tex;}
            RasterCells=raster.AllocatedCells;RasterPayloadBytes=raster.PayloadBytes;hasLightmap=raster.HasLight;
            sparse=raster.Choose(occupied,SystemInfo.maxTextureSize,SystemInfo.IsFormatSupported(GraphicsFormat.R16_UNorm,FormatUsage.Sample));
            int storageWidth=sparse==null?plan.width:sparse.width,storageHeight=sparse==null?plan.height:sparse.height;
            long storageSamples=StorageSamples;
            var packed=raster.Pack(sparse);
            var packedGeometry=packed.geometry;var packedAttributes=packed.attributes;
            var packedColors=packed.colors;var packedMixtures=packed.mixtures;var bakedLight=packed.light;
            // Fit and verify with the ORIGINAL logical cell coordinates even
            // when payloads reside in an atlas. Never fit atlas coordinates.
            if(hasLightmap)affine=sampler.lightmaps.TryAffine(plan.width,packedGeometry,packedAttributes,bakedLight,sparse?.LogicalIndex(plan.width));
            var constants=ConstantChannels(packedGeometry,packedAttributes,packedColors);
            long mapBytes=0;
            if(sparse!=null)
            {
                sparseMap=Save(new Texture2D(sparse.mapWidth,sparse.mapHeight,GraphicsFormat.R16_UNorm,TextureCreationFlags.None),"fieldTileMap");
                sparseMap.SetPixelData(sparse.map,0);sparseMap.Apply(false,false);
                mapBytes=2L*sparse.map.Length;
            }
            Planar=constants.planar && SystemInfo.IsFormatSupported(GraphicsFormat.R16G16_UNorm,FormatUsage.Sample);
            UniformAttributes=Planar && constants.attributes;
            UniformColor=constants.color;
            if(Planar)
            {
                int k=constants.first*4;
                plane=new Vector2(packedGeometry[k+1]/65535f,packedGeometry[k+2]/65535f);
                if(UniformAttributes)uniformAttr=Normalized(packedAttributes[constants.first]);
            }
            if(UniformColor)uniformColor=Normalized(packedColors[constants.first]);
            Texture2D gradients=null;
            if(!Planar && SystemInfo.IsFormatSupported(GraphicsFormat.R16G16_UNorm,FormatUsage.Sample))
            {
                progress?.Invoke("Checking compressed surface gradients",.70f);
                gradients=CompressGradients(storageWidth,storageHeight,packedGeometry,plan.gradient,plan.resolution,out gradientRange);
                if(gradients)Save(gradients,"fieldGradients");
            }
            bool compactGeometry=Planar || gradients;
            var geom=Save(new Texture2D(storageWidth,storageHeight,compactGeometry?GraphicsFormat.R16G16_UNorm:GraphicsFormat.R16G16B16A16_UNorm,TextureCreationFlags.None),"fieldGeometry");
            if(compactGeometry)
            {
                var words=new ushort[checked((int)storageSamples*2)];
                for(int i=0;i<words.Length/2;i++){words[2*i]=packedGeometry[4*i];words[2*i+1]=packedGeometry[4*i+3];}
                geom.SetPixelData(words,0);
            }
            else geom.SetPixelData(packedGeometry,0);
            geom.Apply(false,false);BaseTextureBytes=mapBytes+storageSamples*(compactGeometry?4:8)+(gradients?SurfaceBlockBytes(storageWidth,storageHeight,TextureFormat.BC5):0);
            Texture2D Attr(Color32[] data,string name){var tex=Save(new Texture2D(storageWidth,storageHeight,TextureFormat.RGBA32,false,true),name);tex.SetPixels32(data);tex.Apply(false,false);BaseTextureBytes+=storageSamples*4;return tex;}
            Texture2D ids=null;
            if(Mixed)
            {
                // The shader decodes only R/G. A single-channel texture returns
                // zero in G; select it only when every occupied class fits in R.
                int channels=usedMixtures.Max()<=255 && SystemInfo.IsFormatSupported(GraphicsFormat.R8_UNorm,FormatUsage.Sample)?1:
                    SystemInfo.IsFormatSupported(GraphicsFormat.R8G8_UNorm,FormatUsage.Sample)?2:4;
                if(channels==4)ids=Attr(packedMixtures,"fieldMixtureIds");
                else
                {
                    var format=channels==1?GraphicsFormat.R8_UNorm:GraphicsFormat.R8G8_UNorm;
                    ids=Save(new Texture2D(storageWidth,storageHeight,format,TextureCreationFlags.None),"fieldMixtureIds");
                    var bytes=new byte[checked((int)storageSamples*channels)];
                    for(int i=0;i<packedMixtures.Length;i++){bytes[i*channels]=packedMixtures[i].r;if(channels==2)bytes[i*channels+1]=packedMixtures[i].g;}
                    ids.SetPixelData(bytes,0);ids.Apply(false,false);BaseTextureBytes+=storageSamples*channels;
                }
            }
            foreach(var kv in paintSamples)
            {
                int pi=kv.Key;var data=kv.Value;if(!data.any || data.changed.Count==0)continue;
                int x0=plan.width,z0=plan.height,x1=0,z1=0;
                foreach(int index in data.changed.Keys){int x=index%plan.width,z=index/plan.width;x0=Mathf.Min(x0,x);x1=Mathf.Max(x1,x);z0=Mathf.Min(z0,z);z1=Mathf.Max(z1,z);}
                int w=x1-x0+1,h=z1-z0+1;var pixels=new byte[checked(w*h)];
                if(data.initial!=0)for(int i=0;i<pixels.Length;i++)pixels[i]=data.initial;
                foreach(var sample in data.changed)pixels[(sample.Key/plan.width-z0)*w+sample.Key%plan.width-x0]=sample.Value;
                var tex=Save(new Texture2D(w,h,TextureFormat.R8,false,true),"fieldSpeciesPaint_"+pi);
                tex.SetPixelData(pixels,0);tex.Apply(false,false);
                paintTextures.Add(pi,(tex,new Vector4(x0,z0,w,h),data.initial/255f));
            }
            Texture2D weights=null;
            if(Mixed)
            {
                bool scalar=SystemInfo.IsFormatSupported(GraphicsFormat.R32_SFloat,FormatUsage.Sample);
                weights=Save(new Texture2D(profiles.Length,mixtures.Count,scalar?GraphicsFormat.R32_SFloat:GraphicsFormat.R32G32B32A32_SFloat,TextureCreationFlags.None),"fieldSpeciesWeights");
                int stride=scalar?1:4;
                var values=new float[checked(profiles.Length*mixtures.Count*stride)];
                for(int row=0;row<mixtures.Count;row++)for(int i=0;i<profiles.Length;i++)values[(row*profiles.Length+i)*stride]=maxShare[i]>0?mixtures[row][i]/maxShare[i]:0;
                weights.SetPixelData(values,0);weights.Apply(false,false);BaseTextureBytes+=(long)values.Length*4;
            }
            Texture2D lm=null;
            if(bakedLight!=null)
            {
                if(!affine.Valid)
                {
                    reuseLightmapNormals=true;
                    for(int i=0;i<bakedLight.Length;i++)if(!sampler.lightmaps.CanReuseNormal(bakedLight[i],packedAttributes[i])){reuseLightmapNormals=false;break;}
                    lm=sampler.lightmaps.Texture(storageWidth,storageHeight,bakedLight,"fieldLightmapAddress",reuseLightmapNormals);pending.Add(lm);
                }
            }
            Texture2D surface=null;
            if(packedColors!=null && !UniformColor)
            {
                progress?.Invoke("Compressing inherited surface colour / AO",.78f);
                surface=CompressSurface(storageWidth,storageHeight,packedGeometry,packedColors);
                if(surface)
                {
                    Save(surface,"fieldSurface");BaseTextureBytes+=SurfaceBlockBytes(storageWidth,storageHeight,surface.format);
                }
                else surface=Attr(packedColors,"fieldSurface");
            }
            Texture2D fieldAttr=null;
            if(!UniformAttributes)
            {
                var pairs=ConstantAttributePairs(packedGeometry,packedAttributes,constants.first);
                var a=packedAttributes[constants.first];
                // The usual clump orientation varies. If normals are constant,
                // keep height/orientation exactly in RG8, with no extra fetch.
                if(pairs.normal && SystemInfo.IsFormatSupported(GraphicsFormat.R8G8_UNorm,FormatUsage.Sample))
                {
                    constantNormal=true;attributePair=new Vector2(a.r/255f,a.g/255f);
                    fieldAttr=Save(new Texture2D(storageWidth,storageHeight,GraphicsFormat.R8G8_UNorm,TextureCreationFlags.None),"fieldAttributes");
                    var bytes=new byte[checked(packedAttributes.Length*2)];
                    for(int i=0;i<packedAttributes.Length;i++){bytes[i*2]=packedAttributes[i].b;bytes[i*2+1]=packedAttributes[i].a;}
                    fieldAttr.SetPixelData(bytes,0);fieldAttr.Apply(false,false);BaseTextureBytes+=storageSamples*2;
                }
                // Only compress normal pairs without an extra lookup, and never
                // change normals used for the original directional lightmap decode.
                else if(pairs.shape && !sampler.lightmaps.HasDirectional && settings.inheritSurfaceNormal)
                {
                    progress?.Invoke("Checking compressed surface normals",.80f);
                    fieldAttr=CompressNormals(storageWidth,storageHeight,packedGeometry,packedAttributes);
                    if(fieldAttr)
                    {
                        compressedNormal=true;attributePair=new Vector2(a.b/255f,a.a/255f);
                        Save(fieldAttr,"fieldAttributes");BaseTextureBytes+=SurfaceBlockBytes(storageWidth,storageHeight,TextureFormat.BC5);
                    }
                }
                // Mixed varying normal/shape channels already use one RGBA fetch.
                // BC7 preserves that interface and compresses all four continuous
                // attributes. Keep directional lightmap source normals exact.
                if(!fieldAttr && !pairs.shape && !sampler.lightmaps.HasDirectional)
                {
                    progress?.Invoke("Compressing varying field attributes",.82f);
                    fieldAttr=CompressBlocks(storageWidth,storageHeight,packedGeometry,packedAttributes,TextureFormat.BC7,4);
                    if(fieldAttr){Save(fieldAttr,"fieldAttributes");BaseTextureBytes+=SurfaceBlockBytes(storageWidth,storageHeight,TextureFormat.BC7);}
                }
                if(!fieldAttr)fieldAttr=Attr(packedAttributes,"fieldAttributes");
            }
            return new[]{geom,fieldAttr,surface,ids,weights,lm,gradients};
        }
    }
}

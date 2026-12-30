using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using Object=UnityEngine.Object;

namespace SilkyGrass.Editor
{
    // The generated asset stores atlas addresses, not a second copy of lighting.
    // Original textures are material dependencies, never owned/retired subassets.
    internal sealed class GrassGroundLightmap
    {
        internal const int MaxAtlases=32;
        readonly List<(Texture2D color,Texture2D direction)> atlases=new List<(Texture2D,Texture2D)>();
        readonly HashSet<Renderer> missingUV=new HashSet<Renderer>();
        readonly HashSet<int> unavailable=new HashSet<int>();
        bool overflow;
        bool? subtractive;
        internal GrassGroundLightmap(){}
        // Wide addresses retain 16-bit UVs and a source-surface normal when needed.
        internal bool NeedsWide(bool reuseSurfaceNormals=false)=>atlases.Count>15 || atlases.Any(a=>(a.direction && !reuseSurfaceNormals) || Math.Max(a.color.width,a.color.height)>8192 || a.direction && Math.Max(a.direction.width,a.direction.height)>8192);
        internal int BytesPerReference=>NeedsWide()?8:4;
        internal bool HasDirectional=>atlases.Any(a=>a.direction);
        internal bool Directional(int slot)=>slot>0 && atlases[slot-1].direction;
        // A field whose stored surface normals agree with the source normals
        // can reuse them for directional decoding instead of storing them again.
        internal bool CanReuseNormal(Color address,Color32 normal)=>!Directional((int)address.a) ||
            Mathf.RoundToInt(address.b*65535)==(normal.r|(normal.g<<8));
        internal struct Affine
        {
            internal int slot;
            internal Vector4 u,v; // coefficients of integer field cell x,z,constant
            internal bool Valid=>slot>0;
        }
        // Verify an affine mapping against EVERY occupied cell, including validity
        // and atlas identity. This detects native terrain and planar UV2 meshes
        // without assuming a UV convention or bridging unrelated lightmap charts.
        // Only accept error below 1/16 of an original atlas texel.
        internal Affine TryAffine(int width,ushort[] geometry,Color32[] normals,Color[] addresses,Func<int,int> logicalIndex=null)
        {
            if(addresses==null)return default;
            int first=-1,far=-1,third=-1,slot=0;long bestDistance=0;
            int firstLogical=-1,farLogical=-1,thirdLogical=-1;
            int Logical(int i)=>logicalIndex==null?i:logicalIndex(i);
            // Atlas order is not logical order. Match the original row-major
            // first sample and tie breaking so even the fitted coefficients agree.
            if(logicalIndex!=null)
            {
                int minimum=int.MaxValue;
                for(int i=0;i<addresses.Length;i++)
                {
                    if((geometry[i*4+3]&255)==0)continue;
                    int logical=Logical(i);
                    if(logical<minimum){minimum=logical;first=i;}
                }
                if(first<0)return default;
                firstLogical=minimum;slot=(int)addresses[first].a;
            }
            for(int i=0;i<addresses.Length;i++)
            {
                if((geometry[i*4+3]&255)==0)continue;
                var r=addresses[i];int id=(int)r.a;
                if(id==0 || (slot!=0 && id!=slot) || !CanReuseNormal(r,normals[i]))return default;
                int logical=Logical(i);
                if(first<0){first=i;firstLogical=logical;slot=id;continue;}
                long x=logical%width-firstLogical%width,z=logical/width-firstLogical/width,d=x*x+z*z;
                if(d>bestDistance || (d==bestDistance && d>0 && logical<farLogical))
                {bestDistance=d;far=i;farLogical=logical;}
            }
            if(far<0)return default;
            long dx=farLogical%width-firstLogical%width,dz=farLogical/width-firstLogical/width,bestCross=0;
            for(int i=0;i<addresses.Length;i++)
            {
                if((geometry[i*4+3]&255)==0)continue;
                int logical=Logical(i);
                long cross=dx*(logical/width-firstLogical/width)-dz*(logical%width-firstLogical%width);
                if(Math.Abs(cross)>Math.Abs(bestCross) || (Math.Abs(cross)==Math.Abs(bestCross) && cross!=0 && logical<thirdLogical))
                {bestCross=cross;third=i;thirdLogical=logical;}
            }
            if(third<0 || bestCross==0)return default;
            long ex=thirdLogical%width-firstLogical%width,ez=thirdLogical/width-firstLogical/width;
            Vector4 Fit(float a,float b,float c)
            {
                double sx=(((double)b-a)*ez-((double)c-a)*dz)/bestCross;
                double sz=(dx*((double)c-a)-ex*((double)b-a))/bestCross;
                return new Vector4((float)sx,(float)sz,a,0);
            }
            var r0=addresses[first];var r1=addresses[far];var r2=addresses[third];
            var u=Fit(r0.r,r1.r,r2.r);var v=Fit(r0.g,r1.g,r2.g);
            // Store the reference cell separately (w components) to avoid
            // cancellation in large fields and reproduce the verified mapping.
            u.w=firstLogical%width;v.w=firstLogical/width;
            var atlas=atlases[slot-1];
            int aw=atlas.direction?Math.Max(atlas.color.width,atlas.direction.width):atlas.color.width;
            int ah=atlas.direction?Math.Max(atlas.color.height,atlas.direction.height):atlas.color.height;
            for(int i=0;i<addresses.Length;i++)
            {
                if((geometry[i*4+3]&255)==0)continue;
                int logical=Logical(i);float x=logical%width-u.w,z=logical/width-v.w;
                float pu=x*u.x+z*u.y+u.z,pv=x*v.x+z*v.y+v.z;
                if(Mathf.Abs(pu-addresses[i].r)*aw>.0625f || Mathf.Abs(pv-addresses[i].g)*ah>.0625f)return default;
            }
            return new Affine{slot=slot,u=u,v=v};
        }
        internal static bool IsSubtractive()
        {
            // Only suppress the live main diffuse lobe when the sole eligible
            // directional light actually participated in a subtractive mixed bake.
            // A scene's configured mode alone does not prove direct was baked.
            var lights=Object.FindObjectsByType<Light>(FindObjectsSortMode.None).Where(l=>l.isActiveAndEnabled && l.type==LightType.Directional && l.intensity>0 && l.lightmapBakeType!=LightmapBakeType.Baked).ToArray();
            if(lights.Length!=1)return false;
            var output=lights[0].bakingOutput;
            return output.isBaked && output.lightmapBakeType==LightmapBakeType.Mixed && output.mixedLightingMode==MixedLightingMode.Subtractive;
        }
        internal struct Source
        {
            internal int slot; // 1-based; 0 means unavailable, not black illumination
            internal bool directional;
            internal Vector4 st;
            internal bool Valid=>slot>0;
            internal Color Sample(Vector2 uv,Vector3 normal)
            {
                if(!Valid)return default;
                uv=new Vector2(uv.x*st.x+st.z,uv.y*st.y+st.w);
                if(float.IsNaN(uv.x)||float.IsNaN(uv.y)||float.IsInfinity(uv.x)||float.IsInfinity(uv.y))return default;
                var n=directional?GrassSurfaceSampler.EncodeNormal(normal):default;
                return new Color(Mathf.Clamp01(uv.x),Mathf.Clamp01(uv.y),(n.r|(n.g<<8))/65535f,slot);
            }
        }
        internal static bool NativeHDR(Texture2D texture)=>texture && (texture.format==TextureFormat.BC6H || texture.format==TextureFormat.RGBAHalf || texture.format==TextureFormat.RGBAFloat || texture.format==TextureFormat.RGB9e5Float);
        internal static LightmapData Find(int index)
        {
            var maps=LightmapSettings.lightmaps;
            return maps!=null && index>=0 && index<maps.Length?maps[index]:null;
        }
        internal Source Get(int index,Vector4 st,bool hasUV,Renderer renderer=null)
        {
            var data=Find(index);
            if(!hasUV && data!=null && data.lightmapColor && renderer && missingUV.Add(renderer))
                Debug.LogWarning("Silky Grass: "+renderer.name+" has a baked lightmap but no complete UV2 channel. Grass uses ambient fallback for this mesh; provide valid lightmap UVs.",renderer);
            if(!hasUV || data==null || !data.lightmapColor || !NativeHDR(data.lightmapColor))return default;
            var color=data.lightmapColor;
            var direction=LightmapSettings.lightmapsMode==LightmapsMode.CombinedDirectional?data.lightmapDir:null;
            // A transient lighting preview cannot be saved as a persistent material reference.
            if(!AssetDatabase.Contains(color) || direction && !AssetDatabase.Contains(direction))
            {
                if(unavailable.Add(index))Debug.LogWarning("Silky Grass: lightmap "+index+" is not a persistent project asset. Save/bake scene lighting before building grass; using ambient fallback.");
                return default;
            }
            int slot=atlases.FindIndex(a=>a.color==color && a.direction==direction);
            if(slot<0)
            {
                if(atlases.Count>=MaxAtlases)
                {
                    if(!overflow){overflow=true;Debug.LogWarning("Silky Grass: this system references more than 32 distinct lightmap atlas pairs. Additional atlases use ambient fallback rather than copying lighting. Split this grass system by lightmap region for complete inheritance.");}
                    return default;
                }
                slot=atlases.Count;atlases.Add((color,direction));
            }
            return new Source{slot=slot+1,directional=direction,st=st};
        }
        static ushort Quant(float x,int max)=>(ushort)Mathf.Clamp(Mathf.RoundToInt(Mathf.Clamp01(x)*max),0,max);
        // The compact case is two 14-bit UVs and a four-bit atlas ID. RGBA32
        // rather than a uint texture keeps existing normalized texture support.
        internal static uint PackAddress(Color r)=>(uint)Quant(r.r,16383)|((uint)Quant(r.g,16383)<<14)|((uint)(int)r.a<<28);
        internal Texture2D Texture(int width,int height,Color[] values,string name,bool reuseSurfaceNormals=false)
        {
            bool wide=NeedsWide(reuseSurfaceNormals);
            var t=wide?new Texture2D(width,height,GraphicsFormat.R16G16B16A16_UNorm,TextureCreationFlags.None):new Texture2D(width,height,TextureFormat.RGBA32,false,true);
            t.name=name;t.filterMode=FilterMode.Point;t.wrapMode=TextureWrapMode.Clamp;
            if(wide)
            {
                var words=new ushort[checked(values.Length*4)];
                for(int i=0;i<values.Length;i++){var r=values[i];int j=i*4;words[j]=Quant(r.r,65535);words[j+1]=Quant(r.g,65535);words[j+2]=Quant(r.b,65535);words[j+3]=(ushort)r.a;}
                t.SetPixelData(words,0);
            }
            else
            {
                var bytes=new Color32[values.Length];
                for(int i=0;i<values.Length;i++){uint v=PackAddress(values[i]);bytes[i]=new Color32((byte)v,(byte)(v>>8),(byte)(v>>16),(byte)(v>>24));}
                t.SetPixels32(bytes);
            }
            t.Apply(false,false);return t;
        }
        internal void Bind(Material material,Texture2D texture)
        {
            if(!texture)return;
            int count=atlases.Count;
            material.EnableKeyword(count<=1?"WG_GROUND_LIGHTMAP_REF":count<=4?"WG_GROUND_LIGHTMAP_REF4":count<=16?"WG_GROUND_LIGHTMAP_REF16":"WG_GROUND_LIGHTMAP_REF32");
            material.SetTexture("_GroundLightmap",texture);material.SetFloat("_GroundLightmapWidth",texture.width);
            uint mask=0;
            for(int i=0;i<count;i++)
            {
                var a=atlases[i];material.SetTexture("_GroundLightColor"+i,a.color);
                if(a.direction){material.SetTexture("_GroundLightDir"+i,a.direction);mask|=1u<<i;}
            }
            if(!subtractive.HasValue)subtractive=IsSubtractive();
            material.SetVector("_GroundLightmapRefInfo",new Vector4(texture.graphicsFormat==GraphicsFormat.R16G16B16A16_UNorm?1:0,subtractive.Value?2:1,mask&65535u,mask>>16));
        }
        internal void BindAffine(Material material,Affine affine)
        {
            if(!affine.Valid)return;
            var a=atlases[affine.slot-1];
            material.EnableKeyword("WG_GROUND_LIGHTMAP_AFFINE");
            material.SetTexture("_GroundLightColor0",a.color);
            if(a.direction)material.SetTexture("_GroundLightDir0",a.direction);
            if(!subtractive.HasValue)subtractive=IsSubtractive();
            material.SetVector("_GroundLightmapRefInfo",new Vector4(0,subtractive.Value?2:1,a.direction?1:0,0));
            material.SetVector("_GroundLightmapAffineU",affine.u);material.SetVector("_GroundLightmapAffineV",affine.v);
        }
    }
}

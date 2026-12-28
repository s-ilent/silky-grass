using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Object=UnityEngine.Object;

namespace SilkyGrass.Editor
{
    // Editor-only snapshots. No source asset/importer changes. Alpha is a validity
    // tag, not opacity: 0 unavailable, 1 valid, 2 subtractive mixed lighting.
    internal sealed class GrassGroundLightmap
    {
        readonly Dictionary<Texture2D,Image> images=new Dictionary<Texture2D,Image>();
        readonly HashSet<int> unavailable=new HashSet<int>();
        readonly HashSet<Renderer> missingUV=new HashSet<Renderer>();
        readonly int limit;
        bool? subtractive;
        internal GrassGroundLightmap(int limit)
        {
            this.limit=limit;
        }
        internal static bool IsSubtractive()
        {
            // Only suppress the live main diffuse lobe when the sole eligible
            // directional light actually participated in a subtractive mixed bake.
            // A scene's configured mode alone does not prove direct was baked.
            var lights=Object.FindObjectsOfType<Light>().Where(l=>l.isActiveAndEnabled && l.type==LightType.Directional && l.intensity>0 && l.lightmapBakeType!=LightmapBakeType.Baked).ToArray();
            if(lights.Length!=1)return false;
            var output=lights[0].bakingOutput;
            return output.isBaked && output.lightmapBakeType==LightmapBakeType.Mixed && output.mixedLightingMode==MixedLightingMode.Subtractive;
        }
        internal sealed class Image
        {
            internal int width,height;
            internal Color[] pixels;
            Color At(int x,int y)=>pixels[Mathf.Clamp(y,0,height-1)*width+Mathf.Clamp(x,0,width-1)];
            internal Color Sample(Vector2 uv)
            {
                float x=uv.x*width-.5f,y=uv.y*height-.5f;
                int ix=Mathf.FloorToInt(x),iy=Mathf.FloorToInt(y);
                return Color.LerpUnclamped(Color.LerpUnclamped(At(ix,iy),At(ix+1,iy),x-ix),Color.LerpUnclamped(At(ix,iy+1),At(ix+1,iy+1),x-ix),y-iy);
            }
        }
        internal struct Source
        {
            internal Image color,direction;
            internal Vector4 st;
            internal bool subtractive;
            internal bool Valid=>color!=null;
            internal Color Sample(Vector2 uv,Vector3 normal)
            {
                if(!Valid)return default;
                uv=new Vector2(uv.x*st.x+st.z,uv.y*st.y+st.w);
                var c=color.Sample(uv);
                if(direction!=null)
                {
                    var d=direction.Sample(uv);
                    // UnityCG DecodeDirectionalLightmap, evaluated using the source
                    // surface normal (not a rapidly varying individual grass normal).
                    float f=Mathf.Max(0,Vector3.Dot(normal,new Vector3(d.r-.5f,d.g-.5f,d.b-.5f))+.5f)/Mathf.Max(d.a,1e-4f);
                    c*=f;
                }
                return new Color(Finite(c.r),Finite(c.g),Finite(c.b),subtractive?2:1);
            }
            static float Finite(float x)=>float.IsNaN(x)||float.IsInfinity(x)?0:Mathf.Clamp(x,0,65504);
        }
        internal static bool NativeHDR(Texture2D texture)=>texture && (texture.format==TextureFormat.BC6H || texture.format==TextureFormat.RGBAHalf || texture.format==TextureFormat.RGBAFloat || texture.format==TextureFormat.RGB9e5Float);
        internal static LightmapData Find(int index)
        {
            var maps=LightmapSettings.lightmaps;
            return maps!=null && index>=0 && index<maps.Length?maps[index]:null;
        }
        Image Snapshot(Texture2D texture)
        {
            if(images.TryGetValue(texture,out var image))return image;
            float scale=Mathf.Min(1,limit/(float)Mathf.Max(texture.width,texture.height));
            int w=Mathf.Max(1,Mathf.RoundToInt(texture.width*scale)),h=Mathf.Max(1,Mathf.RoundToInt(texture.height*scale));
            var old=RenderTexture.active;bool oldSRGB=GL.sRGBWrite;RenderTexture rt=null;Texture2D read=null;
            try
            {
                rt=RenderTexture.GetTemporary(w,h,0,RenderTextureFormat.ARGBHalf,RenderTextureReadWrite.Linear);
                GL.sRGBWrite=false;Graphics.Blit(texture,rt);RenderTexture.active=rt;
                read=new Texture2D(w,h,TextureFormat.RGBAHalf,false,true);read.ReadPixels(new Rect(0,0,w,h),0,0,false);
                image=new Image{width=w,height=h,pixels=read.GetPixels()};images.Add(texture,image);return image;
            }
            finally {RenderTexture.active=old;GL.sRGBWrite=oldSRGB;if(read)Object.DestroyImmediate(read);if(rt)RenderTexture.ReleaseTemporary(rt);}
        }
        internal Source Get(int index,Vector4 st,bool hasUV,Renderer renderer=null)
        {
            var data=Find(index);
            if(!hasUV && data!=null && data.lightmapColor && renderer && missingUV.Add(renderer))
                Debug.LogWarning("Silky Grass: "+renderer.name+" has a baked lightmap but no complete UV2 channel. Grass uses ambient fallback for this mesh; provide valid lightmap UVs.",renderer);
            if(!hasUV || data==null || !data.lightmapColor || !NativeHDR(data.lightmapColor) || !SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.ARGBHalf) || !SystemInfo.SupportsTextureFormat(TextureFormat.RGBAHalf))return default;
            // Do not guess RGBM/dLDR encoding or custom Bakery directional modes.
            if(unavailable.Contains(index))return default;
            try
            {
                if(!subtractive.HasValue)subtractive=IsSubtractive();
                return new Source{color=Snapshot(data.lightmapColor),direction=LightmapSettings.lightmapsMode==LightmapsMode.CombinedDirectional && data.lightmapDir?Snapshot(data.lightmapDir):null,st=st,subtractive=subtractive.Value};
            }
            catch(UnityException)
            {
                // An unreadable GPU resource must not prevent planting.
                unavailable.Add(index);return default;
            }
        }
        internal static Texture2D Texture(int width,int height,Color[] values,string name)
        {
            var t=new Texture2D(width,height,TextureFormat.RGBAHalf,false,true){name=name,filterMode=FilterMode.Point,wrapMode=TextureWrapMode.Clamp};
            t.SetPixels(values);t.Apply(false,false);return t;
        }
        internal static void Bind(Material material,Texture2D texture)
        {
            if(!texture)return;
            material.EnableKeyword("WG_GROUND_LIGHTMAP");material.SetTexture("_GroundLightmap",texture);material.SetFloat("_GroundLightmapWidth",texture.width);
        }
    }
}

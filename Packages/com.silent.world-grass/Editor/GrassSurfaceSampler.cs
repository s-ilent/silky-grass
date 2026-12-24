using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace WorldGrass.Editor
{

    // Editor-only snapshot of source albedo. No change to source importer settings or assets.
    internal sealed class GrassSurfaceSampler
    {
        readonly GrassSettings settings;
        readonly Dictionary<Texture2D, Image> images = new Dictionary<Texture2D, Image>();
        readonly HashSet<string> warnings = new HashSet<string>();
        internal readonly GrassGroundLightmap lightmaps;
        internal GrassSurfaceSampler(GrassSettings settings) { this.settings = settings; lightmaps=new GrassGroundLightmap(settings.surfaceTextureLimit); }
        internal static Color WorkingColor(Color c) => QualitySettings.activeColorSpace == ColorSpace.Linear ? c.linear : c;
        void Warn(string key, string message) { if (warnings.Add(key)) Debug.LogWarning("World Grass: " + message); }
        internal sealed class Image
        {
            public int width, height;
            public Color32[] pixels;
            public TextureWrapMode u, v;
            public bool point;
            static int Wrap(int i, int n, TextureWrapMode mode)
            {
                if (mode == TextureWrapMode.Repeat) return ((i % n) + n) % n;
                if (mode == TextureWrapMode.Mirror) { int p = ((i % (2*n)) + 2*n) % (2*n); return p < n ? p : 2*n-1-p; }
                if (mode == TextureWrapMode.MirrorOnce) i = i < 0 ? -i-1 : i;
                return Mathf.Clamp(i, 0, n-1);
            }
            Color At(int x,int y) => pixels[Wrap(y,height,v)*width+Wrap(x,width,u)];
            public Color Sample(Vector2 uv)
            {
                float x=uv.x*width-.5f,y=uv.y*height-.5f;
                if(point) return At(Mathf.FloorToInt(x+.5f),Mathf.FloorToInt(y+.5f));
                int ix=Mathf.FloorToInt(x),iy=Mathf.FloorToInt(y);
                return Color.LerpUnclamped(Color.LerpUnclamped(At(ix,iy),At(ix+1,iy),x-ix),Color.LerpUnclamped(At(ix,iy+1),At(ix+1,iy+1),x-ix),y-iy);
            }
        }
        internal struct Source
        {
            public Color tint;
            public GrassGroundReflectance.Source reflectance;
            public Image image;
            public Vector2 scale, offset;
        }
        internal Image Snapshot(Texture2D texture)
        {
            if (images.TryGetValue(texture, out var image)) return image;
            float scale=Mathf.Min(1f,settings.surfaceTextureLimit/(float)Mathf.Max(texture.width,texture.height));
            int w=Mathf.Max(1,Mathf.RoundToInt(texture.width*scale)),h=Mathf.Max(1,Mathf.RoundToInt(texture.height*scale));
            var old=RenderTexture.active; bool oldSRGB=GL.sRGBWrite;
            RenderTexture rt=null; Texture2D read=null;
            try
            {
                rt=RenderTexture.GetTemporary(w,h,0,RenderTextureFormat.ARGB32,RenderTextureReadWrite.Linear);
                GL.sRGBWrite=false; Graphics.Blit(texture,rt); RenderTexture.active=rt;
                read=new Texture2D(w,h,TextureFormat.RGBA32,false,true);
                read.ReadPixels(new Rect(0,0,w,h),0,0,false);
                image=new Image {width=w,height=h,pixels=read.GetPixels32(),u=texture.wrapModeU,v=texture.wrapModeV,point=texture.filterMode==FilterMode.Point};
                images.Add(texture,image);return image;
            }
            finally { RenderTexture.active=old; GL.sRGBWrite=oldSRGB; if(read)Object.DestroyImmediate(read);if(rt)RenderTexture.ReleaseTemporary(rt); }
        }
        internal Source GetSource(Material material, bool hasUV,bool readReflectance=true)
        {
            var result=new Source{tint=WorkingColor(settings.rootColor),scale=Vector2.one};
            if(!settings.inheritGroundColor || !material)return result;
            if(readReflectance)result.reflectance=GrassGroundReflectance.Read(material,hasUV,this);
            string colorName=material.HasProperty("_BaseColor")?"_BaseColor":material.HasProperty("_Color")?"_Color":null;
            string property=string.IsNullOrWhiteSpace(settings.albedoTextureProperty)?(material.HasProperty("_BaseMap")?"_BaseMap":material.HasProperty("_MainTex")?"_MainTex":null):settings.albedoTextureProperty.Trim();
            bool hasTint=colorName!=null;
            if(hasTint) result.tint=WorkingColor(material.GetColor(colorName));
            if(settings.sampleAlbedoTexture && property!=null && material.HasProperty(property) && material.GetTexture(property) is Texture2D texture)
            {
                if(!hasUV)Warn(material.name+"uv",$"{material.name} has an albedo texture but the mesh has no UV0; using material tint.");
                else {result.image=Snapshot(texture);result.scale=material.GetTextureScale(property);result.offset=material.GetTextureOffset(property);if(!hasTint)result.tint=Color.white;}
            }
            return result;
        }
        internal Color32 Sample(Source source, Vector2 uv, Color vertex)
        {
            Color color=source.tint;
            if(source.image!=null)color*=source.image.Sample(Vector2.Scale(uv,source.scale)+source.offset);
            if(settings.vertexColors==GrassVertexColorMode.Albedo || settings.vertexColors==GrassVertexColorMode.AlbedoAndAmbientOcclusionAlpha)
                color*=settings.vertexColorsAreSRGB?WorkingColor(vertex):vertex;
            float ao=1;
            if(settings.vertexColors==GrassVertexColorMode.AmbientOcclusionRGB)ao=Vector3.Dot(new Vector3(vertex.r,vertex.g,vertex.b),new Vector3(.2126f,.7152f,.0722f));
            if(settings.vertexColors==GrassVertexColorMode.AmbientOcclusionAlpha || settings.vertexColors==GrassVertexColorMode.AlbedoAndAmbientOcclusionAlpha)ao=vertex.a;
            // RGB is albedo only, A is an independent ambient visibility factor.
            color.a=ao; return (Color32)color;
        }
        internal static Color32 EncodeNormal(Vector3 n)
        {
            n/=Mathf.Max(Mathf.Abs(n.x)+Mathf.Abs(n.y)+Mathf.Abs(n.z),1e-8f);
            var p=new Vector2(n.x,n.z);
            if(n.y<0)p=new Vector2((1-Mathf.Abs(p.y))*(p.x<0?-1:1),(1-Mathf.Abs(p.x))*(p.y<0?-1:1));
            return (Color32)new Color(p.x*.5f+.5f,p.y*.5f+.5f,0,1);
        }
    }
}

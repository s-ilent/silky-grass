using UnityEngine;

namespace WorldGrass.Editor
{
    // A conservative material adapter, not a generic shader-property guesser.
    // Inherit roughness only: living vegetation stays dielectric (F0 = 0.04).
    internal static class GrassGroundReflectance
    {
        internal static byte Encode(float roughness) => (byte)(1+Mathf.RoundToInt(254*Mathf.Clamp01(roughness)));
        static bool Dielectric(Color c) => Mathf.Max(c.r,Mathf.Max(c.g,c.b))<=.12f;
        internal struct Descriptor
        {
            internal bool valid,spec;
            internal float smoothness;
            internal Texture2D gloss,albedoAlpha;
            internal Vector2 scale,offset;
            internal bool Mapped=>gloss||albedoAlpha;
        }
        internal static Descriptor Describe(Material m,bool hasUV)
        {
            if(!m || !m.shader)return default;
            string name=m.shader.name;
            bool standard=name=="Standard", spec=name=="Standard (Specular setup)", urp=name=="Universal Render Pipeline/Lit";
            if(!standard&&!spec&&!urp)return default;
            if(urp)spec=m.HasProperty("_WorkflowMode")&&m.GetFloat("_WorkflowMode")<.5f;
            // Use the active shader variant, not just a texture assigned to an inactive slot.
            string baseKey=urp?"_BaseMap":"_MainTex",mapKey=spec?"_SpecGlossMap":"_MetallicGlossMap";
            bool mapped=m.IsKeywordEnabled(urp?"_METALLICSPECGLOSSMAP":spec?"_SPECGLOSSMAP":"_METALLICGLOSSMAP");
            bool alpha=m.IsKeywordEnabled("_SMOOTHNESS_TEXTURE_ALBEDO_CHANNEL_A");
            var gloss=mapped&&m.HasProperty(mapKey)?m.GetTexture(mapKey) as Texture2D:null;
            var albedoAlpha=alpha&&m.HasProperty(baseKey)?m.GetTexture(baseKey) as Texture2D:null;
            if((mapped&&!gloss)||(alpha&&!albedoAlpha)||((mapped||alpha)&&!hasUV))return default;
            if(!gloss)
            {
                if(spec){if(!m.HasProperty("_SpecColor")||!Dielectric(GrassSurfaceSampler.WorkingColor(m.GetColor("_SpecColor"))))return default;}
                else if(!m.HasProperty("_Metallic")||m.GetFloat("_Metallic")>.05f)return default;
            }
            string key=urp?"_Smoothness":mapped||alpha?"_GlossMapScale":"_Glossiness";
            if(!m.HasProperty(key))return default;
            return new Descriptor{valid=true,spec=spec,smoothness=Mathf.Clamp01(m.GetFloat(key)),gloss=gloss,albedoAlpha=albedoAlpha,
                scale=m.HasProperty(baseKey)?m.GetTextureScale(baseKey):Vector2.one,offset=m.HasProperty(baseKey)?m.GetTextureOffset(baseKey):Vector2.zero};
        }
        internal struct Source
        {
            internal Descriptor descriptor;
            internal GrassSurfaceSampler.Image gloss,albedo;
            internal bool Mapped=>descriptor.Mapped;
            internal byte Sample(Vector2 uv)
            {
                if(!descriptor.valid)return 0;
                uv=Vector2.Scale(uv,descriptor.scale)+descriptor.offset;
                float smoothness=descriptor.smoothness;
                if(gloss!=null)
                {
                    Color c=gloss.Sample(uv);
                    if(descriptor.spec?!Dielectric(c):c.r>.05f)return 0;
                    if(albedo==null)smoothness*=c.a;
                }
                if(albedo!=null)smoothness*=albedo.Sample(uv).a;
                return Encode(1-smoothness);
            }
        }
        internal static Source Read(Material m,bool hasUV,GrassSurfaceSampler sampler)
        {
            var d=Describe(m,hasUV);
            try{return new Source{descriptor=d,gloss=d.gloss?sampler.Snapshot(d.gloss):null,albedo=d.albedoAlpha?sampler.Snapshot(d.albedoAlpha):null};}
            catch(UnityException){return default;}
        }
        internal static void WriteFingerprint(System.IO.BinaryWriter w,Material m,bool hasUV,System.Action<System.IO.BinaryWriter,Texture2D> writeTexture)
        {
            var d=Describe(m,hasUV);w.Write(d.valid);if(!d.valid)return;
            w.Write(d.spec);w.Write(d.smoothness);w.Write(d.scale.x);w.Write(d.scale.y);w.Write(d.offset.x);w.Write(d.offset.y);
            w.Write(d.gloss!=null);if(d.gloss)writeTexture(w,d.gloss);
            w.Write(d.albedoAlpha!=null);if(d.albedoAlpha)writeTexture(w,d.albedoAlpha);
        }
        internal static bool TerrainSupported(Material m)=>!m||(m.shader&&(m.shader.name=="Nature/Terrain/Standard"||m.shader.name=="Universal Render Pipeline/Terrain/Lit"));
        internal static bool LayerSupported(TerrainLayer l)=>l && !l.maskMapTexture && l.metallic<=.05f;
        internal static Texture2D Texture(int w,int h,byte[] values,string name)
        {
            // R8 is already used for optional species masks. Do not allocate a fallback
            // format on a platform without R8 support.
            if(!SystemInfo.SupportsTextureFormat(TextureFormat.R8))return null;
            var t=new Texture2D(w,h,TextureFormat.R8,false,true){name=name,filterMode=FilterMode.Point,wrapMode=TextureWrapMode.Clamp};
            t.SetPixelData(values,0);t.Apply(false,false);return t;
        }
        internal static void Bind(Material m,Texture2D t)
        {
            if(!t)return;
            m.EnableKeyword("WG_GROUND_REFLECTANCE");m.SetTexture("_GroundReflectance",t);m.SetFloat("_GroundReflectanceWidth",t.width);
        }
    }
}

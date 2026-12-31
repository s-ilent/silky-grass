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
        static bool Same(Color32 a,Color32 b)=>a.r==b.r && a.g==b.g && a.b==b.b && a.a==b.a;
        // Empty cells never reach shading. Compare the actual encoded values, not
        // source floats or an approximate flatness threshold.
        internal static (int first,bool planar,bool attributes,bool color) ConstantChannels(ushort[] geom,Color32[] attr,Color32[] color)
        {
            int first=-1;bool flat=true,sameAttr=true,sameColor=color!=null;
            for(int i=0;i<attr.Length;i++)
            {
                int j=i*4;if((geom[j+3]&255)==0)continue;
                if(first<0){first=i;continue;}
                int k=first*4;
                flat &= geom[j+1]==geom[k+1] && geom[j+2]==geom[k+2];
                if(sameAttr)sameAttr=Same(attr[i],attr[first]);
                if(sameColor)sameColor=Same(color[i],color[first]);
                if(!flat && !sameAttr && !sameColor)break;
            }
            return (first,first>=0&&flat,first>=0&&sameAttr,first>=0&&sameColor);
        }
        // Only occupied cells contribute AO. BC1 must never encode meaningful
        // alpha (including constant AO below one); BC7 retains the fourth channel.
        internal static bool OpaqueSurface(ushort[] geom,Color32[] color)
        {
            for(int i=0;i<color.Length;i++)if((geom[i*4+3]&255)!=0 && color[i].a!=255)return false;
            return true;
        }
        internal static int BlockExtent(int n)=>(n+3)&~3;
        internal static long SurfaceBlockBytes(int width,int height,TextureFormat format)=>
            (long)(BlockExtent(width)/4)*(BlockExtent(height)/4)*(format==TextureFormat.DXT1?8:16);
        internal static bool CanCompressSurface(TextureFormat format)=>
            SystemInfo.SupportsTextureFormat(format) && GrassTextureFormats.SupportsSampling(GraphicsFormatUtility.GetGraphicsFormat(format,false));
        // The shader uses integer Load at the original field cell coordinates.
        // Align only the colour image, never the placement grid. Empty cells and
        // padding cannot shade grass, but they influence BC endpoints: extend
        // the nearest occupied colour within each 4x4 block instead of black.
        internal static Color32[] SurfaceBlockPixels(int width,int height,ushort[] geom,Color32[] color,bool allowParallel=true)
        {
            int w=BlockExtent(width),h=BlockExtent(height);
            var pixels=new Color32[checked(w*h)];
            // One worker owns a whole set of BC block rows, including padding.
            // No block reads or writes another block's output.
            FieldRanges(h/4,Math.Max(1,32768/(w*4)),(first,end)=>
            {
                for(int z=first*4;z<end*4;z+=4)for(int x=0;x<w;x+=4)
                {
                    int mask=0;
                    for(int dz=0;dz<4 && z+dz<height;dz++)for(int dx=0;dx<4 && x+dx<width;dx++)
                    {
                        int i=(z+dz)*width+x+dx;
                        if((geom[i*4+3]&255)==0)continue;
                        mask|=1<<(dz*4+dx);pixels[(z+dz)*w+x+dx]=color[i];
                    }
                    if(mask==65535)continue;
                    for(int k=0;k<16;k++)
                    {
                        if((mask&(1<<k))!=0)continue;
                        int at=(z+k/4)*w+x+k%4;
                        if(mask==0){pixels[at]=new Color32(0,0,0,255);continue;}
                        int nearest=0,best=7;
                        for(int j=0;j<16;j++)if((mask&(1<<j))!=0)
                        {
                            int d=Math.Abs(k%4-j%4)+Math.Abs(k/4-j/4);
                            if(d<best){best=d;nearest=j;}
                        }
                        pixels[at]=pixels[(z+nearest/4)*w+x+nearest%4];
                    }
                }
            },allowParallel && (long)w*h>=65536);
            return pixels;
        }
        // Compress only the shading payload; integer placement/normal/paint and
        // lightmap-address data must retain their existing exact representation.
        internal static Texture2D CompressSurface(int width,int height,ushort[] geom,Color32[] color)
        {
            var format=OpaqueSurface(geom,color)?TextureFormat.DXT1:TextureFormat.BC7;
            if(format==TextureFormat.DXT1 && !CanCompressSurface(format))format=TextureFormat.BC7;
            return CompressBlocks(width,height,geom,color,format,4);
        }
        static Texture2D CompressBlocks(int width,int height,ushort[] geom,Color32[] color,TextureFormat format,int originalBytes,Func<Texture2D,bool> validate=null)
        {
            int w=BlockExtent(width),h=BlockExtent(height);
            long bytes=SurfaceBlockBytes(width,height,format);
            if(w>SystemInfo.maxTextureSize || h>SystemInfo.maxTextureSize || bytes>=(long)width*height*originalBytes || !CanCompressSurface(format))return null;
            Texture2D tex=null;
            bool accepted=false;
            var watch=System.Diagnostics.Stopwatch.StartNew();
            double encoderSeconds=0;
            try
            {
                tex=new Texture2D(w,h,TextureFormat.RGBA32,false,true);
                tex.SetPixels32(SurfaceBlockPixels(width,height,geom,color));tex.Apply(false,false);
                double beforeEncode=watch.Elapsed.TotalSeconds;
                EditorUtility.CompressTexture(tex,format,TextureCompressionQuality.Fast);
                encoderSeconds=watch.Elapsed.TotalSeconds-beforeEncode;
                // Do not accept an unsupported/no-op conversion, gamma change,
                // unexpected mip chain or any layout other than the requested BC.
                if(tex.format!=format || tex.graphicsFormat!=GraphicsFormatUtility.GetGraphicsFormat(format,false) ||
                   tex.width!=w || tex.height!=h || tex.mipmapCount!=1 || tex.GetRawTextureData<byte>().Length!=bytes)
                    throw new InvalidOperationException("The compressed surface field data is unreadable. Rebuild the grass.");
                if(validate!=null && !validate(tex))return null;
                tex.Apply(false,false);accepted=true;return tex;
            }
            catch(Exception ex)
            {
                Debug.LogWarning("Silky Grass: field block compression failed; keeping the original storage. "+ex.Message);
                return null;
            }
            finally
            {
                if(!accepted && tex)Object.DestroyImmediate(tex);
                Debug.Log($"Silky Grass BC {format} {w}x{h}: {(accepted?"accepted":"fallback")}; {watch.Elapsed.TotalSeconds:F2}s total, {encoderSeconds:F2}s encoder.");
            }
        }
        // BC5_UNORM stores two independent BC4 blocks. Read the actual editor
        // compressor output, not the 8-bit staging texture. Ideal interpolation
        // plus a conservative one UNorm8 code allowance for hardware rounding.
        internal const float GradientErrorLimit=.05f; // additional vertical error, metres
        internal const float NormalErrorLimit=15f; // additional angular error, degrees
        const float BCDecodeMargin=1f/255f;
        // Five centimetres on fine/normal fields; scale the allowance with coarse
        // fields rather than rejecting an entire landscape over one blade root.
        internal static float GradientBudget(float spacing)=>Mathf.Max(GradientErrorLimit,.2f*spacing);
        internal static float DecodeBC4(byte a,byte b,int code)
        {
            if(code==0)return a/255f;if(code==1)return b/255f;
            if(a>b)return ((8-code)*a+(code-1)*b)/(7f*255f);
            if(code>=6)return code==6?0:1;
            return ((6-code)*a+(code-1)*b)/(5f*255f);
        }
        static float DecodeBC4(Unity.Collections.NativeArray<byte> bytes,int block,int pixel)
        {
            int shift=3*pixel,at=block+2+shift/8;
            int bits=bytes[at];if(shift%8>5)bits|=bytes[at+1]<<8;
            return DecodeBC4(bytes[block],bytes[block+1],(bits>>(shift%8))&7);
        }
        static bool ValidateBC5(Texture2D tex,int w,int h,ushort[] geom,Func<int,float,float,bool> accept)
        {
            var bytes=tex.GetRawTextureData<byte>();int stride=tex.width/4;
            for(int z=0;z<h;z++)for(int x=0;x<w;x++)
            {
                int i=z*w+x;if((geom[i*4+3]&255)==0)continue;
                int block=((z/4)*stride+x/4)*16,pixel=(z%4)*4+x%4;
                if(!accept(i,DecodeBC4(bytes,block,pixel),DecodeBC4(bytes,block+8,pixel)))return false;
            }
            return true;
        }
        internal static float GradientError(float originalX,float originalZ,float x,float z,Vector2 range,float spacing)
            => .5f*spacing*(Mathf.Abs(originalX-x)+Mathf.Abs(originalZ-z)+BCDecodeMargin*(Mathf.Abs(range.x)+Mathf.Abs(range.y)));
        internal static Texture2D CompressGradients(int width,int height,ushort[] geom,float maxGradient,float spacing,out Vector4 mapping)
        {
            mapping=default;
            if(!CanCompressSurface(TextureFormat.BC5) || SurfaceBlockBytes(width,height,TextureFormat.BC5)>=(long)width*height*4)return null;
            int minX=65535,minZ=65535,maxX=0,maxZ=0;
            for(int i=0;i<geom.Length;i+=4)
            {
                if((geom[i+3]&255)==0)continue;
                minX=Math.Min(minX,geom[i+1]);maxX=Math.Max(maxX,geom[i+1]);
                minZ=Math.Min(minZ,geom[i+2]);maxZ=Math.Max(maxZ,geom[i+2]);
            }
            if(minX>maxX || minZ>maxZ)return null;
            float Slope(int value)=>(value/65535f*2-1)*maxGradient;
            var offset=new Vector2(Slope(minX),Slope(minZ));
            var range=new Vector2(Slope(maxX)-offset.x,Slope(maxZ)-offset.y);
            // If even the rounding allowance exceeds the budget, avoid compression work.
            if(GradientError(0,0,0,0,range,spacing)>GradientBudget(spacing))return null;
            var pixels=new Color32[checked(width*height)];
            FieldRanges(pixels.Length,32768,(first,end)=>
            {
                for(int i=first;i<end;i++)if((geom[i*4+3]&255)!=0)
                    pixels[i]=new Color32(maxX==minX?(byte)0:Q8((geom[i*4+1]-minX)/(float)(maxX-minX)),maxZ==minZ?(byte)0:Q8((geom[i*4+2]-minZ)/(float)(maxZ-minZ)),0,255);
            });
            var result=CompressBlocks(width,height,geom,pixels,TextureFormat.BC5,4,tex=>ValidateBC5(tex,width,height,geom,(i,x,z)=>
                GradientError(Slope(geom[i*4+1]),Slope(geom[i*4+2]),offset.x+x*range.x,offset.y+z*range.y,range,spacing)<=GradientBudget(spacing)));
            if(result)mapping=new Vector4(offset.x,offset.y,range.x,range.y);
            return result;
        }
        internal static (bool normal,bool shape) ConstantAttributePairs(ushort[] geom,Color32[] attr,int first)
        {
            if(first<0)return (false,false);
            var a=attr[first];bool normal=true,shape=true;
            for(int i=0;i<attr.Length;i++)
            {
                if((geom[i*4+3]&255)==0)continue;
                normal &= attr[i].r==a.r && attr[i].g==a.g;
                shape &= attr[i].b==a.b && attr[i].a==a.a;
                if(!normal && !shape)break;
            }
            return (normal,shape);
        }
        static Vector3 DecodeNormalRaw(float x,float z)
        {
            x=x*2-1;z=z*2-1;float y=1-Mathf.Abs(x)-Mathf.Abs(z),k=Mathf.Clamp01(-y);
            return new Vector3(x+(x>=0?-k:k),y,z+(z>=0?-k:k));
        }
        internal static bool NormalWithinLimit(Color32 original,float x,float z)
        {
            var source=DecodeNormalRaw(original.r/255f,original.g/255f);
            var decoded=DecodeNormalRaw(x,z);
            // The unnormalised octahedral map is continuous and piecewise
            // affine. Each encoded-axis derivative has length 2*sqrt(2).
            // Bound every possible rounding perturbation, including fold lines,
            // not just a finite set of sampled offsets. A ball of radius d
            // around decoded subtends at most asin(d/length) radians.
            float radius=4*Mathf.Sqrt(2)*BCDecodeMargin;
            float margin=Mathf.Asin(Mathf.Min(1,radius/decoded.magnitude))*Mathf.Rad2Deg;
            float remaining=NormalErrorLimit-margin;
            return remaining>0 && Vector3.Dot(source.normalized,decoded.normalized)>=Mathf.Cos(remaining*Mathf.Deg2Rad);
        }
        internal static Texture2D CompressNormals(int width,int height,ushort[] geom,Color32[] attr)
            =>CompressBlocks(width,height,geom,attr,TextureFormat.BC5,4,tex=>ValidateBC5(tex,width,height,geom,(i,x,z)=>NormalWithinLimit(attr[i],x,z)));
        // Each material class has a normalised species distribution. A shared field
        // stores only the class index, never one full surface texture per species.
        int Mixture(Material mat)
        {
            string name=mat?mat.name:"";
            if(mixtureByMaterial.TryGetValue(name,out int id))return id;
            double total=0;var weights=new float[profiles.Length];
            for(int i=0;i<profiles.Length;i++)if(SilkyGrassBaker.Matches(profiles[i].materialFilter,name)){weights[i]=profiles[i].weight;total+=weights[i];}
            if(total<=0){mixtureByMaterial.Add(name,-1);return -1;}
            for(int i=0;i<weights.Length;i++)weights[i]=(float)(weights[i]/(settings.independentSpeciesDensities?settings.TotalWeight:total));
            id=mixtures.FindIndex(row=>row.SequenceEqual(weights));
            if(id<0)
            {
                if(mixtures.Count>=Math.Min(65536,SystemInfo.maxTextureSize))throw new InvalidOperationException("Too many species mixtures were found on the planting materials. Group similar materials or split the Grass System.");
                id=mixtures.Count;mixtures.Add(weights);
            }
            mixtureByMaterial.Add(name,id);return id;
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using Object=UnityEngine.Object;

namespace SilkyGrass.Editor
{
    // Fixed, disjoint 4-aligned lattice blocks preserve the physical XOR
    // permutation, root IDs and nested LOD ranks. No runtime CPU dispatch.
    // A bounded per-camera-bin list can omit blocks outside the visible ring.
    internal static class GrassSparseDispatch
    {
        internal const int MaxBytes=512*1024, MaxFieldBytes=2*1024*1024;
        const int MaxVisits=1000000, MaxBlocks=32767;
        internal const int HeaderShift=17; // 17-bit record offset, 15-bit block count
        internal static uint BlockWord(Vector2Int p)=>(uint)p.x|((uint)p.y<<16);
        internal static uint HeaderWord(int offset,int count)=>(uint)offset|((uint)count<<HeaderShift);
        internal sealed class Work
        {
            internal int slots,shift,binX,binZ,width,height,binSize;
            internal uint[] data;
            internal int atlasShift,atlasWidth,atlasHeight;
            internal long Bytes=>(long)atlasWidth*atlasHeight*4;
            internal Texture2D texture;
            internal void Save(List<Object> pending)
            {
                texture=new Texture2D(atlasWidth,atlasHeight,GraphicsFormat.R32_UInt,TextureCreationFlags.None);
                pending.Add(texture);texture.name="fieldSparseWork";texture.filterMode=FilterMode.Point;texture.wrapMode=TextureWrapMode.Clamp;
                var pixels=new uint[atlasWidth*atlasHeight];Array.Copy(data,pixels,data.Length);
                texture.SetPixelData(pixels,0);texture.Apply(false,false);
            }
            internal void Bind(Material mat)
            {
                mat.EnableKeyword("WG_FIELD_WORK");mat.SetTexture("_FieldWork",texture);
                mat.SetVector("_FieldWorkGrid",new Vector4(binX,binZ,binSize==0?0:1f/binSize,0));
                mat.SetVector("_FieldWorkInfo",new Vector4(width,height,atlasShift,shift));
            }
        }
        static Work Pack(List<uint> data,int slots,int shift,int bx,int bz,int w,int h,int bin,int limit,long budget)
        {
            int width=1,log=0;
            while(width<Math.Min(data.Count,Math.Min(limit,256)) && width*2<=limit){width*=2;log++;}
            int height=(data.Count+width-1)/width;
            if(height>limit || (long)width*height*4>budget)return null;
            return new Work{slots=slots,shift=shift,binX=bx,binZ=bz,width=w,height=h,binSize=bin,
                data=data.ToArray(),atlasWidth=width,atlasHeight=height,atlasShift=log};
        }
        static double Gap(double a,double b,double c,double d)=>Math.Max(0,Math.Max(a-d,c-b));
        static double Far(double a,double b,double c,double d)=>Math.Max(Math.Abs(a-d),Math.Abs(b-c));
        internal static Work Choose(GrassSurfaceField.SparseLayout layout,int fieldWidth,int fieldHeight,float resolution,float spacing,
            int lod,float inner,float outer,int baseline,int textureLimit,long budget)
        {
            if(layout==null || budget<4 || baseline<1 || !(spacing>0) || !(outer>0))return null;
            budget=Math.Min(budget,MaxBytes);
            // Require >=25% fewer candidates, before accepting any new lookup.
            int target=baseline*3/4;
            double extentX=fieldWidth*(double)resolution,extentZ=fieldHeight*(double)resolution;
            double margin=.001+Math.Max(Math.Max(extentX,extentZ),outer)*.000002;
            int fineShift=Math.Max(2,Math.Min(12,(int)Math.Floor(Math.Log(4.0/spacing,2))));
            Work best=null;
            // Two block scales. Small blocks reduce overdraw, large blocks reduce metadata.
            for(int fs=fineShift;fs<=Math.Min(12,fineShift+1);fs++)
            {
                int shift=fs-lod,blockSlots=1<<(2*shift),maxCount=target/blockSlots;
                if(maxCount<1)continue;
                double world=(1<<fs)*(double)spacing,tile=GrassSurfaceField.SparseTile*(double)resolution;
                var set=new HashSet<Vector2Int>();bool overflow=false;int visits=0;
                for(int i=0;i<layout.map.Length && !overflow;i++)
                {
                    if(layout.map[i]==0)continue;
                    int x=i%layout.mapWidth,z=i/layout.mapWidth;
                    int x0=Math.Max(0,(int)Math.Floor((x*tile-margin)/world)),z0=Math.Max(0,(int)Math.Floor((z*tile-margin)/world));
                    int x1=(int)Math.Floor((Math.Min((x+1)*tile,extentX)+margin)/world),z1=(int)Math.Floor((Math.Min((z+1)*tile,extentZ)+margin)/world);
                    if(x1>65535 || z1>65535){overflow=true;break;}
                    for(int j=z0;j<=z1 && !overflow;j++)for(int k=x0;k<=x1;k++)
                    {
                        set.Add(new Vector2Int(k,j));
                        if(++visits>MaxVisits || set.Count>MaxBlocks){overflow=true;break;}
                    }
                }
                if(overflow || set.Count==0)continue;
                var blocks=set.OrderBy(p=>p.y).ThenBy(p=>p.x).ToArray();
                void Accept(Work candidate)
                {
                    if(candidate!=null && (best==null || candidate.slots<best.slots || candidate.slots==best.slots && candidate.Bytes<best.Bytes))best=candidate;
                }
                if(blocks.Length<=maxCount)
                    Accept(Pack(blocks.Select(BlockWord).ToList(),blocks.Length*blockSlots,shift,0,0,0,0,0,textureLimit,budget));
                // Camera bins are power-of-two metres: exact inverse, no floating
                // division, and conservative ring overlap for every camera in a bin.
                foreach(int bin in new[]{4,8})
                {
                    int bx=(int)Math.Floor((-outer-margin)/bin),bz=bx;
                    int w=(int)Math.Floor((extentX+outer+margin)/bin)-bx+1,h=(int)Math.Floor((extentZ+outer+margin)/bin)-bz+1;
                    long headers=(long)w*h;if(headers>budget/4 || headers>int.MaxValue)continue;
                    var lists=new List<int>[(int)headers];int peak=0;visits=0;overflow=false;
                    double r=outer+margin,rin=Math.Max(0,inner-margin),r2=r*r,inner2=rin*rin;
                    for(int bi=0;bi<blocks.Length && !overflow;bi++)
                    {
                        var p=blocks[bi];double x0=p.x*world-margin,x1=(p.x+1)*world+margin,z0=p.y*world-margin,z1=(p.y+1)*world+margin;
                        int ax=Math.Max(0,(int)Math.Floor((x0-r)/bin)-bx),ex=Math.Min(w-1,(int)Math.Floor((x1+r)/bin)-bx);
                        int az=Math.Max(0,(int)Math.Floor((z0-r)/bin)-bz),ez=Math.Min(h-1,(int)Math.Floor((z1+r)/bin)-bz);
                        for(int j=az;j<=ez && !overflow;j++)for(int k=ax;k<=ex;k++)
                        {
                            if(++visits>MaxVisits){overflow=true;break;}
                            double cx=(k+bx)*bin,cz=(j+bz)*bin;
                            double dx=Gap(cx,cx+bin,x0,x1),dz=Gap(cz,cz+bin,z0,z1);
                            if(dx*dx+dz*dz>r2)continue;
                            dx=Far(cx,cx+bin,x0,x1);dz=Far(cz,cz+bin,z0,z1);
                            if(dx*dx+dz*dz<inner2)continue;
                            int ix=j*w+k;var list=lists[ix]??(lists[ix]=new List<int>());list.Add(bi);
                            peak=Math.Max(peak,list.Count);
                            if(peak>maxCount){overflow=true;break;}
                        }
                    }
                    if(overflow || peak==0 || best!=null && peak*blockSlots>=best.slots)continue;
                    var data=new List<uint>(new uint[(int)headers]);
                    // Deduplicate identical neighborhoods. Lists are ordered by
                    // block index and string equality is exact, not a hash assumption.
                    var unique=new Dictionary<string,int>();
                    for(int i=0;i<lists.Length;i++)
                    {
                        var list=lists[i];if(list==null)continue;
                        string key=string.Join(",",list);
                        if(!unique.TryGetValue(key,out int offset))
                        {
                            offset=data.Count;unique.Add(key,offset);
                            foreach(int bi in list)data.Add(BlockWord(blocks[bi]));
                            if(data.Count>budget/4){overflow=true;break;}
                        }
                        data[i]=HeaderWord(offset,list.Count);
                    }
                    if(!overflow)Accept(Pack(data,peak*blockSlots,shift,bx,bz,w,h,bin,textureLimit,budget));
                }
            }
            return best;
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;

namespace SilkyGrass.Editor
{
    // Pair independent ribbon lattices, not their distributions. Only a draw
    // crossing a species boundary needs the paired shader variant.
    internal static class GrassFieldDispatch
    {
        internal struct Range
        {
            public int profile,slots;
            public bool pairable;
        }
        internal struct Draw
        {
            public int profile,start,slots,secondProfile,split;
            public bool Paired=>secondProfile>=0;
        }
        internal static long MeshBytes(int slots,int lod,int positionStride)
        {
            long vertices=(long)slots*(7-2*lod);
            return vertices*positionStride+(long)slots*(5-2*lod)*3*(vertices>65535?4:2);
        }
        // Per LOD, choose pairs that remove a draw. Track unique carrier sizes
        // rather than counting repeated mesh references as separate payloads.
        internal static List<Draw> Plan(Range[] ranges,int lod,int vertexLimit,int positionStride)
        {
            int v=7-2*lod;
            int Size(int n)=>GrassSurfaceField.CarrierSlots(n,v,vertexLimit);
            int Count(int n)=>GrassSurfaceField.CarrierDraws(n,v,vertexLimit);
            var bySize=new Dictionary<int,int>();
            int Refs(int n)=>bySize.TryGetValue(n,out int count)?count:0;
            void Add(int n,int d){int count=Refs(n)+d;if(count==0)bySize.Remove(n);else bySize[n]=count;}
            foreach(var r in ranges)Add(Size(r.slots),1);
            long original=bySize.Keys.Sum(n=>MeshBytes(n,lod,positionStride)),current=original;
            // Small fields can trade a small absolute payload for fewer draws;
            // large fields cannot grow unboundedly merely to save submissions.
            long budget=original+Math.Max(1048576L,original/4);
            var available=ranges.Where(r=>r.pairable).OrderBy(r=>r.profile).ToList();
            var result=new List<Draw>();var paired=new HashSet<int>();
            void Single(Range a)
            {
                int q=Size(a.slots);
                for(int start=0;start<a.slots;start+=q)result.Add(new Draw{profile=a.profile,start=start,slots=q,secondProfile=-1});
            }
            void Pair(Range a,Range b)
            {
                int total=checked(a.slots+b.slots),q=Size(total);
                for(int start=0;start<total;start+=q)
                {
                    if(start>=a.slots)result.Add(new Draw{profile=b.profile,start=start-a.slots,slots=q,secondProfile=-1});
                    else if(start+q<=a.slots)result.Add(new Draw{profile=a.profile,start=start,slots=q,secondProfile=-1});
                    else result.Add(new Draw{profile=a.profile,start=start,slots=q,secondProfile=b.profile,split=a.slots-start});
                }
            }
            while(available.Count>1)
            {
                int ai=-1,bi=-1;long best=long.MaxValue;
                for(int i=0;i<available.Count;i++)for(int j=i+1;j<available.Count;j++)
                {
                    var a=available[i];var b=available[j];int total=checked(a.slots+b.slots);
                    if(Count(total)>=Count(a.slots)+Count(b.slots))continue;
                    int x=Size(a.slots),y=Size(b.slots),z=Size(total);
                    Add(x,-1);Add(y,-1);
                    long delta=(Refs(z)==0?MeshBytes(z,lod,positionStride):0)
                        -(Refs(x)==0?MeshBytes(x,lod,positionStride):0)
                        -(x!=y && Refs(y)==0?MeshBytes(y,lod,positionStride):0);
                    Add(x,1);Add(y,1);
                    if(current+delta>budget || delta>=best)continue;
                    ai=i;bi=j;best=delta;
                }
                if(ai<0)break;
                var first=available[ai];var second=available[bi];
                Add(Size(first.slots),-1);Add(Size(second.slots),-1);Add(Size(first.slots+second.slots),1);current+=best;
                Pair(first,second);paired.Add(first.profile);paired.Add(second.profile);
                available.RemoveAt(bi);available.RemoveAt(ai);
            }
            foreach(var r in ranges)if(!paired.Contains(r.profile))Single(r);
            return result;
        }
    }
}

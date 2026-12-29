using System;
using System.Collections.Generic;

namespace SilkyGrass.Editor
{
    // Offline only. Capacities are expressed in candidate blade slots at this LOD,
    // not full-resolution roots. Each class owns a disjoint interval of slot counts.
    internal static class GrassCapacityPlanner
    {
        internal struct Bucket
        {
            public int min, max, peak;
            public Bucket(int min,int max,int peak){this.min=min;this.max=max;this.peak=peak;}
            public bool Contains(int slots)=>slots>=min && slots<=max;
        }
        internal static int Required(int roots,int stride)=>(roots+stride-1)/stride;
        internal static long Slots(List<Bucket> plan)
        {long n=0;foreach(var b in plan)n+=(long)b.max*b.peak;return n;}
        internal static int Draws(List<Bucket> plan,int vertexLimit,int vpb)
        {int n=0;foreach(var b in plan){int per=vertexLimit/(vpb*b.max);n+=(b.peak+per-1)/per;}return n;}

        internal static List<Bucket> Choose(List<int>[] lists,int[] rootCounts,int capacity,int lod,bool split,bool adaptive,int vertexLimit,int verticesPerRoot=0)
        {
            int stride=1<<(2*lod), cap=capacity/stride, vpb=verticesPerRoot>0?verticesPerRoot:7-2*lod;
            int peak=0,smallPeak=0,largePeak=0,largest=0;
            int small=capacity/4/stride;
            // The legacy split used a minimum of 16 full-resolution roots.
            bool legacySplit=split && capacity/4>=16;
            foreach(var list in lists)if(list!=null)
            {
                peak=Math.Max(peak,list.Count);int n=0;
                foreach(int id in list){int slots=Required(rootCounts[id],stride);largest=Math.Max(largest,slots);if(slots<=small)n++;}
                smallPeak=Math.Max(smallPeak,n);largePeak=Math.Max(largePeak,list.Count-n);
            }
            var legacy=new List<Bucket>();
            if(peak==0)return legacy;
            if(legacySplit && smallPeak>0 && 100L*((long)smallPeak*small+(long)largePeak*cap)<=85L*peak*cap)
            {
                legacy.Add(new Bucket(1,small,smallPeak));if(largePeak>0)legacy.Add(new Bucket(small+1,cap,largePeak));
            }
            else legacy.Add(new Bucket(1,cap,peak));
            if(!adaptive)return legacy;
            // Even one class can be tighter than the nominal full block capacity.
            var best=new List<Bucket>{new Bucket(1,largest,peak)};
            long baseline=Slots(legacy);int baseDraws=Draws(legacy,vertexLimit,vpb);
            if(Slots(best)>baseline || Draws(best,vertexLimit,vpb)>baseDraws)best=legacy;
            if(!split)return best;
            // Power-of-two bin boundaries, with actual maximum occupancy per bin.
            // At most 11 bins at the supported maximum capacity. Empty bins are harmless.
            var upper=new List<int>();for(int n=1;n<largest;n*=2)upper.Add(n);upper.Add(largest);
            int bins=upper.Count;var binOf=new int[largest+1];int bi=0;
            for(int n=1;n<=largest;n++){while(n>upper[bi])bi++;binOf[n]=bi;}
            var required=new int[rootCounts.Length];foreach(var list in lists)if(list!=null)foreach(int id in list)required[id]=Required(rootCounts[id],stride);
            var observed=new int[bins];var maxima=new int[bins,bins];var histogram=new int[bins];
            foreach(var list in lists)if(list!=null && list.Count>0)
            {
                Array.Clear(histogram,0,bins);
                foreach(int id in list){int n=required[id];int i=binOf[n];histogram[i]++;observed[i]=Math.Max(observed[i],n);}
                for(int i=0;i<bins;i++){int sum=0;for(int j=i;j<bins;j++){sum+=histogram[j];maxima[i,j]=Math.Max(maxima[i,j],sum);}}
            }
            // Compare all partitions with up to three nonempty classes. Never increase
            // submitted slots over the legacy plan; new splits must save >=15% versus
            // the best single class or legacy, and add at most two carrier draws.
            var reference=best;long threshold=Slots(reference);int referenceDraws=Draws(reference,vertexLimit,vpb);
            var candidate=new List<Bucket>();
            void Search(int start)
            {
                if(start==bins)
                {
                    if(candidate.Count==0)return;
                    long cost=Slots(candidate);int draws=Draws(candidate,vertexLimit,vpb);
                    if(draws>baseDraws+2 || draws>referenceDraws+2)return;
                    if(draws>referenceDraws && 100L*cost>85L*threshold)return;
                    if(cost<Slots(best) || (cost==Slots(best) && draws<Draws(best,vertexLimit,vpb)))best=new List<Bucket>(candidate);
                    return;
                }
                if(candidate.Count>=3)return;
                int actualMax=0;
                for(int end=start;end<bins;end++)
                {
                    actualMax=Math.Max(actualMax,observed[end]);int count=maxima[start,end];
                    if(count==0){Search(end+1);continue;}
                    int min=start==0?1:upper[start-1]+1;
                    candidate.Add(new Bucket(min,actualMax,count));Search(end+1);candidate.RemoveAt(candidate.Count-1);
                }
            }
            Search(0);return best;
        }
    }
}

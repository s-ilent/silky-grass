using System;
using System.Collections.Generic;
using UnityEngine;

namespace SilkyGrass.Editor
{
    // Preserve ordering and use exact equality, not merely a hash match.
    internal static class GrassCameraLookup
    {
        sealed class SequenceComparer : IEqualityComparer<int[]>
        {
            public bool Equals(int[] a,int[] b)
            {
                if(ReferenceEquals(a,b))return true;
                if(a==null || b==null || a.Length!=b.Length)return false;
                for(int i=0;i<a.Length;i++)if(a[i]!=b[i])return false;
                return true;
            }
            public int GetHashCode(int[] a)
            {
                unchecked {int h=17;foreach(int id in a)h=h*31+id;return h;}
            }
        }
        internal static HashSet<int>[] DrawMembership(List<int>[] lists,Func<int,bool> include,int peak,int blocksPerDraw)
        {
            var result=new HashSet<int>[(peak+blocksPerDraw-1)/blocksPerDraw];
            for(int i=0;i<result.Length;i++)result[i]=new HashSet<int>();
            foreach(var list in lists)if(list!=null)
            {
                int slot=0;
                foreach(int id in list)if(include(id))
                {
                    if(slot>=peak)throw new InvalidOperationException("Carrier plan underestimates list capacity.");
                    result[slot/blocksPerDraw].Add(id);slot++;
                }
            }
            return result;
        }
        // Header Z is a one-based inline ID; zero retains the legacy stream path.
        public static Color[] Encode(List<int>[] lists,Func<int,bool> include,bool compact,out int stored,out long logical)
        {
            var headers=new Color[lists.Length];var stream=new List<int>();
            var offsets=compact?new Dictionary<int[],int>(new SequenceComparer()):null;
            logical=0;
            for(int i=0;i<lists.Length;i++)
            {
                var list=lists[i];if(list==null)continue;
                var ids=list.FindAll(id=>include(id)).ToArray();logical+=ids.Length;
                if(ids.Length==0)continue;
                if(compact && ids.Length==1){headers[i]=new Color(0,1,ids[0]+1,0);continue;}
                int start;
                if(offsets==null || !offsets.TryGetValue(ids,out start))
                {
                    start=stream.Count;stream.AddRange(ids);if(offsets!=null)offsets.Add(ids,start);
                }
                headers[i]=new Color(start,ids.Length,0,0);
            }
            stored=stream.Count;
            var data=new Color[checked(headers.Length+(stored+3)/4)];Array.Copy(headers,data,headers.Length);
            for(int i=0;i<stored;i++){int address=headers.Length+i/4;Color c=data[address];c[i%4]=stream[i];data[address]=c;}
            return data;
        }
    }
}

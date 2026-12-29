using System;
using System.Collections.Generic;
using UnityEngine;

namespace SilkyGrass.Editor
{
    // Editor-only visibility estimate. Runtime uses the actual Unity renderer bounds,
    // never this assumed FOV or a camera-yaw-dependent lookup.
    internal static class GrassViewPartition
    {
        internal struct Carrier
        {
            public Bounds bounds;
            public long slots;
            public Carrier(Bounds bounds,long slots){this.bounds=bounds;this.slots=slots;}
        }

        static bool Outside(Vector2 normal,Vector2 eye,Bounds bounds)
        {
            var c=new Vector2(bounds.center.x,bounds.center.z)-eye;
            var e=new Vector2(bounds.extents.x,bounds.extents.z);
            return Vector2.Dot(normal,c)+Mathf.Abs(normal.x)*e.x+Mathf.Abs(normal.y)*e.y<0;
        }

        internal static bool InWedge(Vector2 eye,Vector2 forward,Bounds bounds)
        {
            // 120-degree horizontal perspective proxy; conservative in XZ for this wedge.
            // No far-plane or vertical test. Used exclusively for scoring a bake choice.
            var right=new Vector2(-forward.y,forward.x);
            var n=forward*.8660254f;
            return !Outside(n+right*.5f,eye,bounds) && !Outside(n-right*.5f,eye,bounds);
        }

        internal static List<Vector2> SampleCells(List<int>[] lists,int width,int minX,int minZ,float cellSize)
        {
            var occupied=new List<int>();
            for(int i=0;i<lists.Length;i++)if(lists[i]!=null&&lists[i].Count>0)occupied.Add(i);
            var samples=new List<Vector2>();int count=Math.Min(128,occupied.Count);
            for(int j=0;j<count;j++)
            {
                int i=occupied[(int)((2L*j+1)*occupied.Count/(2L*count))];
                samples.Add(new Vector2((minX+i%width+.5f)*cellSize,(minZ+i/width+.5f)*cellSize));
            }
            return samples;
        }

        internal static double Score(List<Vector2> eyes,params Carrier[] carriers)
        {
            double work=0;
            foreach(var eye in eyes)for(int k=0;k<8;k++)
            {
                float angle=k*(Mathf.PI*.25f);var forward=new Vector2(Mathf.Cos(angle),Mathf.Sin(angle));
                foreach(var carrier in carriers)if(InWedge(eye,forward,carrier.bounds))work+=carrier.slots;
            }
            return work/Math.Max(1,eyes.Count*8);
        }
    }
}

using System;
using System.Collections.Generic;
using UnityEngine;

namespace SilkyGrass.Editor
{
    // Ordered, world-space density stamps. No source assets or runtime textures are changed.
    internal sealed class GrassPaintMask
    {
        internal const int MaxStamps=4096;
        internal const float MinRadius=.1f, MaxRadius=20f;
        readonly GrassPaintStamp[] stamps;
        readonly float initial;
        sealed class Level
        {
            internal float size;
            internal readonly Dictionary<Vector3Int,List<int>> cells=new Dictionary<Vector3Int,List<int>>();
        }
        readonly List<Level> levels=new List<Level>();
        readonly List<int> scratch=new List<int>();
        internal static bool Active(GrassSettings s)=>s.paintFromEmpty || (s.paintStamps?.Length??0)>0;
        internal static void Validate(GrassSettings s)
        {
            ValidateStamps(s.paintStamps);
            ValidateStamps(s.defaultSpeciesPaintStamps);
            foreach(var p in s.species??Array.Empty<GrassSpecies>())if(p!=null)ValidateStamps(p.paintStamps);
        }
        internal static void ValidateStamps(GrassPaintStamp[] input)
        {
            var stamps=input??Array.Empty<GrassPaintStamp>();
            if(stamps.Length>MaxStamps)throw new InvalidOperationException("Too many brush stamps. Fill or clear the painted mask to start again.");
            foreach(var stamp in stamps)
                if(!(stamp.radius>=MinRadius && stamp.radius<=MaxRadius && stamp.strength>=0 && stamp.strength<=1) ||
                    !Finite(stamp.center.x)||!Finite(stamp.center.y)||!Finite(stamp.center.z))
                    throw new InvalidOperationException("The brush stroke is invalid. Start the stroke again.");
        }
        static bool Finite(float f)=>!float.IsNaN(f)&&!float.IsInfinity(f)&&Mathf.Abs(f)<1e7f;
        static Vector3Int Cell(Vector3 p,float size)=>new Vector3Int(Mathf.FloorToInt(p.x/size),Mathf.FloorToInt(p.y/size),Mathf.FloorToInt(p.z/size));
        internal GrassPaintMask(GrassSettings s):this(s.paintFromEmpty,s.paintStamps){}
        internal GrassPaintMask(bool fromEmpty,GrassPaintStamp[] input)
        {
            ValidateStamps(input);stamps=input??Array.Empty<GrassPaintStamp>();initial=fromEmpty?0:1;
            var bySize=new Dictionary<int,Level>();
            for(int i=0;i<stamps.Length;i++)
            {
                var stamp=stamps[i];int power=Mathf.CeilToInt(Mathf.Log(stamp.radius,2));
                if(!bySize.TryGetValue(power,out var level))
                {
                    level=new Level{size=Mathf.Pow(2,power)};bySize.Add(power,level);levels.Add(level);
                }
                // Cell width >= radius: at most 27 cells per stamp in the usual case.
                var extent=Vector3.one*stamp.radius;
                var lo=Cell(stamp.center-extent,level.size);var hi=Cell(stamp.center+extent,level.size);
                for(int x=lo.x;x<=hi.x;x++)for(int y=lo.y;y<=hi.y;y++)for(int z=lo.z;z<=hi.z;z++)
                {
                    var key=new Vector3Int(x,y,z);
                    if(!level.cells.TryGetValue(key,out var list))level.cells.Add(key,list=new List<int>());
                    list.Add(i);
                }
            }
        }
        internal static float Apply(float value,GrassPaintStamp stamp,Vector3 point)
        {
            float d=(point-stamp.center).sqrMagnitude/(stamp.radius*stamp.radius);
            if(d>=1)return value;
            float t=Mathf.Clamp01((1-Mathf.Sqrt(d))/.4f);
            float blend=t*t*(3-2*t)*stamp.strength;
            return Mathf.Lerp(value,stamp.erase?0:1,blend);
        }
        // Conservative region query using the same radius-binned spatial index as painting.
        // Only cells touched by a stroke can require triangle refinement.
        internal float RefineDetail(Vector3 lo,Vector3 hi,float detail)
        {
            foreach(var level in levels)
            {
                float target=Mathf.Max(MinRadius,level.size*.25f);
                if(target>=detail)continue;
                var a=Cell(lo,level.size);var b=Cell(hi,level.size);
                double cells=((double)b.x-a.x+1)*((double)b.y-a.y+1)*((double)b.z-a.z+1);
                bool hit=false;
                if(cells>level.cells.Count)
                {
                    foreach(var k in level.cells.Keys)if(k.x>=a.x&&k.x<=b.x&&k.y>=a.y&&k.y<=b.y&&k.z>=a.z&&k.z<=b.z){hit=true;break;}
                }
                else
                {
                    for(int x=a.x;x<=b.x&&!hit;x++)for(int y=a.y;y<=b.y&&!hit;y++)for(int z=a.z;z<=b.z;z++)
                        if(level.cells.ContainsKey(new Vector3Int(x,y,z))){hit=true;break;}
                }
                if(hit)detail=target;
            }
            return detail;
        }
        internal float Density(Vector3 point)
        {
            if(levels.Count==0)return initial;
            if(levels.Count==1)
            {
                var level=levels[0];float value=initial;
                if(level.cells.TryGetValue(Cell(point,level.size),out var list))foreach(int i in list)value=Apply(value,stamps[i],point);
                return value;
            }
            scratch.Clear();
            foreach(var level in levels)if(level.cells.TryGetValue(Cell(point,level.size),out var list))scratch.AddRange(list);
            scratch.Sort(); // Preserve authoring order even when radii use different grid levels.
            float result=initial;foreach(int i in scratch)result=Apply(result,stamps[i],point);return result;
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace SilkyGrass.Editor
{
    // Pick only eligible planting triangles, without colliders or Physics state.
    // Build once per brush session/source invalidation, then query a bounded BVH.
    internal sealed class GrassBrushPicker
    {
        struct Triangle { internal Vector3 a,e,f,normal; internal Bounds bounds; }
        struct Node { internal Bounds bounds; internal int left,right,start,count; }
        readonly Triangle[] triangles;
        readonly GrassTerrainSource[] terrains;
        readonly float terrainSlope;
        readonly List<Node> nodes=new List<Node>();
        internal GrassBrushPicker(IEnumerable<MeshFilter> filters,GrassSettings s,IEnumerable<Terrain> terrainSources=null)
        {
            terrainSlope=Mathf.Cos(s.maxSlope*Mathf.Deg2Rad);
            terrains=SilkyGrassBaker.OrderedTerrains(terrainSources).Select(t=>new GrassTerrainSource(t,s,null,false)).Where(t=>t.Eligible(s)).ToArray();
            var list=new List<Triangle>();var tokens=SilkyGrassBaker.MaterialTokens(s.materialFilter);
            float slope=Mathf.Cos(s.maxSlope*Mathf.Deg2Rad);
            foreach(var filter in filters)
            {
                var mesh=filter.sharedMesh;if(!mesh.isReadable)throw new InvalidOperationException("Mesh "+mesh.name+" is not readable. Enable Read/Write in its model import settings.");
                var vertices=mesh.vertices;var matrix=filter.transform.localToWorldMatrix;
                for(int i=0;i<vertices.Length;i++)vertices[i]=matrix.MultiplyPoint3x4(vertices[i]);
                bool flipped=matrix.determinant<0;var materials=filter.GetComponent<MeshRenderer>().sharedMaterials;
                for(int sm=0;sm<mesh.subMeshCount;sm++)
                {
                    if(mesh.GetTopology(sm)!=MeshTopology.Triangles)continue;
                    var material=sm<materials.Length?materials[sm]:null;
                    if(!SilkyGrassBaker.MaterialAllowed(tokens,material))continue;
                    if(!(s.defaultSpeciesWeight>0) && !(s.species??Array.Empty<GrassSpecies>()).Any(p=>p!=null && p.weight>0 && SilkyGrassBaker.Matches(p.materialFilter,material?material.name:"")))continue;
                    var ix=mesh.GetTriangles(sm);
                    for(int i=0;i<ix.Length;i+=3)
                    {
                        var a=vertices[ix[i]];var b=vertices[ix[i+1]];var c=vertices[ix[i+2]];
                        var e=b-a;var f=c-a;var cross=Vector3.Cross(e,f);float mag=cross.magnitude;
                        if(!SilkyGrassBaker.AcceptTriangle(cross,mag,flipped,slope))continue;
                        var bounds=new Bounds(a,Vector3.zero);bounds.Encapsulate(b);bounds.Encapsulate(c);bounds.Expand(.0002f);
                        list.Add(new Triangle{a=a,e=e,f=f,normal=(flipped?-cross:cross)/mag,bounds=bounds});
                    }
                }
            }
            triangles=list.ToArray();if(triangles.Length>0)Build(0,triangles.Length);
        }
        int Build(int start,int count)
        {
            var bounds=triangles[start].bounds;
            for(int i=start+1;i<start+count;i++)bounds.Encapsulate(triangles[i].bounds);
            int id=nodes.Count;nodes.Add(default);
            if(count<=8){nodes[id]=new Node{bounds=bounds,start=start,count=count};return id;}
            var size=bounds.size;int axis=size.x>=size.y&&size.x>=size.z?0:size.y>=size.z?1:2;
            Array.Sort(triangles,start,count,Comparer<Triangle>.Create((a,b)=>a.bounds.center[axis].CompareTo(b.bounds.center[axis])));
            int half=count/2;int left=Build(start,half),right=Build(start+half,count-half);
            nodes[id]=new Node{bounds=bounds,left=left,right=right};return id;
        }
        internal bool Hit(Ray ray,out Vector3 point,out Vector3 normal)
        {
            float distance=float.PositiveInfinity;normal=Vector3.up;
            if(nodes.Count>0)Trace(0,ray,ref distance,ref normal);
            foreach(var terrain in terrains)terrain.Hit(ray,terrainSlope,ref distance,ref normal);
            point=float.IsInfinity(distance)?Vector3.zero:ray.GetPoint(distance);
            return !float.IsInfinity(distance);
        }
        void Trace(int id,Ray ray,ref float limit,ref Vector3 normal)
        {
            var node=nodes[id];if(!node.bounds.IntersectRay(ray,out float enter)||enter>limit)return;
            if(node.count==0){Trace(node.left,ray,ref limit,ref normal);Trace(node.right,ray,ref limit,ref normal);return;}
            for(int i=node.start;i<node.start+node.count;i++)
            {
                var t=triangles[i];var p=Vector3.Cross(ray.direction,t.f);float det=Vector3.Dot(t.e,p);
                if(Mathf.Abs(det)<1e-9f)continue;
                float inv=1/det;var a=ray.origin-t.a;float u=Vector3.Dot(a,p)*inv;if(u<0||u>1)continue;
                var q=Vector3.Cross(a,t.e);float v=Vector3.Dot(ray.direction,q)*inv;if(v<0||u+v>1)continue;
                float d=Vector3.Dot(t.f,q)*inv;if(d<0||d>=limit)continue;
                limit=d;normal=t.normal;
            }
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace SilkyGrass.Editor
{
    // Editor-only double-sided ray queries against explicitly supplied static meshes.
    // No temporary colliders, scene modifications or global physics state.
    internal sealed class GrassWindExposure
    {
        internal static readonly Color32 Open = new Color32(255,255,255,255);
        struct Triangle { public Vector3 a,e,f,center; public Bounds bounds; }
        struct Node { public Bounds bounds; public int left,right,start,count; }
        sealed class AxisComparer : IComparer<Triangle>
        {
            readonly int axis;
            public AxisComparer(int axis) { this.axis=axis; }
            public int Compare(Triangle a,Triangle b)=>a.center[axis].CompareTo(b.center[axis]);
        }
        readonly Triangle[] triangles;
        readonly List<Node> nodes=new List<Node>();
        readonly Dictionary<Vector3Int,Color32> cache=new Dictionary<Vector3Int,Color32>();
        readonly GrassSettings settings;
        internal int TriangleCount=>triangles.Length;
        internal int SampleCount=>cache.Count;
        internal static MeshFilter[] OccluderFilters(GrassSettings s)
        {
            var filters=(s.windOccluders??Array.Empty<GameObject>()).Where(g=>g)
                .SelectMany(g=>g.GetComponentsInChildren<MeshFilter>(false)).Where(f=>f&&f.sharedMesh).Distinct().ToArray();
            var result=new List<MeshFilter>();
            foreach(var filter in filters)
            {
                if(filter.gameObject.scene!=UnityEngine.SceneManagement.SceneManager.GetActiveScene())
                    throw new InvalidOperationException("Wind occluders must be in the active scene.");
                var renderer=filter.GetComponent<MeshRenderer>();
                if(!renderer||!renderer.enabled||renderer.sharedMaterials.Any(m=>m&&m.shader&&m.shader.name.StartsWith("Silky Grass/",StringComparison.Ordinal)))continue;
                result.Add(filter);
            }
            return result.ToArray();
        }
        internal GrassWindExposure(GrassSettings s)
        {
            settings=s;
            var list=new List<Triangle>();
            foreach(var filter in OccluderFilters(s))
            {
                var mesh=filter.sharedMesh;
                if(!mesh.isReadable)throw new InvalidOperationException("Wind occluder mesh "+mesh.name+" is not readable. Enable Read/Write in its model import settings.");
                var verts=mesh.vertices;var transform=filter.transform.localToWorldMatrix;
                for(int i=0;i<verts.Length;i++)verts[i]=transform.MultiplyPoint3x4(verts[i]);
                for(int sm=0;sm<mesh.subMeshCount;sm++)
                {
                    if(mesh.GetTopology(sm)!=MeshTopology.Triangles)continue;
                    var ix=mesh.GetTriangles(sm);
                    for(int i=0;i<ix.Length;i+=3)
                    {
                        var a=verts[ix[i]];var b=verts[ix[i+1]];var c=verts[ix[i+2]];
                        var e=b-a;var f=c-a;if(Vector3.Cross(e,f).sqrMagnitude<1e-14f)continue;
                        var bounds=new Bounds(a,Vector3.zero);bounds.Encapsulate(b);bounds.Encapsulate(c);bounds.Expand(.0002f);
                        list.Add(new Triangle{a=a,e=e,f=f,center=(a+b+c)/3,bounds=bounds});
                    }
                }
            }
            if(list.Count==0)throw new InvalidOperationException("Wind shelter is enabled but no valid occluders were found. Add static occluder meshes or disable wind shelter.");
            triangles=list.ToArray();Build(0,triangles.Length);
        }
        int Build(int start,int count)
        {
            var bounds=triangles[start].bounds;var centers=new Bounds(triangles[start].center,Vector3.zero);
            for(int i=start+1;i<start+count;i++){bounds.Encapsulate(triangles[i].bounds);centers.Encapsulate(triangles[i].center);}
            int id=nodes.Count;nodes.Add(default);
            if(count<=8){nodes[id]=new Node{bounds=bounds,start=start,count=count};return id;}
            var size=centers.size;int axis=size.x>=size.y&&size.x>=size.z?0:size.y>=size.z?1:2;
            Array.Sort(triangles,start,count,new AxisComparer(axis));int mid=count/2;
            int left=Build(start,mid),right=Build(start+mid,count-mid);
            nodes[id]=new Node{bounds=bounds,left=left,right=right};return id;
        }
        static bool BoxHit(Bounds b,Vector3 origin,Vector3 dir,float limit)
        {
            float lo=0,hi=limit;var min=b.min;var max=b.max;
            for(int i=0;i<3;i++)
            {
                if(Mathf.Abs(dir[i])<1e-8f){if(origin[i]<min[i]||origin[i]>max[i])return false;continue;}
                float a=(min[i]-origin[i])/dir[i],z=(max[i]-origin[i])/dir[i];
                if(a>z){float t=a;a=z;z=t;}lo=Mathf.Max(lo,a);hi=Mathf.Min(hi,z);if(lo>hi)return false;
            }
            return true;
        }
        static float TriangleHit(Triangle t,Vector3 origin,Vector3 dir,float limit)
        {
            Vector3 p=Vector3.Cross(dir,t.f);float det=Vector3.Dot(t.e,p);
            if(Mathf.Abs(det)<1e-9f)return limit;
            float inv=1/det;Vector3 a=origin-t.a;float u=Vector3.Dot(a,p)*inv;
            if(u<0||u>1)return limit;
            Vector3 q=Vector3.Cross(a,t.e);float v=Vector3.Dot(dir,q)*inv;
            if(v<0||u+v>1)return limit;
            float distance=Vector3.Dot(t.f,q)*inv;
            return distance>.025f&&distance<limit?distance:limit;
        }
        float Trace(int id,Vector3 origin,Vector3 dir,float limit)
        {
            var n=nodes[id];if(!BoxHit(n.bounds,origin,dir,limit))return limit;
            if(n.count>0){for(int i=n.start;i<n.start+n.count;i++)limit=TriangleHit(triangles[i],origin,dir,limit);return limit;}
            limit=Trace(n.left,origin,dir,limit);return Trace(n.right,origin,dir,limit);
        }
        byte Direction(Vector3 point,Vector3 upstream)
        {
            // Three slightly divergent rays, one horizontal and two slightly raised.
            // The result describes wind flowing FROM upstream, not toward it.
            Vector3 side=new Vector3(-upstream.z,0,upstream.x);float sum=0;
            for(int i=-1;i<=1;i++)
            {
                Vector3 ray=(upstream+side*(i*.46630766f)+Vector3.up*(i==0?0:.12f)).normalized;
                float distance=Trace(0,point,ray,settings.windShelterDistance);
                float t=Mathf.Clamp01(distance/settings.windShelterDistance);
                sum+=Mathf.SmoothStep(settings.windShelterMinimum,1,t)*(i==0?2:1);
            }
            return (byte)Mathf.RoundToInt(Mathf.Clamp01(sum*.25f)*255);
        }
        internal Color32 Sample(Vector3 root)
        {
            var point=root+Vector3.up*(settings.windSampleHeight-settings.rootOffset);
            float size=settings.windExposureCellSize;
            var key=new Vector3Int(Mathf.FloorToInt(point.x/size),Mathf.FloorToInt(point.y/size),Mathf.FloorToInt(point.z/size));
            if(cache.TryGetValue(key,out var value))return value;
            // Sample at the first actual planted root in the cell rather than an arbitrary
            // grid centre that might be inside a wall. Same cell shares all four rays sets.
            value=new Color32(Direction(point,Vector3.left),Direction(point,Vector3.right),Direction(point,Vector3.back),Direction(point,Vector3.forward));
            cache.Add(key,value);return value;
        }
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Unity.Collections;
using UnityEditor;
using UnityEngine;

namespace SilkyGrass.Editor
{
    // Project static model triangles onto XZ. A root is blocked when the model
    // covers its XZ position at or above its planting surface (within tolerance).
    // This is deliberately not a collider or a model bounding-box test.
    internal sealed class GrassModelBlockers
    {
        const float ContactTolerance=.02f;
        struct Triangle
        {
            internal Vector3 a,e,f;
            internal Bounds bounds;
            internal float inverse;
            internal bool Contains(Vector3 p)
            {
                if(!Overlaps(bounds,p.x,p.x,p.z,p.z,p.y))return false;
                float x=p.x-a.x,z=p.z-a.z;
                float u=(x*f.z-z*f.x)*inverse,v=(e.x*z-e.z*x)*inverse;
                return u>=-1e-6f && v>=-1e-6f && u+v<=1.000001f && a.y+e.y*u+f.y*v>=p.y-ContactTolerance;
            }
        }
        struct Node { internal Bounds bounds; internal int left,right,start,count; }
        readonly Triangle[] triangles;
        readonly List<Node> nodes=new List<Node>();
        internal bool Active=>triangles.Length>0;
        internal static MeshFilter[] Filters(GameObject go)=>go?go.GetComponentsInChildren<MeshFilter>(true)
            .Where(f=>f && f.sharedMesh && f.GetComponent<MeshRenderer>() && !GrassPatch.IsGrass(f)).ToArray():Array.Empty<MeshFilter>();
        internal static bool IsSupported(GameObject go)=>go && (go.GetComponent<BoxCollider>() || Filters(go).Length>0);
        internal GrassModelBlockers(GrassSettings s,bool buildIndex=true)
        {
            var list=new List<Triangle>();
            foreach(var filter in (s.exclusionVolumes??Array.Empty<GameObject>()).SelectMany(Filters).Distinct())
            {
                // Editor MeshUtility can read imported meshes even without Read/Write Enabled.
                using(var data=MeshUtility.AcquireReadOnlyMeshData(filter.sharedMesh))
                {
                    var mesh=data[0];var matrix=filter.transform.localToWorldMatrix;
                    using(var verts=new NativeArray<Vector3>(mesh.vertexCount,Allocator.Temp))
                    {
                        mesh.GetVertices(verts);
                        for(int sm=0;sm<mesh.subMeshCount;sm++)
                        {
                            var sub=mesh.GetSubMesh(sm);if(sub.topology!=MeshTopology.Triangles)continue;
                            using(var ix=new NativeArray<int>(sub.indexCount,Allocator.Temp))
                            {
                                mesh.GetIndices(ix,sm,true);
                                for(int i=0;i+2<ix.Length;i+=3)
                                {
                                    var a=matrix.MultiplyPoint3x4(verts[ix[i]]);var b=matrix.MultiplyPoint3x4(verts[ix[i+1]]);var c=matrix.MultiplyPoint3x4(verts[ix[i+2]]);
                                    var e=b-a;var f=c-a;float det=e.x*f.z-e.z*f.x;
                                    if(Mathf.Abs(det)<1e-12f)continue; // vertical faces have no footprint
                                    var bounds=new Bounds(a,Vector3.zero);bounds.Encapsulate(b);bounds.Encapsulate(c);
                                    list.Add(new Triangle{a=a,e=e,f=f,bounds=bounds,inverse=1/det});
                                }
                            }
                        }
                    }
                }
            }
            triangles=list.ToArray();if(buildIndex && Active)Build(0,triangles.Length);
        }
        internal void WriteFingerprint(BinaryWriter w)
        {
            if(!Active)return;
            w.Write("Model blocker triangles 1");w.Write(triangles.Length);
            foreach(var t in triangles){Write(w,t.a);Write(w,t.e);Write(w,t.f); }
        }
        static void Write(BinaryWriter w,Vector3 p){w.Write(p.x);w.Write(p.y);w.Write(p.z);}
        static bool Overlaps(Bounds b,float minX,float maxX,float minZ,float maxZ,float minY)
        {
            var lo=b.min;var hi=b.max;
            return minX<=hi.x+1e-5f && maxX>=lo.x-1e-5f && minZ<=hi.z+1e-5f && maxZ>=lo.z-1e-5f && minY<=hi.y+ContactTolerance;
        }
        int Build(int start,int count)
        {
            var b=triangles[start].bounds;
            for(int i=start+1;i<start+count;i++)b.Encapsulate(triangles[i].bounds);
            int id=nodes.Count;nodes.Add(default);
            if(count<=8){nodes[id]=new Node{bounds=b,start=start,count=count};return id;}
            int axis=b.size.x>=b.size.z?0:2;
            Array.Sort(triangles,start,count,Comparer<Triangle>.Create((a,z)=>a.bounds.center[axis].CompareTo(z.bounds.center[axis])));
            int half=count/2;int left=Build(start,half),right=Build(start+half,count-half);
            nodes[id]=new Node{bounds=b,left=left,right=right};return id;
        }
        internal bool Contains(Vector3 p)=>nodes.Count>0 && Contains(0,p);
        bool Contains(int id,Vector3 p)
        {
            var n=nodes[id];if(!Overlaps(n.bounds,p.x,p.x,p.z,p.z,p.y))return false;
            if(n.count==0)return Contains(n.left,p)||Contains(n.right,p);
            for(int i=n.start;i<n.start+n.count;i++)if(triangles[i].Contains(p))return true;
            return false;
        }
        internal bool MayOverlap(Vector3 a,Vector3 b,Vector3 c)
        {
            if(nodes.Count==0)return false;
            var bounds=new Bounds(a,Vector3.zero);bounds.Encapsulate(b);bounds.Encapsulate(c);
            return MayOverlap(0,bounds.min,bounds.max);
        }
        bool MayOverlap(int id,Vector3 lo,Vector3 hi)
        {
            var n=nodes[id];if(!Overlaps(n.bounds,lo.x,hi.x,lo.z,hi.z,lo.y))return false;
            if(n.count==0)return MayOverlap(n.left,lo,hi)||MayOverlap(n.right,lo,hi);
            for(int i=n.start;i<n.start+n.count;i++)if(Overlaps(triangles[i].bounds,lo.x,hi.x,lo.z,hi.z,lo.y))return true;
            return false;
        }
    }
}

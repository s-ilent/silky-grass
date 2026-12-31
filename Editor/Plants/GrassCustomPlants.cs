using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace SilkyGrass.Editor
{
    internal static class GrassCustomPlants
    {
        internal const int MaxVertices=4095; // minimum supported block is 16 roots, 16-bit carriers
        static bool Finite(float x)=>!float.IsNaN(x)&&!float.IsInfinity(x);
        static bool Finite(Vector3 v)=>Finite(v.x)&&Finite(v.y)&&Finite(v.z);
        internal static string AssetId(UnityEngine.Object obj)
        {
            return obj && AssetDatabase.TryGetGUIDAndLocalFileIdentifier(obj,out string guid,out long id)?guid+":"+id:"";
        }
        internal static void CopyReferences(GrassSettings source,GrassSettings destination)
        {
            if(source.species==null)return;
            for(int i=0;i<source.species.Length;i++)if(source.species[i]!=null && destination.species[i]!=null)destination.species[i].plantTemplate=source.species[i].plantTemplate;
        }
        internal static GrassPlantGeometry.Template[] Load(GrassPlantTemplate asset)
        {
            if(!asset || !asset.lod0)throw new InvalidOperationException("Custom plants need a template with a LOD 0 mesh.");
            var result=new GrassPlantGeometry.Template[3];
            float height=0,radius=0;
            for(int lod=0;lod<3;lod++)
            {
                var mesh=asset.MeshFor(lod);
                if(!mesh.isReadable)throw new InvalidOperationException("Enable Read/Write on plant mesh "+mesh.name+".");
                if(mesh.vertexCount<3 || mesh.vertexCount>MaxVertices || mesh.subMeshCount!=1 || mesh.GetTopology(0)!=MeshTopology.Triangles)
                    throw new InvalidOperationException("Plant mesh "+mesh.name+" must contain one triangle submesh and 3–4095 vertices.");
                var positions=mesh.vertices;var normals=mesh.normals;var colors=mesh.colors;var indices=mesh.GetIndices(0);
                if(normals.Length!=positions.Length || indices.Length<3 || indices.Length%3!=0 || indices.Any(i=>i<0||i>=positions.Length))throw new InvalidOperationException("Plant mesh "+mesh.name+" needs valid indices and authored normals.");
                float h=0,r=0,minY=float.PositiveInfinity;
                for(int i=0;i<positions.Length;i++)
                {
                    var p=positions[i];var n=normals[i];
                    if(!Finite(p)||!Finite(n)||n.sqrMagnitude<1e-10f)throw new InvalidOperationException("Plant "+mesh.name+" has an invalid position or normal.");
                    h=Mathf.Max(h,p.y);r=Mathf.Max(r,new Vector2(p.x,p.z).magnitude);minY=Mathf.Min(minY,p.y);
                }
                if(lod==0){height=h;radius=r;}
                if(height<1e-5f || radius<1e-5f || minY<-.0001f*height || minY>.01f*height || h>height*1.001f || r>radius*1.001f)
                    throw new InvalidOperationException("Plant LODs in "+mesh.name+" must share a ground-level root and fit within LOD 0 height and spread.");
                var t=new GrassPlantGeometry.Template{colors=new List<Color>(positions.Length)};
                bool authored=colors.Length==positions.Length;
                for(int i=0;i<positions.Length;i++)
                {
                    var p=positions[i];var n=normals[i];
                    t.Add(new Vector3(p.x/(2*radius),Mathf.Clamp01(p.y/height),p.z/(2*radius)),authored?1:0);
                    t.normals.Add(new Vector3(n.x*2*radius,n.y*height,n.z*2*radius).normalized);
                    var c=authored?colors[i]:Color.white;
                    if(!Finite(c.r)||!Finite(c.g)||!Finite(c.b)||!Finite(c.a))throw new InvalidOperationException("Plant "+mesh.name+" has an invalid vertex colour.");
                    c=new Color(Mathf.Clamp01(c.r),Mathf.Clamp01(c.g),Mathf.Clamp01(c.b),Mathf.Clamp01(c.a));
                    if(asset.colorsAreSRGB)c=GrassSurfaceSampler.WorkingColor(c);
                    t.colors.Add(c);
                }
                t.indices.AddRange(indices);result[lod]=t;
            }
            return result;
        }
        internal static int Capacity(int requested,GrassPlantGeometry.Template[] templates)
        {
            // Preserve the power-of-two block contract and the existing 4/16 strides.
            for(int lod=0;lod<3;lod++)while((long)(requested>>(2*lod))*templates[lod].vertices.Count>65535)requested/=2;
            if(requested<16)throw new InvalidOperationException("This plant exceeds the minimum carrier capacity. Reduce its vertex count.");
            return requested;
        }
    }
}

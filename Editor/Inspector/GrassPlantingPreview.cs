using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Object=UnityEngine.Object;

namespace SilkyGrass.Editor
{
    // Static Scene view approximation, not a second runtime renderer.
    internal sealed class GrassPlantingPreview : IDisposable
    {
        internal Mesh Mesh {get;private set;}
        Material material;
        internal int Count {get;private set;}
        internal double DensityScale {get;private set;}
        internal int CandidatesVisited {get;private set;}

        internal GrassPlantingPreview(IEnumerable<MeshFilter> sources,GrassSettings settings,GrassSourceAnalysis analysis,IEnumerable<Terrain> terrains=null)
        {
            var blades=SilkyGrassBaker.PreviewRoots(sources,settings,analysis.candidates,out var scale,out var visited,terrains);
            Count=blades.Count;DensityScale=scale;CandidatesVisited=visited;
            if(Count==0)return;
            var shader=Shader.Find("Hidden/Internal-Colored");
            if(!shader || !shader.isSupported)throw new InvalidOperationException("The Scene view preview shader is unavailable. Reimport Silky Grass.");
            try
            {
                material=new Material(shader){hideFlags=HideFlags.HideAndDontSave};
                material.SetInt("_Cull",(int)CullMode.Off);
                material.SetInt("_ZWrite",1);
                material.SetInt("_ZTest",(int)CompareFunction.LessEqual);
                material.SetInt("_SrcBlend",(int)BlendMode.One);
                material.SetInt("_DstBlend",(int)BlendMode.Zero);
                // Ribbons and whole plants use the same rest templates as the baker.
                var vertices=new List<Vector3>(Count*7);var colors=new List<Color>(Count*7);var indices=new List<int>(Count*15);
                for(int i=0;i<Count;i++)
                {
                    var b=blades[i];var dir=new Vector2(Mathf.Cos(b.angle),Mathf.Sin(b.angle));var sideDir=new Vector2(-dir.y,dir.x);
                    int start=vertices.Count;
                    if(b.family!=GrassGeometryFamily.Ribbon)
                    {
                        var plant=b.custom??GrassPlantGeometry.Get(b.family,0);
                        for(int j=0;j<plant.vertices.Count;j++)
                        {
                            var q=plant.vertices[j];
                            Vector2 off=b.height*b.bend*dir*q.y*q.y+b.width*(dir*q.x+sideDir*q.z);
                            vertices.Add(b.root+new Vector3(off.x,b.height*q.y,off.y));
                            Color color=q.w>1.5f?new Color(.9f,.57f,.045f):q.w>.5f?b.bloomColor:Color.Lerp(b.baseColor,b.tipColor,q.y);
                            if(b.custom!=null){var c=plant.colors[j];color=q.w>.5f?Color.Lerp(c,b.ground,b.inheritGround ? .65f*c.a : 0):Color.Lerp(b.baseColor,b.tipColor,q.y);}
                            color.a=1;colors.Add(color);
                        }
                        foreach(int index in plant.indices)indices.Add(start+index);
                        continue;
                    }
                    for(int j=0;j<7;j++)
                    {
                        float t=j==6?1:(j/2)/3f,side=j==6?0:(j%2==0?-1:1);
                        Vector2 off=b.height*b.bend*dir*t*t+sideDir*(side*b.width*.5f*(1-t*t));
                        vertices.Add(b.root+new Vector3(off.x,b.height*t,off.y));
                        var color=Color.Lerp(b.baseColor,b.tipColor,t);color.a=1;colors.Add(color);
                    }
                    for(int j=0;j<2;j++)
                    {
                        int a=start+j*2;indices.Add(a);indices.Add(a+2);indices.Add(a+1);
                        indices.Add(a+1);indices.Add(a+2);indices.Add(a+3);
                    }
                    indices.Add(start+4);indices.Add(start+6);indices.Add(start+5);
                }
                Mesh=new Mesh{name="Grass planting preview",hideFlags=HideFlags.HideAndDontSave,indexFormat=IndexFormat.UInt16};
                Mesh.SetVertices(vertices);Mesh.SetColors(colors);Mesh.SetIndices(indices,MeshTopology.Triangles,0);

            }
            catch{Dispose();throw;}
        }
        internal void Draw()
        {
            if(Mesh && material && material.SetPass(0))Graphics.DrawMeshNow(Mesh,Matrix4x4.identity);
        }
        public void Dispose()
        {
            if(Mesh)Object.DestroyImmediate(Mesh);Mesh=null;
            if(material)Object.DestroyImmediate(material);material=null;
        }
    }
}

using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Object=UnityEngine.Object;

namespace WorldGrass.Editor
{
    // Static Scene view approximation, not a second runtime renderer.
    internal sealed class GrassPlantingPreview : IDisposable
    {
        internal Mesh Mesh {get;private set;}
        Material material;
        internal int Count {get;private set;}
        internal double DensityScale {get;private set;}
        internal int CandidatesVisited {get;private set;}

        internal GrassPlantingPreview(IEnumerable<MeshFilter> sources,GrassSettings settings,GrassSourceAnalysis analysis)
        {
            var blades=WorldGrassBaker.PreviewRoots(sources,settings,analysis.candidates,out var scale,out var visited);
            Count=blades.Count;DensityScale=scale;CandidatesVisited=visited;
            if(Count==0)return;
            var shader=Shader.Find("Hidden/Internal-Colored");
            if(!shader || !shader.isSupported)throw new InvalidOperationException("Scene preview shader is unavailable.");
            try
            {
                material=new Material(shader){hideFlags=HideFlags.HideAndDontSave};
                material.SetInt("_Cull",(int)CullMode.Off);
                material.SetInt("_ZWrite",1);
                material.SetInt("_ZTest",(int)CompareFunction.LessEqual);
                material.SetInt("_SrcBlend",(int)BlendMode.One);
                material.SetInt("_DstBlend",(int)BlendMode.Zero);
                // Same seven-vertex rest ribbon as the baked carrier, with a simple colour gradient.
                var vertices=new Vector3[Count*7];var colors=new Color[vertices.Length];var indices=new int[Count*15];
                int cursor=0;
                for(int i=0;i<Count;i++)
                {
                    var b=blades[i];var dir=new Vector2(Mathf.Cos(b.angle),Mathf.Sin(b.angle));var sideDir=new Vector2(-dir.y,dir.x);
                    int start=i*7;
                    for(int j=0;j<7;j++)
                    {
                        float t=j==6?1:(j/2)/3f,side=j==6?0:(j%2==0?-1:1);
                        Vector2 off=b.height*b.bend*dir*t*t+sideDir*(side*b.width*.5f*(1-t*t));
                        vertices[start+j]=b.root+new Vector3(off.x,b.height*t,off.y);
                        var color=Color.Lerp(b.baseColor,b.tipColor,t);color.a=1;colors[start+j]=color;
                    }
                    for(int j=0;j<2;j++)
                    {
                        int a=start+j*2;indices[cursor++]=a;indices[cursor++]=a+2;indices[cursor++]=a+1;
                        indices[cursor++]=a+1;indices[cursor++]=a+2;indices[cursor++]=a+3;
                    }
                    indices[cursor++]=start+4;indices[cursor++]=start+6;indices[cursor++]=start+5;
                }
                Mesh=new Mesh{name="Grass planting preview",hideFlags=HideFlags.HideAndDontSave,indexFormat=IndexFormat.UInt16};
                Mesh.vertices=vertices;Mesh.colors=colors;Mesh.SetIndices(indices,MeshTopology.Triangles,0);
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

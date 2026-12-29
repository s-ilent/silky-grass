using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;

namespace SilkyGrass.Editor
{
    // An optional distant representation. Each convex footprint is constructed from
    // roots of ONE source triangle, never from unrelated or overlapping surfaces.
    internal sealed class GrassAggregateBuilder
    {
        internal struct Sample { public Vector3 p; public float height; public Color32 color, exposure; public Color rootTint, tipTint; }
        internal sealed class Patch
        {
            public List<Vector3> rim;
            public Vector3 center, normal;
            public float height;
            public Color32 color, exposure;
            public Color rootTint, tipTint;
        }
        readonly GrassSettings settings;
        internal readonly List<Patch> patches = new List<Patch>();
        internal int representedRoots;
        internal GrassAggregateBuilder(GrassSettings settings) { this.settings=settings; }
        static double Cross(Vector3 a,Vector3 b,Vector3 c) => (double)(b.x-a.x)*(c.z-a.z)-(double)(b.z-a.z)*(c.x-a.x);
        static List<Vector3> Hull(List<Sample> samples)
        {
            var pts=samples.Select(s=>s.p).OrderBy(p=>p.x).ThenBy(p=>p.z).ToArray();
            var h=new List<Vector3>();
            foreach(var p in pts) { while(h.Count>=2&&Cross(h[h.Count-2],h[h.Count-1],p)<=0)h.RemoveAt(h.Count-1);h.Add(p); }
            int lower=h.Count;
            for(int i=pts.Length-2;i>=0;i--) { var p=pts[i];while(h.Count>lower&&Cross(h[h.Count-2],h[h.Count-1],p)<=0)h.RemoveAt(h.Count-1);h.Add(p); }
            if(h.Count>1)h.RemoveAt(h.Count-1);
            return h;
        }
        static double Area(List<Vector3> h)
        {
            double area=0;for(int i=1;i+1<h.Count;i++)area+=Cross(h[0],h[i],h[i+1]);return Math.Abs(area)*.5;
        }
        internal void AddTriangle(List<Sample> samples,Vector3 face)
        {
            if(samples.Count<settings.aggregateMinRoots)return;
            foreach(var cell in samples.GroupBy(s=>new Vector2Int(Mathf.FloorToInt(s.p.x/settings.aggregateCellSize),Mathf.FloorToInt(s.p.z/settings.aggregateCellSize))))
            {
                var list=cell.ToList();if(list.Count<settings.aggregateMinRoots)continue;
                var hull=Hull(list);if(hull.Count<3)continue;
                double area=Area(hull);
                // Surface area rather than projected XZ area for the density test.
                if(area<.02 || list.Count*Math.Max(face.y,.001f)/area<settings.aggregateMinDensity)continue;
                while(hull.Count>8)
                {
                    int best=0;double loss=double.MaxValue;
                    for(int i=0;i<hull.Count;i++) { double a=Math.Abs(Cross(hull[(i+hull.Count-1)%hull.Count],hull[i],hull[(i+1)%hull.Count]));if(a<loss){best=i;loss=a;} }
                    hull.RemoveAt(best);
                }
                if(Area(hull)<.02)continue;
                Vector3 center=hull.Aggregate(Vector3.zero,(sum,p)=>sum+p)/hull.Count;
                // Remove the user root sinking offset: the rim follows the actual source plane.
                Vector3 lift=Vector3.up*(.012f-settings.rootOffset);
                center+=lift;for(int i=0;i<hull.Count;i++)hull[i]+=lift;
                Color exposure=Color.clear;Color color=Color.clear,rootTint=Color.clear,tipTint=Color.clear;float height=0;
                foreach(var sample in list){color+=(Color)sample.color;exposure+=(Color)sample.exposure;height+=sample.height;rootTint+=sample.rootTint;tipTint+=sample.tipTint;}
                color/=list.Count;height=height/list.Count*settings.aggregateHeight;
                patches.Add(new Patch{rim=hull,center=center,normal=face,height=height,color=(Color32)color,exposure=(Color32)(exposure/list.Count),rootTint=rootTint/list.Count,tipTint=tipTint/list.Count});representedRoots+=list.Count;
            }
        }
        internal static Mesh BuildMesh(List<Patch> group,Vector3 pivot,bool windExposure)
        {
            var vertices=new List<Vector3>();var anchors=new List<Vector4>();var heights=new List<Vector2>();
            var exposures=windExposure?new List<Vector4>():null;var rootTints=new List<Vector4>();var tipTints=new List<Vector4>();
            var normals=new List<Vector3>();var colors=new List<Color32>();var indices=new List<int>();
            foreach(var p in group)
            {
                int start=vertices.Count;
                void Add(Vector3 position,float height)
                {
                    vertices.Add(position-pivot);var a=p.center-pivot;
                    anchors.Add(new Vector4(a.x,a.y,a.z,0));heights.Add(new Vector2(height,p.height));normals.Add(p.normal);colors.Add(p.color);rootTints.Add((Vector4)p.rootTint);tipTints.Add((Vector4)p.tipTint);if(exposures!=null)exposures.Add((Vector4)(Color)p.exposure);
                }
                Add(p.center,p.height);foreach(var point in p.rim)Add(point,0);
                for(int i=0;i<p.rim.Count;i++){indices.Add(start);indices.Add(start+1+(i+1)%p.rim.Count);indices.Add(start+1+i);}
            }
            var mesh=new Mesh{indexFormat=IndexFormat.UInt16};mesh.SetVertices(vertices);mesh.SetUVs(0,anchors);mesh.SetUVs(1,heights);mesh.SetUVs(2,rootTints);mesh.SetUVs(3,tipTints);if(exposures!=null)mesh.SetUVs(4,exposures);mesh.SetNormals(normals);mesh.SetColors(colors);mesh.SetIndices(indices,MeshTopology.Triangles,0,false);
            // Shader interpolates toward each convex center and raises only the apex.
            // All positions stay in the original XZ bounds; wind amplitude <= .12 * height.
            mesh.RecalculateBounds();var bounds=mesh.bounds;bounds.Encapsulate(bounds.max+Vector3.up*(group.Max(p=>p.height)*1.12f+.001f));mesh.bounds=bounds;
            var sub=mesh.GetSubMesh(0);sub.bounds=bounds;sub.firstVertex=0;sub.vertexCount=vertices.Count;mesh.SetSubMesh(0,sub,MeshUpdateFlags.DontRecalculateBounds);
            return mesh;
        }
    }
}

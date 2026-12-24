using UnityEngine;

namespace WorldGrass.Editor
{
    // Geometry workload scales approximately with ring area. Scale all three
    // radii together so the existing nested 4/16 rank and fade contract holds.
    // Low-cost grass retains its full authored distances. This is a conservative
    // workload heuristic, not a GPU timing model or a change to root density.
    internal static class GrassSpeciesVisibility
    {
        internal const float TargetVertices=32f, MinimumScale=.25f;
        internal static Vector3 Full(GrassSettings s)=>new Vector3(s.nearDistance,s.midDistance,s.farDistance);
        internal static float Scale(GrassGeometryFamily family,int peakVertices)
        {
            if(family==GrassGeometryFamily.Ribbon || family==GrassGeometryFamily.FoldedBlade || family==GrassGeometryFamily.Tuft)return 1;
            return Mathf.Clamp(Mathf.Sqrt(TargetVertices/Mathf.Max(1,peakVertices)),MinimumScale,1);
        }
        internal static Vector3 Distances(GrassSettings s,GrassGeometryFamily family,GrassPlantTemplate template=null)
        {
            int peak=0;
            if(family==GrassGeometryFamily.Custom)
            {
                if(template && template.lod0)for(int lod=0;lod<3;lod++)peak=Mathf.Max(peak,template.MeshFor(lod).vertexCount);
            }
            else for(int lod=0;lod<3;lod++)peak=Mathf.Max(peak,GrassPlantGeometry.VertexCount(family,lod));
            return Full(s)*Scale(family,peak);
        }
        internal static Vector3 Distances(GrassSettings s,GrassSpecies profile)=>Distances(s,profile.geometry,profile.plantTemplate);
        internal static Vector4 Uniform(Vector3 d)=>new Vector4(d.x,d.y,d.z,0);
    }
}

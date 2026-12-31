using UnityEngine;

namespace SilkyGrass.Editor
{
    // Data-only authoring asset. Generated carriers do not reference this asset at runtime.
    [UnityEngine.Scripting.APIUpdating.MovedFrom(true, "WorldGrass.Editor", "WorldGrass.Authoring", "GrassPlantTemplate")]
    public sealed class GrassPlantTemplate : ScriptableObject
    {
        [InspectorName("LOD 0")] public Mesh lod0;
        [InspectorName("LOD 1")] public Mesh lod1;
        [InspectorName("LOD 2")] public Mesh lod2;
        [InspectorName("Vertex colours are sRGB")]
        [Tooltip("Treat authored vertex colours as sRGB and convert them to the project colour space. Alpha is the ground colour influence.")]
        public bool colorsAreSRGB;
        public Mesh MeshFor(int lod) => lod==0?lod0:lod==1?(lod1?lod1:lod0):(lod2?lod2:lod1?lod1:lod0);
    }
}

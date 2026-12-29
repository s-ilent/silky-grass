using UnityEngine;

namespace SilkyGrass.Editor
{
    // Data-only authoring asset. Generated carriers do not reference this asset at runtime.
    [UnityEngine.Scripting.APIUpdating.MovedFrom(true, "WorldGrass.Editor", "WorldGrass.Authoring", "GrassPlantTemplate")]
    public sealed class GrassPlantTemplate : ScriptableObject
    {
        public Mesh lod0, lod1, lod2;
        [Tooltip("Interpret authored vertex RGB as sRGB and convert to the project working colour space. Alpha is a ground-colour weight.")]
        public bool colorsAreSRGB;
        public Mesh MeshFor(int lod) => lod==0?lod0:lod==1?(lod1?lod1:lod0):(lod2?lod2:lod1?lod1:lod0);
    }
}

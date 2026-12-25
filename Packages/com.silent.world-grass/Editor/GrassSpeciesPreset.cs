using UnityEngine;
namespace WorldGrass.Editor
{
    [CreateAssetMenu(menuName="Silky Grass/Species",fileName="Grass Species")]
    public sealed class GrassSpeciesPreset : ScriptableObject
    {
        public GrassSpecies profile=new GrassSpecies();
    }
}

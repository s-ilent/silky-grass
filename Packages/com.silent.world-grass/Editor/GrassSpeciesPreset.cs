using UnityEngine;
namespace WorldGrass.Editor
{
    [CreateAssetMenu(menuName="World Grass/Species",fileName="Grass Species")]
    public sealed class GrassSpeciesPreset : ScriptableObject
    {
        public GrassSpecies profile=new GrassSpecies();
    }
}

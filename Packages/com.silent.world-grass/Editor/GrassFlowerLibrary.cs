using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace WorldGrass.Editor
{
    // Only consulted when the existing Add built-in preset menu is opened.
    // No changes to default species or to the bake/render path for ribbon grass.
    internal static class GrassFlowerLibrary
    {
        internal const string PathPrefix="Packages/com.silent.world-grass/Editor/Flower Library/";
        static GrassSpecies Profile(string name,float weight,float height,float spread,float bend,float wind)
        {
            var template=AssetDatabase.LoadAssetAtPath<GrassPlantTemplate>(PathPrefix+name+".wgplant");
            if(!template)return null;
            return new GrassSpecies{name=name,geometry=GrassGeometryFamily.Custom,plantTemplate=template,
                weight=weight,heightMin=height*.82f,heightMax=height*1.14f,widthMin=spread*.85f,widthMax=spread*1.12f,
                bend=bend,windResponse=wind,rootColor=Color.white,tipColor=Color.white,materialFilter=""};
        }
        internal static IEnumerable<GrassSpecies> Profiles()
        {
            var profiles=new[]{
                Profile("Field Poppy",.018f,.312f,.141f,.10f,.48f),
                Profile("Baby Blue Eyes",.025f,.130f,.084f,.08f,.40f),
                Profile("Common Daisy",.018f,.111f,.082f,.05f,.32f),
                Profile("Meadow Buttercup",.018f,.242f,.098f,.10f,.50f)
            };
            foreach(var profile in profiles)if(profile!=null)yield return profile;
        }
    }
}

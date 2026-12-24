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
                Profile("Meadow Buttercup",.018f,.242f,.098f,.10f,.50f),
                Profile("White Clover",.022f,.118f,.120f,.06f,.36f),
                Profile("Garden Cosmos",.010f,.488f,.211f,.13f,.65f),
                Profile("English Lavender",.008f,.360f,.114f,.08f,.38f),
                Profile("Sweet Violet",.018f,.128f,.134f,.06f,.35f),
                Profile("Red Spider Lily",.006f,.480f,.270f,.10f,.45f),
                Profile("Woodland Fern",0.008f,0.330f,0.530f,0.110f,0.480f),
                Profile("Meadow Foxtail",0.013f,0.468f,0.400f,0.130f,0.800f),
                Profile("Cotton Grass",0.009f,0.365f,0.206f,0.120f,0.720f),
                Profile("Broadleaf Plantain",0.024f,0.095f,0.279f,0.045f,0.280f)
            };
            foreach(var profile in profiles)if(profile!=null)yield return profile;
        }
    }
}

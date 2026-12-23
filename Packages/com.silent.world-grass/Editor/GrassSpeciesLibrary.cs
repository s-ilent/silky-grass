using UnityEngine;

namespace WorldGrass.Editor
{
    // Built-ins are recipe values, not generated assets. Each call returns new profiles;
    // adding one never creates files or shares mutable settings between grass systems.
    internal static class GrassSpeciesLibrary
    {
        static GrassSpecies Profile(string name,float weight,float minHeight,float maxHeight,float minWidth,float maxWidth,float bend,float wind,Color root,Color tip)
        {
            return new GrassSpecies{name=name,weight=weight,heightMin=minHeight,heightMax=maxHeight,widthMin=minWidth,widthMax=maxWidth,bend=bend,windResponse=wind,rootColor=root,tipColor=tip,materialFilter=""};
        }
        static GrassSpecies Plant(GrassGeometryFamily family,string name,float weight,float h0,float h1,float w0,float w1,float bend,float wind,Color root,Color tip,Color bloom)
        {var p=Profile(name,weight,h0,h1,w0,w1,bend,wind,root,tip);p.geometry=family;p.bloomColor=bloom;return p;}
        internal static GrassSpecies[] Profiles()=>new[]{
            Profile("Fine lawn",1f,.045f,.12f,.006f,.014f,.12f,.65f,new Color(.16f,.29f,.075f),new Color(.43f,.63f,.19f)),
            Profile("Lush meadow",1f,.15f,.38f,.014f,.032f,.24f,1.05f,new Color(.17f,.30f,.07f),new Color(.50f,.68f,.24f)),
            Profile("Long verge grass",.55f,.25f,.60f,.010f,.026f,.32f,1.25f,new Color(.19f,.28f,.08f),new Color(.60f,.70f,.30f)),
            Profile("Broad sedge",.35f,.23f,.55f,.026f,.055f,.29f,.85f,new Color(.12f,.25f,.10f),new Color(.38f,.56f,.23f)),
            Profile("Dry golden grass",.35f,.18f,.45f,.009f,.024f,.30f,1.1f,new Color(.30f,.25f,.10f),new Color(.76f,.65f,.34f)),
            Profile("Tall reed-like leaves",.15f,.50f,.95f,.018f,.040f,.36f,1.4f,new Color(.20f,.28f,.09f),new Color(.58f,.64f,.28f)),
            Plant(GrassGeometryFamily.FoldedBlade,"Folded sedge",.25f,.22f,.50f,.025f,.055f,.20f,.85f,new Color(.14f,.29f,.09f),new Color(.52f,.66f,.25f),Color.white),
            Plant(GrassGeometryFamily.Tuft,"Bunchgrass",.12f,.18f,.38f,.18f,.34f,.15f,.90f,new Color(.16f,.25f,.07f),new Color(.59f,.67f,.24f),Color.white),
            Plant(GrassGeometryFamily.SeedHead,"Golden seed heads",.025f,.38f,.75f,.08f,.14f,.12f,.65f,new Color(.24f,.32f,.10f),new Color(.47f,.53f,.20f),new Color(.77f,.64f,.32f)),
            Plant(GrassGeometryFamily.Flower,"White meadow flower",.015f,.13f,.26f,.075f,.13f,.10f,.45f,new Color(.14f,.32f,.10f),new Color(.35f,.53f,.12f),new Color(.96f,.94f,.84f)),
            Plant(GrassGeometryFamily.Flower,"Pink meadow flower",.012f,.16f,.30f,.07f,.12f,.10f,.50f,new Color(.15f,.29f,.09f),new Color(.32f,.47f,.13f),new Color(.83f,.35f,.60f)),
            Plant(GrassGeometryFamily.Rosette,"Broadleaf groundcover",.06f,.07f,.16f,.15f,.29f,.05f,.35f,new Color(.11f,.27f,.08f),new Color(.37f,.56f,.16f),Color.white)
        };
    }
}

using System;
using System.Linq;
using System.Collections.Generic;

namespace SilkyGrass.Editor
{
    // Editor recipes only. Each weight is an expected candidate count per m²
    // before masking/thinning, with no default species and all profiles eligible.
    internal static class GrassMixtureLibrary
    {
        internal sealed class Mixture
        {
            internal readonly string name;
            internal readonly (string species, int roots)[] members;
            internal int Density => members.Sum(m=>m.roots);
            internal Mixture(string name, params (string species, int roots)[] members)
            { this.name=name; this.members=members; }
        }
        internal static Mixture[] Presets()=>new[]{
            new Mixture("Flowering meadow", ("Lush meadow",220), ("Long verge grass",48), ("Common Daisy",5), ("Meadow Buttercup",4), ("White Clover",3), ("Field Poppy",2)),
            new Mixture("Roadside verge", ("Long verge grass",125), ("Dry golden grass",60), ("Fine lawn",40), ("Meadow Foxtail",4), ("Broadleaf Plantain",3), ("Common Daisy",2)),
            new Mixture("Woodland floor", ("Fine lawn",44), ("Broadleaf Plantain",12), ("Sweet Violet",8), ("Woodland Fern",3), ("White Clover",3)),
            new Mixture("Wet meadow", ("Broad sedge",90), ("Lush meadow",60), ("Meadow Foxtail",5), ("Cotton Grass",5), ("Meadow Buttercup",3)),
            new Mixture("Blue and white flower bed", ("Baby Blue Eyes",32), ("Common Daisy",24), ("Sweet Violet",12), ("White Clover",6)),
            new Mixture("Ornamental border", ("English Lavender",6), ("Garden Cosmos",5), ("Red Spider Lily",3), ("Sweet Violet",12), ("Broadleaf Plantain",6))
        };

        // Resolve everything first: missing imports must never partially replace a recipe.
        internal static GrassSpecies[] Resolve(Mixture mixture)
        {
            var lookup=GrassSpeciesLibrary.Profiles().Concat(GrassFlowerLibrary.Profiles()).ToDictionary(p=>p.name);
            var result=new List<GrassSpecies>();
            foreach(var member in mixture.members)
            {
                if(member.roots<=0 || !lookup.TryGetValue(member.species,out var profile))
                    throw new InvalidOperationException("A species preset is missing or invalid: "+member.species);
                profile.weight=member.roots;
                result.Add(profile);
            }
            return result.ToArray();
        }
        internal static void Apply(GrassSettings settings, Mixture mixture)
        {
            var profiles=Resolve(mixture);
            settings.species=profiles;
            settings.defaultSpeciesWeight=0;
            settings.density=mixture.Density;
            settings.independentSpeciesDensities=true;
            settings.defaultSpeciesPaintFromEmpty=false;settings.defaultSpeciesPaintStamps=Array.Empty<GrassPaintStamp>();
        }
    }
}

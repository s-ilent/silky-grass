using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace WorldGrass.Editor
{
    // The same controls are used for an individual material and an entire patch's materials.
    public sealed class GrassMaterialGUI : ShaderGUI
    {
        sealed class Control
        {
            public readonly string name,label,tip;
            public Control(string n,string l,string t){name=n;label=l;tip=t;}
        }
        static Control C(string n,string l,string t)=>new Control(n,l,t);
        static readonly Control[][] Groups={
            new[]{
                C("_RootColor","Root colour","Default species base tint. For a Grass Patch, edit the Species tab to persist this colour across rebuilds."),
                C("_TipColor","Tip colour","Default species tip tint. For a Grass Patch, edit the Species tab to persist this colour across rebuilds."),
                C("_GroundColorInfluence","Ground colour influence","Blend sampled ground albedo into the blade base. Requires baked surface data."),
                C("_TipGroundInfluence","Ground colour at tips","Fraction of the ground colour influence retained at the tip."),
                C("_Variation","Colour variation","Random brightness variation between blades."),
                C("_RootAO","Root darkening","Darken the base of each blade to suggest occlusion by neighbouring grass.")},
            new[]{
                C("_Wrap","Diffuse wrap","Softens directional diffuse lighting around the surface terminator."),
                C("_Ambient","Ambient brightness","Scale ambient and optional Light Volumes illumination."),
                C("_BakedAOInfluence","Baked ambient occlusion","Attenuate ambient lighting using the baked root AO channel."),
                C("_SurfaceNormalInfluence","Ground normal influence","Blend up direction towards the baked source normal."),
                C("_NormalFade","Distant normal smoothing","Blend detailed blade normals towards ground normals at distance."),
                C("_LVMode","Light Volumes mode","Replace Unity ambient with volumes, or add only additive volumes and analytic lights."),
                C("_LVInfluence","Light Volumes influence","Strength of the optional volume contribution."),
                C("_LVSampleHeight","Sample height fraction","Position above each root where Light Volumes are sampled."),
                C("_LVBladeDirectionality","Two-sided directionality","Blend ground-normal SH lighting towards symmetric blade-normal lighting.")},
            new[]{
                C("_WindDirection","Wind direction (XZ)","First two components are world X and Z. Magnitude is ignored."),
                C("_WindStrength","Wind strength","Maximum normalized blade bend from wind."),
                C("_WindSpeed","Wind speed","Rate at which wind phases advance."),
                C("_WindFrequency","Wind frequency","Spatial frequency of gusts; lower values create larger waves."),
                C("_WindTurbulence","Crosswind turbulence","Strength of sideways wind variation."),
                C("_Flutter","Tip flutter","Small rapid bend variation."),
                C("_LengthPreservation","Preserve blade length","Compensate the curved centreline length as a blade bends."),
                C("_WindExposureInfluence","Shelter influence","Strength of baked directional shelter; requires wind exposure data."),
                C("_AggregateWind","Canopy movement","Height variation of the distant canopy."),
                C("_InteractionInfluence","Interaction influence","Strength of the optional player and vehicle deformation field.")},
            new[]{
                C("_Transition","Distance transition","Fraction of each distance band used for fading; keep blade and canopy values matched."),
                C("_WidthCompensation","Density width compensation","Widen surviving blades as density decreases."),
                C("_MaxWidthScale","Maximum width scale","Maximum width multiplier; baked bounds allow up to four times width."),
                C("_ProjectedLOD","Screen-size density reduction","Reduce density when nominal blade width becomes subpixel."),
                C("_ReferenceFocalPixels","Reference focal length (px)","Fixed projection scale for stable stereo density selection."),
                C("_MinProjectedWidth","Minimum target width (px)","Projected width below which density reaches its floor."),
                C("_FullProjectedWidth","Full-detail width (px)","Projected width at which no additional density reduction is applied."),
                C("_ProjectedDensityFloor","Minimum density multiplier","Smallest additional projected-size density multiplier."),
                C("_EdgeWidthCompensation","Edge-on width compensation","Widen nearly edge-on blades within the width limit."),
                C("_TopologyMorph","Topology morph","Collapse intermediate vertices before switching to a simpler blade."),
                C("_AggregateEndFade","Canopy outer fade","Fraction of canopy distance used to shrink away distant footprints."),
                C("_MixedPrecision","Mixed precision (D3D11)","Experimental reduced-precision local deformation and lighting. Enable for GPU comparison."),
                C("_RelativeGeometry","Camera-relative projection","Experimental projection that retains local blade offsets at large world coordinates.")}
        };
        int tab;
        public override void OnGUI(MaterialEditor materialEditor,MaterialProperty[] properties)=>Draw(materialEditor,properties,ref tab,false);
        static bool Available(MaterialProperty p)=>p!=null && (p.flags&MaterialProperty.PropFlags.HideInInspector)==0;
        internal static void Draw(MaterialEditor editor,MaterialProperty[] props,ref int tab,bool patch)
        {
            tab=GUILayout.Toolbar(tab,new[]{"Colour","Lighting","Wind","Detail"});
            var materials=editor.targets.OfType<Material>().ToArray();
            bool AnyKeyword(string k)=>materials.Any(m=>m.IsKeywordEnabled(k));
            bool displayed=false;
            foreach(var field in Groups[tab])
            {
                if(patch && (field.name=="_RootColor"||field.name=="_TipColor"))continue;
                if(field.name=="_WindExposureInfluence"&&!AnyKeyword("WG_WIND_EXPOSURE"))continue;
                if(field.name=="_InteractionInfluence"&&!AnyKeyword("WG_INTERACTION"))continue;
                if(field.name=="_SurfaceNormalInfluence"&&!AnyKeyword("WG_NORMALS"))continue;
                var p=props.FirstOrDefault(x=>x.name==field.name);
                if(!Available(p))continue;
                displayed=true;EditorGUI.BeginChangeCheck();
                editor.ShaderProperty(p,new GUIContent(field.label,field.tip));
                if(EditorGUI.EndChangeCheck()&&field.name=="_LVMode")foreach(var m in materials)GrassLightVolumes.SpecializeMode(m);
            }
            if(patch && tab==0)EditorGUILayout.LabelField("Base colours are set in Species. These controls update the built grass immediately.",EditorStyles.wordWrappedMiniLabel);
            else if(!displayed)EditorGUILayout.LabelField("No settings for this material.",EditorStyles.wordWrappedMiniLabel);
            // Future public properties must still be discoverable until deliberately grouped.
            if(tab==3)
            {
                var known=new HashSet<string>(Groups.SelectMany(g=>g).Select(c=>c.name));
                foreach(var p in props.Where(p=>Available(p)&&!known.Contains(p.name)))editor.ShaderProperty(p,p.displayName);
            }
        }
        internal static void CopyLiveSettings(GrassPatch patch,IEnumerable<Material> fresh)
        {
            // Patch-wide live appearance edits survive rebuilds. Individual generated-material
            // overrides are not recipes; the first material of each representation is the template.
            var oldBlade=patch.Materials(false).FirstOrDefault();var oldCanopy=patch.Materials(true).FirstOrDefault();
            foreach(var m in fresh)
            {
                var source=m.shader.name.IndexOf("Aggregate",StringComparison.Ordinal)>=0?oldCanopy:oldBlade;
                if(!source)continue;
                foreach(var c in Groups.SelectMany(g=>g))
                {
                    if(c.name=="_RootColor"||c.name=="_TipColor"||!source.HasProperty(c.name)||!m.HasProperty(c.name))continue;
                    // Use the new bake default if inheritance changed; otherwise preserve the user’s value.
                    if(c.name=="_GroundColorInfluence" && patch.settings.inheritGroundColor!=patch.bakedInheritGroundColor)continue;
                    if(c.name=="_WindDirection")m.SetVector(c.name,source.GetVector(c.name));
                    else m.SetFloat(c.name,source.GetFloat(c.name));
                }
                foreach(var k in new[]{"WG_MIXED_PRECISION","WG_RELATIVE_GEOMETRY"})
                    if(m.shader.keywordSpace.FindKeyword(k).isValid){if(source.IsKeywordEnabled(k))m.EnableKeyword(k);else m.DisableKeyword(k);}
                if(m.HasProperty("_LVMode"))
                {
                    if(source.HasProperty("_LVMode")&&!source.IsKeywordEnabled("_LVMODE_REPLACEAMBIENT")&&!source.IsKeywordEnabled("_LVMODE_ADDITIVEONLY"))
                    {m.DisableKeyword("_LVMODE_REPLACEAMBIENT");m.DisableKeyword("_LVMODE_ADDITIVEONLY");}
                    else GrassLightVolumes.SpecializeMode(m);
                }
            }
        }
    }
}

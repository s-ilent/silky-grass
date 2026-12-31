using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace SilkyGrass.Editor
{
    // The same controls are used for an individual material and an entire patch's materials.
    public sealed class GrassMaterialGUI : ShaderGUI
    {
        sealed class Control
        {
            public readonly string name,label,tip;
            public readonly GUIContent content;
            public Control(string n,string l,string t){name=n;label=l;tip=t;content=new GUIContent(l,t);}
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
                C("_EnergyBalance","Energy-balanced lighting (experimental)","Thin-leaf reflection and transmission share incoming light, including directional scene probes and Light Volumes. Includes normalized diffuse and a roughness-aware estimate of the existing GGX reflection budget. Legacy lighting is unchanged when off."),
                C("_Wrap","Diffuse wrap","Softens directional diffuse lighting around the surface terminator."),
                C("_Ambient","Indirect lighting strength","Scale Unity ambient or interpolated probes, inherited ground lightmaps and optional Light Volumes. 1 leaves incoming indirect illumination unchanged."),
                C("_BakedAOInfluence","Baked ambient occlusion","Attenuate ambient lighting using the baked root AO channel."),
                C("_SurfaceNormalInfluence","Ground normal influence","Blend up direction towards the baked source normal."),
                C("_NormalFade","Distant normal smoothing","Blend detailed blade normals towards ground normals at distance."),
                C("_LVMode","Light Volumes mode","Replace Unity ambient with volumes, or add only additive volumes and analytic lights."),
                C("_LVInfluence","Light Volumes influence","Strength of the optional volume contribution."),
                C("_LVSampleHeight","Sample height fraction","Position above each root where Light Volumes are sampled."),
                C("_LVBladeDirectionality","Two-sided directionality","Blend ground-normal lighting towards blade-normal lighting. Balanced lighting uses the visible reflection/transmission split; legacy lighting uses the brighter side."),
                C("_Specular","Specular highlights","Reflect the main light from both sides of a blade. Useful for glossy or wet grass; no extra texture or pass."),
                C("_SpecularStrength","Strength","Scale dielectric reflection. Filtered highlights respect root darkening and baked ambient occlusion. Zero removes the highlight."),
                C("_SpecularRoughness","Roughness","Lower values give brighter, tighter highlights. The minimum is limited to 0.4 to avoid very sharp vertex-sampled highlights."),
                C("_SpecularFiltering","Highlight filtering","Stabilize highlights by converging unresolved blade normals towards the planting surface. Ribbon grass retains its sheen through the geometry LODs; whole plants retain their existing distance filtering."),
                C("_Transmission","Transmission","Scatter light through thin blades. In energy-balanced mode this includes opposite-side indirect light and shares the diffuse budget. Grass stays opaque."),
                C("_TransmissionStrength","Strength","Balanced mode: fraction of the non-specular scattering allocated to transmission (0 = reflected, 1 = transmitted), before pigment and colour absorption. Legacy mode: additive main-light strength."),
                C("_TransmissionColor","Colour","Tint transmitted light in addition to blade pigment. Balanced mode also tints the transmitted indirect contribution and limits each channel to 0–1."),
                C("_TransmissionDistortion","Distortion","Broaden the backlight lobe according to blade orientation. Fades to zero at the distant canopy."),
                C("_TransmissionPower","Power","Higher values concentrate the forward-scattering peak near the direction of the main light. Balanced mode retains a broad diffuse transmission component."),
                C("_TransmissionShadowStrength","Shadow strength","At 1, transmission respects scene shadows. At 0, transmission ignores them; ordinary diffuse light still receives shadows.")},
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
        static readonly string[] Headings={"Colour","Lighting","Wind","Detail"};
        static readonly HashSet<string> KnownProperties=new HashSet<string>(Groups.SelectMany(g=>g).Select(c=>c.name));
        public override void OnGUI(MaterialEditor materialEditor,MaterialProperty[] properties)=>Draw(materialEditor,properties,false);
        static bool Available(MaterialProperty p)=>p!=null && (p.flags&MaterialProperty.PropFlags.HideInInspector)==0;
        internal static void Draw(MaterialEditor editor,MaterialProperty[] props,bool patch,bool inheritGroundColor=true)
        {
            var materials=editor.targets.OfType<Material>().ToArray();
            var propertyByName=new Dictionary<string,MaterialProperty>(props.Length,StringComparer.Ordinal);
            foreach(var prop in props)if(prop!=null)propertyByName[prop.name]=prop;
            var keywords=new Dictionary<string,bool>(StringComparer.Ordinal);
            bool AnyKeyword(string k)
            {
                if(!keywords.TryGetValue(k,out bool enabled))
                {
                    enabled=materials.Any(m=>m.IsKeywordEnabled(k));
                    keywords.Add(k,enabled);
                }
                return enabled;
            }
            for(int group=0;group<Groups.Length;group++)
            {
                bool displayed=false;
                foreach(var field in Groups[group])
                {
                    if((patch||AnyKeyword("WG_FIELD_PAIR")) && (field.name=="_RootColor"||field.name=="_TipColor"))continue;
                    if(field.name=="_TransmissionDistortion" && materials.All(m=>m.shader.name.IndexOf("Aggregate",StringComparison.Ordinal)>=0))continue;
                    if(!propertyByName.TryGetValue(field.name,out var p)||!Available(p))continue;
                    if(!displayed)
                    {
                        if(group>0)EditorGUILayout.Space(10);
                        EditorGUILayout.LabelField(Headings[group],EditorStyles.boldLabel);
                        displayed=true;
                    }
                    // Keep dependent rows in place when toggling a feature. The disabled
                    // state explains applicability without changing the next control's ID.
                    bool inactive=(field.name=="_GroundColorInfluence"&&!inheritGroundColor)
                        ||(field.name=="_WindExposureInfluence"&&!AnyKeyword("WG_WIND_EXPOSURE"))
                        ||(field.name=="_InteractionInfluence"&&!AnyKeyword("WG_INTERACTION"))
                        ||(field.name=="_SurfaceNormalInfluence"&&!AnyKeyword("WG_NORMALS"))
                        ||(field.name.StartsWith("_Specular",StringComparison.Ordinal)&&field.name!="_Specular"&&!AnyKeyword("WG_SPECULAR"))
                        ||(field.name.StartsWith("_Transmission",StringComparison.Ordinal)&&field.name!="_Transmission"&&!AnyKeyword("WG_TRANSMISSION"));
                    if(field.name=="_Transmission"||field.name=="_Specular")EditorGUILayout.Space(6);
                    using(new EditorGUI.DisabledScope(inactive))
                    {
                        EditorGUI.BeginChangeCheck();
                        editor.ShaderProperty(p,field.content);
                        if(EditorGUI.EndChangeCheck())
                        {
                            // A toggle drawer can change keywords in the same event.
                            keywords.Clear();
                            if(field.name=="_LVMode")foreach(var m in materials)GrassLightVolumes.SpecializeMode(m);
                        }
                    }
                }
                if(group==0 && displayed && (patch || AnyKeyword("WG_FIELD_PAIR")))EditorGUILayout.LabelField("Base colours are set in Species. Rebuild to apply species changes.",EditorStyles.wordWrappedMiniLabel);
            }
            // Future public properties must still be discoverable until deliberately grouped.
            var remaining=props.Where(p=>Available(p)&&!KnownProperties.Contains(p.name)).ToArray();
            if(remaining.Length>0)
            {
                EditorGUILayout.Space(10);EditorGUILayout.LabelField("Other",EditorStyles.boldLabel);
                foreach(var p in remaining)editor.ShaderProperty(p,p.displayName);
            }
        }
        internal static void CopyTransmission(Material source,Material target)
        {
            if(!source.HasProperty("_Transmission")||!target.HasProperty("_Transmission"))return;
            foreach(var key in new[]{"_Transmission","_TransmissionStrength","_TransmissionDistortion","_TransmissionPower","_TransmissionShadowStrength"})
                target.SetFloat(key,source.GetFloat(key));
            target.SetColor("_TransmissionColor",source.GetColor("_TransmissionColor"));
            if(source.IsKeywordEnabled("WG_TRANSMISSION"))target.EnableKeyword("WG_TRANSMISSION");
            else target.DisableKeyword("WG_TRANSMISSION");
        }
        static readonly string[] AppearanceKeywords={"WG_MIXED_PRECISION","WG_RELATIVE_GEOMETRY","WG_TRANSMISSION","WG_SPECULAR","WG_ENERGY_BALANCED","_LVMODE_REPLACEAMBIENT","_LVMODE_ADDITIVEONLY"};
        internal static GrassAppearance Recipe(UnityEngine.Object owner)=>owner is SilkyGrassAuthoring a?a.appearance:((GrassPatch)owner).appearance;
        internal static GrassAppearance.Profile Capture(Material source,GrassAppearance.Profile previous,bool inheritGroundColor)
        {
            // Keep unavailable optional shader values when changing lighting variants.
            var values=(previous.values??Array.Empty<GrassAppearance.Value>()).ToDictionary(v=>v.name);
            foreach(var c in Groups.SelectMany(g=>g))
            {
                if(c.name=="_RootColor"||c.name=="_TipColor"||!source.HasProperty(c.name))continue;
                // A forced zero is not an authored appearance value. An explicit
                // zero while inheritance is enabled is still a valid preference.
                if(c.name=="_GroundColorInfluence"&&!inheritGroundColor)continue;
                Vector4 value=c.name=="_WindDirection"?source.GetVector(c.name):c.name=="_TransmissionColor"?(Vector4)source.GetColor(c.name):new Vector4(source.GetFloat(c.name),0,0,0);
                values[c.name]=new GrassAppearance.Value{name=c.name,value=value};
            }
            var keywords=new HashSet<string>(previous.keywords??Array.Empty<string>());
            foreach(var k in AppearanceKeywords)if(source.shader.keywordSpace.FindKeyword(k).isValid)
            {if(source.IsKeywordEnabled(k))keywords.Add(k);else keywords.Remove(k);}
            return new GrassAppearance.Profile{initialized=true,values=values.Values.OrderBy(v=>v.name,StringComparer.Ordinal).ToArray(),keywords=keywords.OrderBy(k=>k,StringComparer.Ordinal).ToArray()};
        }
        internal static bool Apply(GrassAppearance.Profile profile,Material material,bool inheritGroundColor)
        {
            if(!profile.initialized)return false;
            bool changed=false;
            foreach(var v in profile.values??Array.Empty<GrassAppearance.Value>())
            {
                if(v.name=="_RootColor"||v.name=="_TipColor"||!material.HasProperty(v.name)||!Groups.Any(g=>g.Any(c=>c.name==v.name)))continue;
                if(v.name=="_WindDirection")
                {if(!material.GetVector(v.name).Equals(v.value)){material.SetVector(v.name,v.value);changed=true;}}
                else if(v.name=="_TransmissionColor")
                {if(!material.GetColor(v.name).Equals((Color)v.value)){material.SetColor(v.name,(Color)v.value);changed=true;}}
                else
                {
                    float value=v.name=="_GroundColorInfluence"&&!inheritGroundColor?0:v.value.x;
                    if(!material.GetFloat(v.name).Equals(value)){material.SetFloat(v.name,value);changed=true;}
                }
            }
            bool hasLV=(profile.values??Array.Empty<GrassAppearance.Value>()).Any(v=>v.name=="_LVMode");
            foreach(var k in AppearanceKeywords)if(material.shader.keywordSpace.FindKeyword(k).isValid)
            {
                // A profile captured without the optional LV shader has no LV mode to restore.
                if(!hasLV && k.StartsWith("_LVMODE_",StringComparison.Ordinal))continue;
                bool enabled=(profile.keywords??Array.Empty<string>()).Contains(k);
                if(material.IsKeywordEnabled(k)==enabled)continue;
                if(enabled)material.EnableKeyword(k);else material.DisableKeyword(k);changed=true;
            }
            return changed;
        }
        internal static void SaveAppearance(UnityEngine.Object owner,bool canopy,Material source,bool undo=true,bool? inheritGroundColor=null)
        {
            if(undo)Undo.RecordObject(owner,"Edit grass appearance");
            var recipe=Recipe(owner);
            bool inherit=inheritGroundColor??(owner is SilkyGrassAuthoring component?component.settings.inheritGroundColor:((GrassPatch)owner).settings.inheritGroundColor);
            recipe.Set(canopy,Capture(source,recipe.Get(canopy),inherit));
            if(owner is SilkyGrassAuthoring a)GrassSceneAuthoring.Dirty(a);else EditorUtility.SetDirty(owner);
        }
        internal static Material Preview(bool canopy,GrassSettings settings)
        {
            // Use the actual shader defaults and the baker's explicit default overrides.
            var shader=GrassLightVolumes.GetShader(canopy,settings.useLightVolumes);
            var m=new Material(shader){hideFlags=HideFlags.HideAndDontSave};
            m.SetFloat("_GroundColorInfluence",settings.inheritGroundColor?.65f:0f);
            if(m.HasProperty("_Specular")){m.SetFloat("_Specular",1);m.EnableKeyword("WG_SPECULAR");}
            if(settings.useLightVolumes)GrassLightVolumes.SpecializeMode(m);
            if(settings.bakeWindExposure)m.EnableKeyword("WG_WIND_EXPOSURE");
            if(settings.interactiveDeformation)m.EnableKeyword("WG_INTERACTION");
            if(settings.inheritSurfaceNormal&&!canopy)m.EnableKeyword("WG_NORMALS");
            return m;
        }
        internal static void CopyLiveSettings(GrassPatch patch,IEnumerable<Material> fresh)
        {
            // Patch-wide live appearance edits survive rebuilds. Individual generated-material
            // overrides are not recipes; the first material of each representation is the template.
            var oldBlade=patch.Materials(false).FirstOrDefault();var oldCanopy=patch.Materials(true).FirstOrDefault();
            foreach(var m in fresh)
            {
                bool canopy=m.shader.name.IndexOf("Aggregate",StringComparison.Ordinal)>=0;
                var profile=patch.Appearance.Get(canopy);
                if(profile.initialized){Apply(profile,m,patch.settings.inheritGroundColor);continue;}
                var source=canopy?oldCanopy:oldBlade;
                if(!source){if(oldBlade && m.HasProperty("_Transmission"))CopyTransmission(oldBlade,m);continue;}
                foreach(var c in Groups.SelectMany(g=>g))
                {
                    if(c.name=="_RootColor"||c.name=="_TipColor"||!source.HasProperty(c.name)||!m.HasProperty(c.name))continue;
                    // Use the new bake default if inheritance changed; otherwise preserve the user’s value.
                    if(c.name=="_GroundColorInfluence" && patch.settings.inheritGroundColor!=patch.bakedInheritGroundColor)continue;
                    if(c.name=="_WindDirection")m.SetVector(c.name,source.GetVector(c.name));
                    else if(c.name=="_TransmissionColor")m.SetColor(c.name,source.GetColor(c.name));
                    else m.SetFloat(c.name,source.GetFloat(c.name));
                }
                foreach(var k in new[]{"WG_MIXED_PRECISION","WG_RELATIVE_GEOMETRY","WG_TRANSMISSION","WG_SPECULAR","WG_ENERGY_BALANCED"})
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

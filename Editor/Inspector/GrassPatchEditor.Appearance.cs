using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object=UnityEngine.Object;

namespace SilkyGrass.Editor
{
    public partial class GrassPatchEditor
    {
        void Wind()
        {
            Heading("Wind shelter");Field("bakeWindExposure","Shelter from obstacles","Reduce wind behind selected static meshes when built.");
            // Keep references editable even if shelter is disabled, including missing objects.
            if(On("bakeWindExposure") || ResolvedObjects(true).Length>0)
            {
                Objects(true);EditorGUI.BeginChangeCheck();showBounds=EditorGUILayout.Toggle(Label("Show bounds in Scene view","Green outlines mark planting meshes; orange outlines mark wind occluders."),showBounds);if(EditorGUI.EndChangeCheck())SceneView.RepaintAll();Field("windShelterDistance","Shelter distance (m)","Distance upwind over which an obstacle reduces wind.");
                Field("windExposureCellSize","Sample spacing (m)","Smaller samples capture thinner obstacles but take longer to build.");
                Field("windSampleHeight","Sample height (m)","Height above the root used to test wind shelter.");
                Field("windShelterMinimum","Minimum exposure","Wind strength remaining directly behind an obstacle.");
            }
            Heading("Interaction");Field("interactiveDeformation","React to players and vehicles","Receive deformation from the optional interaction field. Requires the interaction sample and controller.");
            EditorGUILayout.LabelField("Wind speed, strength and direction are set in Appearance.",EditorStyles.wordWrappedMiniLabel);
        }
        Object AppearanceOwner => Authoring ? (Object)Authoring : Patch;
        bool appearanceOutputValid;
        GrassPatch appearanceOutputPatch;
        Object[] appearanceOutputAssets;
        string appearanceOutputError;
        static readonly Unity.Profiling.ProfilerMarker appearanceCheckMarker =
            new Unity.Profiling.ProfilerMarker("Silky Grass.Inspector.AppearanceOutput");
        string CheckAppearanceOutput()
        {
            var patch=Patch;
            if(!appearanceOutputValid || appearanceOutputPatch!=patch ||
                !ReferenceEquals(appearanceOutputAssets,patch.generated) || !PassiveGuiEvent(Event.current.type))
            {
                using(appearanceCheckMarker.Auto())
                {
                    try{appearanceOutputError=patch.OutputIsCurrent(patch.FindOutput())?null:"The scene contains an older build. Rebuild before editing the current materials.";}
                    catch(Exception ex){appearanceOutputError=ex.Message;}
                    appearanceOutputPatch=patch;appearanceOutputAssets=patch.generated;appearanceOutputValid=true;
                }
            }
            return appearanceOutputError;
        }
        Material AppearancePreview(bool canopy)
        {
            var recipe=GrassMaterialGUI.Recipe(AppearanceOwner).Get(canopy);
            var settings=RecipeSettings;
            // Preview() only consumes these switches. Painted stamps, planting
            // geometry and species data have no effect on the preview material.
            string key=canopy+"/"+JsonUtility.ToJson(recipe)+"/"+settings.useLightVolumes+"/"+settings.inheritGroundColor+
                "/"+settings.bakeWindExposure+"/"+settings.interactiveDeformation+"/"+settings.inheritSurfaceNormal;
            if(previewMaterial && previewKey==key)return previewMaterial;
            var fresh=GrassMaterialGUI.Preview(canopy,RecipeSettings);
            GrassMaterialGUI.Apply(recipe,fresh,RecipeSettings.inheritGroundColor);
            if(previewMaterial && previewMaterial.shader==fresh.shader)
            {
                previewMaterial.CopyPropertiesFromMaterial(fresh);DestroyImmediate(fresh);
            }
            else
            {
                if(materialEditor){DestroyImmediate(materialEditor);materialEditor=null;}
                if(previewMaterial)DestroyImmediate(previewMaterial);
                previewMaterial=fresh;
            }
            previewKey=key;return previewMaterial;
        }
        void Appearance()
        {
            if(HasBake && PendingSave && IsOpen)
            {
                string issue=CheckAppearanceOutput();
                if(issue!=null){EditorGUILayout.HelpBox(issue,MessageType.Warning);return;}
            }
            appearanceTarget=GUILayout.Toolbar(appearanceTarget,new[]{"Blades","Distant canopy"});
            bool canopy=appearanceTarget==1;
            var mats=InspectorMaterials(canopy);
            bool live=mats.Length>0;
            if(!live)
            {
                try{mats=new[]{AppearancePreview(canopy)};}
                catch(Exception ex){EditorGUILayout.HelpBox(ex.Message,MessageType.Warning);return;}
            }
            if(mats.Any(m=>m.shader!=mats[0].shader)){EditorGUILayout.HelpBox("These materials use different shaders. Select them individually on the Output tab.",MessageType.Warning);return;}
            EditorGUILayout.LabelField(live?$"{mats.Length} materials":"Preview only. Changes apply when you build.");
            UnityEditor.Editor.CreateCachedEditor(mats,typeof(MaterialEditor),ref materialEditor);
            EditorGUI.BeginChangeCheck();
            bool inheritGroundColor=live?Patch.bakedInheritGroundColor:RecipeSettings.inheritGroundColor;
            GrassMaterialGUI.Draw((MaterialEditor)materialEditor,MaterialEditor.GetMaterialProperties(mats),true,inheritGroundColor);
            if(EditorGUI.EndChangeCheck())
            {
                GrassMaterialGUI.SaveAppearance(AppearanceOwner,canopy,mats[0],inheritGroundColor:inheritGroundColor);
                serializedObject.Update();
            }
            if(canopy)
                if(GUILayout.Button(new GUIContent("Match blade settings","Copy wind direction, speed, frequency, distance transition, transmission and energy balance from the blades."),EditorStyles.miniButton))
                {
                    var blade=InspectorMaterials(false).FirstOrDefault();
                    bool temporary=!blade;
                    try
                    {
                        if(temporary){blade=GrassMaterialGUI.Preview(false,RecipeSettings);GrassMaterialGUI.Apply(GrassMaterialGUI.Recipe(AppearanceOwner).blades,blade,RecipeSettings.inheritGroundColor);}
                        Undo.RecordObjects(mats,"Match canopy blade settings");
                        foreach(var m in mats){m.SetVector("_WindDirection",blade.GetVector("_WindDirection"));foreach(var key in new[]{"_WindSpeed","_WindFrequency","_Transition"})m.SetFloat(key,blade.GetFloat(key));GrassMaterialGUI.CopyTransmission(blade,m);if(blade.HasProperty("_EnergyBalance") && m.HasProperty("_EnergyBalance")){m.SetFloat("_EnergyBalance",blade.GetFloat("_EnergyBalance"));if(blade.IsKeywordEnabled("WG_ENERGY_BALANCED"))m.EnableKeyword("WG_ENERGY_BALANCED");else m.DisableKeyword("WG_ENERGY_BALANCED");}if(live)EditorUtility.SetDirty(m);}
                        GrassMaterialGUI.SaveAppearance(AppearanceOwner,canopy,mats[0],inheritGroundColor:inheritGroundColor);serializedObject.Update();
                    }
                    finally{if(temporary && blade)DestroyImmediate(blade);}
                }
        }
    }
}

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
            Heading("Wind shelter");Field("bakeWindExposure","Shelter from obstacles","Bake directional wind exposure using explicitly selected static meshes.");
            // Keep references editable even if shelter is disabled, including missing objects.
            if(On("bakeWindExposure") || ResolvedObjects(true).Length>0)
            {
                Objects(true);EditorGUI.BeginChangeCheck();showBounds=EditorGUILayout.Toggle(Label("Show bounds in Scene view","Green bounds are planting meshes; orange bounds are shelter meshes."),showBounds);if(EditorGUI.EndChangeCheck())SceneView.RepaintAll();Field("windShelterDistance","Shelter distance (m)","Maximum upstream distance at which an obstacle reduces wind.");
                Field("windExposureCellSize","Sample spacing (m)","Smaller cells preserve thin obstacles but increase baking work.");
                Field("windSampleHeight","Sample height (m)","Height above a blade root at which shelter rays are evaluated.");
                Field("windShelterMinimum","Minimum exposure","Residual wind behind a nearby obstacle.");
            }
            Heading("Interaction");Field("interactiveDeformation","React to players and vehicles","Enable the optional shared deformation-field receiver. Requires the separate interaction sample/controller.");
            EditorGUILayout.LabelField("Wind speed, strength and direction can be adjusted in Appearance.",EditorStyles.wordWrappedMiniLabel);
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
                    try{appearanceOutputError=patch.OutputIsCurrent(patch.FindOutput())?null:"The scene contains an earlier bake. Rebuild before editing the current materials.";}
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
            if(mats.Any(m=>m.shader!=mats[0].shader)){EditorGUILayout.HelpBox("These materials use different shaders. Select them individually in Output.",MessageType.Warning);return;}
            EditorGUILayout.LabelField("Appearance",live?$"{mats.Length} materials":"Applied on build");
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
                if(GUILayout.Button(new GUIContent("Match blade settings","Copy wind direction, speed, frequency, transition fraction, transmission and energy balance from blade settings."),EditorStyles.miniButton))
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

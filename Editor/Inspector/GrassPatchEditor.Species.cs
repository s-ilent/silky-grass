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
        void Species()
        {
            var list=Settings.FindPropertyRelative("species");
            speciesIndex=Mathf.Clamp(speciesIndex,0,list.arraySize);
            Heading("Plant mixture");
            // Convert only when an author requests editing, not on every repaint or build.
            if(!RecipeSettings.independentSpeciesDensities)
            {
                EditorGUILayout.HelpBox("This recipe uses legacy relative weights. Convert to individual planting densities to edit species independently. Unfiltered mixtures retain their existing density; material-filtered species no longer redistribute unused density.",MessageType.Info);
                if(GUILayout.Button("Edit independent species densities"))
                {
                    serializedObject.ApplyModifiedProperties();Run(()=>{Undo.RecordObject(target,"Convert species densities");RecipeSettings.MakeSpeciesDensitiesIndependent();if(Authoring)GrassSceneAuthoring.Dirty(Authoring);else EditorUtility.SetDirty(target);});serializedObject.Update();GUIUtility.ExitGUI();
                }
            }
            EditorGUILayout.LabelField("Total candidate density",$"{RecipeSettings.TotalDensity:0.##} / m²");
            float weightSum=Mathf.Max(1e-8f,RecipeSettings.TotalWeight);
            for(int i=0;i<=list.arraySize;i++)
            {
                var entry=i==0?null:list.GetArrayElementAtIndex(i-1);
                var weight=i==0?Settings.FindPropertyRelative("defaultSpeciesWeight"):entry.FindPropertyRelative("weight");
                string name=i==0?"Default grass":entry.FindPropertyRelative("name").stringValue;
                float density=RecipeSettings.independentSpeciesDensities?weight.floatValue:RecipeSettings.density*weight.floatValue/weightSum;
                EditorGUILayout.BeginHorizontal(EditorStyles.helpBox);
                bool select=GUILayout.Toggle(speciesIndex==i,new GUIContent(string.IsNullOrEmpty(name)?"Unnamed species":name,"Select this species to edit and paint."),EditorStyles.miniButton);
                GUILayout.Label($"{density:0.##} / m²",EditorStyles.miniLabel,GUILayout.Width(90));
                EditorGUILayout.EndHorizontal();
                if(select && speciesIndex!=i){CancelBrushStroke();speciesIndex=i;serializedObject.ApplyModifiedProperties();Repaint();GUIUtility.ExitGUI();}
                if(speciesIndex==i)
                {
                    int tris=5;var visibility=GrassSpeciesVisibility.Full(RecipeSettings);
                    if(entry!=null)
                    {
                        var family=(GrassGeometryFamily)entry.FindPropertyRelative("geometry").enumValueIndex;
                        visibility=GrassSpeciesVisibility.Distances(RecipeSettings,family,entry.FindPropertyRelative("plantTemplate").objectReferenceValue as GrassPlantTemplate);
                        if(family==GrassGeometryFamily.Custom)
                        {
                            var template=entry.FindPropertyRelative("plantTemplate").objectReferenceValue as GrassPlantTemplate;
                            tris=template && template.lod0 && template.lod0.subMeshCount>0?(int)(template.lod0.GetIndexCount(0)/3):0;
                        }
                        else if(family!=GrassGeometryFamily.Ribbon)tris=GrassPlantGeometry.Get(family,0).indices.Count/3;
                    }
                    EditorGUILayout.LabelField("Near geometry (before thinning)",$"{density*tris:N0} tris/m²");
                    EditorGUILayout.LabelField(new GUIContent("LOD distances", "Near / middle / far. Automatic per-species distances based on plant geometry. Global maximum distances are in Rendering."),new GUIContent($"{visibility.x:0.#} / {visibility.y:0.#} / {visibility.z:0.#} m"));
                }
            }
            EditorGUILayout.BeginHorizontal();
            bool addSpecies=GUILayout.Button("Add species",EditorStyles.miniButton);
            bool removeSpecies;
            using(new EditorGUI.DisabledScope(speciesIndex==0))removeSpecies=GUILayout.Button("Remove",EditorStyles.miniButton);
            EditorGUILayout.EndHorizontal();
            if(addSpecies){Run(()=>AddSpecies(new GrassSpecies()));GUIUtility.ExitGUI();}
            if(removeSpecies){CancelBrushStroke();list.DeleteArrayElementAtIndex(speciesIndex-1);speciesIndex=Mathf.Max(0,speciesIndex-1);serializedObject.ApplyModifiedProperties();MarkAnalysisStale();InvalidateBrushPicker();GUIUtility.ExitGUI();}
            Rect presetRect=EditorGUILayout.GetControlRect();
            if(GUI.Button(presetRect,Label("Add built-in preset…","Choose a bundled grass species. Adds an independent editable copy without changing the existing mixture or density."),EditorStyles.miniButton))
            {
                var menu=new GenericMenu();
                foreach(var profile in GrassSpeciesLibrary.Profiles().Concat(GrassFlowerLibrary.Profiles()))
                {
                    var selected=profile;
                    menu.AddItem(new GUIContent(selected.name),false,()=>
                    {
                        if(!this || !target)return;
                        serializedObject.Update();Run(()=>AddSpecies(selected));Repaint();
                    });
                }
                menu.DropDown(presetRect);
            }
            Rect mixtureRect=EditorGUILayout.GetControlRect();
            if(GUI.Button(mixtureRect,Label("Replace with planting mixture…","Choose a curated mixture. Replaces species and their densities after confirmation; keeps placement, appearance and rendering settings."),EditorStyles.miniButton))
            {
                var menu=new GenericMenu();
                foreach(var mixture in GrassMixtureLibrary.Presets())
                {
                    var selected=mixture;
                    menu.AddItem(new GUIContent($"{selected.name} ({selected.Density}/m²)"),false,()=>
                    {
                        if(!this || !target)return;
                        if(!EditorUtility.DisplayDialog("Replace planting mixture?",$"Apply {selected.name} at {selected.Density} candidates/m²? This replaces the species list and its painting masks and densities. Other settings and the existing bake are preserved until you rebuild.","Replace mixture","Cancel"))return;
                        serializedObject.Update();Run(()=>ApplyMixture(selected));Repaint();
                    });
                }
                menu.DropDown(mixtureRect);
            }
            preset=(GrassSpeciesPreset)EditorGUILayout.ObjectField("Species preset",preset,typeof(GrassSpeciesPreset),false);
            using(new EditorGUI.DisabledScope(!preset))if(GUILayout.Button("Add copy of preset",EditorStyles.miniButton)){Run(()=>AddSpecies(preset.profile));GUIUtility.ExitGUI();}
            Heading(speciesIndex==0?"Default grass":"Species properties");
            if(speciesIndex==0)
            {
                Field("defaultSpeciesWeight",RecipeSettings.independentSpeciesDensities?"Density (plants/m²)":"Relative weight", "Zero disables default grass.");
                Field("heightMin","Minimum height (m)","Shortest blade in the default species.");Field("heightMax","Maximum height (m)","Tallest blade in the default species.");
                Field("widthMin","Minimum width (m)","Narrowest blade before LOD width compensation.");Field("widthMax","Maximum width (m)","Widest blade before LOD width compensation.");
                Field("defaultBladeDetail","Fine blade detail","Optional midrib, subtle side veins and edge contrast. Automatically filtered using local screen width; only resolved near ribbon blades. Zero disables the feature. Rebuild to apply.");
                Field("rootColor","Root colour","Default colour at the base before ground inheritance.");Field("tipColor","Tip colour","Default colour at the tip before ground inheritance.");
            }
            else if(speciesIndex<=list.arraySize)
                GrassSpeciesPresetEditor.DrawProfile(list.GetArrayElementAtIndex(speciesIndex-1),RecipeSettings.independentSpeciesDensities);
            EditorGUILayout.LabelField(RecipeSettings.independentSpeciesDensities?"Each species has its own density; adding flowers does not reduce grass density. Whole plants cost more geometry per root.":"Legacy weights divide the global density. Convert above before adding independent species.",EditorStyles.wordWrappedMiniLabel);
            DrawBrushControls();
        }
        void ApplyMixture(GrassMixtureLibrary.Mixture mixture)
        {
            CancelBrushStroke();Undo.RecordObject(target,"Replace planting mixture");
            GrassMixtureLibrary.Apply(RecipeSettings,mixture);
            speciesIndex=1;
            EditorUtility.SetDirty(target);if(Authoring)GrassSceneAuthoring.Dirty(Authoring);
        }
        void AddSpecies(GrassSpecies profile)
        {
            if(profile==null)throw new InvalidOperationException("The species preset has no profile.");
            var current=RecipeSettings.species??Array.Empty<GrassSpecies>();if(current.Length>=255)throw new InvalidOperationException("A patch supports at most 255 additional species.");
            CancelBrushStroke();Undo.RecordObject(target,"Add grass species");RecipeSettings.MakeSpeciesDensitiesIndependent();var clone=JsonUtility.FromJson<GrassSpecies>(JsonUtility.ToJson(profile));clone.plantTemplate=profile.plantTemplate;clone.weight=Mathf.Clamp(profile.weight*GrassSettings.DenseDensity,0,GrassSettings.DenseDensity);clone.paintFromEmpty=false;clone.paintStamps=Array.Empty<GrassPaintStamp>();RecipeSettings.species=current.Concat(new[]{clone}).ToArray();speciesIndex=RecipeSettings.species.Length;EditorUtility.SetDirty(target);if(Authoring)GrassSceneAuthoring.Dirty(Authoring);
        }
    }
}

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
        void Objects(bool shelter)
        {
            if(Authoring){SceneObjects(shelter);return;}
            var ids=shelter?Patch.shelterIds:Patch.surfaceIds;
            bool editable=string.IsNullOrEmpty(Patch.sceneGuid)||Patch.SceneIsOpen;
            using(new EditorGUI.DisabledScope(!editable))
            {
                for(int i=0;i<ids.Length;i++)
                {
                    var obj=GrassPatch.Resolve(ids[i]);
                    EditorGUILayout.BeginHorizontal();
                    EditorGUI.BeginChangeCheck();
                    var next=(GameObject)EditorGUILayout.ObjectField(obj,typeof(GameObject),true);
                    bool changed=EditorGUI.EndChangeCheck();
                    if(!obj)GUILayout.Label("Missing",EditorStyles.miniLabel,GUILayout.Width(45));
                    bool remove=GUILayout.Button(new GUIContent("−","Remove this reference. The object is not deleted."),EditorStyles.miniButton,GUILayout.Width(24));
                    EditorGUILayout.EndHorizontal();
                    if(changed||remove)
                    {
                        int index=i;Run(()=>{var list=ids.ToList();if(remove||!next)list.RemoveAt(index);else list[index]=GrassPatch.ObjectId(next);SetIds(list,shelter);});break;
                    }
                }
                EditorGUILayout.BeginHorizontal();
                var add=(GameObject)EditorGUILayout.ObjectField(new GUIContent("Add object","Drag a scene object here. Child meshes and terrains can be included."),null,typeof(GameObject),true);
                if(add)Run(()=>SetIds(ids.Concat(new[]{GrassPatch.ObjectId(add)}),shelter));
                EditorGUILayout.EndHorizontal();
                using(new EditorGUI.DisabledScope(!Selection.gameObjects.Any(g=>g&&g.scene.IsValid())))
                    if(GUILayout.Button(shelter?"Add selected occluders":"Add selected surfaces",EditorStyles.miniButton))
                        Run(()=>SetIds(ids.Concat(Selection.gameObjects.Where(g=>g.scene.IsValid()).Select(GrassPatch.ObjectId)),shelter));
            }
            if(ids.Length==0)EditorGUILayout.LabelField(shelter?"No wind occluders added.":"No planting surfaces added.",EditorStyles.miniLabel);
        }
        void SceneObjects(bool shelter)
        {
            var list=ResolvedObjects(shelter);
            using(new EditorGUI.DisabledScope(!IsOpen))
            {
                for(int i=0;i<list.Length;i++)
                {
                    EditorGUILayout.BeginHorizontal();EditorGUI.BeginChangeCheck();
                    var next=(GameObject)EditorGUILayout.ObjectField(list[i],typeof(GameObject),true);
                    bool changed=EditorGUI.EndChangeCheck();
                    if(!list[i])GUILayout.Label("Missing",EditorStyles.miniLabel,GUILayout.Width(45));
                    bool remove=GUILayout.Button(Label("−","Remove this reference. The object is not deleted."),EditorStyles.miniButton,GUILayout.Width(24));
                    EditorGUILayout.EndHorizontal();
                    if(changed||remove)
                    {
                        int index=i;Run(()=>{var copy=list.ToList();if(remove||!next)copy.RemoveAt(index);else copy[index]=next;GrassSceneAuthoring.SetObjects(Authoring,copy.ToArray(),shelter);});break;
                    }
                }
                var add=(GameObject)EditorGUILayout.ObjectField(Label("Add object","Choose or drag a scene object."),null,typeof(GameObject),true);
                if(add)Run(()=>GrassSceneAuthoring.SetObjects(Authoring,list.Concat(new[]{add}).Distinct().ToArray(),shelter));
                var selected=Selection.gameObjects.Where(g=>g && g.scene==Authoring.gameObject.scene && g!=Authoring.gameObject).ToArray();
                using(new EditorGUI.DisabledScope(selected.Length==0))if(GUILayout.Button(shelter?"Add selected occluders":"Add selected surfaces",EditorStyles.miniButton))
                    Run(()=>GrassSceneAuthoring.SetObjects(Authoring,list.Concat(selected).Distinct().ToArray(),shelter));
            }
            if(list.Length==0)EditorGUILayout.LabelField(shelter?"No wind occluders added.":"No planting surfaces added.",EditorStyles.miniLabel);
        }
        void SetIds(IEnumerable<string> ids,bool shelter)
        {
            var scene=SceneManager.GetActiveScene();if(string.IsNullOrEmpty(scene.path))throw new InvalidOperationException("Save the active scene first.");
            var guid=AssetDatabase.AssetPathToGUID(scene.path);
            if(!string.IsNullOrEmpty(Patch.sceneGuid)&&Patch.sceneGuid!=guid)throw new InvalidOperationException("Open the scene that owns this Grass Patch first.");
            Undo.RecordObject(Patch,shelter?"Edit wind occluders":"Edit planting surfaces");
            Patch.sceneGuid=guid;if(shelter)Patch.shelterIds=ids.Distinct().ToArray();else Patch.surfaceIds=ids.Distinct().ToArray();EditorUtility.SetDirty(Patch);
        }
        void Exclusions()
        {
            var list=ResolvedExclusions;
            void Set(GameObject[] values)
            {
                var scene=SceneManager.GetActiveScene();
                if(values.Any(g=>g && (g.scene!=scene || !GrassModelBlockers.IsSupported(g))))throw new InvalidOperationException("Choose static models or Box Collider objects from this scene as grass blockers.");
                if(Authoring)
                {
                    Undo.RecordObject(Authoring,"Edit grass blockers");Authoring.exclusions=values;GrassSceneAuthoring.Dirty(Authoring);
                }
                else
                {
                    var guid=AssetDatabase.AssetPathToGUID(scene.path);
                    if(string.IsNullOrEmpty(scene.path) || (!string.IsNullOrEmpty(Patch.sceneGuid)&&Patch.sceneGuid!=guid))throw new InvalidOperationException("Open and save the scene that owns this Grass Patch first.");
                    var ids=values.Select(GrassPatch.ObjectId).ToArray();
                    Undo.RecordObject(Patch,"Edit grass blockers");Patch.sceneGuid=guid;Patch.exclusionIds=ids;EditorUtility.SetDirty(Patch);
                }
                SceneView.RepaintAll();
            }
            // For standalone patches preserve unresolved IDs when editing another entry.
            void Edit(int index,GameObject next)
            {
                if(Authoring){var copy=list.ToList();if(next)copy[index]=next;else copy.RemoveAt(index);Set(copy.ToArray());return;}
                if(next && (!GrassModelBlockers.IsSupported(next) || next.scene!=SceneManager.GetActiveScene()))throw new InvalidOperationException("Choose a static model or Box Collider object in this scene as a grass blocker.");
                var ids=Patch.exclusionIds.ToList();if(next)ids[index]=GrassPatch.ObjectId(next);else ids.RemoveAt(index);
                Undo.RecordObject(Patch,"Edit grass blockers");Patch.exclusionIds=ids.ToArray();EditorUtility.SetDirty(Patch);SceneView.RepaintAll();
            }
            using(new EditorGUI.DisabledScope(!IsOpen && (Authoring || !string.IsNullOrEmpty(Patch.sceneGuid))))
            {
                for(int i=0;i<list.Length;i++)
                {
                    EditorGUILayout.BeginHorizontal();EditorGUI.BeginChangeCheck();
                    var next=(GameObject)EditorGUILayout.ObjectField(list[i],typeof(GameObject),true);bool changed=EditorGUI.EndChangeCheck();
                    if(!list[i])GUILayout.Label("Missing",EditorStyles.miniLabel,GUILayout.Width(45));
                    bool remove=GUILayout.Button(Label("−","Remove this reference. The object is not deleted."),EditorStyles.miniButton,GUILayout.Width(24));EditorGUILayout.EndHorizontal();
                    if(changed||remove){int index=i;Run(()=>Edit(index,remove?null:next));break;}
                }
                var add=(GameObject)EditorGUILayout.ObjectField(Label("Add blocker","Assign a static model or hierarchy to exclude its footprint, or an object with only a Box Collider to exclude its volume."),null,typeof(GameObject),true);
                if(add)Run(()=>{
                    if(Authoring){Set(list.Concat(new[]{add}).Distinct().ToArray());return;}
                    if(!GrassModelBlockers.IsSupported(add))throw new InvalidOperationException("Choose a static model or Box Collider object as a grass blocker.");
                    var id=GrassPatch.ObjectId(add);Undo.RecordObject(Patch,"Edit grass blockers");Patch.sceneGuid=AssetDatabase.AssetPathToGUID(add.scene.path);Patch.exclusionIds=Patch.exclusionIds.Concat(new[]{id}).Distinct().ToArray();EditorUtility.SetDirty(Patch);SceneView.RepaintAll();
                });
            }
        }
        void Placement()
        {
            EditorGUI.BeginChangeCheck();
            showPreview=EditorGUILayout.Toggle(Label("Planting preview","Show a temporary static preview of the planting in the Scene view. Large patches are sampled. Use Recheck sources to update it."),showPreview);
            if(EditorGUI.EndChangeCheck())
            {
                if(showPreview)RequestAnalysis();else ClearPlantingPreview();
                SceneView.RepaintAll();
            }
            Heading("Planting surfaces");Objects(false);
            EditorGUILayout.PropertyField(serializedObject.FindProperty("includeChildren"),Label("Include children","Also plant on meshes and terrains below the listed objects."));
            if(IsOpen)
            {
                RefreshSourceSummary();
                EditorGUILayout.LabelField("Mesh objects",sourceMeshCount.ToString());
                EditorGUILayout.LabelField("Terrain objects",sourceTerrainCount.ToString());
                if(sourceUnreadable)EditorGUILayout.HelpBox("Some meshes are not readable. Enable Read/Write in their model import settings before building.",MessageType.Warning);
            }
            EditorGUI.BeginChangeCheck();showBounds=EditorGUILayout.Toggle(Label("Show surface bounds","Outline planting meshes and terrain in the Scene view. Grass blockers are red; wind occluders appear on the Wind tab."),showBounds);if(EditorGUI.EndChangeCheck())SceneView.RepaintAll();
            Field("materialFilter","Material names","Plant only on materials whose names contain one of these comma-separated terms. Leave empty to use all materials.");
            if(IsOpen && sourceTerrainCount>0)
            {
                Field("terrainLayerFilter","Terrain layers","Comma-separated Terrain Layer names. Matching painted layer weights reduce grass density; leave empty to plant everywhere. Material names still apply to the Terrain material.");
                if(Settings.FindPropertyRelative("maskSource").enumValueIndex==(int)GrassMaskSource.VertexColors)EditorGUILayout.HelpBox("Terrain has no vertex colours. Use a texture mask or painted density instead.",MessageType.Warning);
            }
            Heading("Distribution");
            if(RecipeSettings.placementStorage!=GrassPlacementStorage.Auto)
                EditorGUILayout.HelpBox("Placement benchmark override: "+RecipeSettings.placementStorage+". Reset in Tools > Silky Grass > Benchmarks > Placement > Automatic.",MessageType.Info);
            if(RecipeSettings.independentSpeciesDensities)EditorGUILayout.LabelField("Total species density",$"{RecipeSettings.TotalDensity:0.##} / m² (edit in Species)");
            else Field("density","Density (roots/m²)","Total density before clumping. Convert it on the Species tab to set individual species densities.");
            if(GUILayout.Button(Label("Use dense grass defaults","Set the default grass density to 512 roots/m², blade width to 16–34 mm and density variation to 0.20. Other species and settings are unchanged. Rebuild to apply."),EditorStyles.miniButton))
            {
                Settings.FindPropertyRelative(RecipeSettings.independentSpeciesDensities?"defaultSpeciesWeight":"density").floatValue=GrassSettings.DenseDensity;
                Settings.FindPropertyRelative("widthMin").floatValue=GrassSettings.DenseWidthMin;
                Settings.FindPropertyRelative("widthMax").floatValue=GrassSettings.DenseWidthMax;
                Settings.FindPropertyRelative("clumpDensity").floatValue=GrassSettings.DenseClumpDensity;
            }
            EditorGUILayout.LabelField("Density and blade width determine coverage. Edit per-species widths on the Species tab.",EditorStyles.wordWrappedMiniLabel);
            Field("maxSlope","Maximum slope (°)","Skip surfaces steeper than this angle.");
            Field("rootOffset","Root offset (m)","Vertical offset for roots. A small negative value sinks them into the ground.");
            Field("seed","Random seed","Change the distribution without changing density or surfaces.");
            Heading("Placement mask");
            Field("maskSource","Mask source","Red controls density; green can also control blade height. Channels are read as linear values.");
            int mask=Settings.FindPropertyRelative("maskSource").enumValueIndex;
            using(new EditorGUI.DisabledScope(mask!=(int)GrassMaskSource.Texture))
            {
                Field("placementMask","Mask texture","Linear texture mapped with mesh UV0 or terrain XZ. Disable sRGB in the texture import settings.");
                Field("maskScale","Tiling","Tile the mask across mesh UV0 or terrain XZ.");
                Field("maskOffset","Offset","Shift the mask UV coordinates.");
            }
            using(new EditorGUI.DisabledScope(mask==(int)GrassMaskSource.None))
            {
                Field("maskHeight","Mask height","Use the green channel to scale blade height without changing density.");
                using(new EditorGUI.DisabledScope(!On("maskHeight")))Field("maskMinimumHeight","Minimum height scale","Height multiplier where green is 0. Green at 1 leaves height unchanged.");
            }
            DrawBrushControls();
            Heading("Grass blockers");Exclusions();
            Heading("Clumping");
            Field("clumpSize","Clump size (m)","Size of the clump pattern in world space.");
            Field("clumpDensity","Density variation","How much open space appears between clumps.");
            Field("clumpHeight","Height correlation","How closely neighbouring blade heights follow the clump pattern.");
            Field("clumpOrientation","Direction correlation","How closely neighbouring blade directions follow the clump pattern.");
            Heading("Ground inheritance");
            Field("inheritGroundColor","Inherit ground colour","Sample the ground material colour at each root.");
            if(On("inheritGroundColor"))
            {
                Field("sampleAlbedoTexture","Sample albedo texture","Sample the source albedo texture at each root using mesh UV0.");
                if(On("sampleAlbedoTexture"))
                {Field("albedoTextureProperty","Albedo property override","Leave empty to find the albedo texture automatically.");Field("surfaceTextureLimit","Sample texture limit (px)","Maximum size of the temporary texture used for sampling. The source texture is not changed.");}
            }
            Field("inheritSurfaceNormal","Inherit ground normal","Use the ground normal for more stable distant lighting.");
            Field("vertexColors","Vertex colours","Set whether source vertex colours store albedo, ambient occlusion or both.");
            if(Settings.FindPropertyRelative("vertexColors").enumValueIndex!=0)Field("vertexColorsAreSRGB","Vertex colours are sRGB","Treat vertex colours as sRGB when used as albedo.");
        }
    }
}

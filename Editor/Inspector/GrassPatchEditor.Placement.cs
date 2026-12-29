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
                    bool remove=GUILayout.Button(new GUIContent("−","Remove this reference; does not delete the scene object."),EditorStyles.miniButton,GUILayout.Width(24));
                    EditorGUILayout.EndHorizontal();
                    if(changed||remove)
                    {
                        int index=i;Run(()=>{var list=ids.ToList();if(remove||!next)list.RemoveAt(index);else list[index]=GrassPatch.ObjectId(next);SetIds(list,shelter);});break;
                    }
                }
                EditorGUILayout.BeginHorizontal();
                var add=(GameObject)EditorGUILayout.ObjectField(new GUIContent("Add object","Drag a scene object here; child meshes and terrains can be included."),null,typeof(GameObject),true);
                if(add)Run(()=>SetIds(ids.Concat(new[]{GrassPatch.ObjectId(add)}),shelter));
                EditorGUILayout.EndHorizontal();
                using(new EditorGUI.DisabledScope(!Selection.gameObjects.Any(g=>g&&g.scene.IsValid())))
                    if(GUILayout.Button(shelter?"Add selected occluders":"Add selected surfaces",EditorStyles.miniButton))
                        Run(()=>SetIds(ids.Concat(Selection.gameObjects.Where(g=>g.scene.IsValid()).Select(GrassPatch.ObjectId)),shelter));
            }
            if(ids.Length==0)EditorGUILayout.LabelField(shelter?"No shelter geometry added.":"No planting surfaces added.",EditorStyles.miniLabel);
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
                    bool remove=GUILayout.Button(Label("−","Remove this reference without deleting the object."),EditorStyles.miniButton,GUILayout.Width(24));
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
            if(list.Length==0)EditorGUILayout.LabelField(shelter?"No shelter geometry added.":"No planting surfaces added.",EditorStyles.miniLabel);
        }
        void SetIds(IEnumerable<string> ids,bool shelter)
        {
            var scene=SceneManager.GetActiveScene();if(string.IsNullOrEmpty(scene.path))throw new InvalidOperationException("Save the active scene first.");
            var guid=AssetDatabase.AssetPathToGUID(scene.path);
            if(!string.IsNullOrEmpty(Patch.sceneGuid)&&Patch.sceneGuid!=guid)throw new InvalidOperationException("Open the patch's scene first.");
            Undo.RecordObject(Patch,shelter?"Edit shelter geometry":"Edit planting surfaces");
            Patch.sceneGuid=guid;if(shelter)Patch.shelterIds=ids.Distinct().ToArray();else Patch.surfaceIds=ids.Distinct().ToArray();EditorUtility.SetDirty(Patch);
        }
        void Exclusions()
        {
            var list=ResolvedExclusions;
            void Set(GameObject[] values)
            {
                var scene=SceneManager.GetActiveScene();
                if(values.Any(g=>g && (g.scene!=scene || !GrassModelBlockers.IsSupported(g))))throw new InvalidOperationException("Choose static models or Box Collider objects in this scene.");
                if(Authoring)
                {
                    Undo.RecordObject(Authoring,"Edit grass exclusions");Authoring.exclusions=values;GrassSceneAuthoring.Dirty(Authoring);
                }
                else
                {
                    var guid=AssetDatabase.AssetPathToGUID(scene.path);
                    if(string.IsNullOrEmpty(scene.path) || (!string.IsNullOrEmpty(Patch.sceneGuid)&&Patch.sceneGuid!=guid))throw new InvalidOperationException("Open and save the patch's scene first.");
                    var ids=values.Select(GrassPatch.ObjectId).ToArray();
                    Undo.RecordObject(Patch,"Edit grass exclusions");Patch.sceneGuid=guid;Patch.exclusionIds=ids;EditorUtility.SetDirty(Patch);
                }
                SceneView.RepaintAll();
            }
            // For standalone patches preserve unresolved IDs when editing another entry.
            void Edit(int index,GameObject next)
            {
                if(Authoring){var copy=list.ToList();if(next)copy[index]=next;else copy.RemoveAt(index);Set(copy.ToArray());return;}
                if(next && (!GrassModelBlockers.IsSupported(next) || next.scene!=SceneManager.GetActiveScene()))throw new InvalidOperationException("Choose a static model or Box Collider object in this scene.");
                var ids=Patch.exclusionIds.ToList();if(next)ids[index]=GrassPatch.ObjectId(next);else ids.RemoveAt(index);
                Undo.RecordObject(Patch,"Edit grass exclusions");Patch.exclusionIds=ids.ToArray();EditorUtility.SetDirty(Patch);SceneView.RepaintAll();
            }
            using(new EditorGUI.DisabledScope(!IsOpen && (Authoring || !string.IsNullOrEmpty(Patch.sceneGuid))))
            {
                for(int i=0;i<list.Length;i++)
                {
                    EditorGUILayout.BeginHorizontal();EditorGUI.BeginChangeCheck();
                    var next=(GameObject)EditorGUILayout.ObjectField(list[i],typeof(GameObject),true);bool changed=EditorGUI.EndChangeCheck();
                    if(!list[i])GUILayout.Label("Missing",EditorStyles.miniLabel,GUILayout.Width(45));
                    bool remove=GUILayout.Button(Label("−","Remove the reference without deleting the volume."),EditorStyles.miniButton,GUILayout.Width(24));EditorGUILayout.EndHorizontal();
                    if(changed||remove){int index=i;Run(()=>Edit(index,remove?null:next));break;}
                }
                var add=(GameObject)EditorGUILayout.ObjectField(Label("Add blocker","Assign a static model or hierarchy to exclude its projected mesh footprint, or an object with only a Box Collider to exclude its volume. No physics required."),null,typeof(GameObject),true);
                if(add)Run(()=>{
                    if(Authoring){Set(list.Concat(new[]{add}).Distinct().ToArray());return;}
                    if(!GrassModelBlockers.IsSupported(add))throw new InvalidOperationException("Choose a static model or Box Collider object.");
                    var id=GrassPatch.ObjectId(add);Undo.RecordObject(Patch,"Edit grass exclusions");Patch.sceneGuid=AssetDatabase.AssetPathToGUID(add.scene.path);Patch.exclusionIds=Patch.exclusionIds.Concat(new[]{id}).Distinct().ToArray();EditorUtility.SetDirty(Patch);SceneView.RepaintAll();
                });
            }
        }
        void Placement()
        {
            EditorGUI.BeginChangeCheck();
            showPreview=EditorGUILayout.Toggle(Label("Planting preview","Show a temporary static blade preview in the Scene view. Large patches are sampled. Use Recheck sources to update after changes. Hide existing baked grass using Scene visibility to compare placement."),showPreview);
            if(EditorGUI.EndChangeCheck())
            {
                if(showPreview)RequestAnalysis();else ClearPlantingPreview();
                SceneView.RepaintAll();
            }
            Heading("Planting surfaces");Objects(false);
            EditorGUILayout.PropertyField(serializedObject.FindProperty("includeChildren"),Label("Include children","Plant on meshes and terrains below listed objects as well as the objects themselves."));
            if(IsOpen)
            {
                var filters=GrassPatch.Filters(ResolvedObjects(false),serializedObject.FindProperty("includeChildren").boolValue);
                var terrains=GrassPatch.Terrains(ResolvedObjects(false),IncludeChildren);
                EditorGUILayout.LabelField("Mesh objects",filters.Length.ToString());
                EditorGUILayout.LabelField("Terrain objects",terrains.Length.ToString());
                if(filters.Any(f=>!f.sharedMesh.isReadable))EditorGUILayout.HelpBox("Some meshes are not readable. Enable Read/Write in their model import settings before building.",MessageType.Warning);
            }
            EditorGUI.BeginChangeCheck();showBounds=EditorGUILayout.Toggle(Label("Show surface bounds","Outline planting mesh and terrain bounds in the Scene view; blocker bounds are red and wind occluders are shown on the Wind tab."),showBounds);if(EditorGUI.EndChangeCheck())SceneView.RepaintAll();
            Field("materialFilter","Material names","Only plant on materials whose names contain one of these comma-separated terms. Leave empty for all materials.");
            if(IsOpen && GrassPatch.Terrains(ResolvedObjects(false),IncludeChildren).Length>0)
            {
                Field("terrainLayerFilter","Terrain layers","Comma-separated Terrain Layer asset names. Matching painted layer weights thin terrain grass; empty plants everywhere. Material names still filter the terrain material template.");
                if(Settings.FindPropertyRelative("maskSource").enumValueIndex==(int)GrassMaskSource.VertexColors)EditorGUILayout.HelpBox("Terrain has no vertex colours. Use a texture mask or painted density instead.",MessageType.Warning);
            }
            Heading("Distribution");
            if(RecipeSettings.placementStorage!=GrassPlacementStorage.Auto)
                EditorGUILayout.HelpBox("Benchmark override: "+RecipeSettings.placementStorage+". Reset in Tools > Silky Grass > Benchmarks > Placement > Automatic.",MessageType.Info);
            if(RecipeSettings.independentSpeciesDensities)EditorGUILayout.LabelField("Total species density",$"{RecipeSettings.TotalDensity:0.##} / m² (edit in Species)");
            else Field("density","Density (blades/m²)","Legacy total density before clump thinning. Convert in Species to set independent densities.");
            if(GUILayout.Button(Label("Use dense grass defaults","Set density to 512, default blade width to 16–34 mm and density variation to 0.20. Other species and settings are unchanged. Rebuild to apply."),EditorStyles.miniButton))
            {
                Settings.FindPropertyRelative(RecipeSettings.independentSpeciesDensities?"defaultSpeciesWeight":"density").floatValue=GrassSettings.DenseDensity;
                Settings.FindPropertyRelative("widthMin").floatValue=GrassSettings.DenseWidthMin;
                Settings.FindPropertyRelative("widthMax").floatValue=GrassSettings.DenseWidthMax;
                Settings.FindPropertyRelative("clumpDensity").floatValue=GrassSettings.DenseClumpDensity;
            }
            EditorGUILayout.LabelField("Density and blade width determine coverage. Edit individual species widths in Species.",EditorStyles.wordWrappedMiniLabel);
            Field("maxSlope","Maximum slope (°)","Reject surfaces steeper than this angle from horizontal.");
            Field("rootOffset","Root offset (m)","Vertical displacement of roots. A small negative value sinks roots into the ground.");
            Field("seed","Random seed","Change the distribution while keeping the same density and surfaces.");
            Heading("Placement mask");
            Field("maskSource","Source","Red controls density; green optionally controls blade height. Values are linear. No runtime texture sampling.");
            int mask=Settings.FindPropertyRelative("maskSource").enumValueIndex;
            using(new EditorGUI.DisabledScope(mask!=(int)GrassMaskSource.Texture))
            {
                Field("placementMask","Mask texture","Linear data texture sampled using mesh UV0 or normalized terrain XZ. Disable sRGB in the texture importer. Read/Write is not required.");
                Field("maskScale","Tiling","Scale mesh UV0 or normalized terrain XZ coordinates before sampling the placement mask.");
                Field("maskOffset","Offset","Offset the scaled UV coordinates.");
            }
            using(new EditorGUI.DisabledScope(mask==(int)GrassMaskSource.None))
            {
                Field("maskHeight","Mask height","Use green to scale blade height independently of red density.");
                using(new EditorGUI.DisabledScope(!On("maskHeight")))Field("maskMinimumHeight","Minimum height scale","Height multiplier at green=0; green=1 leaves blade height unchanged.");
            }
            DrawBrushControls();
            Heading("Grass blockers");Exclusions();
            Heading("Clumping");
            Field("clumpSize","Clump size (m)","World-space scale of the continuous clump field.");
            Field("clumpDensity","Density variation","Controls how much open space appears between clumps.");
            Field("clumpHeight","Height correlation","Controls how closely neighbouring blade heights follow the clump field.");
            Field("clumpOrientation","Direction correlation","Controls how closely neighbouring blade directions follow the clump field.");
            Heading("Ground inheritance");
            Field("inheritGroundColor","Inherit ground colour","Sample source material colour at each root.");
            if(On("inheritGroundColor"))
            {
                Field("sampleAlbedoTexture","Sample albedo texture","Read UV0 and source albedo texture at each planting position.");
                if(On("sampleAlbedoTexture"))
                {Field("albedoTextureProperty","Albedo property override","Leave empty to detect _BaseMap or _MainTex automatically.");Field("surfaceTextureLimit","Sample texture limit (px)","Maximum dimension of the temporary source texture used for baking; source imports are unchanged.");}
            }
            Field("inheritSurfaceNormal","Inherit ground normal","Store the source surface normal for stable distant lighting.");
            Field("vertexColors","Vertex colours","Choose whether source vertex colours represent albedo, ambient occlusion or both.");
            if(Settings.FindPropertyRelative("vertexColors").enumValueIndex!=0)Field("vertexColorsAreSRGB","Vertex colours are sRGB","Convert authored sRGB vertex colours into the project's working colour space when used as albedo.");
        }
    }
}

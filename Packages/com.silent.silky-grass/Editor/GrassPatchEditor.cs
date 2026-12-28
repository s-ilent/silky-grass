using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object=UnityEngine.Object;

namespace SilkyGrass.Editor
{
    [CustomEditor(typeof(GrassPatch))]
    public partial class GrassPatchEditor : UnityEditor.Editor
    {
        static readonly string[] Tabs={"Placement","Species","Wind","Appearance","Rendering","Output"};
        int tab, speciesIndex, appearanceTarget;
        bool advancedRendering;
        bool showBounds, showPreview;
        GrassPlantingPreview plantingPreview;
        string plantingPreviewError;
        GrassSpeciesPreset preset;
        UnityEditor.Editor materialEditor;
        Material previewMaterial;
        string previewKey;
        string error;
        GrassSourceAnalysis analysis;
        GrassSettings analysisSettings;
        GrassSurfaceField.Plan analysisField;
        string analysisFieldError;
        string analysisError;
        bool analysisPending, analysisStale, analysisFromBake;

        SilkyGrassAuthoring Authoring => target as SilkyGrassAuthoring;
        GrassPatch Patch => Authoring ? GrassSceneAuthoring.OwnedPatch(Authoring) : target as GrassPatch;
        GrassSettings RecipeSettings => Authoring ? Authoring.settings : Patch.settings;
        bool IsOpen => Authoring ? GrassSceneAuthoring.IsActive(Authoring) : Patch.SceneIsOpen;
        GameObject[] ResolvedObjects(bool shelter) => Authoring ? GrassSceneAuthoring.Objects(Authoring,shelter) :
            (shelter?Patch.shelterIds:Patch.surfaceIds).Select(GrassPatch.Resolve).ToArray();
        GameObject[] ResolvedExclusions => Authoring ? Authoring.exclusions??Array.Empty<GameObject>() : (Patch.exclusionIds??Array.Empty<string>()).Select(GrassPatch.Resolve).ToArray();
        bool HasBake => Patch && Patch.HasBake;
        bool IncludeChildren => Authoring ? Authoring.includeChildren : Patch.includeChildren;
        string BuildBlocker => Authoring ? GrassSceneAuthoring.BuildBlocker(Authoring) :
            !Patch.SceneIsOpen ? "Open the patch's saved scene to build." : Patch.surfaceIds.Length==0 ? "Add a planting surface to build." :
            Patch.surfaceIds.Any(id=>!GrassPatch.Resolve(id)) ? "Replace or remove missing surface references." : null;
        SerializedProperty Settings => serializedObject.FindProperty("settings");
        protected void OnEnable()
        {
            SceneView.duringSceneGui+=DrawSceneBounds;
            TerrainCallbacks.heightmapChanged+=TerrainHeightChanged;
            TerrainCallbacks.textureChanged+=TerrainTextureChanged;
            EditorApplication.hierarchyChanged+=MarkAnalysisStale;
            EditorApplication.projectChanged+=MarkAnalysisStale;
            Undo.undoRedoPerformed+=MarkAnalysisStale;
            ObjectChangeEvents.changesPublished+=SourcesEdited;
            EditorApplication.update+=UpdateAnalysis;
            EditorApplication.playModeStateChanged+=PreviewPlayModeChanged;
            AssemblyReloadEvents.beforeAssemblyReload+=ClearPlantingPreview;
            AssemblyReloadEvents.beforeAssemblyReload+=StopBrush;
        }
        protected void OnDisable()
        {
            SceneView.duringSceneGui-=DrawSceneBounds;
            TerrainCallbacks.heightmapChanged-=TerrainHeightChanged;
            TerrainCallbacks.textureChanged-=TerrainTextureChanged;
            EditorApplication.hierarchyChanged-=MarkAnalysisStale;
            EditorApplication.projectChanged-=MarkAnalysisStale;
            Undo.undoRedoPerformed-=MarkAnalysisStale;
            ObjectChangeEvents.changesPublished-=SourcesEdited;
            EditorApplication.update-=UpdateAnalysis;
            EditorApplication.playModeStateChanged-=PreviewPlayModeChanged;
            AssemblyReloadEvents.beforeAssemblyReload-=ClearPlantingPreview;
            AssemblyReloadEvents.beforeAssemblyReload-=StopBrush;
            StopBrush();
            ClearPlantingPreview();
            if(materialEditor)DestroyImmediate(materialEditor);if(previewMaterial)DestroyImmediate(previewMaterial);SceneView.RepaintAll();
        }
        void ClearPlantingPreview()
        {
            if(plantingPreview!=null){plantingPreview.Dispose();plantingPreview=null;SceneView.RepaintAll();}
        }
        void PreviewPlayModeChanged(PlayModeStateChange state)
        {
            StopBrush();
            showPreview=false;ClearPlantingPreview();
        }
        void TerrainHeightChanged(Terrain t,RectInt region,bool synched){if(target && t)MarkAnalysisStale();}
        void TerrainTextureChanged(Terrain t,string textureName,RectInt region,bool synched)=>TerrainHeightChanged(t,region,synched);
        void SourcesEdited(ref ObjectChangeEventStream stream)=>MarkAnalysisStale();
        // Event callbacks are deliberately O(1). Never traverse sources, invalidate the
        // brush BVH, rebuild preview geometry, or repaint from a change notification.
        void MarkAnalysisStale(){analysisStale=true;}
        void RequestAnalysis(){analysisPending=true;Repaint();}
        void UpdateAnalysis()
        {
            if(!analysisPending || !target ||
                EditorApplication.isCompiling || EditorApplication.isUpdating || EditorApplication.isPlayingOrWillChangePlaymode ||
                EditorGUIUtility.editingTextField || GUIUtility.hotControl!=0 || brushControl!=0)return;
            analysisPending=false;analysisStale=false;analysisFromBake=false;analysis=null;analysisSettings=null;analysisField=null;analysisFieldError=null;analysisError=null;plantingPreviewError=null;
            InvalidateBrushPicker();
            ClearPlantingPreview();
            if(!Authoring && Patch.SceneManaged){return;}
            if(IsOpen)
            {
                try
                {
                    var surfaces=ResolvedObjects(false);
                    if(surfaces.Any(g=>!g))throw new InvalidOperationException("Replace missing planting surfaces.");
                    var s=JsonUtility.FromJson<GrassSettings>(JsonUtility.ToJson(RecipeSettings));
                    s.windOccluders=s.bakeWindExposure?ResolvedObjects(true):Array.Empty<GameObject>();
                    if(s.windOccluders.Any(g=>!g))throw new InvalidOperationException("Replace missing wind occluders.");
                    GrassCustomPlants.CopyReferences(RecipeSettings,s);s.placementMask=RecipeSettings.placementMask;s.exclusionVolumes=ResolvedExclusions;
                    var filters=GrassPatch.Filters(surfaces,IncludeChildren);
                    var terrains=GrassPatch.Terrains(surfaces,IncludeChildren);
                    analysis=GrassSourceAnalysis.Capture(filters,s,terrains);
                    analysisSettings=s;
                    if(GrassSurfaceField.Requested(s,analysis))
                    {
                        try{analysisField=GrassSurfaceField.MakePlan(s,analysis);}
                        catch(Exception ex){analysisFieldError=ex.Message;}
                    }
                    if(showPreview)
                    {
                        try{plantingPreview=new GrassPlantingPreview(filters,s,analysis,terrains);}
                        catch(Exception ex){plantingPreviewError=ex.Message;}
                        SceneView.RepaintAll();
                    }
                }
                catch(Exception ex){analysisError=ex.Message;}
            }
            Repaint();
        }
        void DrawSceneBounds(SceneView view)
        {
            if(!target||!IsOpen||EditorApplication.isPlayingOrWillChangePlaymode)return;
            DrawBrush(view);
            if(Event.current.type!=EventType.Repaint)return;
            if(showPreview && !analysisPending)plantingPreview?.Draw();
            if(!showBounds)return;
            var old=Handles.color;
            try
            {
                Handles.color=new Color(.35f,.85f,.4f,.85f);
                foreach(var f in GrassPatch.Filters(ResolvedObjects(false),IncludeChildren))
                {var r=f.GetComponent<Renderer>();if(r)Handles.DrawWireCube(r.bounds.center,r.bounds.size);}
                foreach(var t in GrassPatch.Terrains(ResolvedObjects(false),IncludeChildren))
                {var size=t.terrainData.size;Handles.DrawWireCube(t.GetPosition()+size*.5f,size);}
                if(tab==0)
                {
                    Handles.color=new Color(.95f,.35f,.25f,.9f);
                    foreach(var go in ResolvedExclusions.Where(g=>g))
                    {
                        var models=GrassModelBlockers.Filters(go);
                        if(models.Length>0)foreach(var f in models){var r=f.GetComponent<MeshRenderer>();Handles.DrawWireCube(r.bounds.center,r.bounds.size);}
                        else foreach(var box in go.GetComponents<BoxCollider>())
                            using(new Handles.DrawingScope(box.transform.localToWorldMatrix))Handles.DrawWireCube(box.center,box.size);
                    }
                }
                if(tab==2&&RecipeSettings.bakeWindExposure)
                {
                    Handles.color=new Color(1,.65f,.22f,.85f);
                    foreach(var g in ResolvedObjects(true).Where(g=>g))
                        foreach(var r in g.GetComponentsInChildren<MeshRenderer>(false))Handles.DrawWireCube(r.bounds.center,r.bounds.size);
                }
            }
            finally{Handles.color=old;}
        }
        static GUIContent Label(string label,string tip)=>new GUIContent(label,tip);
        static void Heading(string name){EditorGUILayout.Space(9);EditorGUILayout.LabelField(name,EditorStyles.boldLabel);}
        void Field(string field,string label,string tip){var p=Settings.FindPropertyRelative(field);if(p!=null)EditorGUILayout.PropertyField(p,Label(label,tip));}
        bool On(string field)=>Settings.FindPropertyRelative(field).boolValue;
        void Run(Action action,bool invalidatePicker=true,bool seedBuild=false)
        {
            bool succeeded=false;
            try{serializedObject.ApplyModifiedProperties();action();error=null;serializedObject.Update();succeeded=true;}
            catch(OperationCanceledException){error=null;serializedObject.Update();}
            catch(ArgumentException ex){error=ex.Message;serializedObject.Update();}
            catch(InvalidOperationException ex){error=ex.Message;serializedObject.Update();}
            catch(Exception ex){error=ex.Message;Debug.LogException(ex);serializedObject.Update();}
            finally
            {
                if(succeeded && seedBuild && Patch && Patch.lastBuildAnalysis!=null)
                {
                    analysis=Patch.lastBuildAnalysis;analysisSettings=Patch.lastBuildSettings;analysisField=Patch.lastBuildField;
                    analysisPending=false;analysisStale=false;analysisFromBake=true;
                    analysisError=null;analysisFieldError=null;plantingPreviewError=null;
                    // A preview belongs to its previous sampling operation. Recheck
                    // explicitly if another preview is needed after building.
                    ClearPlantingPreview();
                }
                else MarkAnalysisStale();
                if(invalidatePicker)InvalidateBrushPicker();
            }
        }
        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            if(!Authoring && Patch.SceneManaged)
            {
                EditorGUILayout.LabelField("Generated Grass Data",EditorStyles.boldLabel);
                EditorGUILayout.LabelField("Settings are saved on the scene component.",EditorStyles.wordWrappedLabel);
                var owner=Patch.SceneOwner;
                using(new EditorGUI.DisabledScope(!owner))if(GUILayout.Button("Select grass system"))Selection.activeGameObject=owner.gameObject;
                if(!owner)EditorGUILayout.LabelField("Open the owning scene to edit this grass system.",EditorStyles.wordWrappedMiniLabel);
                Output();return;
            }
            EditorGUILayout.LabelField(Authoring?"Grass System":"Grass Patch",EditorStyles.boldLabel);
            var path=Authoring?Authoring.gameObject.scene.path:Patch.ScenePath;
            EditorGUILayout.LabelField("Scene",string.IsNullOrEmpty(path)?"Not saved":System.IO.Path.GetFileNameWithoutExtension(path));
            // Fixed header layout. Inserting a HelpBox above editable IMGUI controls when
            // a property changes can move the controls between input and repaint events.
            bool hasBake=HasBake;
            bool settingsChanged=hasBake && (Authoring?GrassSceneAuthoring.SettingsChanged(Authoring,Patch):Patch.SettingsChanged);
            string blocker=BuildBlocker;
            bool legacy=hasBake && string.IsNullOrEmpty(Patch.bakedSourceFingerprint);
            bool sourcesChanged=hasBake && !analysisPending && !analysisStale && analysis!=null && !legacy && analysis.fingerprint!=Patch.bakedSourceFingerprint;
            string status=blocker!=null?"Cannot build":!hasBake?"Not built":settingsChanged||sourcesChanged||legacy?"Rebuild needed":analysisPending?"Checking sources":Patch.PendingSceneSave?"Save scene":"Built";
            string statusTip=blocker??(!hasBake?"Build to generate grass from the current planting recipe.":settingsChanged?"Placement settings changed. Rebuild to update the grass.":legacy?"This bake predates source tracking. Rebuild once to establish a baseline.":sourcesChanged?"Planting geometry, ground appearance, placement masks, exclusions or wind shelter changed. Rebuild to update the grass.":analysisPending?"Checking source changes.":Patch.PendingSceneSave?"Save the scene to release previous grass data.":analysis==null||analysisStale?analysisError??"Grass is built. Sources have not been rechecked since the last change notification; use Recheck sources in Placement to verify them.":"The current planting recipe and generated data.");
            EditorGUILayout.LabelField("Last bake",hasBake?$"{((FieldBake||TriangleBake)?"~":"")}{Patch.rootCount:N0} blades · {Patch.rendererCount:N0} renderers":"Not built");
            EditorGUILayout.LabelField(new GUIContent("Status",statusTip),new GUIContent(status,statusTip));
            EditorGUILayout.Space(10);
            using(new EditorGUI.DisabledScope(blocker!=null))
                if(GUILayout.Button(new GUIContent(hasBake?"Rebuild Grass":"Build Grass",blocker??"Build the current planting recipe."),GUILayout.Height(27)))
                {
                    if(!hasBake || EditorUtility.DisplayDialog("Rebuild grass?","Replace this system’s generated meshes, materials and scene hierarchy. The planting surfaces are unchanged. Save the scene afterwards to remove the previous bake. Rebuilding is not an Undo operation. Do not reuse generated sub-assets elsewhere.","Rebuild","Cancel"))
                    {
                        Run(()=>{try{Action<string,float> progress=(message,fraction)=>{if(EditorUtility.DisplayCancelableProgressBar("Build "+target.name,message,fraction))throw new OperationCanceledException();};if(Authoring)GrassSceneAuthoring.Build(Authoring,progress);else Patch.Build(progress);}finally{EditorUtility.ClearProgressBar();}},seedBuild:true);
                        GUIUtility.ExitGUI();
                    }
                }
            EditorGUILayout.Space(5);
            // Two rows fit Unity's narrow default inspector without a horizontal scroll or truncated labels.
            int nextTab=GUILayout.SelectionGrid(tab,Tabs,3,EditorStyles.miniButton);
            if(nextTab!=tab){CancelBrushStroke();tab=nextTab;}
            if(tab!=0 && tab!=1 && brushMode!=0)StopBrush();
            EditorGUILayout.Space(6);
            switch(tab){case 0:Placement();break;case 1:Species();break;case 2:Wind();break;case 3:Appearance();break;case 4:Rendering();break;case 5:Output();break;}
            if(serializedObject.ApplyModifiedProperties()){error=null;MarkAnalysisStale();InvalidateBrushPicker();}
            if(tab==0)DrawEstimate();
            if(tab==0)DrawPreviewStatus();
            // Variable-height notices are below the editable controls, never above them.
            if(blocker!=null)EditorGUILayout.HelpBox(blocker,MessageType.Info);
            if(Patch && Patch.PendingSceneSave && tab!=5)EditorGUILayout.HelpBox(Patch.cleanupNote??"Previous grass data is retained until the scene is saved and reference checks pass.",MessageType.Info);
            if(Authoring && Authoring.outputAsset && !Patch)
                EditorGUILayout.HelpBox("The saved grass data link needs verification. Build will try to recover this system’s existing data before asking for a new asset. Data owned by another system is protected.",MessageType.Info);
            if(!string.IsNullOrEmpty(error))EditorGUILayout.HelpBox(error,MessageType.Error);
        }

        void DrawPreviewStatus()
        {
            if(!showPreview)return;
            string status=analysisPending?"Updating…":plantingPreview==null?"Not sampled":
                $"{plantingPreview.Count:N0} roots · {plantingPreview.DensityScale:P1} density"+(analysisStale?" (stale)":"");
            if(!analysisPending && plantingPreview!=null && plantingPreview.CandidatesVisited>=SilkyGrassBaker.PreviewCandidateLimit)status+=" (capped)";
            EditorGUILayout.LabelField(Label("Preview","Static sampled geometry; final wind, lighting, LOD and shading are not simulated."),new GUIContent(status));
            if(!analysisStale && analysis!=null && (GrassSurfaceField.Requested(RecipeSettings,analysis)||RecipeSettings.placementStorage==GrassPlacementStorage.TriangleRecords))EditorGUILayout.LabelField("Preview is a reduced-density sample; procedural root positions may differ from the preview.",EditorStyles.wordWrappedMiniLabel);
            if(!analysisPending && !string.IsNullOrEmpty(plantingPreviewError))EditorGUILayout.HelpBox(plantingPreviewError,MessageType.Warning);
            if(HasBake)EditorGUILayout.LabelField("Hide the existing grass using Scene visibility to compare the preview.",EditorStyles.wordWrappedMiniLabel);
        }
        bool TriangleBake=>Patch && (Patch.generated??Array.Empty<UnityEngine.Object>()).OfType<Material>().Any(GrassTrianglePlacement.IsMaterial);
        bool FieldBake=>Patch && (Patch.generated??Array.Empty<UnityEngine.Object>()).OfType<Material>().Any(GrassSurfaceField.IsMaterial);
        void DrawEstimate()
        {
            Heading("Estimated build");
            bool ready=!analysisPending && analysis!=null && analysisSettings!=null;
            string unavailable=analysisPending?"Checking…":"Not checked";
            EditorGUILayout.LabelField("Estimate status",analysisPending?"Checking…":!ready?"Not checked":analysisStale?"Stale — recheck":analysisFromBake?"Last build":"Last check");
            EditorGUILayout.LabelField(Label("Eligible surface area","World-space triangle area after material, slope and species filtering."),new GUIContent(ready?$"{analysis.area:N1} m²":unavailable));
            EditorGUILayout.LabelField(Label("Candidate roots","Expected count before stochastic rounding and clump thinning, terrain layer thinning, masks and exclusions; not a hard upper bound."),new GUIContent(ready?$"{analysis.candidates:N0}":unavailable));
            var field=ready?analysisField:null;
            string fieldError=ready && !analysisStale?analysisFieldError:null;
            bool requested=ready && GrassSurfaceField.Requested(analysisSettings,analysis);
            bool triangles=ready && (analysisSettings.placementStorage==GrassPlacementStorage.TriangleRecords || (analysisSettings.placementStorage==GrassPlacementStorage.Auto && GrassSurfaceField.Unsupported(analysisSettings)!=null && GrassTrianglePlacement.Unsupported(analysisSettings)==null) || (analysisFromBake && TriangleBake));
            EditorGUILayout.LabelField(Label("Estimated placement","Automatic placement prefers surface fields and uses triangle records for overlapping layers. Legacy roots are retained for unsupported features. Benchmark overrides are available in Tools > Silky Grass > Benchmarks."),new GUIContent(!ready?unavailable:triangles?"Triangle records":field!=null?"Surface field":requested?"Procedural (plan pending)":"Explicit roots"));
            if(field!=null)
            {
                EditorGUILayout.LabelField(Label("Field samples","Surface texels, not individual grass roots. Empty samples also occupy storage."),new GUIContent($"{field.width:N0} × {field.height:N0} · {field.resolution:0.###} m"));
                EditorGUILayout.LabelField(Label("Uncompacted field estimate","Base texture estimate before constant-channel/mixture compaction and BC colour compression; excludes species paint, lightmap references, geometry, materials and CPU copies. Actual texture payload is reported by the baker."),new GUIContent($"{field.Bytes(analysisSettings)/1048576.0:N2} MiB"));
                EditorGUILayout.LabelField(Label("Reference camera slots","Reference single-mixture lattice across all distance bands; compact fields may use fixed local windows. Actual mixed-species slots depend on material eligibility and species weights."),new GUIContent($"{field.Slots:N0}"));
                EditorGUILayout.HelpBox("Procedural field: roots are reconstructed on demand. Placement edges and masks are sampled at the field spacing. Automatic placement can use triangle records for stacked surfaces.",MessageType.Info);
            }
            else if(triangles || requested)
            {
                EditorGUILayout.LabelField("Placement payload","Calculated during build");
                if(fieldError!=null)EditorGUILayout.HelpBox(fieldError,MessageType.Warning);
            }
            else
            {
                EditorGUILayout.LabelField(Label("Placement payload","Unpadded explicit root and attribute texture bytes before thinning. Actual storage depends on accepted roots. Excludes block headers, lookup tables, meshes, materials and CPU copies."),new GUIContent(ready?$"{analysis.placementBytes/1048576.0:N2} MiB":unavailable));
                if(fieldError!=null)EditorGUILayout.HelpBox(fieldError,MessageType.Warning);
                if(ready && !analysisStale && !requested && analysis.ExceedsCandidateBudget(analysisSettings))EditorGUILayout.HelpBox("The explicit-root path may exceed its limit. Disable legacy-only features or reset a placement benchmark override.",MessageType.Warning);
            }
            using(new EditorGUI.DisabledScope(analysisPending || !IsOpen))
                if(GUILayout.Button(Label("Recheck sources","Explicitly recalculate the estimate, source fingerprint and enabled planting preview. This can take time on large landscapes."),EditorStyles.miniButton))RequestAnalysis();
            if(!analysisPending && !string.IsNullOrEmpty(analysisError))EditorGUILayout.HelpBox(analysisError,MessageType.Warning);
        }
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
        Material AppearancePreview(bool canopy)
        {
            var recipe=GrassMaterialGUI.Recipe(AppearanceOwner).Get(canopy);
            string key=canopy+"/"+JsonUtility.ToJson(recipe)+"/"+JsonUtility.ToJson(RecipeSettings);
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
            if(HasBake && Patch.PendingSceneSave && IsOpen)
            {
                try{if(!Patch.OutputIsCurrent(Patch.FindOutput())){EditorGUILayout.HelpBox("The scene contains an earlier bake. Rebuild before editing the current materials.",MessageType.Warning);return;}}
                catch(Exception ex){EditorGUILayout.HelpBox(ex.Message,MessageType.Warning);return;}
            }
            appearanceTarget=GUILayout.Toolbar(appearanceTarget,new[]{"Blades","Distant canopy"});
            bool canopy=appearanceTarget==1;
            var mats=HasBake?Patch.Materials(canopy):Array.Empty<Material>();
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
                if(GUILayout.Button(new GUIContent("Match blade settings","Copy wind direction, speed, frequency, transition fraction and transmission from blade settings."),EditorStyles.miniButton))
                {
                    var blade=HasBake?Patch.Materials(false).FirstOrDefault():null;
                    bool temporary=!blade;
                    try
                    {
                        if(temporary){blade=GrassMaterialGUI.Preview(false,RecipeSettings);GrassMaterialGUI.Apply(GrassMaterialGUI.Recipe(AppearanceOwner).blades,blade,RecipeSettings.inheritGroundColor);}
                        Undo.RecordObjects(mats,"Match canopy blade settings");
                        foreach(var m in mats){m.SetVector("_WindDirection",blade.GetVector("_WindDirection"));foreach(var key in new[]{"_WindSpeed","_WindFrequency","_Transition"})m.SetFloat(key,blade.GetFloat(key));GrassMaterialGUI.CopyTransmission(blade,m);if(live)EditorUtility.SetDirty(m);}
                        GrassMaterialGUI.SaveAppearance(AppearanceOwner,canopy,mats[0],inheritGroundColor:inheritGroundColor);serializedObject.Update();
                    }
                    finally{if(temporary && blade)DestroyImmediate(blade);}
                }
        }
        internal static string BackendLabel(GrassBackend modes)
        {
            switch(modes)
            {
                case GrassBackend.Camera:return "Camera (recommended)";
                case GrassBackend.Native:return "Native instancing";
                case GrassBackend.Regional:return "Regional carriers";
                case GrassBackend.Baked:return "Baked geometry";
            }
            if(modes==0 || (modes&~GrassBackend.All)!=0)return "Invalid selection";
            return "Comparison ("+new[]{GrassBackend.Camera,GrassBackend.Native,GrassBackend.Regional,GrassBackend.Baked}.Count(mode=>(modes&mode)!=0)+" backends)";
        }
        void Rendering()
        {
            var backend=Settings.FindPropertyRelative("backends");
            EditorGUILayout.LabelField(Label("Renderer","Camera is recommended based on desktop benchmarks. Other backends are available under Advanced. This is independent of camera-relative projection in Appearance."),new GUIContent(BackendLabel((GrassBackend)backend.intValue)));
            Field("castShadows","Cast realtime shadows","Render the deformed grass into realtime light shadow maps. Disable to avoid additional shadow-map rendering work; the shader retains its camera depth pass.");
            Field("useLightVolumes","Receive Light Volumes","Use the optional VRC Light Volumes 3.x receiver shaders. Install that package first.");
            Heading("Visibility distances");
            Field("nearDistance","Detailed blades (m)","Distance at which full-detail blades transition to simpler geometry.");
            Field("midDistance","Simplified blades (m)","Distance at which simplified blades transition to sparse triangles.");
            Field("farDistance","Grass distance (m)","Outer individual-blade distance; determines the camera lookup coverage.");
            EditorGUILayout.Space(8);
            // The disclosure is inspector state only; opening it never modifies the recipe.
            advancedRendering=EditorGUILayout.Foldout(advancedRendering,On("aggregateLOD")?"Advanced (canopy enabled)":"Advanced",true);
            if(!advancedRendering)return;
            Heading("Renderer comparison");
            var modes=new[]{(int)GrassBackend.Camera,(int)GrassBackend.Native,(int)GrassBackend.Regional,(int)GrassBackend.Baked,(int)GrassBackend.All};
            int selected=Array.IndexOf(modes,backend.intValue);if(selected<0)selected=4;
            int choice=EditorGUILayout.Popup(Label("Rendering method","Camera is the measured desktop default. Comparison builds several groups from identical roots; only the first starts enabled."),selected,new[]{"Camera (recommended)","Native instancing","Regional carriers","Baked geometry","Compare backends"}.Select(x=>new GUIContent(x)).ToArray());
            if(choice!=selected)backend.intValue=modes[choice];
            if(choice==4)Field("backends","Comparison modes","Choose which backends to build for benchmarking. Use one renderer for shipping.");
            Heading("Distant canopy");
            Field("aggregateLOD","Enable canopy (experimental)","Build an optional opaque approximation of dense grass beyond individual blades. Off by default.");
            using(new EditorGUI.DisabledScope(!On("aggregateLOD")))
            {
                Field("aggregateDistance","Canopy distance (m)","Outer visibility distance for the distant canopy.");Field("aggregateCellSize","Footprint size (m)","Maximum spatial cell size used to group roots within each source triangle.");
                Field("aggregateMinDensity","Minimum density (blades/m²)","Do not form a canopy from sparse patches below this density.");Field("aggregateMinRoots","Minimum roots","Reject groups containing fewer roots than this.");Field("aggregateHeight","Canopy height fraction","Canopy apex height relative to mean blade height.");
            }
            Heading("Allocation");
            Field("tileSize","Block width (m)","Horizontal root partition size; smaller blocks improve spatial rejection but add metadata.");Field("verticalSlice","Block height (m)","Vertical root partition size.");Field("cameraCellSize","Camera grid spacing (m)","Size of the offline camera lookup cells.");Field("capacity","Roots per block","Maximum number of roots in a block, power of two from 16 to 1024.");Field("regionTiles","Region width (blocks)","Maximum horizontal region size for regional and baked rendering.");
            Field("compactRoots","Compact root texture","Use one RGBA16 UNorm root record when supported.");Field("packAttributes","Pack attributes","Combine compatible root attributes into fewer texture fetches.");Field("specializeDataFormats","Specialise packed formats","Compile out unsupported legacy format paths for compatible materials.");Field("compactCameraLists","Compact camera lists","Share identical lookup lists and inline singleton blocks.");Field("splitPartialBlocks","Split partial blocks","Allow smaller carrier capacity classes for sparsely occupied blocks.");Field("adaptiveCarrierCapacity","Adaptive carrier sizing","Fit carriers to root occupancy independently at each LOD.");Field("tightCarrierBounds","Tight carrier bounds","Calculate conservative bounds for each draw rather than the whole region.");Field("partitionRegionalViews","Subdivide regional views","Split regional carriers when estimated frustum rejection improves.");Field("spatialLODOrder","Spatial LOD ordering","Distribute retained roots spatially when reducing density at distance.");
            Field("maxBlades","Maximum explicit roots","Safety limit on accepted explicit roots after thinning. Auto prefers procedural fields when compatible; fields have separate sample and camera-slot limits.");Field("maxLookupEntries","Maximum lookup entries","Safety limit on camera lookup allocation.");
        }
        void Output()
        {
            Heading("Generated assets");
            if(Authoring)
            {
                using(new EditorGUI.DisabledScope(true))EditorGUILayout.ObjectField("Grass data",Patch,typeof(GrassPatch),false);
                if(Patch && GUILayout.Button("Show grass data in Project"))EditorGUIUtility.PingObject(Patch);
            }
            if(Patch && Patch.PendingSceneSave)
            {
                EditorGUILayout.HelpBox(Patch.cleanupNote??"Previous data is retained until the scene is saved and reference checks pass.",MessageType.Info);
                using(new EditorGUI.DisabledScope(!Patch.SceneIsOpen || SceneManager.GetActiveScene().isDirty))
                    if(GUILayout.Button("Check previous data"))Run(()=>Patch.RetireAfterSceneSave(SceneManager.GetActiveScene()));
            }
            if(!HasBake){EditorGUILayout.LabelField("Nothing built yet.");return;}
            EditorGUILayout.LabelField("Built placement",TriangleBake?"Triangle records":FieldBake?"Surface field":"Explicit roots");
            EditorGUILayout.LabelField(TriangleBake?"Triangle records":FieldBake?"Occupied field samples":"Blocks",Patch.blockCount.ToString("N0"));
            EditorGUILayout.LabelField("Meshes",Patch.generated.OfType<Mesh>().Count().ToString("N0"));
            EditorGUILayout.LabelField("Textures",Patch.generated.OfType<Texture2D>().Count().ToString("N0"));
            EditorGUILayout.LabelField("Materials",Patch.generated.OfType<Material>().Count().ToString("N0"));
            if(GUILayout.Button("Select grass in scene"))Run(()=>{var go=Patch.FindOutput();if(!go)throw new InvalidOperationException("Generated grass not found. Rebuild to recreate it.");Selection.activeGameObject=go;EditorGUIUtility.PingObject(go);});
            if(GUILayout.Button("Select blade materials"))Selection.objects=Patch.Materials(false);
            using(new EditorGUI.DisabledScope(Patch.Materials(true).Length==0))if(GUILayout.Button("Select canopy materials"))Selection.objects=Patch.Materials(true);
            EditorGUILayout.LabelField("Generated data is stored inside this patch. Save the scene after rebuilding or removing grass to release previous data.",EditorStyles.wordWrappedLabel);
            if(Authoring || !Patch.SceneManaged)
            {
                using(new EditorGUI.DisabledScope(!IsOpen))
                    if(GUILayout.Button(new GUIContent("Remove Grass","Remove the generated hierarchy, retaining the planting recipe. Old resources are released after scene save if unreferenced.")))
                        if(EditorUtility.DisplayDialog("Remove grass?","Remove generated grass and materials, keeping the planting and appearance settings and source objects. Save the scene to release unused resources. This is not an Undo operation; discarding scene changes restores the saved output.","Remove Grass","Cancel"))Run(()=>Patch.RemoveGrass());
            }
        }
    }
    [CustomEditor(typeof(SilkyGrassAuthoring))]
    public sealed class GrassSystemEditor : GrassPatchEditor { }
    [CustomEditor(typeof(GrassSpeciesPreset))]
    public sealed class GrassSpeciesPresetEditor : UnityEditor.Editor
    {
        internal static void DrawProfile(SerializedProperty p,bool independent=false)
        {
            void Draw(string field,string label,string tip)=>EditorGUILayout.PropertyField(p.FindPropertyRelative(field),new GUIContent(label,tip));
            Draw("name","Name","Name displayed in the patch's species list.");Draw("geometry","Geometry","Blade or whole-plant shape. Width is the overall spread for whole plants.");
            if(p.FindPropertyRelative("geometry").enumValueIndex==(int)GrassGeometryFamily.Custom)
            {
                Draw("plantTemplate","Plant template","Assign a custom opaque mesh template.");
                var template=p.FindPropertyRelative("plantTemplate");
                if(!template.objectReferenceValue && GUILayout.Button("Create plant template…",EditorStyles.miniButton))
                {
                    string path=EditorUtility.SaveFilePanelInProject("Create plant template","Plant Template","asset","Choose a project asset location.");
                    if(!string.IsNullOrEmpty(path))
                    {
                        var asset=ScriptableObject.CreateInstance<GrassPlantTemplate>();AssetDatabase.CreateAsset(asset,path);template.objectReferenceValue=asset;EditorGUIUtility.PingObject(asset);
                    }
                }
                if(template.objectReferenceValue is GrassPlantTemplate assetWithMesh && assetWithMesh.lod0 && assetWithMesh.lod0.isReadable && GUILayout.Button("Use mesh dimensions",EditorStyles.miniButton))
                {
                    float h=0,r=0;foreach(var v in assetWithMesh.lod0.vertices){h=Mathf.Max(h,v.y);r=Mathf.Max(r,new Vector2(v.x,v.z).magnitude);}
                    p.FindPropertyRelative("heightMin").floatValue=p.FindPropertyRelative("heightMax").floatValue=h;
                    p.FindPropertyRelative("widthMin").floatValue=p.FindPropertyRelative("widthMax").floatValue=2*r;
                }
            }
            Draw("materialFilter","Material names","Comma-separated source material name fragments; empty means eligible everywhere.");Draw("weight",independent?"Density (plants/m²)":"Relative weight",independent?"Candidate plants per square metre; zero disables this species.":"Share of eligible candidate roots.");Draw("heightMin","Minimum height (m)","Shortest blade of this species.");Draw("heightMax","Maximum height (m)","Tallest blade of this species.");Draw("widthMin","Minimum width (m)","Narrowest blade before compensation.");Draw("widthMax","Maximum width (m)","Widest blade before compensation.");Draw("bend","Natural lean","Baseline bend of a blade at rest.");Draw("windResponse","Wind response","Multiplier for wind deformation.");Draw("rootColor","Root colour","Tint at the blade base.");Draw("tipColor","Tip colour","Tint at the blade tip.");using(new EditorGUI.DisabledScope(p.FindPropertyRelative("geometry").enumValueIndex!=3 && p.FindPropertyRelative("geometry").enumValueIndex!=4))Draw("bloomColor","Flower / seed colour","Colour of petals or seed heads, independent of leaf pigment.");
        }
        public override void OnInspectorGUI(){serializedObject.Update();DrawProfile(serializedObject.FindProperty("profile"));serializedObject.ApplyModifiedProperties();}
    }
    internal static class GrassPatchCommands
    {
        [MenuItem("Tools/Silky Grass/Create Patch from Selection",false,0)]
        [MenuItem("GameObject/Silky Grass/Create Patch from Selection",false,30)]
        static void Create()
        {
            try
            {
                var selection=Selection.gameObjects.Where(g=>g.scene.IsValid()).ToArray();
                if(string.IsNullOrEmpty(SceneManager.GetActiveScene().path))throw new InvalidOperationException("Save the scene first, then create a grass patch.");
                string name=selection.Length==1?selection[0].name+" Grass":"Grass Patch";
                string path=EditorUtility.SaveFilePanelInProject("Create Grass Patch",name,"asset","Choose where to save the editable grass patch.");if(string.IsNullOrEmpty(path))return;
                if(AssetDatabase.LoadMainAssetAtPath(path))throw new InvalidOperationException("Choose a new asset name, or select the existing patch to edit it.");
                var patch=GrassPatch.Create(path,selection);Selection.activeObject=patch;EditorGUIUtility.PingObject(patch);
            }
            catch(Exception ex){EditorUtility.DisplayDialog("Silky Grass",ex.Message,"OK");}
        }
        [MenuItem("GameObject/Silky Grass/Edit Grass Patch",false,31)]
        [MenuItem("Tools/Silky Grass/Edit Selected Grass Patch",false,1)]
        static void Edit()
        {
            var patches=Selection.gameObjects.SelectMany(go=>go.GetComponentsInChildren<MeshFilter>(true)).Select(f=>AssetDatabase.GetAssetPath(f.sharedMesh)).Distinct().Select(AssetDatabase.LoadMainAssetAtPath).OfType<GrassPatch>().ToArray();
            if(patches.Length==1)
            {
                var owner=patches[0].SceneOwner;
                if(owner){Selection.activeGameObject=owner.gameObject;EditorGUIUtility.PingObject(owner.gameObject);}
                else{Selection.activeObject=patches[0];EditorGUIUtility.PingObject(patches[0]);}
            }
            else EditorUtility.DisplayDialog("Silky Grass","Select a generated grass root or one of its mesh objects.","OK");
        }
    }
}

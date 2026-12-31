using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using Unity.Profiling;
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
        GrassPatch ResolvePatch() => Authoring ? (GrassSceneAuthoring.PlayMode?
            GrassSceneAuthoring.PreviewPatch(Authoring):GrassSceneAuthoring.OwnedPatch(Authoring)) : target as GrassPatch;
        // Passive GUI events reuse ownership until an actual change. Commands
        // and input events still resolve ownership against the current scene.
        bool drawingInspector,guiOpen,ownershipValid;
        GrassPatch guiPatch,ownedSnapshot;
        Object ownedLink;
        string ownedScenePath;
        int ownedSceneHandle;
        GrassPatch Patch => drawingInspector ? guiPatch : ResolvePatch();
        static bool PassiveGuiEvent(EventType type) =>
            type==EventType.Layout || type==EventType.Repaint || type==EventType.MouseMove;
        GrassPatch ResolveInspectorPatch()
        {
            if(!Authoring)return target as GrassPatch;
            var scene=Authoring.gameObject.scene;
            var link=Authoring.outputAsset;
            if(!ownershipValid || ownedLink!=link || ownedSceneHandle!=scene.handle ||
                ownedScenePath!=scene.path || !PassiveGuiEvent(Event.current.type))
            {
                ownedSnapshot=ResolvePatch();
                ownedLink=link;ownedScenePath=scene.path;ownedSceneHandle=scene.handle;
                ownershipValid=true;
            }
            return ownedSnapshot;
        }
        static readonly ProfilerMarker inspectorMarker = new ProfilerMarker("Silky Grass.Inspector.GUI");
        static readonly ProfilerMarker ownershipMarker = new ProfilerMarker("Silky Grass.Inspector.Ownership");
        static readonly ProfilerMarker sceneToolsMarker = new ProfilerMarker("Silky Grass.SceneTools");

        const double InspectorRefreshInterval = .5;
        static readonly ProfilerMarker statusMarker = new ProfilerMarker("Silky Grass.Inspector.Status");
        static readonly ProfilerMarker sourceSummaryMarker = new ProfilerMarker("Silky Grass.Inspector.SourceSummary");
        bool statusDirty=true, statusValid, cachedSettingsChanged;
        GrassPatch statusPatch;
        bool statusHasBake;
        string cachedBlocker;
        double nextStatusRefresh;
        bool summaryDirty=true, summaryValid;
        double nextSummaryRefresh;
        int sourceMeshCount, sourceTerrainCount;
        bool sourceUnreadable;
        bool generatedValid,generatedHasBake,generatedPendingSave;
        GrassPatch generatedPatch;
        Object[] generatedAssets,retiredAssets;
        int generatedMeshCount,generatedTextureCount,generatedMaterialCount;
        Material[] generatedBlades=Array.Empty<Material>(),generatedCanopy=Array.Empty<Material>();
        bool generatedField,generatedTriangles;
        void RefreshGeneratedSnapshot()
        {
            var patch=Patch;
            var assets=patch?patch.generated:null;
            var retired=patch?patch.retired:null;
            if(generatedValid && generatedPatch==patch &&
                ReferenceEquals(generatedAssets,assets) && ReferenceEquals(retiredAssets,retired))return;
            generatedPatch=patch;generatedAssets=assets;retiredAssets=retired;
            generatedHasBake=false;generatedPendingSave=false;
            generatedMeshCount=generatedTextureCount=generatedMaterialCount=0;
            generatedField=generatedTriangles=false;
            var blades=new List<Material>();
            var canopy=new List<Material>();
            foreach(var asset in assets??Array.Empty<Object>())
            {
                if(!asset)continue;
                generatedHasBake=true;
                if(asset is Mesh)generatedMeshCount++;
                else if(asset is Texture2D)generatedTextureCount++;
                else if(asset is Material material)
                {
                    if(material==patch.fieldCache?.prototype)continue;
                    generatedMaterialCount++;
                    if(!material.shader)continue;
                    if(material.shader.name.IndexOf("Aggregate",StringComparison.Ordinal)>=0)canopy.Add(material);
                    else blades.Add(material);
                    generatedField|=GrassSurfaceField.IsMaterial(material);
                    generatedTriangles|=GrassTrianglePlacement.IsMaterial(material);
                }
            }
            if(retired!=null)foreach(var asset in retired)if(asset){generatedPendingSave=true;break;}
            generatedBlades=blades.ToArray();generatedCanopy=canopy.ToArray();
            generatedValid=true;
        }
        Material[] InspectorMaterials(bool canopy)
        {
            RefreshGeneratedSnapshot();
            return canopy?generatedCanopy:generatedBlades;
        }
        bool PendingSave
        {
            get{RefreshGeneratedSnapshot();return generatedPendingSave;}
        }
        // Expensive recipe serialization, asset/material enumeration and source
        // hierarchy counts are display snapshots, not build validation.
        void RefreshInspectorStatus(bool hasBake)
        {
            double now=EditorApplication.timeSinceStartup;
            if(statusValid && statusPatch==Patch && statusHasBake==hasBake &&
                (!statusDirty || now<nextStatusRefresh))return;
            using(statusMarker.Auto())
            {
                statusPatch=Patch;statusHasBake=hasBake;
                bool dataOnly=!Authoring && Patch && Patch.SceneManaged;
                cachedSettingsChanged=!dataOnly && hasBake && (Authoring?GrassSceneAuthoring.SettingsChanged(Authoring,Patch):Patch.SettingsChanged);
                cachedBlocker=dataOnly?null:BuildBlocker;
                statusDirty=false;statusValid=true;nextStatusRefresh=now+InspectorRefreshInterval;
            }
        }
        void RefreshSourceSummary()
        {
            double now=EditorApplication.timeSinceStartup;
            if(summaryValid && (!summaryDirty || now<nextSummaryRefresh))return;
            using(sourceSummaryMarker.Auto())
            {
                var surfaces=ResolvedObjects(false);
                var filters=GrassPatch.Filters(surfaces,IncludeChildren);
                sourceMeshCount=filters.Length;
                sourceTerrainCount=GrassPatch.Terrains(surfaces,IncludeChildren).Length;
                sourceUnreadable=filters.Any(f=>!f.sharedMesh.isReadable);
                summaryDirty=false;summaryValid=true;nextSummaryRefresh=now+InspectorRefreshInterval;
            }
        }
        void InvalidateInspectorSnapshots(bool immediate=false)
        {
            statusDirty=true;summaryDirty=true;
            ownershipValid=false;generatedValid=false;appearanceOutputValid=false;boundsDirty=true;
            if(immediate){statusValid=false;summaryValid=false;}
        }
        GrassSettings RecipeSettings => Authoring ? Authoring.settings : Patch.settings;
        bool ResolveIsOpen() => !GrassSceneAuthoring.PlayMode && (Authoring ? GrassSceneAuthoring.IsActive(Authoring) : Patch && Patch.SceneIsOpen);
        bool IsOpen => drawingInspector ? guiOpen : ResolveIsOpen();
        GameObject[] ResolvedObjects(bool shelter) => Authoring ? GrassSceneAuthoring.Objects(Authoring,shelter) :
            (shelter?Patch.shelterIds:Patch.surfaceIds).Select(GrassPatch.Resolve).ToArray();
        GameObject[] ResolvedExclusions => Authoring ? Authoring.exclusions??Array.Empty<GameObject>() : (Patch.exclusionIds??Array.Empty<string>()).Select(GrassPatch.Resolve).ToArray();
        bool HasBake
        {
            get{RefreshGeneratedSnapshot();return generatedHasBake;}
        }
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
            UnityEditor.SceneManagement.EditorSceneManager.activeSceneChangedInEditMode+=InspectorActiveSceneChanged;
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
            UnityEditor.SceneManagement.EditorSceneManager.activeSceneChangedInEditMode-=InspectorActiveSceneChanged;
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
            InvalidateInspectorSnapshots(true);
        }
        void InspectorActiveSceneChanged(Scene before,Scene after){MarkAnalysisStale();InvalidateInspectorSnapshots(true);}
        void TerrainHeightChanged(Terrain t,RectInt region,bool synched){if(target && t)MarkAnalysisStale();}
        void TerrainTextureChanged(Terrain t,string textureName,RectInt region,bool synched)=>TerrainHeightChanged(t,region,synched);
        void SourcesEdited(ref ObjectChangeEventStream stream)=>MarkAnalysisStale();
        // Event callbacks are deliberately O(1). Never traverse sources, invalidate the
        // brush BVH, rebuild preview geometry, or repaint from a change notification.
        void MarkAnalysisStale(){analysisStale=true;InvalidateInspectorSnapshots();}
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
            // An idle Inspector must not do Scene view work on hover, layout,
            // picking or repaint. Only explicitly enabled authoring tools need it.
            if(brushMode==0 && !showPreview && !showBounds)return;
            if(!target||!IsOpen||EditorApplication.isPlayingOrWillChangePlaymode)return;
            using(sceneToolsMarker.Auto())DrawActiveSceneTools(view);
        }
        bool boundsDirty=true;
        int boundsTab=-1;
        readonly List<Renderer> plantingBounds=new List<Renderer>();
        readonly List<Terrain> terrainBounds=new List<Terrain>();
        readonly List<Renderer> blockerBounds=new List<Renderer>();
        readonly List<BoxCollider> boxBounds=new List<BoxCollider>();
        readonly List<Renderer> shelterBounds=new List<Renderer>();
        void RefreshBoundsTargets()
        {
            if(!boundsDirty && boundsTab==tab)return;
            plantingBounds.Clear();terrainBounds.Clear();blockerBounds.Clear();boxBounds.Clear();shelterBounds.Clear();
            var surfaces=ResolvedObjects(false);
            foreach(var filter in GrassPatch.Filters(surfaces,IncludeChildren))
                if(filter.TryGetComponent<Renderer>(out var renderer))plantingBounds.Add(renderer);
            terrainBounds.AddRange(GrassPatch.Terrains(surfaces,IncludeChildren));
            if(tab==0)
                foreach(var go in ResolvedExclusions.Where(g=>g))
                {
                    var models=GrassModelBlockers.Filters(go);
                    if(models.Length>0)
                    {
                        foreach(var filter in models)
                            if(filter.TryGetComponent<MeshRenderer>(out var blocker))blockerBounds.Add(blocker);
                    }
                    else boxBounds.AddRange(go.GetComponents<BoxCollider>());
                }
            if(tab==2 && RecipeSettings.bakeWindExposure)
                foreach(var go in ResolvedObjects(true).Where(g=>g))
                    shelterBounds.AddRange(go.GetComponentsInChildren<MeshRenderer>(false));
            boundsDirty=false;boundsTab=tab;
        }
        static void DrawRendererBounds(List<Renderer> renderers)
        {
            foreach(var renderer in renderers)if(renderer)
            {
                var bounds=renderer.bounds;
                Handles.DrawWireCube(bounds.center,bounds.size);
            }
        }
        void DrawActiveSceneTools(SceneView view)
        {
            if(brushMode!=0)DrawBrush(view);
            if(Event.current.type!=EventType.Repaint)return;
            if(showPreview && !analysisPending)plantingPreview?.Draw();
            if(!showBounds)return;
            RefreshBoundsTargets();
            var old=Handles.color;
            try
            {
                Handles.color=new Color(.35f,.85f,.4f,.85f);
                DrawRendererBounds(plantingBounds);
                foreach(var terrain in terrainBounds)if(terrain && terrain.terrainData)
                {
                    var size=terrain.terrainData.size;
                    Handles.DrawWireCube(terrain.GetPosition()+size*.5f,size);
                }
                if(tab==0)
                {
                    Handles.color=new Color(.95f,.35f,.25f,.9f);
                    DrawRendererBounds(blockerBounds);
                    foreach(var box in boxBounds)if(box)
                        using(new Handles.DrawingScope(box.transform.localToWorldMatrix))Handles.DrawWireCube(box.center,box.size);
                }
                if(tab==2)
                {
                    Handles.color=new Color(1,.65f,.22f,.85f);
                    DrawRendererBounds(shelterBounds);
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
                if(drawingInspector)guiPatch=ResolvePatch();
                InvalidateInspectorSnapshots(true);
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
            using(inspectorMarker.Auto())
            {
                using(ownershipMarker.Auto())guiPatch=ResolveInspectorPatch();
                drawingInspector=true;
                try
                {
                    guiOpen=ResolveIsOpen();
                    DrawInspector();
                }
                finally{drawingInspector=false;guiPatch=null;}
            }
        }
        void DrawInspector()
        {
            serializedObject.Update();
            if(GrassSceneAuthoring.PlayMode){DrawPlayModeInspector();return;}
            if(!Authoring && Patch.SceneManaged)
            {
                EditorGUILayout.LabelField("Generated Grass Data",EditorStyles.boldLabel);
                EditorGUILayout.LabelField("Settings are saved on the scene component.",EditorStyles.wordWrappedLabel);
                var owner=Patch.SceneOwner;
                using(new EditorGUI.DisabledScope(!owner))if(GUILayout.Button("Select grass system"))Selection.activeGameObject=owner.gameObject;
                if(!owner)EditorGUILayout.LabelField("Open the owning scene to edit this grass system.",EditorStyles.wordWrappedMiniLabel);
                RefreshInspectorStatus(HasBake);
                Output();return;
            }
            EditorGUILayout.LabelField(Authoring?"Grass System":"Grass Patch",EditorStyles.boldLabel);
            var path=Authoring?Authoring.gameObject.scene.path:Patch.ScenePath;
            EditorGUILayout.LabelField("Scene",string.IsNullOrEmpty(path)?"Not saved":System.IO.Path.GetFileNameWithoutExtension(path));
            // Fixed header layout. Inserting a HelpBox above editable IMGUI controls when
            // a property changes can move the controls between input and repaint events.
            bool hasBake=HasBake;
            RefreshInspectorStatus(hasBake);
            bool settingsChanged=hasBake && cachedSettingsChanged;
            string blocker=cachedBlocker;
            bool legacy=hasBake && string.IsNullOrEmpty(Patch.bakedSourceFingerprint);
            bool sourcesChanged=hasBake && !analysisPending && !analysisStale && analysis!=null && !legacy && analysis.fingerprint!=Patch.bakedSourceFingerprint;
            string status=blocker!=null?"Cannot build":!hasBake?"Not built":settingsChanged||sourcesChanged||legacy?"Rebuild needed":analysisPending?"Checking sources":PendingSave?"Save scene":"Built";
            string statusTip=blocker??(!hasBake?"Build to generate grass from the current planting recipe.":settingsChanged?"Placement settings changed. Rebuild to update the grass.":legacy?"This bake predates source tracking. Rebuild once to establish a baseline.":sourcesChanged?"Planting geometry, ground appearance, placement masks, exclusions or wind shelter changed. Rebuild to update the grass.":analysisPending?"Checking source changes.":PendingSave?"Save the scene to release previous grass data.":analysis==null||analysisStale?analysisError??"Grass is built. Sources have not been rechecked since the last change notification; use Recheck sources in Placement to verify them.":"The current planting recipe and generated data.");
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
            using(new EditorGUI.DisabledScope(!hasBake || !IsOpen))
            {
                EditorGUILayout.BeginHorizontal();
                bool hide=GUILayout.Button(Label("Hide built grass","Hide generated grass in the Scene view only. Does not change the scene, materials or uploaded world."),EditorStyles.miniButtonLeft);
                bool show=GUILayout.Button(Label("Show built grass","Restore generated grass in the Scene view."),EditorStyles.miniButtonRight);
                EditorGUILayout.EndHorizontal();
                if(hide || show)SetBuiltGrassVisibility(hide);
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
            if(Patch && PendingSave && tab!=5)EditorGUILayout.HelpBox(Patch.cleanupNote??"Previous grass data is retained until the scene is saved and reference checks pass.",MessageType.Info);
            if(Authoring && Authoring.outputAsset && !Patch)
                EditorGUILayout.HelpBox("The saved grass data link needs verification. Build will try to recover this system’s existing data before asking for a new asset. Data owned by another system is protected.",MessageType.Info);
            if(!string.IsNullOrEmpty(error))EditorGUILayout.HelpBox(error,MessageType.Error);
        }

        // Only live appearance is meaningful without an Edit Mode bake.
        // Bypass source IDs, fingerprint/status refresh and scene authoring UI.
        void DrawPlayModeInspector()
        {
            EditorGUILayout.LabelField(Authoring?"Grass System":"Grass Patch",EditorStyles.boldLabel);
            if(!EditorApplication.isPlaying)
            {
                EditorGUILayout.LabelField("Switching Play Mode…",EditorStyles.wordWrappedMiniLabel);
                return;
            }
            if(!Authoring && Patch && Patch.SceneManaged)
            {
                EditorGUILayout.HelpBox("Select the scene's Grass System to adjust its live appearance.",MessageType.Info);
                return;
            }
            if(!HasBake)
            {
                EditorGUILayout.HelpBox("No linked current grass output to tune. Exit Play Mode to build or repair the grass.",MessageType.Info);
                return;
            }
            EditorGUILayout.LabelField("Live appearance",EditorStyles.boldLabel);
            Appearance();
            EditorGUILayout.HelpBox("Build and placement editing are unavailable in Play Mode. Live material changes can persist on generated assets; scene recipe changes are not saved.",MessageType.Info);
        }

        void SetBuiltGrassVisibility(bool hide)
        {
            try
            {
                // Only explicit user actions locate the generated hierarchy.
                var patch=ResolvePatch();
                if(!patch || !IsOpen)throw new InvalidOperationException("Open the owning scene first.");
                var output=patch.FindOutput();
                if(!output)throw new InvalidOperationException("Generated grass not found. Rebuild to recreate it.");
                GrassScenePicking.SetOutputVisibility(output,hide);
                error=null;
            }
            catch(Exception ex){error=ex.Message;}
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
        bool TriangleBake{get{RefreshGeneratedSnapshot();return generatedTriangles;}}
        bool FieldBake{get{RefreshGeneratedSnapshot();return generatedField;}}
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
            if(p.FindPropertyRelative("geometry").enumValueIndex==(int)GrassGeometryFamily.Ribbon)
                Draw("bladeDetail","Fine blade detail","Subtle midrib, side veins and edge contrast on resolved near ribbon blades. Automatically filtered by local screen width. Zero disables it; rebuild to apply.");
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

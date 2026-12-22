using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object=UnityEngine.Object;

namespace WorldGrass.Editor
{
    [CustomEditor(typeof(GrassPatch))]
    public sealed class GrassPatchEditor : UnityEditor.Editor
    {
        static readonly string[] Tabs={"Placement","Species","Wind","Appearance","Rendering","Output"};
        int tab, speciesIndex, appearanceTarget, materialTab, renderingTab;
        bool showBounds;
        GrassSpeciesPreset preset;
        UnityEditor.Editor materialEditor;
        string error;
        GrassPatch Patch => (GrassPatch)target;
        SerializedProperty Settings => serializedObject.FindProperty("settings");
        void OnEnable(){SceneView.duringSceneGui+=DrawSceneBounds;}
        void OnDisable(){SceneView.duringSceneGui-=DrawSceneBounds;if(materialEditor)DestroyImmediate(materialEditor);SceneView.RepaintAll();}
        void DrawSceneBounds(SceneView view)
        {
            if(!showBounds||!Patch||!Patch.SceneIsOpen||Event.current.type!=EventType.Repaint)return;
            var old=Handles.color;
            try
            {
                Handles.color=new Color(.35f,.85f,.4f,.85f);
                foreach(var f in GrassPatch.Filters(Patch.surfaceIds.Select(GrassPatch.Resolve),Patch.includeChildren))
                {var r=f.GetComponent<Renderer>();if(r)Handles.DrawWireCube(r.bounds.center,r.bounds.size);}
                if(tab==2&&Patch.settings.bakeWindExposure)
                {
                    Handles.color=new Color(1,.65f,.22f,.85f);
                    foreach(var g in Patch.shelterIds.Select(GrassPatch.Resolve).Where(g=>g))
                        foreach(var r in g.GetComponentsInChildren<MeshRenderer>(false))Handles.DrawWireCube(r.bounds.center,r.bounds.size);
                }
            }
            finally{Handles.color=old;}
        }
        static GUIContent Label(string label,string tip)=>new GUIContent(label,tip);
        static void Heading(string name){EditorGUILayout.Space(9);EditorGUILayout.LabelField(name,EditorStyles.boldLabel);}
        void Field(string field,string label,string tip){var p=Settings.FindPropertyRelative(field);if(p!=null)EditorGUILayout.PropertyField(p,Label(label,tip));}
        bool On(string field)=>Settings.FindPropertyRelative(field).boolValue;
        void Run(Action action)
        {
            try{serializedObject.ApplyModifiedProperties();action();error=null;serializedObject.Update();}
            catch(OperationCanceledException){error=null;serializedObject.Update();}
            catch(Exception ex){error=ex.Message;Debug.LogException(ex);}
        }
        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            EditorGUILayout.LabelField("Grass Patch",EditorStyles.boldLabel);
            var path=Patch.ScenePath;
            EditorGUILayout.LabelField("Scene",string.IsNullOrEmpty(path)?"Not assigned":System.IO.Path.GetFileNameWithoutExtension(path));
            if(Patch.HasBake)
            {
                EditorGUILayout.LabelField("Last bake",$"{Patch.rootCount:N0} blades · {Patch.rendererCount:N0} renderers");
                if(Patch.SettingsChanged)EditorGUILayout.HelpBox("Placement settings changed. Rebuild to update the grass.",MessageType.Info);
                if(Patch.PendingSceneSave)EditorGUILayout.HelpBox("Save the scene to finish replacing the previous bake. If you discarded scene changes, rebuild to restore the current patch.",MessageType.Warning);
            }
            else EditorGUILayout.LabelField("Last bake","Not built");
            if(!string.IsNullOrEmpty(path)&&!Patch.SceneIsOpen)EditorGUILayout.HelpBox("Open this patch's scene to edit its surfaces or rebuild.",MessageType.Info);
            if(!string.IsNullOrEmpty(error))EditorGUILayout.HelpBox(error,MessageType.Error);
            EditorGUILayout.Space(10);
            bool canBuild=Patch.SceneIsOpen && Patch.surfaceIds.Length>0 && Patch.surfaceIds.All(id=>GrassPatch.Resolve(id));
            using(new EditorGUI.DisabledScope(!canBuild))
                if(GUILayout.Button(Patch.HasBake?"Rebuild Grass":"Build Grass",GUILayout.Height(27)))
                {
                    if(!Patch.HasBake || EditorUtility.DisplayDialog("Rebuild grass?","Replace this patch’s generated meshes, materials and scene hierarchy. The planting surfaces are unchanged. Save the scene afterwards to remove the previous bake. Rebuilding is not an Undo operation. Do not reuse generated sub-assets elsewhere.","Rebuild","Cancel"))
                        Run(()=>{try{Patch.Build((message,progress)=>{if(EditorUtility.DisplayCancelableProgressBar("Build "+Patch.name,message,progress))throw new OperationCanceledException();});}finally{EditorUtility.ClearProgressBar();}});
                }
            if(!canBuild)EditorGUILayout.LabelField(string.IsNullOrEmpty(path)?"Add a surface from a saved scene to begin.":!Patch.SceneIsOpen?"Open the patch's scene to build.":Patch.surfaceIds.Length==0?"Add a planting surface to build.":"Replace or remove missing surface references.",EditorStyles.wordWrappedMiniLabel);

            EditorGUILayout.Space(5);
            // Two rows fit Unity's narrow default inspector without a horizontal scroll or truncated labels.
            tab=GUILayout.SelectionGrid(tab,Tabs,3,EditorStyles.miniButton);
            EditorGUILayout.Space(6);
            switch(tab){case 0:Placement();break;case 1:Species();break;case 2:Wind();break;case 3:Appearance();break;case 4:Rendering();break;case 5:Output();break;}
            serializedObject.ApplyModifiedProperties();
        }

        void Objects(bool shelter)
        {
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
                var add=(GameObject)EditorGUILayout.ObjectField(new GUIContent("Add object","Drag a scene object here; child meshes are included."),null,typeof(GameObject),true);
                if(add)Run(()=>SetIds(ids.Concat(new[]{GrassPatch.ObjectId(add)}),shelter));
                EditorGUILayout.EndHorizontal();
                using(new EditorGUI.DisabledScope(!Selection.gameObjects.Any(g=>g&&g.scene.IsValid())))
                    if(GUILayout.Button(shelter?"Add selected occluders":"Add selected surfaces",EditorStyles.miniButton))
                        Run(()=>SetIds(ids.Concat(Selection.gameObjects.Where(g=>g.scene.IsValid()).Select(GrassPatch.ObjectId)),shelter));
            }
            if(ids.Length==0)EditorGUILayout.LabelField(shelter?"No shelter geometry added.":"No planting surfaces added.",EditorStyles.miniLabel);
        }
        void SetIds(IEnumerable<string> ids,bool shelter)
        {
            var scene=SceneManager.GetActiveScene();if(string.IsNullOrEmpty(scene.path))throw new InvalidOperationException("Save the active scene first.");
            var guid=AssetDatabase.AssetPathToGUID(scene.path);
            if(!string.IsNullOrEmpty(Patch.sceneGuid)&&Patch.sceneGuid!=guid)throw new InvalidOperationException("Open the patch's scene first.");
            Undo.RecordObject(Patch,shelter?"Edit shelter geometry":"Edit planting surfaces");
            Patch.sceneGuid=guid;if(shelter)Patch.shelterIds=ids.Distinct().ToArray();else Patch.surfaceIds=ids.Distinct().ToArray();EditorUtility.SetDirty(Patch);
        }
        void Placement()
        {
            Heading("Planting surfaces");Objects(false);
            EditorGUILayout.PropertyField(serializedObject.FindProperty("includeChildren"),Label("Include child meshes","Plant on meshes below listed objects as well as the objects themselves."));
            if(Patch.SceneIsOpen)
            {
                var filters=GrassPatch.Filters(Patch.surfaceIds.Select(GrassPatch.Resolve),serializedObject.FindProperty("includeChildren").boolValue);
                EditorGUILayout.LabelField("Mesh objects",filters.Length.ToString());
                if(filters.Any(f=>!f.sharedMesh.isReadable))EditorGUILayout.HelpBox("Some meshes are not readable. Enable Read/Write in their model import settings before building.",MessageType.Warning);
            }
            EditorGUI.BeginChangeCheck();showBounds=EditorGUILayout.Toggle(Label("Show surface bounds","Outline planting mesh bounds in the Scene view; wind occluders are also shown on the Wind tab."),showBounds);if(EditorGUI.EndChangeCheck())SceneView.RepaintAll();
            Field("materialFilter","Material names","Only plant on materials whose names contain one of these comma-separated terms. Leave empty for all materials.");
            Heading("Distribution");
            Field("density","Density (blades/m²)","Maximum candidate blades per square metre before clump thinning. 512 is the dense grass default; 128 is suitable for sparse growth. Higher density increases geometry and placement storage.");
            if(GUILayout.Button(Label("Use dense grass defaults","Set density to 512, default blade width to 16–34 mm and density variation to 0.20. Other species and settings are unchanged. Rebuild to apply."),EditorStyles.miniButton))
            {
                Settings.FindPropertyRelative("density").floatValue=GrassSettings.DenseDensity;
                Settings.FindPropertyRelative("widthMin").floatValue=GrassSettings.DenseWidthMin;
                Settings.FindPropertyRelative("widthMax").floatValue=GrassSettings.DenseWidthMax;
                Settings.FindPropertyRelative("clumpDensity").floatValue=GrassSettings.DenseClumpDensity;
            }
            EditorGUILayout.LabelField("Density and blade width determine coverage. Edit individual species widths in Species.",EditorStyles.wordWrappedMiniLabel);
            Field("maxSlope","Maximum slope (°)","Reject surfaces steeper than this angle from horizontal.");
            Field("rootOffset","Root offset (m)","Vertical displacement of roots. A small negative value sinks roots into the ground.");
            Field("seed","Random seed","Change the distribution while keeping the same density and surfaces.");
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
            var options=new List<string>{"Default grass"};
            for(int i=0;i<list.arraySize;i++){var name=list.GetArrayElementAtIndex(i).FindPropertyRelative("name").stringValue;options.Add(string.IsNullOrEmpty(name)?"Unnamed species":name);}
            speciesIndex=EditorGUILayout.Popup("Edit species",speciesIndex,options.ToArray());
            EditorGUILayout.BeginHorizontal();
            bool addSpecies=GUILayout.Button("Add species",EditorStyles.miniButton);
            bool removeSpecies;
            using(new EditorGUI.DisabledScope(speciesIndex==0))removeSpecies=GUILayout.Button("Remove",EditorStyles.miniButton);
            EditorGUILayout.EndHorizontal();
            if(addSpecies){Run(()=>AddSpecies(new GrassSpecies()));GUIUtility.ExitGUI();}
            if(removeSpecies){list.DeleteArrayElementAtIndex(speciesIndex-1);speciesIndex=Mathf.Max(0,speciesIndex-1);serializedObject.ApplyModifiedProperties();GUIUtility.ExitGUI();}
            preset=(GrassSpeciesPreset)EditorGUILayout.ObjectField("Species preset",preset,typeof(GrassSpeciesPreset),false);
            using(new EditorGUI.DisabledScope(!preset))if(GUILayout.Button("Add copy of preset",EditorStyles.miniButton)){Run(()=>AddSpecies(preset.profile));GUIUtility.ExitGUI();}
            Heading(speciesIndex==0?"Default grass":"Species properties");
            if(speciesIndex==0)
            {
                Field("defaultSpeciesWeight","Relative weight","Share of candidate roots when other species are eligible; zero disables default grass.");
                Field("heightMin","Minimum height (m)","Shortest blade in the default species.");Field("heightMax","Maximum height (m)","Tallest blade in the default species.");
                Field("widthMin","Minimum width (m)","Narrowest blade before LOD width compensation.");Field("widthMax","Maximum width (m)","Widest blade before LOD width compensation.");
                Field("rootColor","Root colour","Default colour at the base before ground inheritance.");Field("tipColor","Tip colour","Default colour at the tip before ground inheritance.");
            }
            else if(speciesIndex<=list.arraySize)
                GrassSpeciesPresetEditor.DrawProfile(list.GetArrayElementAtIndex(speciesIndex-1));
            EditorGUILayout.LabelField("Weights divide the planting density; they do not add more blades.",EditorStyles.wordWrappedMiniLabel);
        }
        void AddSpecies(GrassSpecies profile)
        {
            if(profile==null)throw new InvalidOperationException("The species preset has no profile.");
            var current=Patch.settings.species??Array.Empty<GrassSpecies>();if(current.Length>=255)throw new InvalidOperationException("A patch supports at most 255 additional species.");
            Undo.RecordObject(Patch,"Add grass species");Patch.settings.species=current.Concat(new[]{JsonUtility.FromJson<GrassSpecies>(JsonUtility.ToJson(profile))}).ToArray();speciesIndex=Patch.settings.species.Length;EditorUtility.SetDirty(Patch);
        }
        void Wind()
        {
            Heading("Wind shelter");Field("bakeWindExposure","Shelter from obstacles","Bake directional wind exposure using explicitly selected static meshes.");
            if(On("bakeWindExposure"))
            {
                Objects(true);EditorGUI.BeginChangeCheck();showBounds=EditorGUILayout.Toggle(Label("Show bounds in Scene view","Green bounds are planting meshes; orange bounds are shelter meshes."),showBounds);if(EditorGUI.EndChangeCheck())SceneView.RepaintAll();Field("windShelterDistance","Shelter distance (m)","Maximum upstream distance at which an obstacle reduces wind.");
                Field("windExposureCellSize","Sample spacing (m)","Smaller cells preserve thin obstacles but increase baking work.");
                Field("windSampleHeight","Sample height (m)","Height above a blade root at which shelter rays are evaluated.");
                Field("windShelterMinimum","Minimum exposure","Residual wind behind a nearby obstacle.");
            }
            Heading("Interaction");Field("interactiveDeformation","React to players and vehicles","Enable the optional shared deformation-field receiver. Requires the separate interaction sample/controller.");
            EditorGUILayout.LabelField("Wind speed, strength and direction can be adjusted after building in Appearance.",EditorStyles.wordWrappedMiniLabel);
        }
        void Appearance()
        {
            if(!Patch.HasBake){EditorGUILayout.LabelField("Build the patch to edit its live material settings. Set base colours in Species.",EditorStyles.wordWrappedLabel);return;}
            if(Patch.PendingSceneSave && Patch.SceneIsOpen)
            {
                try{if(!Patch.OutputIsCurrent(Patch.FindOutput())){EditorGUILayout.HelpBox("The scene contains an earlier bake. Rebuild before editing the current materials.",MessageType.Warning);return;}}
                catch(Exception ex){EditorGUILayout.HelpBox(ex.Message,MessageType.Warning);return;}
            }
            appearanceTarget=GUILayout.Toolbar(appearanceTarget,new[]{"Blades","Distant canopy"});
            var mats=Patch.Materials(appearanceTarget==1);
            if(mats.Length==0){EditorGUILayout.LabelField("No materials for this representation.",EditorStyles.wordWrappedLabel);return;}
            if(mats.Any(m=>m.shader!=mats[0].shader)){EditorGUILayout.HelpBox("These materials use different shaders. Select them individually in Output.",MessageType.Warning);return;}
            EditorGUILayout.LabelField("Live material settings",$"{mats.Length} materials");
            UnityEditor.Editor.CreateCachedEditor(mats,typeof(MaterialEditor),ref materialEditor);
            GrassMaterialGUI.Draw((MaterialEditor)materialEditor,MaterialEditor.GetMaterialProperties(mats),ref materialTab,true);
            if(appearanceTarget==1 && Patch.Materials(false).Length>0)
                if(GUILayout.Button(new GUIContent("Match blade settings","Copy wind direction, speed, frequency, transition fraction and transmission from the first blade material."),EditorStyles.miniButton))
                {
                    var blade=Patch.Materials(false)[0];Undo.RecordObjects(mats,"Match canopy blade settings");
                    foreach(var m in mats){m.SetVector("_WindDirection",blade.GetVector("_WindDirection"));foreach(var key in new[]{"_WindSpeed","_WindFrequency","_Transition"})m.SetFloat(key,blade.GetFloat(key));GrassMaterialGUI.CopyTransmission(blade,m);EditorUtility.SetDirty(m);}
                }
        }
        void Rendering()
        {
            renderingTab=GUILayout.Toolbar(renderingTab,new[]{"Renderer & LOD","Allocation"});
            if(renderingTab==0)
            {
            Heading("Renderer");
            var backend=Settings.FindPropertyRelative("backends");
            var modes=new[]{1,2,4,8,15};int selected=Array.IndexOf(modes,backend.intValue);if(selected<0)selected=4;
            int choice=EditorGUILayout.Popup(Label("Rendering method","Choose a production renderer, or generate separate groups for comparison."),selected,new[]{"Camera-relative","Spatial instancing","Regional camera-relative","Baked geometry","Compare backends"}.Select(x=>new GUIContent(x)).ToArray());
            if(choice!=selected)backend.intValue=modes[choice];
            if(choice==4)Field("backends","Comparison modes","Generate the selected comparison groups from identical roots. Only the first group starts enabled.");
            Field("useLightVolumes","Receive Light Volumes","Use the optional VRC Light Volumes 3.x receiver shaders. Install that package first.");
            Heading("Visibility distances");
            Field("nearDistance","Detailed blades (m)","Distance at which full-detail blades transition to simpler geometry.");
            Field("midDistance","Simplified blades (m)","Distance at which simplified blades transition to sparse triangles.");
            Field("farDistance","Grass distance (m)","Outer individual-blade distance; determines the camera lookup coverage.");
            Field("aggregateLOD","Distant canopy (experimental)","Build an optional opaque approximation of dense grass beyond individual blades.");
            if(On("aggregateLOD"))
            {
                Field("aggregateDistance","Canopy distance (m)","Outer visibility distance for the distant canopy.");Field("aggregateCellSize","Footprint size (m)","Maximum spatial cell size used to group roots within each source triangle.");
                Field("aggregateMinDensity","Minimum density (blades/m²)","Do not form a canopy from sparse patches below this density.");Field("aggregateMinRoots","Minimum roots","Reject groups containing fewer roots than this.");Field("aggregateHeight","Canopy height fraction","Canopy apex height relative to mean blade height.");
            }
            }
            else
            {
            Heading("Advanced allocation");
            Field("tileSize","Block width (m)","Horizontal root partition size; smaller blocks improve spatial rejection but add metadata.");Field("verticalSlice","Block height (m)","Vertical root partition size.");Field("cameraCellSize","Camera grid spacing (m)","Size of the offline camera lookup cells.");Field("capacity","Roots per block","Maximum number of roots in a block, power of two from 16 to 1024.");Field("regionTiles","Region width (blocks)","Maximum horizontal region size for regional and baked rendering.");
            Field("compactRoots","Compact root texture","Use one RGBA16 UNorm root record when supported.");Field("packAttributes","Pack attributes","Combine compatible root attributes into fewer texture fetches.");Field("specializeDataFormats","Specialise packed formats","Compile out unsupported legacy format paths for compatible materials.");Field("compactCameraLists","Compact camera lists","Share identical lookup lists and inline singleton blocks.");Field("splitPartialBlocks","Split partial blocks","Allow smaller carrier capacity classes for sparsely occupied blocks.");Field("adaptiveCarrierCapacity","Adaptive carrier sizing","Fit carriers to root occupancy independently at each LOD.");Field("tightCarrierBounds","Tight carrier bounds","Calculate conservative bounds for each draw rather than the whole region.");Field("partitionRegionalViews","Subdivide regional views","Split regional carriers when estimated frustum rejection improves.");Field("spatialLODOrder","Spatial LOD ordering","Distribute retained roots spatially when reducing density at distance.");
            Field("maxBlades","Maximum blades","Safety limit on total candidate roots before asset generation.");Field("maxLookupEntries","Maximum lookup entries","Safety limit on camera lookup allocation.");
            }
        }
        void Output()
        {
            Heading("Generated assets");
            if(!Patch.HasBake){EditorGUILayout.LabelField("Nothing built yet.");return;}
            EditorGUILayout.LabelField("Blocks",Patch.blockCount.ToString("N0"));
            EditorGUILayout.LabelField("Meshes",Patch.generated.OfType<Mesh>().Count().ToString("N0"));
            EditorGUILayout.LabelField("Textures",Patch.generated.OfType<Texture2D>().Count().ToString("N0"));
            EditorGUILayout.LabelField("Materials",Patch.generated.OfType<Material>().Count().ToString("N0"));
            if(GUILayout.Button("Select grass in scene"))Run(()=>{var go=Patch.FindOutput();if(!go)throw new InvalidOperationException("Generated scene root not found. Rebuild to recreate it.");Selection.activeGameObject=go;EditorGUIUtility.PingObject(go);});
            if(GUILayout.Button("Select blade materials"))Selection.objects=Patch.Materials(false);
            using(new EditorGUI.DisabledScope(Patch.Materials(true).Length==0))if(GUILayout.Button("Select canopy materials"))Selection.objects=Patch.Materials(true);
            EditorGUILayout.LabelField("The generated assets are stored inside this patch. Do not move the scene root or reuse its meshes elsewhere. Save the scene after rebuilding to retire the previous output.",EditorStyles.wordWrappedLabel);
        }
    }
    [CustomEditor(typeof(GrassSpeciesPreset))]
    public sealed class GrassSpeciesPresetEditor : UnityEditor.Editor
    {
        internal static void DrawProfile(SerializedProperty p)
        {
            void Draw(string field,string label,string tip)=>EditorGUILayout.PropertyField(p.FindPropertyRelative(field),new GUIContent(label,tip));
            Draw("name","Name","Name displayed in the patch's species list.");Draw("materialFilter","Material names","Comma-separated source material name fragments; empty means eligible everywhere.");Draw("weight","Relative weight","Share of eligible candidate roots.");Draw("heightMin","Minimum height (m)","Shortest blade of this species.");Draw("heightMax","Maximum height (m)","Tallest blade of this species.");Draw("widthMin","Minimum width (m)","Narrowest blade before compensation.");Draw("widthMax","Maximum width (m)","Widest blade before compensation.");Draw("bend","Natural lean","Baseline bend of a blade at rest.");Draw("windResponse","Wind response","Multiplier for wind deformation.");Draw("rootColor","Root colour","Tint at the blade base.");Draw("tipColor","Tip colour","Tint at the blade tip.");
        }
        public override void OnInspectorGUI(){serializedObject.Update();DrawProfile(serializedObject.FindProperty("profile"));serializedObject.ApplyModifiedProperties();}
    }
    internal static class GrassPatchCommands
    {
        [MenuItem("Tools/World Grass/Create Patch from Selection",false,0)]
        [MenuItem("GameObject/World Grass/Create Patch from Selection",false,30)]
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
            catch(Exception ex){EditorUtility.DisplayDialog("World Grass",ex.Message,"OK");}
        }
        [MenuItem("GameObject/World Grass/Edit Grass Patch",false,31)]
        [MenuItem("Tools/World Grass/Edit Selected Grass Patch",false,1)]
        static void Edit()
        {
            var patches=Selection.gameObjects.SelectMany(go=>go.GetComponentsInChildren<MeshFilter>(true)).Select(f=>AssetDatabase.GetAssetPath(f.sharedMesh)).Distinct().Select(AssetDatabase.LoadMainAssetAtPath).OfType<GrassPatch>().ToArray();
            if(patches.Length==1){Selection.activeObject=patches[0];EditorGUIUtility.PingObject(patches[0]);}
            else EditorUtility.DisplayDialog("World Grass","Select a generated grass root or one of its mesh objects.","OK");
        }
    }
}

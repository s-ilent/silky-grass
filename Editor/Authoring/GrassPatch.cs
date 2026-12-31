using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace SilkyGrass.Editor
{
    // Authoring-only asset. Rendered scene objects have no dependency on an authoring behaviour.
    // The main asset owns large generated mesh and texture subassets. Avoid
    // expanding their byte streams to YAML in Force Text projects.
    [PreferBinarySerialization]
    [CreateAssetMenu(menuName="Silky Grass/Grass Patch", fileName="Grass Patch")]
    [UnityEngine.Scripting.APIUpdating.MovedFrom(true, "WorldGrass.Editor", "WorldGrass.Editor", "GrassPatch")]
    public sealed class GrassPatch : ScriptableObject
    {
        [SerializeField] internal GrassSettings settings = new GrassSettings();
        [SerializeField, HideInInspector] internal GrassAppearance appearance = new GrassAppearance();
        [SerializeField] internal string sceneGuid = "";
        [SerializeField, HideInInspector] internal string sceneOwnerId = "";
        internal bool SceneManaged => !string.IsNullOrEmpty(sceneOwnerId);
        internal SilkyGrassAuthoring SceneOwner => !GrassSceneAuthoring.PlayMode && GlobalObjectId.TryParse(sceneOwnerId,out var gid) ? GlobalObjectId.GlobalObjectIdentifierToObjectSlow(gid) as SilkyGrassAuthoring : null;
        [SerializeField] internal bool includeChildren=true;
        [SerializeField] internal string[] surfaceIds = Array.Empty<string>();
        [SerializeField] internal string[] shelterIds = Array.Empty<string>();
        [SerializeField] internal string[] exclusionIds = Array.Empty<string>();
        [SerializeField, HideInInspector] internal Object[] generated = Array.Empty<Object>();
        [SerializeField, HideInInspector] internal Object[] retired = Array.Empty<Object>();
        [SerializeField, HideInInspector] internal string bakedRecipe = "";
        [SerializeField, HideInInspector] internal string bakedSourceFingerprint = "";
        [SerializeField, HideInInspector] internal int rootCount, blockCount, rendererCount;
        [SerializeField, HideInInspector] internal bool bakedInheritGroundColor;
        [SerializeField, HideInInspector] internal GrassSurfaceField.PackedCache fieldCache;

        // Keep enough metadata to recover the last saved generation after a discarded rebuild.
        [Serializable] internal sealed class BakeGeneration
        {
            public Object[] assets;
            public string recipe, hierarchy, sourceFingerprint;
            public int roots, blocks, renderers;
            public bool inheritGroundColor;
            public GrassSurfaceField.PackedCache fieldCache;
        }
        [SerializeField, HideInInspector] internal BakeGeneration[] previousBakes=Array.Empty<BakeGeneration>();
        [SerializeField, HideInInspector] internal string bakedHierarchy="";
        [NonSerialized] internal string cleanupNote;
        [NonSerialized] internal GrassSourceAnalysis lastBuildAnalysis;
        [NonSerialized] internal GrassSettings lastBuildSettings;
        [NonSerialized] internal GrassSurfaceField.Plan lastBuildField;
        internal void RememberBuildAnalysis(GrassSourceAnalysis analysis,GrassSettings settings,GrassSurfaceField.Plan field=null)
        {
            // Only committed bakes may supply an inspector estimate. No source rescan.
            if(analysis==null || analysis.fingerprint!=bakedSourceFingerprint)return;
            lastBuildAnalysis=analysis;lastBuildSettings=settings;lastBuildField=field;
        }
        internal Object[] AllGenerated => (generated??Array.Empty<Object>()).Concat(retired??Array.Empty<Object>()).Where(o=>o).Distinct().ToArray();
        internal BakeGeneration CurrentGeneration() => new BakeGeneration { assets=generated??Array.Empty<Object>(),recipe=bakedRecipe,hierarchy=bakedHierarchy,sourceFingerprint=bakedSourceFingerprint,roots=rootCount,blocks=blockCount,renderers=rendererCount,inheritGroundColor=bakedInheritGroundColor,fieldCache=fieldCache };
        void SetGeneration(BakeGeneration g)
        {
            generated=g.assets; bakedRecipe=g.recipe; bakedHierarchy=g.hierarchy; bakedSourceFingerprint=g.sourceFingerprint;
            rootCount=g.roots; blockCount=g.blocks; rendererCount=g.renderers; bakedInheritGroundColor=g.inheritGroundColor;fieldCache=g.fieldCache;
            lastBuildAnalysis=null;lastBuildSettings=null;lastBuildField=null;
        }
        // Structural signature, deliberately independent of display names and activation state.
        // A wrapper or unrelated child must never be destroyed as part of a grass rebuild.
        internal static string HierarchySignature(GameObject root)
        {
            var signature=new System.Text.StringBuilder();
            void Visit(Transform t)
            {
                signature.Append('(').Append(t.GetComponent<MeshFilter>()?'M':'G');
                for(int i=0;i<t.childCount;i++)Visit(t.GetChild(i));
                signature.Append(')');
            }
            Visit(root.transform);return signature.ToString();
        }
        internal string ScenePath => AssetDatabase.GUIDToAssetPath(sceneGuid);
        internal bool SceneIsOpen => SceneManager.GetActiveScene().path == ScenePath && !string.IsNullOrEmpty(ScenePath);
        internal string Recipe => RecipeFor(false);
        internal string FieldPlacementRecipe => RecipeFor(true);
        string RecipeFor(bool placementOnly) => includeChildren + "\n" + GrassPlacementMask.RecipeSettings(settings,placementOnly) + "\n" + string.Join("\n",surfaceIds) + "\n--\n" + string.Join("\n",shelterIds) + "\n--\n" + string.Join("\n",exclusionIds);
        internal bool HasBake => generated != null && generated.Any(o=>o);
        internal bool SettingsChanged => HasBake && bakedRecipe != Recipe;
        internal bool PendingSceneSave => retired!=null && retired.Any(o=>o);
        internal static GameObject Resolve(string id)
        {
            if(GrassSceneAuthoring.PlayMode || !GlobalObjectId.TryParse(id,out var gid))return null;
            return GlobalObjectId.GlobalObjectIdentifierToObjectSlow(gid) as GameObject;
        }
        internal static string ObjectId(GameObject go)
        {
            if(GrassSceneAuthoring.PlayMode)throw new InvalidOperationException("Edit scene references outside Play Mode.");
            if(!go || !go.scene.IsValid() || go.scene.path != SceneManager.GetActiveScene().path || string.IsNullOrEmpty(go.scene.path))
                throw new InvalidOperationException("Select objects in the active scene and save the scene first.");
            var id=GlobalObjectId.GetGlobalObjectIdSlow(go);
            if(id.targetObjectId==0 || Resolve(id.ToString())!=go)
                throw new InvalidOperationException("Save the scene before adding objects to a Grass Patch.");
            return id.ToString();
        }
        internal static bool IsGrass(MeshFilter f)
        {
            var r=f ? f.GetComponent<MeshRenderer>() : null;
            return r && r.sharedMaterials.Any(m=>m && m.shader && m.shader.name.StartsWith("Silky Grass/",StringComparison.Ordinal));
        }
        internal static Terrain[] Terrains(IEnumerable<GameObject> objects,bool children=true) => objects.Where(g=>g).SelectMany(g=>children?g.GetComponentsInChildren<Terrain>(false):g.GetComponents<Terrain>()).Where(t=>t.terrainData).Distinct().ToArray();
        internal static MeshFilter[] Filters(IEnumerable<GameObject> objects,bool children=true) => objects.Where(g=>g).SelectMany(g=>children?g.GetComponentsInChildren<MeshFilter>(false):g.GetComponents<MeshFilter>()).Where(f=>f.sharedMesh && f.GetComponent<MeshRenderer>() && !IsGrass(f)).Distinct().ToArray();
        internal void SetObjects(IEnumerable<GameObject> objects,bool shelter)
        {
            var list=objects.Where(g=>g).Distinct().ToArray();
            string path=SceneManager.GetActiveScene().path;
            if(string.IsNullOrEmpty(path))throw new InvalidOperationException("Save the active scene first.");
            string guid=AssetDatabase.AssetPathToGUID(path);
            if(!string.IsNullOrEmpty(sceneGuid) && sceneGuid!=guid)throw new InvalidOperationException("Open the scene that owns this Grass Patch before changing its surfaces.");
            var ids=list.Select(ObjectId).ToArray();
            if(AssetDatabase.Contains(this))Undo.RecordObject(this,shelter?"Edit wind shelter":"Edit planting surfaces");
            sceneGuid=guid;
            if(shelter)shelterIds=ids;else surfaceIds=ids;
            EditorUtility.SetDirty(this);
        }
        internal GameObject[] ResolveRequired(string[] ids,string label)
        {
            var list=ids.Select(Resolve).ToArray();
            if(list.Any(g=>!g))throw new InvalidOperationException("Some "+label+" are missing. Replace or remove them in the inspector.");
            return list;
        }
        internal GrassSettings BakeSettings()
        {
            var copy=JsonUtility.FromJson<GrassSettings>(JsonUtility.ToJson(settings));
            copy.windOccluders=copy.bakeWindExposure?ResolveRequired(shelterIds,"wind occluders"):Array.Empty<GameObject>();
            GrassCustomPlants.CopyReferences(settings,copy);copy.placementMask=settings.placementMask;
            copy.exclusionVolumes=ResolveRequired(exclusionIds??Array.Empty<string>(),"grass blockers");
            return copy;
        }
        // Shared carrier geometry cannot identify a patch. Private meshes and
        // generation-local materials still can, including copied or retired output.
        internal sealed class OutputReferences
        {
            internal readonly HashSet<Mesh> meshes,privateMeshes;
            internal readonly HashSet<Material> materials;
            internal OutputReferences(IEnumerable<Object> assets)
            {
                meshes=new HashSet<Mesh>(assets.OfType<Mesh>().Where(m=>m));
                privateMeshes=new HashSet<Mesh>(meshes.Where(m=>!GrassCarrierCache.IsExternal(m)));
                materials=new HashSet<Material>(assets.OfType<Material>().Where(m=>m));
            }
            internal bool Matches(MeshFilter filter)
            {
                if(!filter)return false;
                if(privateMeshes.Contains(filter.sharedMesh))return true;
                var renderer=filter.GetComponent<MeshRenderer>();
                return renderer && renderer.sharedMaterials.Any(materials.Contains);
            }
        }
        internal OutputReferences References()=>new OutputReferences(AllGenerated);
        internal GameObject FindOutput()
        {
            var references=References();var meshes=references.meshes;
            if(meshes.Count==0 && references.materials.Count==0)return null;
            var roots=new HashSet<GameObject>();
            var owner=SceneManaged?SceneOwner:null;
            for(int i=0;i<SceneManager.sceneCount;i++)
            {
                var scene=SceneManager.GetSceneAt(i);if(!scene.isLoaded)continue;
                foreach(var go in scene.GetRootGameObjects())
                foreach(var f in go.GetComponentsInChildren<MeshFilter>(true))
                {
                    // Within the actual owner, also detect an edited generated child
                    // whose materials have all been replaced. Exclude nested systems.
                    bool ownerCarrier=owner && meshes.Contains(f.sharedMesh) &&
                        f.GetComponentInParent<SilkyGrassAuthoring>(true)==owner;
                    if(!references.Matches(f) && !ownerCarrier)continue;
                    // The generated container is either a direct child of its owning
                    // system or a legacy scene root. Never select the owner itself.
                    var t=f.transform;
                    while(t.parent && (!owner || t.parent!=owner.transform))t=t.parent;
                    roots.Add(t.gameObject);
                }
            }
            if(roots.Count==0)return null;
            if(roots.Count!=1)throw new InvalidOperationException("This Grass Patch's meshes or materials are used by more than one generated hierarchy. Remove the copied grass before rebuilding.");
            var output=roots.First();
            var materials=references.materials;
            if(output.scene.path!=ScenePath || output.GetComponentsInChildren<MeshFilter>(true).Any(f=>!meshes.Contains(f.sharedMesh)) ||
                output.GetComponentsInChildren<Renderer>(true).Any(r=>r.sharedMaterials.Any(m=>!materials.Contains(m))) ||
                output.GetComponentsInChildren<Component>(true).Any(c=>!(c is Transform || c is MeshFilter || c is MeshRenderer)))
                throw new InvalidOperationException("Keep generated grass in its own container. Move custom objects and materials outside it before rebuilding or removing the grass.");
            var generation=OutputUses(output,generated)?CurrentGeneration():(previousBakes??Array.Empty<BakeGeneration>()).FirstOrDefault(g=>OutputUses(output,g.assets));
            // Legacy bakes have no hierarchy manifest. Require the original root name as a conservative fallback.
            bool known=generation!=null || OutputUses(output,retired);
            if(!known || (!string.IsNullOrEmpty(generation?.hierarchy) ? generation.hierarchy!=HierarchySignature(output) : output.name!=name))
                throw new InvalidOperationException("The generated grass hierarchy has changed. Move unrelated children out of it or remove the old grass manually.");
            return output;
        }
        internal void Build(Action<string,float> progress=null)
        {
            if(SceneManaged)throw new InvalidOperationException("Build this grass from its Grass System.");
            if(!SceneIsOpen)throw new InvalidOperationException("Open the saved scene that owns this Grass Patch.");
            var surfaces=ResolveRequired(surfaceIds,"planting surfaces");
            var filters=Filters(surfaces,includeChildren);var terrains=Terrains(surfaces,includeChildren);
            if(filters.Length+terrains.Length==0)throw new InvalidOperationException("Add at least one readable mesh or Terrain to the planting surfaces.");
            SilkyGrassBaker.BakePatch(filters,BakeSettings(),this,progress,terrains);
        }
        // Transform an AABB conservatively, including rotation, nonuniform scale
        // and shear. No Renderer.localBounds overrides (they are not serialized).
        internal static Bounds TransformBounds(Matrix4x4 m,Bounds b)
        {
            Vector3 e=b.extents;
            Vector3 x=m.MultiplyVector(new Vector3(e.x,0,0));
            Vector3 y=m.MultiplyVector(new Vector3(0,e.y,0));
            Vector3 z=m.MultiplyVector(new Vector3(0,0,e.z));
            Vector3 ext=new Vector3(Mathf.Abs(x.x)+Mathf.Abs(y.x)+Mathf.Abs(z.x),Mathf.Abs(x.y)+Mathf.Abs(y.y)+Mathf.Abs(z.y),Mathf.Abs(x.z)+Mathf.Abs(y.z)+Mathf.Abs(z.z));
            return new Bounds(m.MultiplyPoint3x4(b.center),2*ext);
        }
        internal static void FitCarrierBounds(Transform t,Bounds world)
        {
            var inverse=t.parent.worldToLocalMatrix;
            if(Mathf.Abs(t.parent.localToWorldMatrix.determinant)<1e-12f)throw new InvalidOperationException("The Grass System hierarchy must have a non-zero scale.");
            var local=TransformBounds(inverse,world);
            t.localPosition=local.center;t.localRotation=Quaternion.identity;
            // Inflate slightly to cover transform roundoff. World placement is independent of this transform.
            t.localScale=local.size*1.00001f;
        }
        internal void Commit(GameObject output, List<Object> pending, GameObject previous, int roots,int blocks,int renderers,string sourceFingerprint,GrassSurfaceField.PackedCache packed=null,bool reusePacked=false)
        {
            var old=generated;var oldRetired=retired;var oldHistory=previousBakes;var oldGeneration=CurrentGeneration();
            try
            {
                if(SceneManaged)
                {
                    var owner=SceneOwner;
                    if(!owner || owner.gameObject.scene!=output.scene)throw new InvalidOperationException("The owning Grass System is missing. Save the scene and rebuild from the Grass System.");
                    // Placement is baked in world space. Preserve renderer transforms and
                    // bounds at the time of parenting, including on legacy rebuilds.
                    var sharedBounds=output.GetComponentsInChildren<MeshFilter>(true)
                        .Where(f=>f.sharedMesh && f.sharedMesh.name.StartsWith(SilkyGrassBaker.SharedCarrierPrefix,StringComparison.Ordinal))
                        .Select(f=>(transform:f.transform,bounds:TransformBounds(f.transform.localToWorldMatrix,f.sharedMesh.bounds))).ToArray();
                    output.transform.SetParent(owner.transform,true);
                    foreach(var entry in sharedBounds)FitCarrierBounds(entry.transform,entry.bounds);
                }
                // Cache meshes are already persistent main assets, not objects owned
                // by this generation. Track their references for exact recovery, but
                // never add them as sub-assets or destroy them in rollback/retirement.
                var privateAssets=new HashSet<Object>(pending);
                var sharedMeshes=output.GetComponentsInChildren<MeshFilter>(true).Select(f=>f.sharedMesh)
                    .Where(m=>m && !privateAssets.Contains(m)).Distinct().ToArray();
                if(sharedMeshes.Any(m=>!GrassCarrierCache.IsShared(m)))
                    throw new InvalidOperationException("Found an unexpected external mesh while building grass.");
                var reused=reusePacked?packed.assets:Array.Empty<Object>();
                if(reusePacked && (packed!=fieldCache || reused.Any(o=>!o || !old.Contains(o) || !AssetDatabase.IsSubAsset(o) || AssetDatabase.GetAssetPath(o)!=AssetDatabase.GetAssetPath(this))))
                    throw new InvalidOperationException("This field data belongs to another build and cannot be reused here.");
                StorePending(pending,false);
                RememberCurrent();
                retired=(retired??Array.Empty<Object>()).Concat(old??Array.Empty<Object>()).Distinct().ToArray();
                generated=pending.Concat(reused).Concat(sharedMeshes.Cast<Object>()).Distinct().ToArray();fieldCache=packed;bakedRecipe=Recipe;bakedSourceFingerprint=sourceFingerprint;bakedHierarchy=HierarchySignature(output);bakedInheritGroundColor=settings.inheritGroundColor;rootCount=roots;blockCount=blocks;rendererCount=renderers;
                EditorUtility.SetDirty(this);AssetDatabase.SaveAssetIfDirty(this);
            }
            catch
            {
                SetGeneration(oldGeneration);retired=oldRetired;previousBakes=oldHistory;
                EditorUtility.SetDirty(this);
                throw;
            }
            // Keep the previous sub-assets until the updated scene is saved. A discarded
            // scene edit must not leave the last saved scene referencing deleted assets.
            if(previous)Object.DestroyImmediate(previous);
            output.SetActive(true);
            GrassScenePicking.RegisterOutput(output);
            GrassScenePicking.QueueRefresh();
            EditorSceneManager.MarkSceneDirty(output.scene);
        }
        // AddObjectToAsset changes the in-memory asset. The import database can still
        // report the old main/sub-asset classification until that file is saved.
        // Do not destroy an otherwise valid bake based on a pre-save IsSubAsset result.
        internal void StorePending(List<Object> pending,bool saveReadability=true)
        {
            string path=AssetDatabase.GetAssetPath(this);
            if(string.IsNullOrEmpty(path) || !path.StartsWith("Assets/",StringComparison.Ordinal) ||
                !path.EndsWith(".asset",StringComparison.OrdinalIgnoreCase) || AssetDatabase.LoadMainAssetAtPath(path)!=this)
                throw new InvalidOperationException("Grass data must be a saved Grass Patch asset in Assets.");
            var seen=new HashSet<Object>();
            foreach(var o in pending)
            {
                if(!o || !seen.Add(o) || EditorUtility.IsPersistent(o) || !string.IsNullOrEmpty(AssetDatabase.GetAssetPath(o)))
                    throw new InvalidOperationException("Expected a new generated object: "+(o?o.name:"<missing>"));
            }
            foreach(var o in pending)
            {
                AssetDatabase.AddObjectToAsset(o,path);
                EditorUtility.SetDirty(o);
            }
            // Serialize the whole container before consulting import metadata.
            EditorUtility.SetDirty(this);
            AssetDatabase.SaveAssetIfDirty(this);
            bool Stored(Object o)=>o && AssetDatabase.IsSubAsset(o) && AssetDatabase.GetAssetPath(o)==path;
            if(AssetDatabase.LoadMainAssetAtPath(path)!=this || pending.Any(o=>!Stored(o)))
            {
                // Some editor/AssetDatabase versions require a targeted reimport.
                // Never reimport unsaved additions. Keep the recipe as the main object.
                if(AssetDatabase.GetAssetPath(this)!=path)
                    throw new InvalidOperationException("The Grass Patch was lost while storing generated data: "+path);
                AssetDatabase.SetMainObject(this,path);
                AssetDatabase.SaveAssetIfDirty(this);
                AssetDatabase.ImportAsset(path,ImportAssetOptions.ForceSynchronousImport|ImportAssetOptions.ForceUpdate);
            }
            if(AssetDatabase.LoadMainAssetAtPath(path)!=this)
                throw new InvalidOperationException("Could not keep the Grass Patch as the main asset: "+path);
            foreach(var o in pending)
            {
                if(!Stored(o))
                    throw new InvalidOperationException("Could not store the generated asset after saving and refreshing '"+path+"': "+
                        (o?o.name+" ("+o.GetType().Name+", path='"+AssetDatabase.GetAssetPath(o)+"', persistent="+EditorUtility.IsPersistent(o)+", sub-asset="+AssetDatabase.IsSubAsset(o)+")":"<missing object>"));
            }
            // Keep the serialized pixel payload intact. Calling Apply(false,true)
            // before the first save can lose CPU data needed by the asset writer.
            // Only change the readability flag on newly persisted grass textures;
            // never touch source textures, meshes, or the previous generation.
            bool changed=false,unsupported=false;
            foreach(var texture in pending.OfType<Texture2D>())
            {
                using(var serialized=new SerializedObject(texture))
                {
                    var readable=serialized.FindProperty("m_IsReadable");
                    if(readable==null || readable.propertyType!=SerializedPropertyType.Boolean){unsupported=true;continue;}
                    if(!readable.boolValue)continue;
                    readable.boolValue=false;
                    serialized.ApplyModifiedPropertiesWithoutUndo();
                    EditorUtility.SetDirty(texture);changed=true;
                }
            }
            if(changed){EditorUtility.SetDirty(this);if(saveReadability)AssetDatabase.SaveAssetIfDirty(this);}
            if(unsupported)Debug.LogWarning("Silky Grass: this Unity version does not expose the generated texture readability flag. Those textures remain readable.",this);
        }
        void RememberCurrent()
        {
            if(HasBake)previousBakes=(previousBakes??Array.Empty<BakeGeneration>()).Append(CurrentGeneration()).ToArray();
        }
        static bool OutputUses(GameObject output,Object[] assets)
        {
            if(!output || assets==null)return false;
            var meshSet=new HashSet<Mesh>(assets.OfType<Mesh>());
            var materialSet=new HashSet<Material>(assets.OfType<Material>());
            var filters=output.GetComponentsInChildren<MeshFilter>(true);
            return filters.Length>0 && filters.All(f=>meshSet.Contains(f.sharedMesh)) &&
                output.GetComponentsInChildren<Renderer>(true).All(r=>r.sharedMaterials.All(materialSet.Contains));
        }
        internal bool OutputIsCurrent(GameObject output)=>OutputUses(output,generated);
        internal void RemoveGrass()
        {
            if(!SceneIsOpen || EditorApplication.isPlayingOrWillChangePlaymode || PrefabStageUtility.GetCurrentPrefabStage()!=null)
                throw new InvalidOperationException("Open the scene that owns this patch outside Play Mode and Prefab Mode.");
            if(SceneManaged && (!SceneOwner || SceneOwner.outputAsset!=this))
                throw new InvalidOperationException("Remove the grass from its Grass System. If the Grass System is gone, remove the rendered root manually and run Clean Up Unused Grass Data.");
            var output=FindOutput();
            RememberAppearance();
            var before=CurrentGeneration();var oldRetired=retired;var oldHistory=previousBakes;
            try
            {
                RememberCurrent();retired=(retired??Array.Empty<Object>()).Concat(generated??Array.Empty<Object>()).Distinct().ToArray();
                SetGeneration(new BakeGeneration{assets=Array.Empty<Object>(),recipe="",hierarchy=""});
                EditorUtility.SetDirty(this);AssetDatabase.SaveAssets();
            }
            catch{SetGeneration(before);retired=oldRetired;previousBakes=oldHistory;EditorUtility.SetDirty(this);throw;}
            // Not an Undo operation. The old data remains available until the scene is saved.
            if(output)Object.DestroyImmediate(output);
            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
        }
        internal void RetireAfterSceneSave(Scene scene)
        {
            if(!PendingSceneSave || scene.path!=ScenePath || scene.isDirty || !scene.isLoaded)return;
            if(EditorApplication.isPlayingOrWillChangePlaymode || PrefabStageUtility.GetCurrentPrefabStage()!=null)return;
            // A discarded rebuild/removal can leave an older generation in the saved scene.
            // Restore its metadata before collecting the now-unused newer generation.
            var output=FindOutput();
            if(output && !OutputIsCurrent(output))
            {
                var match=(previousBakes??Array.Empty<BakeGeneration>()).Where(g=>OutputUses(output,g.assets)).ToArray();
                if(match.Length!=1){cleanupNote="Previous data kept: the saved output is from an untracked build. Rebuild to update it.";return;} // Legacy or mixed output: rebuild explicitly, never guess.
                var saved=match[0];var unused=CurrentGeneration();
                previousBakes=previousBakes.Where(g=>g!=saved).Concat(HasBake?new[]{unused}:Array.Empty<BakeGeneration>()).ToArray();
                retired=retired.Concat(unused.assets).Except(saved.assets).Distinct().ToArray();
                SetGeneration(saved);EditorUtility.SetDirty(this);AssetDatabase.SaveAssets();
            }
            if(HasBake && !OutputIsCurrent(output)){cleanupNote="Previous data kept: current grass output is missing. Rebuild or use Remove grass.";return;}
            GrassAssetCleanup.Retire(this,scene);
        }
        internal Object AppearanceOwner => SceneManaged && SceneOwner ? (Object)SceneOwner : this;
        internal GrassAppearance Appearance => AppearanceOwner is SilkyGrassAuthoring a ? a.appearance : appearance;
        internal void RememberAppearance()
        {
            foreach(bool canopy in new[]{false,true})
            {
                if(Appearance.Get(canopy).initialized)continue;
                var material=Materials(canopy).FirstOrDefault();
                if(material)GrassMaterialGUI.SaveAppearance(AppearanceOwner,canopy,material,false,bakedInheritGroundColor);
            }
        }
        internal Material[] Materials(bool canopy) => (generated??Array.Empty<Object>()).OfType<Material>().Where(m=>m && m.shader && m!=fieldCache?.prototype && (m.shader.name.IndexOf("Aggregate",StringComparison.Ordinal)>=0)==canopy).ToArray();
        internal static GrassPatch Create(string path,IEnumerable<GameObject> surfaces,GrassSettings initial=null,bool children=true)
        {
            var patch=CreateInstance<GrassPatch>();patch.name=System.IO.Path.GetFileNameWithoutExtension(path);patch.includeChildren=children;
            if(initial!=null){patch.settings=JsonUtility.FromJson<GrassSettings>(JsonUtility.ToJson(initial));GrassCustomPlants.CopyReferences(initial,patch.settings);patch.settings.placementMask=initial.placementMask;}
            try
            {
                patch.SetObjects(surfaces,false);
                if(initial!=null){patch.SetObjects(initial.windOccluders??Array.Empty<GameObject>(),true);patch.exclusionIds=(initial.exclusionVolumes??Array.Empty<GameObject>()).Select(ObjectId).ToArray();}
                patch.settings.windOccluders=Array.Empty<GameObject>(); // Scene references live as GlobalObjectIds, never asset object references.
                AssetDatabase.CreateAsset(patch,path);AssetDatabase.SaveAssets();return patch;
            }
            catch { if(!AssetDatabase.Contains(patch))Object.DestroyImmediate(patch);throw; }
        }
    }
    [InitializeOnLoad]
    internal static class GrassPatchSceneSave
    {
        static GrassPatchSceneSave()
        {
            EditorSceneManager.sceneSaved+=Saved;
            EditorSceneManager.sceneOpened+=Opened;
        }
        static void Opened(Scene scene,OpenSceneMode mode)
        {
            Saved(scene); // Recover the saved generation before touching its materials.
            string path=scene.path;
            EditorApplication.delayCall+=()=>
            {
                var current=SceneManager.GetSceneByPath(path);
                if(!current.isLoaded||current.isDirty||current!=SceneManager.GetActiveScene()||EditorApplication.isPlayingOrWillChangePlaymode)return;
                foreach(var a in current.GetRootGameObjects().SelectMany(g=>g.GetComponentsInChildren<SilkyGrassAuthoring>(true)))
                {
                    var patch=GrassSceneAuthoring.OwnedPatch(a);
                    if(!patch||!patch.HasBake)continue;
                    try
                    {
                        if(!patch.OutputIsCurrent(patch.FindOutput()))continue;
                        foreach(bool canopy in new[]{false,true})
                            foreach(var m in patch.Materials(canopy))
                                if(GrassMaterialGUI.Apply(a.appearance.Get(canopy),m,a.settings.inheritGroundColor))EditorUtility.SetDirty(m);
                    }
                    catch(Exception ex){Debug.LogWarning("Silky Grass: appearance could not be restored: "+ex.Message,a);}
                }
            };
        }
        static void Saved(Scene scene)
        {
            string path=scene.path;
            EditorApplication.delayCall+=()=>
            {
                var current=SceneManager.GetSceneByPath(path);if(!current.isLoaded||current.isDirty)return;
                foreach(var patch in GrassAssetCleanup.Patches())
                {
                    if(!patch || patch.ScenePath!=path || !patch.PendingSceneSave)continue;
                    try{patch.RetireAfterSceneSave(current);}catch(Exception ex){patch.cleanupNote="Previous data kept: "+ex.Message;Debug.LogWarning("Silky Grass: previous build kept: "+ex.Message,patch);}
                }
            };
        }
    }
}

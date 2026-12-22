using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace WorldGrass.Editor
{
    // Authoring-only asset. Rendered scene objects have no dependency on an authoring behaviour.
    [CreateAssetMenu(menuName="World Grass/Grass Patch", fileName="Grass Patch")]
    public sealed class GrassPatch : ScriptableObject
    {
        [SerializeField] internal GrassSettings settings = new GrassSettings();
        [SerializeField] internal string sceneGuid = "";
        [SerializeField, HideInInspector] internal string sceneOwnerId = "";
        internal bool SceneManaged => !string.IsNullOrEmpty(sceneOwnerId);
        internal WorldGrassAuthoring SceneOwner => GlobalObjectId.TryParse(sceneOwnerId,out var gid) ? GlobalObjectId.GlobalObjectIdentifierToObjectSlow(gid) as WorldGrassAuthoring : null;
        [SerializeField] internal bool includeChildren=true;
        [SerializeField] internal string[] surfaceIds = Array.Empty<string>();
        [SerializeField] internal string[] shelterIds = Array.Empty<string>();
        [SerializeField, HideInInspector] internal Object[] generated = Array.Empty<Object>();
        [SerializeField, HideInInspector] internal Object[] retired = Array.Empty<Object>();
        [SerializeField, HideInInspector] internal string bakedRecipe = "";
        [SerializeField, HideInInspector] internal int rootCount, blockCount, rendererCount;
        [SerializeField, HideInInspector] internal bool bakedInheritGroundColor;

        internal string ScenePath => AssetDatabase.GUIDToAssetPath(sceneGuid);
        internal bool SceneIsOpen => SceneManager.GetActiveScene().path == ScenePath && !string.IsNullOrEmpty(ScenePath);
        internal string Recipe => includeChildren + "\n" + JsonUtility.ToJson(settings) + "\n" + string.Join("\n",surfaceIds) + "\n--\n" + string.Join("\n",shelterIds);
        internal bool HasBake => generated != null && generated.Any(o=>o);
        internal bool SettingsChanged => HasBake && bakedRecipe != Recipe;
        internal bool PendingSceneSave => retired!=null && retired.Any(o=>o);
        internal static GameObject Resolve(string id)
        {
            if(!GlobalObjectId.TryParse(id,out var gid))return null;
            return GlobalObjectId.GlobalObjectIdentifierToObjectSlow(gid) as GameObject;
        }
        internal static string ObjectId(GameObject go)
        {
            if(!go || !go.scene.IsValid() || go.scene.path != SceneManager.GetActiveScene().path || string.IsNullOrEmpty(go.scene.path))
                throw new InvalidOperationException("Select objects in the saved active scene.");
            var id=GlobalObjectId.GetGlobalObjectIdSlow(go);
            if(id.targetObjectId==0 || Resolve(id.ToString())!=go)
                throw new InvalidOperationException("Save the scene before adding new objects to a grass patch.");
            return id.ToString();
        }
        internal static bool IsGrass(MeshFilter f)
        {
            var r=f ? f.GetComponent<MeshRenderer>() : null;
            return r && r.sharedMaterials.Any(m=>m && m.shader && m.shader.name.StartsWith("World Grass/",StringComparison.Ordinal));
        }
        internal static MeshFilter[] Filters(IEnumerable<GameObject> objects,bool children=true) => objects.Where(g=>g).SelectMany(g=>children?g.GetComponentsInChildren<MeshFilter>(false):g.GetComponents<MeshFilter>()).Where(f=>f.sharedMesh && f.GetComponent<MeshRenderer>() && !IsGrass(f)).Distinct().ToArray();
        internal void SetObjects(IEnumerable<GameObject> objects,bool shelter)
        {
            var list=objects.Where(g=>g).Distinct().ToArray();
            string path=SceneManager.GetActiveScene().path;
            if(string.IsNullOrEmpty(path))throw new InvalidOperationException("Save the active scene first.");
            string guid=AssetDatabase.AssetPathToGUID(path);
            if(!string.IsNullOrEmpty(sceneGuid) && sceneGuid!=guid)throw new InvalidOperationException("Open the scene that owns this patch before changing its surfaces.");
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
            return copy;
        }
        internal GameObject FindOutput()
        {
            if(!HasBake)return null;
            var meshes=new HashSet<Mesh>(generated.Concat(retired??Array.Empty<Object>()).OfType<Mesh>());
            var roots=new HashSet<GameObject>();
            for(int i=0;i<SceneManager.sceneCount;i++)
            {
                var scene=SceneManager.GetSceneAt(i);if(!scene.isLoaded)continue;
                foreach(var go in scene.GetRootGameObjects())
                    if(go.GetComponentsInChildren<MeshFilter>(true).Any(f=>meshes.Contains(f.sharedMesh)))roots.Add(go);
            }
            if(roots.Count==0)return null;
            if(roots.Count!=1)throw new InvalidOperationException("This patch's meshes are used by more than one scene root. Remove copies before rebuilding.");
            var output=roots.First();
            if(output.scene!=SceneManager.GetActiveScene() || output.GetComponentsInChildren<MeshFilter>(true).Any(f=>!meshes.Contains(f.sharedMesh)) || output.GetComponentsInChildren<Component>(true).Any(c=>!(c is Transform || c is MeshFilter || c is MeshRenderer)))
                throw new InvalidOperationException("Keep generated grass in its own scene root. Move custom objects outside it before rebuilding.");
            return output;
        }
        internal void Build(Action<string,float> progress=null)
        {
            if(SceneManaged)throw new InvalidOperationException("Build this grass from its scene component.");
            if(!SceneIsOpen)throw new InvalidOperationException("Open the saved scene that owns this grass patch.");
            var filters=Filters(ResolveRequired(surfaceIds,"planting surfaces"),includeChildren);
            if(filters.Length==0)throw new InvalidOperationException("Add at least one readable mesh surface.");
            WorldGrassBaker.BakePatch(filters,BakeSettings(),this,progress);
        }
        internal void Commit(GameObject output, List<Object> pending, GameObject previous, int roots,int blocks,int renderers)
        {
            var old=generated;var oldRetired=retired;bool oldInherit=bakedInheritGroundColor;string oldRecipe=bakedRecipe;int oldRoots=rootCount,oldBlocks=blockCount,oldRenderers=rendererCount;
            try
            {
                foreach(var o in pending)
                {
                    AssetDatabase.AddObjectToAsset(o,this);
                    if(!AssetDatabase.IsSubAsset(o)||AssetDatabase.GetAssetPath(o)!=AssetDatabase.GetAssetPath(this))
                        throw new InvalidOperationException("Could not store generated asset: "+o.name);
                    EditorUtility.SetDirty(o);
                }
                retired=(retired??Array.Empty<Object>()).Concat(old??Array.Empty<Object>()).Distinct().ToArray();
                generated=pending.ToArray();bakedRecipe=Recipe;bakedInheritGroundColor=settings.inheritGroundColor;rootCount=roots;blockCount=blocks;rendererCount=renderers;
                EditorUtility.SetDirty(this);AssetDatabase.SaveAssets();
            }
            catch
            {
                generated=old;retired=oldRetired;bakedRecipe=oldRecipe;bakedInheritGroundColor=oldInherit;rootCount=oldRoots;blockCount=oldBlocks;rendererCount=oldRenderers;
                EditorUtility.SetDirty(this);
                throw;
            }
            // Keep the previous sub-assets until the updated scene is saved. A discarded
            // scene edit must not leave the last saved scene referencing deleted assets.
            if(previous)Object.DestroyImmediate(previous);
            output.SetActive(true);
            EditorSceneManager.MarkSceneDirty(output.scene);
        }
        internal bool OutputIsCurrent(GameObject output)
        {
            if(!output)return false;
            var currentMeshes=new HashSet<Mesh>(generated.OfType<Mesh>());
            var oldMeshes=new HashSet<Mesh>((retired??Array.Empty<Object>()).OfType<Mesh>());
            var meshes=output.GetComponentsInChildren<MeshFilter>(true).Select(f=>f.sharedMesh).ToArray();
            return meshes.Any(currentMeshes.Contains)&&!meshes.Any(oldMeshes.Contains);
        }
        internal void RetireAfterSceneSave(Scene scene)
        {
            if(!PendingSceneSave || scene.path!=ScenePath || scene.isDirty || !SceneIsOpen)return;
            if(SceneManaged && (!SceneOwner || SceneOwner.outputAsset!=this))return;
            var output=FindOutput();if(!OutputIsCurrent(output))return;
            // Also guard references in other loaded scenes. Generated sub-assets are private;
            // copying them to closed scenes or unrelated assets is not supported.
            var oldSet=new HashSet<Object>(retired.Where(o=>o));
            for(int i=0;i<SceneManager.sceneCount;i++)
            {
                var other=SceneManager.GetSceneAt(i);if(!other.isLoaded)continue;
                foreach(var go in other.GetRootGameObjects())
                    if(go.GetComponentsInChildren<MeshFilter>(true).Any(f=>oldSet.Contains(f.sharedMesh)) ||
                       go.GetComponentsInChildren<Renderer>(true).Any(r=>r.sharedMaterials.Any(oldSet.Contains)))return;
            }
            string path=AssetDatabase.GetAssetPath(this);var failed=new List<Object>();
            foreach(var o in retired)
                if(o && AssetDatabase.IsSubAsset(o) && AssetDatabase.GetAssetPath(o)==path)
                {
                    try { AssetDatabase.RemoveObjectFromAsset(o);Object.DestroyImmediate(o,true); }
                    catch(Exception ex){failed.Add(o);Debug.LogWarning("World Grass: could not retire old sub-asset: "+ex.Message,this);}
                }
            retired=failed.ToArray();EditorUtility.SetDirty(this);AssetDatabase.SaveAssets();
        }
        internal Material[] Materials(bool canopy) => (generated??Array.Empty<Object>()).OfType<Material>().Where(m=>m && m.shader && (m.shader.name.IndexOf("Aggregate",StringComparison.Ordinal)>=0)==canopy).ToArray();
        internal static GrassPatch Create(string path,IEnumerable<GameObject> surfaces,GrassSettings initial=null,bool children=true)
        {
            var patch=CreateInstance<GrassPatch>();patch.name=System.IO.Path.GetFileNameWithoutExtension(path);patch.includeChildren=children;
            if(initial!=null)patch.settings=JsonUtility.FromJson<GrassSettings>(JsonUtility.ToJson(initial));
            try
            {
                patch.SetObjects(surfaces,false);
                if(initial!=null)patch.SetObjects(initial.windOccluders??Array.Empty<GameObject>(),true);
                patch.settings.windOccluders=Array.Empty<GameObject>(); // Scene references live as GlobalObjectIds, never asset object references.
                AssetDatabase.CreateAsset(patch,path);AssetDatabase.SaveAssets();return patch;
            }
            catch { if(!AssetDatabase.Contains(patch))Object.DestroyImmediate(patch);throw; }
        }
    }
    [InitializeOnLoad]
    internal static class GrassPatchSceneSave
    {
        static GrassPatchSceneSave(){EditorSceneManager.sceneSaved+=Saved;}
        static void Saved(Scene scene)
        {
            string path=scene.path;
            EditorApplication.delayCall+=()=>
            {
                var current=SceneManager.GetActiveScene();if(current.path!=path||current.isDirty)return;
                foreach(string guid in AssetDatabase.FindAssets("t:GrassPatch",new[]{"Assets"}))
                {
                    var patch=AssetDatabase.LoadAssetAtPath<GrassPatch>(AssetDatabase.GUIDToAssetPath(guid));
                    if(!patch || patch.ScenePath!=path || !patch.PendingSceneSave)continue;
                    try{patch.RetireAfterSceneSave(current);}catch(Exception ex){Debug.LogWarning("World Grass: previous bake retained: "+ex.Message,patch);}
                }
            };
        }
    }
}

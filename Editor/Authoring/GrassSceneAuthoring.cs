using System;
using System.Linq;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace SilkyGrass.Editor
{
    internal static class GrassSceneAuthoring
    {
        internal static bool IsActive(SilkyGrassAuthoring a) => a && a.gameObject.scene.IsValid() &&
            a.gameObject.scene == SceneManager.GetActiveScene() && PrefabStageUtility.GetPrefabStage(a.gameObject)==null &&
            !EditorUtility.IsPersistent(a) && !EditorApplication.isPlayingOrWillChangePlaymode;
        internal static bool PlayMode => EditorApplication.isPlaying || EditorApplication.isPlayingOrWillChangePlaymode;
        internal static string OwnerId(SilkyGrassAuthoring a)
        {
            if(PlayMode || !a || EditorUtility.IsPersistent(a) || !a.gameObject.scene.IsValid() || PrefabStageUtility.GetPrefabStage(a.gameObject)!=null || string.IsNullOrEmpty(a.gameObject.scene.path))return "";
            var id=GlobalObjectId.GetGlobalObjectIdSlow(a);
            return id.targetObjectId!=0 && GlobalObjectId.GlobalObjectIdentifierToObjectSlow(id)==a ? id.ToString() : "";
        }
        internal static GrassPatch OwnedPatch(SilkyGrassAuthoring a)
        {
            if(PlayMode || !a)return null;
            var p=a.outputAsset as GrassPatch;
            // An unbuilt component has no owner link to verify. Do not make
            // Unity resolve a scene-wide GlobalObjectId just to display it.
            if(!p || !p.SceneManaged || p.ScenePath!=a.gameObject.scene.path)return null;
            string id=OwnerId(a);
            return !string.IsNullOrEmpty(id) && p.sceneOwnerId==id ? p : null;
        }
        // Play Mode is not an ownership/recovery operation. Use the serialized
        // link and the live child's current material references, not scene IDs
        // (which can trigger scene serialization and are unstable in Play Mode).
        // Never adopt or relink a patch here.
        internal static GrassPatch PreviewPatch(SilkyGrassAuthoring a)
        {
            if(!a || EditorUtility.IsPersistent(a))return null;
            var p=a.outputAsset as GrassPatch;
            if(!p || !p.SceneManaged || string.IsNullOrEmpty(p.ScenePath) || p.ScenePath!=a.gameObject.scene.path)return null;
            var materials=new HashSet<Material>(p.Materials(false).Concat(p.Materials(true)));
            if(materials.Count==0)return null;
            foreach(var renderer in a.GetComponentsInChildren<MeshRenderer>(true))
                if(renderer.GetComponentInParent<SilkyGrassAuthoring>(true)==a &&
                    renderer.sharedMaterials.Any(materials.Contains))return p;
            return null;
        }
        // Only used on explicit Build, never in the inspector's repaint path.
        static bool UsesGeneratedChild(SilkyGrassAuthoring a,GrassPatch p)
        {
            var references=p.References();
            return a.GetComponentsInChildren<MeshFilter>(true).Any(references.Matches);
        }
        static bool CanRecover(SilkyGrassAuthoring a,GrassPatch p,bool explicitlySelected=false)
        {
            if(!p || p.ScenePath!=a.gameObject.scene.path || string.IsNullOrEmpty(OwnerId(a)))return false;
            // Never take a live owner's asset, even if its component link has been cleared.
            var owner=p.SceneOwner;
            if(owner && owner!=a)return false;
            for(int i=0;i<SceneManager.sceneCount;i++)
            {
                var scene=SceneManager.GetSceneAt(i);if(!scene.isLoaded)continue;
                if(scene.GetRootGameObjects().SelectMany(g=>g.GetComponentsInChildren<SilkyGrassAuthoring>(true)).Any(other=>other!=a && other.outputAsset==p))return false;
            }
            if(a.outputAsset==p || UsesGeneratedChild(a,p))return true;
            // The asset picker explicitly authorizes reuse of a same-scene patch
            // with no other live owner, even if planting sources changed. Never
            // auto-adopt a standalone/orphaned patch by matching its recipe alone.
            // BakePatch still validates the old hierarchy before replacement.
            return explicitlySelected;
        }
        internal static GameObject[] Objects(SilkyGrassAuthoring a,bool shelter) =>
            (shelter?a.shelters:a.surfaces)??Array.Empty<GameObject>();
        internal static void SetObjects(SilkyGrassAuthoring a,GameObject[] objects,bool shelter)
        {
            if(!IsActive(a))throw new InvalidOperationException("Edit grass in the active scene, outside Prefab Mode.");
            if(objects.Any(g=>g && (EditorUtility.IsPersistent(g)||g.scene!=a.gameObject.scene)))
                throw new InvalidOperationException("Choose objects in the grass system's scene.");
            Undo.RecordObject(a,shelter?"Edit wind shelter":"Edit planting surfaces");
            if(shelter)a.shelters=objects;else a.surfaces=objects;
            Dirty(a);
        }
        internal static void Dirty(SilkyGrassAuthoring a)
        {
            // Scene/prefab persistence is an Edit Mode operation. Appearance
            // controls can still adjust the live materials during Play Mode.
            if(PlayMode)return;
            EditorUtility.SetDirty(a);PrefabUtility.RecordPrefabInstancePropertyModifications(a);
            EditorSceneManager.MarkSceneDirty(a.gameObject.scene);
        }
        internal static string Recipe(SilkyGrassAuthoring a) => a.includeChildren+"\n"+GrassPlacementMask.RecipeSettings(SettingsCopy(a))+"\n"+
            string.Join("\n",Objects(a,false).Select(GrassPatch.ObjectId))+"\n--\n"+string.Join("\n",Objects(a,true).Select(GrassPatch.ObjectId))+"\n--\n"+string.Join("\n",(a.exclusions??Array.Empty<GameObject>()).Select(GrassPatch.ObjectId));
        static GrassSettings SettingsCopy(SilkyGrassAuthoring a)
        {
            var s=JsonUtility.FromJson<GrassSettings>(JsonUtility.ToJson(a.settings));
            GrassCustomPlants.CopyReferences(a.settings,s);s.placementMask=a.settings.placementMask;s.windOccluders=Array.Empty<GameObject>();return s;
        }
        internal static bool SettingsChanged(SilkyGrassAuthoring a,GrassPatch p)
        {
            if(PlayMode)return false;
            try{return p && p.bakedRecipe!=Recipe(a);}catch{return true;}
        }
        internal static string BuildBlocker(SilkyGrassAuthoring a,bool thorough=false)
        {
            if(!IsActive(a))return "Open this system's scene outside Prefab Mode to build.";
            if(string.IsNullOrEmpty(OwnerId(a)))return "Save the scene before building this grass system.";
            var surfaces=Objects(a,false);var shelters=Objects(a,true);var exclusions=a.exclusions??Array.Empty<GameObject>();
            if(surfaces.Length==0)return "Add a planting surface to build.";
            if(surfaces.Any(g=>!g))return "Replace or remove missing planting surfaces.";
            if(shelters.Any(g=>!g))return "Replace or remove missing wind occluders in Wind.";
            if(exclusions.Any(g=>!g))return "Replace or remove missing grass blockers.";
            if(surfaces.Concat(shelters).Concat(exclusions).Any(g=>g.scene!=a.gameObject.scene))return "Use objects in this system's scene.";
            if(!thorough)return null;
            // A copied scene may contain an independent copy of the old rendered root.
            // Never remove that root automatically or silently add a second overlapping bake.
            var linked=a.outputAsset as GrassPatch;
            if(linked && linked.ScenePath!=a.gameObject.scene.path)
            {
                var references=linked.References();
                if(a.gameObject.scene.GetRootGameObjects().Any(go=>go.GetComponentsInChildren<MeshFilter>(true).Any(references.Matches)))
                    return "This copied scene contains grass from another scene. Remove the copied generated grass root before building separate data.";
            }
            if(GrassPatch.Filters(surfaces,a.includeChildren).Length+GrassPatch.Terrains(surfaces,a.includeChildren).Length==0)return "Add a mesh with a MeshFilter and MeshRenderer, or a Terrain with TerrainData.";
            // An ordinary generated child is expected after a successful build. A
            // duplicate of the system may carry a copy of another owner's output.
            if(linked && linked!=OwnedPatch(a) && !CanRecover(a,linked))
            {
                if(UsesGeneratedChild(a,linked))
                    return "This duplicated system contains copied grass output. Remove its generated child before building independent data.";
            }
            if(a.GetComponentsInParent<MeshFilter>(true).Any(GrassPatch.IsGrass))return "Keep the authoring component outside generated grass hierarchies.";
            try{foreach(var g in surfaces.Concat(shelters).Concat(exclusions))GrassPatch.ObjectId(g);}catch(Exception ex){return ex.Message;}
            return null;
        }
        internal static void Build(SilkyGrassAuthoring a,Action<string,float> progress,string newAssetPath=null)
        {
            string blocker=BuildBlocker(a,true);if(blocker!=null)throw new InvalidOperationException(blocker);
            string owner=OwnerId(a);
            var p=OwnedPatch(a);
            if(!p)
            {
                // Recover a lost scene link after Discard/Undo, or stale ownership
                // after scene/component migration. Prefer the exact owner, then
                // a valid linked patch or an unambiguous generated child.
                var patches=GrassAssetCleanup.Patches();
                var matches=patches.Where(x=>x.sceneOwnerId==owner && x.ScenePath==a.gameObject.scene.path).ToArray();
                if(matches.Length>1)throw new InvalidOperationException("More than one data asset claims this system. Resolve the ownership conflict first.");
                if(matches.Length==1)p=matches[0];
                if(!p && CanRecover(a,a.outputAsset as GrassPatch))p=a.outputAsset as GrassPatch;
                if(!p)
                {
                    var children=a.GetComponentsInChildren<MeshFilter>(true);
                    var attached=patches.Where(x=>children.Any(x.References().Matches)).ToArray();
                    if(attached.Length>1)throw new InvalidOperationException("More than one existing grass asset is attached to this system. Resolve the conflicting generated children first.");
                    if(attached.Length==1)
                    {
                        if(!CanRecover(a,attached[0]))throw new InvalidOperationException("This system contains generated grass belonging to another system. Remove the copied grass output before building independent data.");
                        p=attached[0];
                    }
                }
            }
            bool created=false;
            if(!p)
            {
                string path=newAssetPath??EditorUtility.SaveFilePanelInProject("Save or Reuse Grass Data",a.name+" Grass","asset","Choose a new data asset, or select the existing Grass Patch to rebuild in place.");
                if(string.IsNullOrEmpty(path))throw new OperationCanceledException();
                if(!path.StartsWith("Assets/",StringComparison.Ordinal) || !path.EndsWith(".asset",StringComparison.OrdinalIgnoreCase) || !AssetDatabase.IsValidFolder(System.IO.Path.GetDirectoryName(path).Replace('\\','/')))throw new InvalidOperationException("Choose a .asset file in an existing Assets folder.");
                var existing=AssetDatabase.LoadMainAssetAtPath(path);
                if(!existing && System.IO.File.Exists(path))
                {
                    AssetDatabase.ImportAsset(path,ImportAssetOptions.ForceSynchronousImport);
                    existing=AssetDatabase.LoadMainAssetAtPath(path);
                }
                if(existing)
                {
                    p=existing as GrassPatch;
                    if(!p || !CanRecover(a,p,true))throw new InvalidOperationException("The selected asset is not recoverable grass data for this system. Choose this system's own Grass Patch or a new asset name; other assets are not overwritten.");
                }
                else
                {
                    if(System.IO.File.Exists(path) || System.IO.File.Exists(path+".meta"))throw new InvalidOperationException("Unity cannot load the existing asset at this path. Reimport it or choose another path; the existing file is protected.");
                    p=ScriptableObject.CreateInstance<GrassPatch>();p.name=System.IO.Path.GetFileNameWithoutExtension(path);
                    p.sceneOwnerId=owner;p.sceneGuid=AssetDatabase.AssetPathToGUID(a.gameObject.scene.path);
                    AssetDatabase.CreateAsset(p,path);created=true;
                }
            }
            var oldSettings=p.settings;var oldSurfaces=p.surfaceIds;var oldShelters=p.shelterIds;var oldExclusions=p.exclusionIds;bool oldChildren=p.includeChildren;
            string oldOwner=p.sceneOwnerId,oldGuid=p.sceneGuid;
            try
            {
                // FindOutput and Commit must see the new owner to locate the old
                // child safely and parent the replacement. Roll back on failure.
                p.sceneOwnerId=owner;p.sceneGuid=AssetDatabase.AssetPathToGUID(a.gameObject.scene.path);
                p.settings=SettingsCopy(a);p.includeChildren=a.includeChildren;
                p.surfaceIds=Objects(a,false).Select(GrassPatch.ObjectId).ToArray();
                p.shelterIds=Objects(a,true).Select(GrassPatch.ObjectId).ToArray();
                p.exclusionIds=(a.exclusions??Array.Empty<GameObject>()).Select(GrassPatch.ObjectId).ToArray();
                var bake=p.BakeSettings();
                SilkyGrassBaker.BakePatch(GrassPatch.Filters(Objects(a,false),a.includeChildren),bake,p,progress,GrassPatch.Terrains(Objects(a,false),a.includeChildren));
            }
            catch
            {
                if(created)AssetDatabase.DeleteAsset(AssetDatabase.GetAssetPath(p));
                else{p.settings=oldSettings;p.surfaceIds=oldSurfaces;p.shelterIds=oldShelters;p.exclusionIds=oldExclusions;p.includeChildren=oldChildren;p.sceneOwnerId=oldOwner;p.sceneGuid=oldGuid;EditorUtility.SetDirty(p);AssetDatabase.SaveAssets();}
                throw;
            }
            // Do not link an uncommitted bake. The scene recipe remains independent of asset data.
            a.outputAsset=p;Dirty(a);
        }
        internal static IEnumerable<GrassPatch> SelectedPatches() => Selection.gameObjects
            .SelectMany(go=>go.GetComponentsInChildren<SilkyGrassAuthoring>(true))
            .Select(OwnedPatch).Where(p=>p).Distinct();
        [MenuItem("GameObject/Silky Grass/Create Grass System",false,29)]
        [MenuItem("Tools/Silky Grass/Create Grass System",false,-1)]
        static void Create()
        {
            var scene=SceneManager.GetActiveScene();
            if(!scene.IsValid() || PrefabStageUtility.GetCurrentPrefabStage()!=null || EditorApplication.isPlayingOrWillChangePlaymode)return;
            var selection=Selection.gameObjects.Where(g=>g.scene==scene).Distinct().ToArray();
            var go=new GameObject(selection.Length==1?selection[0].name+" Grass System":"Grass System");
            SceneManager.MoveGameObjectToScene(go,scene);
            Undo.RegisterCreatedObjectUndo(go,"Create Grass System");
            var a=Undo.AddComponent<SilkyGrassAuthoring>(go);a.surfaces=selection;Dirty(a);
            Selection.activeGameObject=go;
        }
    }
    // Standard Unity scene build pipeline: strip only the authoring component, not its
    // GameObject or children. VRChat's actual build/upload pipeline needs separate validation.
    #if UNITY_2023_2_OR_NEWER
    [BuildCallbackVersion(2)]
    #endif
    public sealed class GrassAuthoringBuildStrip : IProcessSceneWithReport
    {
        public int callbackOrder => 0;
        public void OnProcessScene(Scene scene,BuildReport report)
        {
            // AssetBundle/Addressables scene processing can also have no report.
            // Preserve authoring only during actual editor Play Mode, not a null-report build.
            if(report==null && !BuildPipeline.isBuildingPlayer && EditorApplication.isPlayingOrWillChangePlaymode)return;
            foreach(var root in scene.GetRootGameObjects())
                foreach(var a in root.GetComponentsInChildren<SilkyGrassAuthoring>(true))
                    Object.DestroyImmediate(a);
        }
    }
}

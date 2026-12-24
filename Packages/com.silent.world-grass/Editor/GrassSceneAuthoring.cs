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

namespace WorldGrass.Editor
{
    internal static class GrassSceneAuthoring
    {
        internal static bool IsActive(WorldGrassAuthoring a) => a && a.gameObject.scene.IsValid() &&
            a.gameObject.scene == SceneManager.GetActiveScene() && PrefabStageUtility.GetPrefabStage(a.gameObject)==null &&
            !EditorUtility.IsPersistent(a) && !EditorApplication.isPlayingOrWillChangePlaymode;
        internal static string OwnerId(WorldGrassAuthoring a)
        {
            if(!a || EditorUtility.IsPersistent(a) || !a.gameObject.scene.IsValid() || PrefabStageUtility.GetPrefabStage(a.gameObject)!=null || string.IsNullOrEmpty(a.gameObject.scene.path))return "";
            var id=GlobalObjectId.GetGlobalObjectIdSlow(a);
            return id.targetObjectId!=0 && GlobalObjectId.GlobalObjectIdentifierToObjectSlow(id)==a ? id.ToString() : "";
        }
        internal static GrassPatch OwnedPatch(WorldGrassAuthoring a)
        {
            var p=a.outputAsset as GrassPatch;
            string id=OwnerId(a);
            return p && !string.IsNullOrEmpty(id) && p.sceneOwnerId==id && p.ScenePath==a.gameObject.scene.path ? p : null;
        }
        internal static GameObject[] Objects(WorldGrassAuthoring a,bool shelter) =>
            (shelter?a.shelters:a.surfaces)??Array.Empty<GameObject>();
        internal static void SetObjects(WorldGrassAuthoring a,GameObject[] objects,bool shelter)
        {
            if(!IsActive(a))throw new InvalidOperationException("Edit grass in the active scene, outside Prefab Mode.");
            if(objects.Any(g=>g && (EditorUtility.IsPersistent(g)||g.scene!=a.gameObject.scene)))
                throw new InvalidOperationException("Choose objects in the grass system's scene.");
            Undo.RecordObject(a,shelter?"Edit wind shelter":"Edit planting surfaces");
            if(shelter)a.shelters=objects;else a.surfaces=objects;
            Dirty(a);
        }
        internal static void Dirty(WorldGrassAuthoring a)
        {
            EditorUtility.SetDirty(a);PrefabUtility.RecordPrefabInstancePropertyModifications(a);
            EditorSceneManager.MarkSceneDirty(a.gameObject.scene);
        }
        internal static string Recipe(WorldGrassAuthoring a) => a.includeChildren+"\n"+GrassPlacementMask.RecipeSettings(SettingsCopy(a))+"\n"+
            string.Join("\n",Objects(a,false).Select(GrassPatch.ObjectId))+"\n--\n"+string.Join("\n",Objects(a,true).Select(GrassPatch.ObjectId))+"\n--\n"+string.Join("\n",(a.exclusions??Array.Empty<GameObject>()).Select(GrassPatch.ObjectId));
        static GrassSettings SettingsCopy(WorldGrassAuthoring a)
        {
            var s=JsonUtility.FromJson<GrassSettings>(JsonUtility.ToJson(a.settings));
            GrassCustomPlants.CopyReferences(a.settings,s);s.placementMask=a.settings.placementMask;s.windOccluders=Array.Empty<GameObject>();return s;
        }
        internal static bool SettingsChanged(WorldGrassAuthoring a,GrassPatch p)
        {
            try{return p && p.bakedRecipe!=Recipe(a);}catch{return true;}
        }
        internal static string BuildBlocker(WorldGrassAuthoring a,bool thorough=false)
        {
            if(!IsActive(a))return "Open this system's scene outside Prefab Mode to build.";
            if(string.IsNullOrEmpty(OwnerId(a)))return "Save the scene before building this grass system.";
            var surfaces=Objects(a,false);var shelters=Objects(a,true);var exclusions=a.exclusions??Array.Empty<GameObject>();
            if(surfaces.Length==0)return "Add a planting surface to build.";
            if(surfaces.Any(g=>!g))return "Replace or remove missing planting surfaces.";
            if(shelters.Any(g=>!g))return "Replace or remove missing wind occluders in Wind.";
            if(exclusions.Any(g=>!g))return "Replace or remove missing exclusion volumes.";
            if(surfaces.Concat(shelters).Concat(exclusions).Any(g=>g.scene!=a.gameObject.scene))return "Use objects in this system's scene.";
            if(!thorough)return null;
            // A copied scene may contain an independent copy of the old rendered root.
            // Never remove that root automatically or silently add a second overlapping bake.
            var linked=a.outputAsset as GrassPatch;
            if(linked && linked.ScenePath!=a.gameObject.scene.path)
            {
                var meshes=new HashSet<Mesh>(linked.generated.Concat(linked.retired??Array.Empty<Object>()).OfType<Mesh>());
                if(a.gameObject.scene.GetRootGameObjects().Any(go=>go.GetComponentsInChildren<MeshFilter>(true).Any(f=>meshes.Contains(f.sharedMesh))))
                    return "This copied scene contains grass from another scene. Remove the copied generated grass root before building separate data.";
            }
            if(GrassPatch.Filters(surfaces,a.includeChildren).Length+GrassPatch.Terrains(surfaces,a.includeChildren).Length==0)return "Add a mesh with a MeshFilter and MeshRenderer, or a Terrain with TerrainData.";
            // An ordinary generated child is expected after a successful build. A
            // duplicate of the system may carry a copy of another owner's output.
            if(linked && linked!=OwnedPatch(a))
            {
                var meshes=new HashSet<Mesh>(linked.AllGenerated.OfType<Mesh>());
                if(a.GetComponentsInChildren<MeshFilter>(true).Any(f=>meshes.Contains(f.sharedMesh)))
                    return "This duplicated system contains copied grass output. Remove its generated child before building independent data.";
            }
            if(a.GetComponentsInParent<MeshFilter>(true).Any(GrassPatch.IsGrass))return "Keep the authoring component outside generated grass hierarchies.";
            try{foreach(var g in surfaces.Concat(shelters).Concat(exclusions))GrassPatch.ObjectId(g);}catch(Exception ex){return ex.Message;}
            return null;
        }
        internal static void Build(WorldGrassAuthoring a,Action<string,float> progress,string newAssetPath=null)
        {
            string blocker=BuildBlocker(a,true);if(blocker!=null)throw new InvalidOperationException(blocker);
            var p=OwnedPatch(a);
            if(!p)
            {
                // A first bake followed by Discard/Undo may leave its asset on disk but
                // remove the scene link. Reuse only an exact owner match, never a duplicate's data.
                string owner=OwnerId(a);
                var matches=GrassAssetCleanup.Patches().Where(x=>x.sceneOwnerId==owner && x.ScenePath==a.gameObject.scene.path).ToArray();
                if(matches.Length>1)throw new InvalidOperationException("More than one data asset claims this system. Clean unused grass data or resolve the ownership conflict first.");
                if(matches.Length==1)p=matches[0];
            }
            bool created=!p;
            if(created)
            {
                // A duplicated component or a Save As scene never takes ownership of the old bake.
                string path=newAssetPath??EditorUtility.SaveFilePanelInProject("Save Grass Data",a.name+" Grass","asset","Choose where to store this system's generated meshes, textures and materials.");
                if(string.IsNullOrEmpty(path))throw new OperationCanceledException();
                if(!path.StartsWith("Assets/",StringComparison.Ordinal) || !path.EndsWith(".asset",StringComparison.OrdinalIgnoreCase) || !AssetDatabase.IsValidFolder(System.IO.Path.GetDirectoryName(path).Replace('\\','/')))throw new InvalidOperationException("Choose a .asset file in an existing Assets folder.");
                if(System.IO.File.Exists(path))throw new InvalidOperationException("Choose a new asset path.");
                if(AssetDatabase.LoadMainAssetAtPath(path))throw new InvalidOperationException("Choose a new asset name. This system cannot overwrite another system's data.");
                p=ScriptableObject.CreateInstance<GrassPatch>();p.name=System.IO.Path.GetFileNameWithoutExtension(path);
                p.sceneOwnerId=OwnerId(a);p.sceneGuid=AssetDatabase.AssetPathToGUID(a.gameObject.scene.path);
                AssetDatabase.CreateAsset(p,path);
            }
            var oldSettings=p.settings;var oldSurfaces=p.surfaceIds;var oldShelters=p.shelterIds;var oldExclusions=p.exclusionIds;bool oldChildren=p.includeChildren;
            try
            {
                p.settings=SettingsCopy(a);p.includeChildren=a.includeChildren;
                p.surfaceIds=Objects(a,false).Select(GrassPatch.ObjectId).ToArray();
                p.shelterIds=Objects(a,true).Select(GrassPatch.ObjectId).ToArray();
                p.exclusionIds=(a.exclusions??Array.Empty<GameObject>()).Select(GrassPatch.ObjectId).ToArray();
                var bake=p.BakeSettings();
                WorldGrassBaker.BakePatch(GrassPatch.Filters(Objects(a,false),a.includeChildren),bake,p,progress,GrassPatch.Terrains(Objects(a,false),a.includeChildren));
            }
            catch
            {
                if(created)AssetDatabase.DeleteAsset(AssetDatabase.GetAssetPath(p));
                else{p.settings=oldSettings;p.surfaceIds=oldSurfaces;p.shelterIds=oldShelters;p.exclusionIds=oldExclusions;p.includeChildren=oldChildren;EditorUtility.SetDirty(p);AssetDatabase.SaveAssets();}
                throw;
            }
            // Do not link an uncommitted bake. The scene recipe remains independent of asset data.
            a.outputAsset=p;Dirty(a);
        }
        internal static IEnumerable<GrassPatch> SelectedPatches() => Selection.gameObjects
            .SelectMany(go=>go.GetComponentsInChildren<WorldGrassAuthoring>(true))
            .Select(OwnedPatch).Where(p=>p).Distinct();
        [MenuItem("GameObject/World Grass/Create Grass System",false,29)]
        [MenuItem("Tools/World Grass/Create Grass System",false,-1)]
        static void Create()
        {
            var scene=SceneManager.GetActiveScene();
            if(!scene.IsValid() || PrefabStageUtility.GetCurrentPrefabStage()!=null || EditorApplication.isPlayingOrWillChangePlaymode)return;
            var selection=Selection.gameObjects.Where(g=>g.scene==scene).Distinct().ToArray();
            var go=new GameObject(selection.Length==1?selection[0].name+" Grass System":"Grass System");
            SceneManager.MoveGameObjectToScene(go,scene);
            Undo.RegisterCreatedObjectUndo(go,"Create Grass System");
            var a=Undo.AddComponent<WorldGrassAuthoring>(go);a.surfaces=selection;Dirty(a);
            Selection.activeGameObject=go;
        }
    }
    // Standard Unity scene build pipeline: strip only the authoring component, not its
    // GameObject or children. VRChat's actual build/upload pipeline needs separate validation.
    public sealed class GrassAuthoringBuildStrip : IProcessSceneWithReport
    {
        public int callbackOrder => 0;
        public void OnProcessScene(Scene scene,BuildReport report)
        {
            if(report==null)return; // Do not modify the scene on entry to Play Mode.
            foreach(var root in scene.GetRootGameObjects())
                foreach(var a in root.GetComponentsInChildren<WorldGrassAuthoring>(true))
                    Object.DestroyImmediate(a);
        }
    }
}

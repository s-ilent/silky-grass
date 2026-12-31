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
    // AssetDatabase dependencies are file-level, not sub-asset local-file-ID level.
    // Only the clean, loaded owning scene can be checked at object granularity.
    // Any other file depending on this patch conservatively protects all its sub-assets.
    internal static class GrassAssetCleanup
    {
        internal static GrassPatch[] Patches() => AssetDatabase.FindAssets("t:GrassPatch",new[]{"Assets"})
            .Select(g=>AssetDatabase.LoadAssetAtPath<GrassPatch>(AssetDatabase.GUIDToAssetPath(g)))
            .Where(p=>p).Distinct().ToArray();

        static bool FileReferences(string path,string excludedScene)
        {
            var files=AssetDatabase.GetAllAssetPaths().Where(p=>
                (p.StartsWith("Assets/",StringComparison.Ordinal) || p.StartsWith("Packages/",StringComparison.Ordinal)) &&
                !string.Equals(p,path,StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(p,excludedScene,StringComparison.OrdinalIgnoreCase) &&
                !AssetDatabase.IsValidFolder(p)).ToArray();
            // Batch the dependency query to avoid a native round trip per asset.
            return files.Length>0 && AssetDatabase.GetDependencies(files,false).Contains(path,StringComparer.OrdinalIgnoreCase);
        }
        static bool References(Object source,HashSet<Object> candidates)
        {
            if(!source)return false;
            // Geometry and pixel payloads cannot contain references to other generated
            // assets. Avoid walking millions of native vertex/texture data elements.
            if(source is Mesh || source is Texture || source is Transform)return false;
            if(source is Material material && material.GetTexturePropertyNames().Any(n=>candidates.Contains(material.GetTexture(n))))return true;
            using(var serialized=new SerializedObject(source))
            {
                var property=serialized.GetIterator();
                int count=0;
                while(property.Next(true))
                {
                    // Fail closed for pathological/cyclic managed-reference graphs.
                    if(++count>1000000)throw new InvalidOperationException("The reference data is too large to check safely.");
                    if(property.propertyType==SerializedPropertyType.ObjectReference && candidates.Contains(property.objectReferenceValue))return true;
                    if(property.propertyType==SerializedPropertyType.ExposedReference && candidates.Contains(property.exposedReferenceValue))return true;
                }
            }
            return false;
        }
        static bool LoadedReferences(HashSet<Object> candidates,string patchPath,Scene owner)
        {
            for(int i=0;i<SceneManager.sceneCount;i++)
            {
                var scene=SceneManager.GetSceneAt(i);if(!scene.isLoaded)continue;
                foreach(var root in scene.GetRootGameObjects())
                    foreach(var component in root.GetComponentsInChildren<Component>(true))
                    {
                        // A missing script in the excluded owner scene could hide an asset reference.
                        if(!component){if(scene==owner || scene.isDirty)return true;continue;}
                        if(References(component,candidates))return true;
                    }
            }
            // Unsaved persistent asset edits may not yet be present in the dependency database.
            foreach(var o in Resources.FindObjectsOfTypeAll<Object>())
            {
                if(!o || !EditorUtility.IsPersistent(o) || !EditorUtility.IsDirty(o) || AssetDatabase.GetAssetPath(o)==patchPath)continue;
                if(References(o,candidates))return true;
            }
            return false;
        }
        static bool SafeContext => !EditorApplication.isPlayingOrWillChangePlaymode && PrefabStageUtility.GetCurrentPrefabStage()==null;
        internal static void Retire(GrassPatch patch,Scene scene)
        {
            if(!SafeContext || !scene.isLoaded || scene.isDirty || scene.path!=patch.ScenePath)return;
            string path=AssetDatabase.GetAssetPath(patch);
            if(string.IsNullOrEmpty(path))return;
            // Never delete a foreign reference, even if a serialized ownership list was edited.
            var current=new HashSet<Object>(patch.generated??Array.Empty<Object>());
            var candidates=new HashSet<Object>((patch.retired??Array.Empty<Object>()).Where(o=>o && !current.Contains(o) && AssetDatabase.IsSubAsset(o) && AssetDatabase.GetAssetPath(o)==path));
            patch.cleanupNote=null;
            try
            {
                if(candidates.Count>0)
                {
                    if(FileReferences(path,scene.path)) { patch.cleanupNote="Previous data kept: another project asset or scene references this grass data.";return; }
                    if(LoadedReferences(candidates,path,scene)) { patch.cleanupNote="Previous data kept: a loaded object still references it, or has missing scripts.";return; }
                    foreach(var o in AssetDatabase.LoadAllAssetsAtPath(path))
                        if(o && o!=patch && !candidates.Contains(o) && References(o,candidates))
                        { patch.cleanupNote="Previous data kept: another sub-asset still references it.";return; }
                    foreach(var o in candidates)
                    {
                        // Destroy only verified, owned sub-assets. Never delete their parent asset here.
                        try { if(o && AssetDatabase.IsSubAsset(o) && AssetDatabase.GetAssetPath(o)==path)Object.DestroyImmediate(o,true); }
                        catch(Exception ex){Debug.LogWarning("Silky Grass: could not remove "+o.name+": "+ex.Message,patch);}
                    }
                }
                // Keep any undeleted owned assets for the next attempt. Drop stale/null/foreign bookkeeping only.
                patch.retired=candidates.Where(o=>o && AssetDatabase.IsSubAsset(o) && AssetDatabase.GetAssetPath(o)==path).ToArray();
                var remaining=new HashSet<Object>(patch.retired);
                patch.previousBakes=(patch.previousBakes??Array.Empty<GrassPatch.BakeGeneration>()).Where(g=>g.assets!=null && g.assets.Any(remaining.Contains)).ToArray();
                EditorUtility.SetDirty(patch);AssetDatabase.SaveAssetIfDirty(patch);
            }
            catch(Exception ex){patch.cleanupNote="Previous data kept: reference checks could not finish.";Debug.LogWarning("Silky Grass: cleanup deferred: "+ex.Message,patch);}
        }
        static bool CanTrash(GrassPatch patch)
        {
            if(!SafeContext || !patch || !patch.SceneManaged)return false; // Standalone authoring assets are user documents.
            string path=AssetDatabase.GetAssetPath(patch);
            if(string.IsNullOrEmpty(path) || !path.StartsWith("Assets/",StringComparison.Ordinal))return false;
            var owned=new HashSet<Object>(patch.AllGenerated);
            var all=AssetDatabase.LoadAllAssetsAtPath(path);
            // Do not trash a container with user-added or otherwise untracked sub-assets.
            if(all.Any(o=>o && o!=patch && !owned.Contains(o)))return false;
            var references=new HashSet<Object>(all.Where(o=>o));
            // Do not exclude even the owning scene for a whole-file deletion.
            return !FileReferences(path,null) && !LoadedReferences(references,path,default(Scene));
        }
        // One batched dependency scan for all immutable, individually stored
        // carriers. A dirty object or missing script conservatively protects the
        // entire unreferenced set. Only the explicit cleanup command calls this.
        static Mesh[] UnusedCarriers()
        {
            if(!SafeContext)return Array.Empty<Mesh>();
            var candidates=GrassCarrierCache.CleanupCandidates();
            if(candidates.Length==0)return candidates;
            var paths=new HashSet<string>(candidates.Select(AssetDatabase.GetAssetPath),StringComparer.OrdinalIgnoreCase);
            var files=AssetDatabase.GetAllAssetPaths().Where(p=>
                (p.StartsWith("Assets/",StringComparison.Ordinal) || p.StartsWith("Packages/",StringComparison.Ordinal)) &&
                !paths.Contains(p) && !AssetDatabase.IsValidFolder(p)).ToArray();
            var dependencies=new HashSet<string>(files.Length>0?AssetDatabase.GetDependencies(files,false):Array.Empty<string>(),StringComparer.OrdinalIgnoreCase);
            var unused=candidates.Where(m=>!dependencies.Contains(AssetDatabase.GetAssetPath(m))).ToArray();
            if(unused.Length>0 && LoadedReferences(new HashSet<Object>(unused.Cast<Object>()),null,default(Scene)))return Array.Empty<Mesh>();
            return unused;
        }
        [MenuItem("Tools/Silky Grass/Clean Up Unused Grass Data",false,90)]
        static void CleanUnused()
        {
            if(!SafeContext){EditorUtility.DisplayDialog("Clean Up Unused Grass Data","Exit Play Mode or Prefab Mode before cleaning up grass data.","OK");return;}
            var candidates=new List<GrassPatch>();Mesh[] carriers=Array.Empty<Mesh>();
            try
            {
                var patches=Patches();
                for(int i=0;i<patches.Length;i++)
                {
                    var patch=patches[i];
                    if(EditorUtility.DisplayCancelableProgressBar("Checking unused grass data",patch.name,(float)i/Math.Max(1,patches.Length)))return;
                    var scene=SceneManager.GetSceneByPath(patch.ScenePath);
                    if(patch.PendingSceneSave && scene.isLoaded && !scene.isDirty)
                    {
                        try{patch.RetireAfterSceneSave(scene);}catch(Exception ex){Debug.LogWarning("Silky Grass: previous build kept: "+ex.Message,patch);}
                    }
                    if(CanTrash(patch))candidates.Add(patch);
                }
                if(EditorUtility.DisplayCancelableProgressBar("Checking unused grass data","Checking shared mesh references",1f))return;
                carriers=UnusedCarriers();
            }
            catch(Exception ex){EditorUtility.DisplayDialog("Clean Up Unused Grass Data","Cleanup stopped without moving anything to Trash: "+ex.Message,"OK");return;}
            finally{EditorUtility.ClearProgressBar();}
            if(candidates.Count==0 && carriers.Length==0){EditorUtility.DisplayDialog("Clean Up Unused Grass Data","No unused grass data or shared carrier meshes were found. Referenced data and standalone Grass Patches are kept.","OK");return;}
            string paths=string.Join("\n",candidates.Select(AssetDatabase.GetAssetPath).Concat(carriers.Select(AssetDatabase.GetAssetPath)));
            if(!EditorUtility.DisplayDialog("Move unused grass data to Trash?","These unused grass data assets and shared carrier meshes have no detected references from the project or loaded scenes. Standalone Grass Patches and source assets are not affected. This cannot be undone.\n\n"+paths,"Move to Trash","Cancel"))return;
            int removed=0,removedCarriers=0;
            foreach(var patch in candidates)
            {
                try{if(CanTrash(patch) && AssetDatabase.MoveAssetToTrash(AssetDatabase.GetAssetPath(patch)))removed++;}
                catch(Exception ex){Debug.LogWarning("Silky Grass: data kept: "+ex.Message,patch);}
            }
            try
            {
                // Recheck immediately before trashing, and only remove the entries
                // explicitly listed in the confirmation (not newly orphaned meshes).
                var confirmed=new HashSet<Mesh>(carriers);
                foreach(var mesh in carriers.Length==0?Array.Empty<Mesh>():UnusedCarriers())
                    if(confirmed.Contains(mesh) && GrassCarrierCache.IsShared(mesh) && AssetDatabase.MoveAssetToTrash(AssetDatabase.GetAssetPath(mesh)))removedCarriers++;
            }
            catch(Exception ex){Debug.LogWarning("Silky Grass: shared carrier cleanup deferred: "+ex.Message);}
            EditorUtility.DisplayDialog("Clean Up Unused Grass Data",$"Moved {removed} of {candidates.Count} unused grass data assets and {removedCarriers} of {carriers.Length} shared carrier meshes to Trash. Anything that could not be checked or removed was kept.","OK");
        }
    }
}

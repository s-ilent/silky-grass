using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Experimental.Rendering;
using Object = UnityEngine.Object;

namespace SilkyGrass.Editor
{
    public static partial class SilkyGrassBaker
    {
        static void LogDispatch(Baker b,GrassPatch patch,long legacyDraws,long logicalVertices)
        {
            long carrierBytes=0,sharedBytes=0;
            foreach(var mesh in patch.generated.OfType<Mesh>().Distinct())
            {
                long bytes=0;
                for(int stream=0;stream<mesh.vertexBufferCount;stream++)bytes+=(long)mesh.vertexCount*mesh.GetVertexBufferStride(stream);
                for(int sub=0;sub<mesh.subMeshCount;sub++)bytes+=(long)mesh.GetIndexCount(sub)*(mesh.indexFormat==IndexFormat.UInt16?2:4);
                carrierBytes+=bytes;if(GrassCarrierCache.IsShared(mesh))sharedBytes+=bytes;
            }
            string path=AssetDatabase.GetAssetPath(patch);
            string editorSize=System.IO.File.Exists(path)?$"{new System.IO.FileInfo(path).Length/1048576.0:F2} MiB":"unavailable";
            Debug.Log($"Silky Grass dispatch: {legacyDraws:N0} equivalent 16-bit rectangle renderers -> {b.rendererCount:N0} current renderers; {logicalVertices:N0} logical -> {b.submittedSlots:N0} allocated vertices before culling, {b.carrierVertices:N0} unique carrier vertices. This is not a measured frame batch count.",b.root);
            Debug.Log($"Silky Grass storage: {carrierBytes/1048576.0:F2} MiB current carrier vertex/index payload ({sharedBytes/1048576.0:F2} MiB project-shared, {b.sharedCarrierHits} reused / {b.sharedCarrierCreated} new shared meshes); editor asset {editorSize}; {patch.retired?.Count(o=>o!=null)??0} retired subassets pending safe cleanup. Editor asset size is not the VRChat bundle size.",b.root);
        }
        static void Rollback(Baker b,GrassPatch patch)
        {
            if(b.root)Object.DestroyImmediate(b.root);
            var retained=new HashSet<Object>(patch.AllGenerated);
            foreach(var o in b.pending)if(o && !retained.Contains(o))
            {
                string objectPath=AssetDatabase.GetAssetPath(o),patchPath=AssetDatabase.GetAssetPath(patch);
                if(!string.IsNullOrEmpty(patchPath) && objectPath==patchPath && o!=patch && !AssetDatabase.IsMainAsset(o))Object.DestroyImmediate(o,true);
                else if(string.IsNullOrEmpty(objectPath) && !EditorUtility.IsPersistent(o))Object.DestroyImmediate(o);
                else Debug.LogWarning("Silky Grass: unexpected persistent object retained during rollback: "+o.name,patch);
            }
            AssetDatabase.SaveAssets();
        }
    }
}

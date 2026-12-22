using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using Object = UnityEngine.Object;

namespace WorldGrass.Editor
{
    internal static class GrassStorageDiagnostics
    {
        // Optional small real Unity API smoke test. Never uses an existing grass asset.
        [MenuItem("Tools/World Grass/Utilities/Test generated asset storage")]
        static void TestStorage()
        {
            string path=AssetDatabase.GenerateUniqueAssetPath("Assets/World Grass Storage Test.asset");
            GrassPatch patch=null;
            var pending=new List<Object>();
            try
            {
                patch=ScriptableObject.CreateInstance<GrassPatch>();
                AssetDatabase.CreateAsset(patch,path);
                var wide=SystemInfo.IsFormatSupported(GraphicsFormat.R16G16B16A16_UNorm,FormatUsage.Sample);
                var tex=wide ? new Texture2D(4,4,GraphicsFormat.R16G16B16A16_UNorm,TextureCreationFlags.None) : new Texture2D(4,4,TextureFormat.RGBA32,false,true);
                tex.name="roots";pending.Add(tex);
                if(wide){var words=new ushort[64];words[0]=12345;tex.SetPixelData(words,0);}
                else{var pixels=new Color32[16];pixels[0]=new Color32(57,48,0,0);tex.SetPixels32(pixels);}
                tex.Apply(false,false);
                var mesh=new Mesh{name="carrier"};pending.Add(mesh);
                mesh.vertices=new[]{Vector3.zero,Vector3.right,Vector3.up};mesh.triangles=new[]{0,1,2};
                var shader=Shader.Find("World Grass/Opaque Comparative");
                if(!shader)throw new InvalidOperationException("World Grass shader not found.");
                var material=new Material(shader){name="grass"};pending.Add(material);material.SetTexture("_Roots",tex);
                patch.StorePending(pending);
                patch.generated=pending.ToArray();EditorUtility.SetDirty(patch);AssetDatabase.SaveAssetIfDirty(patch);
                AssetDatabase.ImportAsset(path,ImportAssetOptions.ForceSynchronousImport|ImportAssetOptions.ForceUpdate);
                var saved=AssetDatabase.LoadMainAssetAtPath(path) as GrassPatch;
                if(!saved || saved.generated.Length!=3 || Array.Exists(saved.generated,o=>!o || !AssetDatabase.IsSubAsset(o) || AssetDatabase.GetAssetPath(o)!=path))
                    throw new InvalidOperationException("Generated asset references did not survive import.");
                if(!(saved.generated[0] is Texture2D storedTexture) || !(saved.generated[1] is Mesh storedMesh) || !(saved.generated[2] is Material storedMaterial) ||
                    storedMaterial.GetTexture("_Roots")!=storedTexture || storedMesh.vertexCount!=3)
                    throw new InvalidOperationException("Saved material or mesh payload did not survive import.");
                if(wide ? storedTexture.GetPixelData<ushort>(0)[0]!=12345 : storedTexture.GetPixels32()[0].r!=57)
                    throw new InvalidOperationException("Saved placement texel did not survive import.");
                Debug.Log("World Grass: generated asset storage test passed ("+(wide?"RGBA16 UNorm":"RGBA8")+").");
            }
            catch(Exception ex){Debug.LogException(ex);}
            finally
            {
                // Only the freshly allocated test path and transient test objects are ours.
                if(patch && AssetDatabase.GetAssetPath(patch)==path)AssetDatabase.DeleteAsset(path);
                foreach(var o in pending)if(o && !EditorUtility.IsPersistent(o) && string.IsNullOrEmpty(AssetDatabase.GetAssetPath(o)))Object.DestroyImmediate(o);
                if(patch && !EditorUtility.IsPersistent(patch))Object.DestroyImmediate(patch);
            }
        }
    }
}

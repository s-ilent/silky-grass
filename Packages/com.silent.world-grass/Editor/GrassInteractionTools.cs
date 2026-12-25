using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace WorldGrass.Editor
{
    // No SDK references: the UdonSharp sample is imported separately, on request.
    public static class GrassInteractionTools
    {
        const string Folder="Assets/WorldGrassInteraction";
        [MenuItem("Tools/Silky Grass/Utilities/Interaction/Create field assets")]
        static void CreateFieldAssets()
        {
            var shader=Shader.Find("Silky Grass/Interaction Field Update");
            if(!shader||!shader.isSupported||ShaderUtil.ShaderHasError(shader))
            {Debug.LogError("Silky Grass: interaction update shader is missing or unsupported.");return;}
            if(!SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.ARGBHalf))
            {Debug.LogError("Silky Grass: signed ARGBHalf render textures are required.");return;}
            if(!AssetDatabase.IsValidFolder(Folder))AssetDatabase.CreateFolder("Assets","WorldGrassInteraction");
            var assets=new List<UnityEngine.Object>();
            for(int i=0;i<2;i++)
            {
                var rt=new RenderTexture(512,512,0,RenderTextureFormat.ARGBHalf,RenderTextureReadWrite.Linear)
                {name=i==0?"Interaction A":"Interaction B",filterMode=FilterMode.Bilinear,wrapMode=TextureWrapMode.Clamp,
                    useMipMap=false,autoGenerateMips=false,antiAliasing=1};
                AssetDatabase.CreateAsset(rt,AssetDatabase.GenerateUniqueAssetPath(Folder+"/"+rt.name+".renderTexture"));assets.Add(rt);
            }
            var mat=new Material(shader){name="Interaction Update"};
            AssetDatabase.CreateAsset(mat,AssetDatabase.GenerateUniqueAssetPath(Folder+"/Interaction Update.mat"));assets.Add(mat);
            AssetDatabase.SaveAssets();Selection.objects=assets.ToArray();
            Debug.Log("Silky Grass: field assets created. Assign the two textures and update material to the imported WorldGrassInteraction UdonSharp sample.");
        }
        [MenuItem("Tools/Silky Grass/Utilities/Interaction/Enable on selected grass")]
        static void Enable()=>SetSelected(true);
        [MenuItem("Tools/Silky Grass/Utilities/Interaction/Disable on selected grass")]
        static void Disable()=>SetSelected(false);
        static void SetSelected(bool enabled)
        {
            var materials=new HashSet<Material>(Selection.objects.OfType<Material>());
            foreach(var patch in Selection.objects.OfType<GrassPatch>().Concat(GrassSceneAuthoring.SelectedPatches()).Distinct())foreach(var m in patch.Materials(false).Concat(patch.Materials(true)))materials.Add(m);
            foreach(var go in Selection.gameObjects)
                foreach(var r in go.GetComponentsInChildren<MeshRenderer>(true))
                    foreach(var m in r.sharedMaterials)if(m)materials.Add(m);
            int count=0;
            foreach(var m in materials)
            {
                if(!m||!m.shader||!m.shader.name.StartsWith("Silky Grass/Opaque ",StringComparison.Ordinal)||!m.HasProperty("_InteractionInfluence"))continue;
                Undo.RecordObject(m,"Silky Grass interaction");
                if(enabled)m.EnableKeyword("WG_INTERACTION");else m.DisableKeyword("WG_INTERACTION");
                EditorUtility.SetDirty(m);count++;
            }
            AssetDatabase.SaveAssets();Debug.Log($"Silky Grass: {(enabled?"enabled":"disabled")} interaction on {count} material(s). Refresh optional Light Volumes shaders first if needed.");
        }
    }
}

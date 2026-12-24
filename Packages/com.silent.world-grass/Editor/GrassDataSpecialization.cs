using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Experimental.Rendering;

namespace WorldGrass.Editor
{
    // One optional vertex keyword. Only the editor may select it after validating
    // the actual texture layout; legacy and partially packed materials stay dynamic.
    internal static class GrassDataSpecialization
    {
        internal const string Keyword="WG_MODERN_DATA";
        static bool IsGrass(Material m) => m && m.shader &&
            (m.shader.name=="World Grass/Opaque Comparative" || m.shader.name=="World Grass/Opaque Comparative (Light Volumes)" || m.shader.name=="World Grass/Opaque Custom Plant" || m.shader.name=="World Grass/Opaque Custom Plant (Light Volumes)");
        static bool HasPair(Material m,string flag,string a,string b,GraphicsFormat format)
        {
            if(!m.HasProperty(flag)||m.GetFloat(flag)<=.5f)return false;
            var tex=m.GetTexture(a) as Texture2D;
            return tex && tex==m.GetTexture(b) && tex.graphicsFormat==format;
        }
        internal static bool CanUse(Material m)
        {
            if(!IsGrass(m)||m.IsKeywordEnabled("WG_BAKED")||!m.shader.keywordSpace.FindKeyword(Keyword).isValid)return false;
            var roots=m.GetTexture("_Roots") as Texture2D;
            if(!roots||roots.graphicsFormat!=GraphicsFormat.R16G16B16A16_UNorm||m.GetFloat("_RootWide")<=.5f)return false;
            if(m.IsKeywordEnabled("WG_NORMALS")&&m.IsKeywordEnabled("WG_TRAITS")&&
                !HasPair(m,"_PackedNormalTraits","_Traits","_Normals",GraphicsFormat.R8G8B8A8_UNorm))return false;
            if(m.IsKeywordEnabled("WG_SURFACE")&&m.IsKeywordEnabled("WG_WIND_EXPOSURE")&&
                !HasPair(m,"_PackedSurfaceExposure","_Surface","_WindExposure",GraphicsFormat.R16G16B16A16_UNorm))return false;
            return true;
        }
        static void Apply(bool enable)
        {
            var mats=new HashSet<Material>();
            foreach(var patch in GrassSceneAuthoring.SelectedPatches())foreach(var m in patch.Materials(false))mats.Add(m);
            foreach(var obj in Selection.objects)
            {
                if(obj is Material mat)mats.Add(mat);
                if(obj is GrassPatch patch)foreach(var m in patch.Materials(false))mats.Add(m);
                if(obj is GameObject go)
                    foreach(var renderer in go.GetComponentsInChildren<Renderer>(true))
                        foreach(var m in renderer.sharedMaterials)mats.Add(m);
            }
            int changed=0, skipped=0;
            foreach(var m in mats)
            {
                if(!IsGrass(m))continue;
                bool use=enable&&CanUse(m);
                if(enable&&!use)skipped++;
                if(m.IsKeywordEnabled(Keyword)==use)continue;
                Undo.RecordObject(m,"World Grass data specialization");
                if(use)m.EnableKeyword(Keyword);else m.DisableKeyword(Keyword);
                EditorUtility.SetDirty(m);changed++;
            }
            AssetDatabase.SaveAssets();
            Debug.Log($"World Grass format specialization: {changed} shared material(s) changed, {skipped} incompatible material(s) kept on the dynamic path.");
        }
        [MenuItem("Tools/World Grass/Utilities/Data Formats/Enable specialization on selection")]
        static void Enable()=>Apply(true);
        [MenuItem("Tools/World Grass/Utilities/Data Formats/Disable specialization on selection")]
        static void Disable()=>Apply(false);
    }
}

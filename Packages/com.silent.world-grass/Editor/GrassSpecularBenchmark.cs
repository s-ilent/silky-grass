using System.Linq;
using UnityEditor;
using UnityEngine;

namespace WorldGrass.Editor
{
    // Live comparison on built materials. No bake, recipe mutation or keyword
    // expansion. A rebuild may restore the saved appearance profile.
    internal static class GrassSpecularBenchmark
    {
        const string Menu="Tools/World Grass/Benchmarks/Specular/";
        static Material[] Targets()=>Selection.objects.OfType<Material>()
            .Concat(Selection.objects.OfType<GrassPatch>().Concat(GrassSceneAuthoring.SelectedPatches())
                .Distinct().SelectMany(p=>p.Materials(false)))
            .Concat(Selection.gameObjects.SelectMany(g=>g.GetComponentsInChildren<MeshRenderer>(true))
                .SelectMany(r=>r.sharedMaterials))
            .Where(m=>m && m.shader && m.shader.name.StartsWith("World Grass/") && m.HasProperty("_SpecularModel"))
            .Distinct().ToArray();
        static void Set(float mode,string label)
        {
            var materials=Targets();if(materials.Length==0)return;
            Undo.RecordObjects(materials,"Compare grass specular");
            foreach(var m in materials){m.SetFloat("_SpecularModel",mode);EditorUtility.SetDirty(m);}
            SceneView.RepaintAll();
            int enabled=materials.Count(m=>m.IsKeywordEnabled("WG_SPECULAR"));
            Debug.Log($"World Grass: {label} specular on {materials.Length} selected materials ({enabled} with specular enabled). No rebuild required.");
        }
        [MenuItem(Menu+"A - Legacy",false,10)] static void Legacy()=>Set(0,"Legacy");
        [MenuItem(Menu+"B - Filtered (default)",false,11)] static void Filtered()=>Set(1,"Filtered");
        [MenuItem(Menu+"C - Ground-aligned",false,12)] static void Ground()=>Set(2,"Ground-aligned");
        [MenuItem(Menu+"A - Legacy",true)] [MenuItem(Menu+"B - Filtered (default)",true)]
        [MenuItem(Menu+"C - Ground-aligned",true)] static bool Validate()=>Targets().Length>0;
    }
}

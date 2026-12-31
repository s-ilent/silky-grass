using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace SilkyGrass.Editor
{
    // Explicit developer-only override for reproducible A/B bakes. The normal
    // authoring inspector has no representation or texture-resolution controls.
    internal static class GrassPlacementBenchmark
    {
        const string Menu="Tools/Silky Grass/Benchmarks/Placement/";
        static Object[] Targets()=>Selection.objects.OfType<GrassPatch>().Where(p=>!p.SceneManaged).Cast<Object>()
            .Concat(Selection.gameObjects.SelectMany(g=>g.GetComponentsInChildren<SilkyGrassAuthoring>(true)).Cast<Object>()).Distinct().ToArray();
        static void Set(GrassPlacementStorage mode)
        {
            var targets=Targets();if(targets.Length==0)return;
            Undo.RecordObjects(targets,"Change placement benchmark override");
            foreach(var target in targets)
            {
                var recipe=target is GrassPatch patch?patch.settings:((SilkyGrassAuthoring)target).settings;
                recipe.placementStorage=mode;
                // Reset former artist-facing resolution overrides for a clean A/B baseline.
                if(mode==GrassPlacementStorage.Auto)recipe.fieldResolution=GrassSurfaceField.DefaultResolution;
                EditorUtility.SetDirty(target);
                if(target is SilkyGrassAuthoring authoring)EditorSceneManager.MarkSceneDirty(authoring.gameObject.scene);
            }
            Debug.Log("Silky Grass: set placement to "+mode+" on "+targets.Length+" selected recipe(s). Rebuild grass to apply.");
        }
        [MenuItem(Menu+"Automatic",false,10)] static void Auto()=>Set(GrassPlacementStorage.Auto);
        [MenuItem(Menu+"Surface Field",false,11)] static void Field()=>Set(GrassPlacementStorage.SurfaceField);
        [MenuItem(Menu+"Triangle Records",false,12)] static void Triangles()=>Set(GrassPlacementStorage.TriangleRecords);
        [MenuItem(Menu+"Explicit Roots (Legacy Baseline)",false,13)] static void Roots()=>Set(GrassPlacementStorage.ExplicitRoots);
        [MenuItem(Menu+"Automatic",true)] [MenuItem(Menu+"Surface Field",true)]
        [MenuItem(Menu+"Triangle Records",true)] [MenuItem(Menu+"Explicit Roots (Legacy Baseline)",true)]
        static bool Validate()=>Targets().Length>0;
    }
}

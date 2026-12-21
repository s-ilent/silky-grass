using System;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace WorldGrass.Editor
{
    public static class WorldGrassSamples
    {
        [MenuItem("Tools/World Grass/Create Comparison Surfaces")]
        static void Create()
        {
            const string baseFolder="Assets/GeneratedGrass";
            if(!AssetDatabase.IsValidFolder(baseFolder))AssetDatabase.CreateFolder("Assets","GeneratedGrass");
            string folder="Samples_"+Guid.NewGuid().ToString("N").Substring(0,8);
            AssetDatabase.CreateFolder(baseFolder,folder);folder=baseFolder+"/"+folder;
            var root=new GameObject("World Grass comparison surfaces");
            var shader=Shader.Find("Standard");if(!shader)throw new InvalidOperationException("Requires Built-in Render Pipeline.");
            var mat=new Material(shader){color=new Color(.23f,.33f,.12f)};AssetDatabase.CreateAsset(mat,folder+"/ground.mat");
            int number=0;
            void Surface(string name,Vector3 origin,Vector3 alongX,Vector3 alongZ)
            {
                var mesh=new Mesh{name=name};mesh.vertices=new[]{Vector3.zero,alongX,alongZ,alongX+alongZ};
                mesh.triangles=new[]{0,2,1,1,2,3};mesh.RecalculateNormals();mesh.RecalculateBounds();
                AssetDatabase.CreateAsset(mesh,$"{folder}/surface{number++}.asset");
                var go=new GameObject(name);go.transform.SetParent(root.transform,false);go.transform.position=origin;
                go.AddComponent<MeshFilter>().sharedMesh=mesh;go.AddComponent<MeshRenderer>().sharedMaterial=mat;
            }
            Surface("Dense 32m meadow",new Vector3(-16,0,-16),new Vector3(32,0,0),new Vector3(0,0,32));
            Surface("Roadside verge A",new Vector3(80,0,-32),new Vector3(2,0,0),new Vector3(0,0,64));
            Surface("Roadside verge B",new Vector3(88,0,-32),new Vector3(2,0,0),new Vector3(0,0,64));
            Surface("Sloped bank",new Vector3(91,0,-32),new Vector3(6,3,0),new Vector3(0,0,64));
            Surface("Elevated planting surface",new Vector3(80,6,-8),new Vector3(2,0,0),new Vector3(0,0,16));
            Undo.RegisterCreatedObjectUndo(root,"Create grass comparison surfaces");EditorSceneManager.MarkSceneDirty(root.scene);AssetDatabase.SaveAssets();Selection.activeGameObject=root;
            Debug.Log("Select the comparison root and bake. Camera waypoints: (0, 1.7, -12), (84, 1.7, -28), (84, 1.7, 0), (84, 7.7, 0). Switch only one backend on at a time.",root);
        }
    }
}

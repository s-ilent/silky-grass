using System;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace WorldGrass.Editor
{
    public static class WorldGrassSamples
    {
        [MenuItem("Tools/World Grass/Examples/Create Comparison Surfaces")]
        static void Create()
        {
            const string baseFolder="Assets/Grass Examples";
            if(!AssetDatabase.IsValidFolder(baseFolder))AssetDatabase.CreateFolder("Assets","Grass Examples");
            string folder=AssetDatabase.GenerateUniqueAssetPath(baseFolder+"/Comparison Surfaces");
            AssetDatabase.CreateFolder(baseFolder,System.IO.Path.GetFileName(folder));
            var root=new GameObject("World Grass comparison surfaces");
            var shader=Shader.Find("Standard");if(!shader)throw new InvalidOperationException("Requires Built-in Render Pipeline.");
            var mat=new Material(shader){color=new Color(.23f,.33f,.12f)};AssetDatabase.CreateAsset(mat,folder+"/ground.mat");
            int number=0;
            void Surface(string name,Vector3 origin,Vector3 alongX,Vector3 alongZ)
            {
                var mesh=new Mesh{name=name};mesh.vertices=new[]{Vector3.zero,alongX,alongZ,alongX+alongZ};
                mesh.uv=new[]{Vector2.zero,Vector2.right,Vector2.up,Vector2.one};
                mesh.colors=new[]{new Color(1,1,1,.35f),new Color(.7f,.9f,.6f,1),new Color(.6f,.7f,.9f,.35f),Color.white};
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
            Surface("LOD transition strip (96m)",new Vector3(-96,0,40),new Vector3(96,0,0),new Vector3(0,0,3));
            // Distinct material tint and UV texture make surface inheritance visible in a simple sample.
            var tex=new Texture2D(64,64,TextureFormat.RGBA32,false,false){name="Planting color gradient",wrapMode=TextureWrapMode.Clamp};
            var pixels=new Color32[64*64];for(int y=0;y<64;y++)for(int x=0;x<64;x++)pixels[y*64+x]=(Color32)Color.Lerp(new Color(.25f,.42f,.13f),new Color(.65f,.62f,.29f),x/63f);
            tex.SetPixels32(pixels);tex.Apply();AssetDatabase.CreateAsset(tex,folder+"/gradient.asset");
            var varied=new Material(shader){color=Color.white,mainTexture=tex};AssetDatabase.CreateAsset(varied,folder+"/gradient.mat");
            Surface("Surface inheritance sample",new Vector3(-16,0,20),new Vector3(12,0,0),new Vector3(0,0,6));
            root.transform.GetChild(root.transform.childCount-1).GetComponent<MeshRenderer>().sharedMaterial=varied;
            // Separate selectable wall: never part of the planting hierarchy.
            var wall=GameObject.CreatePrimitive(PrimitiveType.Cube);wall.name="Wind exposure sample occluder (select separately)";
            wall.transform.position=new Vector3(-4,1.5f,0);wall.transform.localScale=new Vector3(.4f,3,10);
            UnityEngine.Object.DestroyImmediate(wall.GetComponent<BoxCollider>());
            Undo.RegisterCreatedObjectUndo(wall,"Create wind exposure sample wall");
            Undo.RegisterCreatedObjectUndo(root,"Create grass comparison surfaces");EditorSceneManager.MarkSceneDirty(root.scene);AssetDatabase.SaveAssets();Selection.activeGameObject=root;
            Debug.Log("Select the comparison root and bake. Camera waypoints: (0, 1.7, -12), (84, 1.7, -28), (84, 1.7, 0), (84, 7.7, 0). LOD strip: move along Z from 40 toward 0, or along X from -96 toward 0. Switch only one backend on at a time.",root);
        }
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace WorldGrass.Editor
{
    // Explicit editor-only scene generation. No scene assets or benchmark scripts in the core build.
    internal sealed class GrassTestRange : EditorWindow
    {
        internal static readonly string[] VisualCases={"Density","Species","Slopes and layers","Placement and inheritance","Wind shelter","Interaction (SDK setup)","Lighting","LOD and canopy","Large coordinates"};
        internal static readonly string[] BenchCases={"Dense field","Roadside strips","Disconnected islands","Large landscape","Mixed species","Lighting and Light Volumes"};
        int category, selected, precision;
        static readonly string[] PrecisionNames={"FP32","Mixed","Relative","Mixed-relative"};
        bool lightVolumes;
        [MenuItem("Tools/World Grass/Examples/Test Range")]
        static void Open()=>GetWindow<GrassTestRange>("Grass Test Range");
        void OnGUI()
        {
            EditorGUILayout.LabelField("World Grass Test Range",EditorStyles.boldLabel);
            EditorGUILayout.HelpBox("Create one isolated, saved test scene with its own generated data. Existing scenes and assets are not overwritten.",MessageType.Info);
            int next=GUILayout.Toolbar(category,new[]{"Visual cases","Benchmarks"});
            if(next!=category){category=next;selected=0;}
            var names=category==0?VisualCases:BenchCases;
            selected=EditorGUILayout.Popup("Test case",Mathf.Clamp(selected,0,names.Length-1),names);
            bool benchmark=category==1;
            if(benchmark)precision=EditorGUILayout.Popup("Precision",precision,PrecisionNames);
            if(benchmark && selected==5)lightVolumes=EditorGUILayout.Toggle(new GUIContent("Use Light Volumes","Requires Light Volumes 3.x. Add actual volume data before timing."),lightVolumes);
            if(benchmark)EditorGUILayout.HelpBox("Import the Standalone Renderer Benchmark sample first. Run in a standalone player; keep this scene out of VRChat uploads.",MessageType.None);
            if(!benchmark && selected==5)EditorGUILayout.HelpBox("The scene contains a receiver and reference patch. Import the optional UdonSharp sample and configure its field driver separately.",MessageType.None);
            using(new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode))
                if(GUILayout.Button("Create and bake scene",GUILayout.Height(27)))
                {
                    if(!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())return;
                    try{Generate(benchmark,selected,benchmark&&selected==5&&lightVolumes,precision);}
                    catch(OperationCanceledException){Debug.LogWarning("World Grass test creation cancelled. The isolated test folder and last saved scene were retained.");}
                    catch(Exception ex){Debug.LogException(ex);}
                    finally{EditorUtility.ClearProgressBar();}
                }
            EditorGUILayout.Space();
            EditorGUILayout.HelpBox("Select a camera in the generated scene and use Tools > World Grass > Examples > Use selected test camera. See the Test Range sample README for expected results.",MessageType.None);
        }
        [MenuItem("Tools/World Grass/Examples/Use selected test camera")]
        static void SelectCamera()
        {
            var c=Selection.activeGameObject?Selection.activeGameObject.GetComponent<Camera>():null;
            if(!c || c.gameObject.scene!=SceneManager.GetActiveScene())return;
            // Only cameras inside the explicitly marked test camera group are affected.
            var parent=c.transform.parent;
            if(!parent || parent.name!="Test Cameras")return;
            foreach(var other in parent.GetComponentsInChildren<Camera>(true))
            {Undo.RecordObject(other,"Select test camera");other.enabled=other==c;}
            EditorSceneManager.MarkSceneDirty(c.gameObject.scene);
            var view=SceneView.lastActiveSceneView;
            if(view)view.LookAt(c.transform.position+c.transform.forward*5,c.transform.rotation,5,false,true);
        }
        [MenuItem("Tools/World Grass/Examples/Use selected test camera",true)]
        static bool CanSelectCamera()=>Selection.activeGameObject && Selection.activeGameObject.GetComponent<Camera>() && Selection.activeGameObject.transform.parent && Selection.activeGameObject.transform.parent.name=="Test Cameras";

        internal static string Generate(bool benchmark,int index,bool lv=false,int precision=0)
        {
            var names=benchmark?BenchCases:VisualCases;
            if(precision<0||precision>=PrecisionNames.Length)throw new ArgumentOutOfRangeException(nameof(precision));
            if(index<0||index>=names.Length)throw new ArgumentOutOfRangeException(nameof(index));
            Type runner=null;
            if(benchmark)
            {
                runner=TypeCache.GetTypesDerivedFrom<MonoBehaviour>().FirstOrDefault(t=>t.FullName=="WorldGrass.Benchmark.WorldGrassBenchmark");
                if(runner==null || runner.GetField("storedRoots")==null)throw new InvalidOperationException("Import or update the Standalone Renderer Benchmark sample in Package Manager first.");
            }
            if(lv)GrassLightVolumes.Generate(); // Fail before replacing the open scene.
            if(PrefabStageUtility.GetCurrentPrefabStage()!=null)throw new InvalidOperationException("Exit Prefab Mode before creating a test scene.");
            const string baseFolder="Assets/World Grass Tests";
            if(!AssetDatabase.IsValidFolder(baseFolder))AssetDatabase.CreateFolder("Assets","World Grass Tests");
            string title=(benchmark?"Benchmark - ":"Visual - ")+names[index];
            string folder=AssetDatabase.GenerateUniqueAssetPath(baseFolder+"/"+title);
            string guid=AssetDatabase.CreateFolder(baseFolder,Path.GetFileName(folder));
            folder=AssetDatabase.GUIDToAssetPath(guid);
            if(string.IsNullOrEmpty(folder))throw new IOException("Could not create test folder.");
            var scene=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
            var b=new Builder(folder);
            b.Setup();
            if(benchmark)b.Benchmark(index,lv,precision);else b.Visual(index);
            string path=folder+"/Test.unity";
            if(!EditorSceneManager.SaveScene(scene,path))throw new IOException("Could not save test scene.");
            var timer=System.Diagnostics.Stopwatch.StartNew();
            for(int i=0;i<b.systems.Count;i++)
            {
                var a=b.systems[i];int system=i;
                GrassSceneAuthoring.Build(a,(stage,f)=>{
                    if(EditorUtility.DisplayCancelableProgressBar(title,a.name+": "+stage,(system+f)/b.systems.Count))throw new OperationCanceledException();
                },folder+"/Grass "+(i+1).ToString("D2")+".asset");
                var p=GrassSceneAuthoring.OwnedPatch(a);
                if(!p || !p.HasBake)throw new InvalidOperationException("Test bake did not commit: "+a.name);
                // Names are useful in the hierarchy; ownership is based on mesh references, not names.
                p.FindOutput().name=a.name+" (rendered)";
                if(b.tuning.TryGetValue(a,out var tune))foreach(var m in p.Materials(false).Concat(p.Materials(true)))
                {tune(m);EditorUtility.SetDirty(m);}
                AssetDatabase.SaveAssets();
                if(!EditorSceneManager.SaveScene(scene))throw new IOException("Could not save baked test scene.");
            }
            timer.Stop();
            if(benchmark)b.AttachRunner(runner,title+" / "+PrecisionNames[precision]+(lv?" / LV receiver":" / base lighting"),timer.Elapsed.TotalSeconds);
            AssetDatabase.SaveAssets();
            if(!EditorSceneManager.SaveScene(scene))throw new IOException("Could not save final test scene.");
            Selection.activeGameObject=b.cameras[0].gameObject;
            SelectCamera(); // mark dirty; save the camera activation as well
            if(!EditorSceneManager.SaveScene(scene))throw new IOException("Could not save test camera selection.");
            Debug.Log("World Grass test scene created: "+path+". See the Test Range README for expected results.");
            return path;
        }
        sealed class Builder
        {
            readonly string folder;
            int serial;
            Material ground,paving,gradient;
            Transform sources,authoring,cameraGroup;
            internal readonly List<WorldGrassAuthoring> systems=new List<WorldGrassAuthoring>();
            internal readonly List<Camera> cameras=new List<Camera>();
            internal readonly Dictionary<WorldGrassAuthoring,Action<Material>> tuning=new Dictionary<WorldGrassAuthoring,Action<Material>>();
            internal Builder(string folder){this.folder=folder;}
            T Store<T>(T asset) where T:Object
            {AssetDatabase.CreateAsset(asset,folder+"/Source "+(++serial).ToString("D3")+(asset is Material?".mat":".asset"));return asset;}
            internal void Setup()
            {
                var standard=Shader.Find("Standard");if(!standard)throw new InvalidOperationException("Requires the Built-in Render Pipeline.");
                ground=Store(new Material(standard){name="Plantable soil",color=new Color(.28f,.37f,.15f)});
                paving=Store(new Material(standard){name="Paving",color=new Color(.37f,.38f,.39f)});
                var tex=new Texture2D(64,4,TextureFormat.RGBA32,false,false){name="Soil gradient",wrapMode=TextureWrapMode.Clamp};
                var pixels=new Color[64*4];for(int i=0;i<pixels.Length;i++)pixels[i]=Color.Lerp(new Color(.16f,.32f,.09f),new Color(.64f,.45f,.19f),(i%64)/63f);
                tex.SetPixels(pixels);tex.Apply();Store(tex);
                gradient=Store(new Material(standard){name="Plantable gradient",mainTexture=tex,color=Color.white});
                sources=new GameObject("Test Surfaces").transform;authoring=new GameObject("Grass Systems").transform;cameraGroup=new GameObject("Test Cameras").transform;
                var light=new GameObject("Sun").AddComponent<Light>();light.type=LightType.Directional;light.intensity=1.1f;light.shadows=LightShadows.Soft;light.transform.rotation=Quaternion.Euler(40,-30,0);RenderSettings.sun=light;
                RenderSettings.ambientMode=AmbientMode.Trilight;RenderSettings.ambientSkyColor=new Color(.44f,.48f,.55f);RenderSettings.ambientEquatorColor=new Color(.33f,.34f,.28f);RenderSettings.ambientGroundColor=new Color(.18f,.17f,.15f);RenderSettings.fog=false;
            }
            GameObject Plane(string name,Vector3 at,float width,float depth,float rise=0,Material mat=null)
            {
                var mesh=new Mesh{name=name};mesh.vertices=new[]{Vector3.zero,new Vector3(width,rise,0),new Vector3(0,0,depth),new Vector3(width,rise,depth)};
                mesh.uv=new[]{Vector2.zero,Vector2.right,Vector2.up,Vector2.one};mesh.colors=new[]{new Color(1,1,1,.3f),Color.white,new Color(1,1,1,.3f),Color.white};
                mesh.triangles=new[]{0,2,1,1,2,3};mesh.RecalculateNormals();mesh.RecalculateBounds();Store(mesh);
                var go=new GameObject(name);go.transform.SetParent(sources,false);go.transform.position=at;go.AddComponent<MeshFilter>().sharedMesh=mesh;go.AddComponent<MeshRenderer>().sharedMaterial=mat?mat:ground;return go;
            }
            GameObject Wall(string name,Vector3 pos,Vector3 size)
            {
                var g=GameObject.CreatePrimitive(PrimitiveType.Cube);g.name=name;g.transform.SetParent(sources,false);g.transform.position=pos;g.transform.localScale=size;g.GetComponent<MeshRenderer>().sharedMaterial=paving;return g;
            }
            Camera View(string name,Vector3 pos,Vector3 target)
            {
                var c=new GameObject(name).AddComponent<Camera>();c.transform.SetParent(cameraGroup,false);c.transform.SetPositionAndRotation(pos,Quaternion.LookRotation(target-pos));c.fieldOfView=60;c.nearClipPlane=.05f;c.farClipPlane=250;c.clearFlags=CameraClearFlags.SolidColor;c.backgroundColor=new Color(.57f,.66f,.75f);c.enabled=cameras.Count==0;cameras.Add(c);return c;
            }
            WorldGrassAuthoring System(string name,GrassSettings settings,params GameObject[] surfaces)
            {
                var g=new GameObject(name);g.transform.SetParent(authoring,false);var a=g.AddComponent<WorldGrassAuthoring>();a.settings=settings;a.surfaces=surfaces;a.includeChildren=false;systems.Add(a);return a;
            }
            static GrassSettings Settings(float density=512)=>new GrassSettings{density=density,seed=1978,maxBlades=1000000};
            static void Toggle(Material m,string property,string keyword,bool enabled)
            {if(!m.HasProperty(property))return;m.SetFloat(property,enabled?1:0);if(enabled)m.EnableKeyword(keyword);else m.DisableKeyword(keyword);}
            static void Precision(Material m,bool mixed,bool relative)
            {Toggle(m,"_MixedPrecision","WG_MIXED_PRECISION",mixed);Toggle(m,"_RelativeGeometry","WG_RELATIVE_GEOMETRY",relative);}
            internal void Visual(int index)
            {
                switch(index)
                {
                    case 0:
                        int[] densities={64,128,256,512,1024};
                        for(int i=0;i<densities.Length;i++){
                            float x=i*5;var s=Settings(densities[i]);s.clumpDensity=0;
                            System(densities[i]+" blades per m2",s,Plane("Density "+densities[i],new Vector3(x,0,0),4,6));
                            View("Density "+densities[i],new Vector3(x+2,1.7f,-2),new Vector3(x+2,.2f,3));}
                        break;
                    case 1:
                        var profiles=GrassSpeciesLibrary.Profiles();
                        for(int i=0;i<profiles.Length+1;i++){
                            float x=i*5;var s=Settings();s.defaultSpeciesWeight=0;s.species=i<profiles.Length?new[]{profiles[i]}:profiles;
                            string label=i<profiles.Length?profiles[i].name:"Mixed species";
                            System(label,s,Plane(label,new Vector3(x,0,0),4,6));View(label,new Vector3(x+2,1.7f,-2),new Vector3(x+2,.2f,3));}
                        break;
                    case 2:
                        var slopes=new List<GameObject>();int[] angles={0,25,45,55,70};
                        for(int i=0;i<angles.Length;i++)slopes.Add(Plane(angles[i]+" degrees",new Vector3(i*4,0,0),3,5,3*Mathf.Tan(angles[i]*Mathf.Deg2Rad)));
                        slopes.Add(Plane("Lower layer",new Vector3(0,0,8),5,5));slopes.Add(Plane("Upper layer",new Vector3(0,2,8),5,5));
                        System("50 degree slope threshold",Settings(256),slopes.ToArray());
                        View("Slope threshold",new Vector3(8,5,-9),new Vector3(8,1,2));View("Stacked surfaces",new Vector3(2.5f,2.7f,5),new Vector3(2.5f,1,10));break;
                    case 3:
                        var p=Settings();p.materialFilter="Plantable";p.vertexColors=GrassVertexColorMode.AmbientOcclusionAlpha;
                        System("Material filter and surface inheritance",p,
                            Plane("Gradient with AO",Vector3.zero,5,8,0,gradient),Plane("Excluded paving",new Vector3(5,0,0),2,8,0,paving),Plane("Plain soil",new Vector3(7,0,0),5,8));
                        View("Filtered strip",new Vector3(6,3,-5),new Vector3(6,0,4));break;
                    case 4:
                        for(int i=0;i<2;i++){
                            float z=i*15;var s=Settings(256);s.bakeWindExposure=i==1;s.clumpDensity=s.clumpHeight=s.clumpOrientation=0;
                            var wall=Wall("Barrier "+i,new Vector3(3,1.5f,z+4),new Vector3(.4f,3,8));
                            var a=System(i==0?"Shelter disabled":"Shelter enabled",s,Plane("Shelter field "+i,new Vector3(0,0,z),12,8));a.shelters=new[]{wall};
                            tuning[a]=m=>{if(m.HasProperty("_WindDirection"))m.SetVector("_WindDirection",new Vector4(1,0,0,0));if(m.HasProperty("_WindStrength"))m.SetFloat("_WindStrength",.45f);};
                            View(a.name,new Vector3(7,3,z-4),new Vector3(7,0,z+4));}
                        break;
                    case 5:
                        for(int i=0;i<2;i++){
                            var s=Settings();s.interactiveDeformation=i==1;
                            System(i==0?"Interaction reference":"Interaction receiver (requires SDK driver)",s,Plane("Contact field "+i,new Vector3(i*10,0,0),8,8));}
                        View("Interaction pair",new Vector3(9,4,-6),new Vector3(9,0,4));break;
                    case 6:
                        for(int i=0;i<4;i++){
                            int mode=i;float x=i*6;string label=new[]{"Diffuse only","Specular","Transmission","Both"}[i];
                            var a=System(label,Settings(),Plane(label,new Vector3(x,0,0),5,8));
                            Wall("Shadow caster "+label,new Vector3(x+2.5f,1.3f,5),new Vector3(2.5f,2.6f,.5f));
                            tuning[a]=m=>{Toggle(m,"_Specular","WG_SPECULAR",(mode&1)!=0);Toggle(m,"_Transmission","WG_TRANSMISSION",(mode&2)!=0);};
                            View(label+" front",new Vector3(x+2.5f,1.6f,-2),new Vector3(x+2.5f,.2f,4));View(label+" back",new Vector3(x+2.5f,1.6f,10),new Vector3(x+2.5f,.2f,4));}
                        break;
                    case 7:
                        for(int i=0;i<2;i++){
                            var s=Settings(256);s.aggregateLOD=i==1;float x=i*12;
                            System(i==0?"Blade LOD only":"With aggregate canopy",s,Plane("96m strip "+i,new Vector3(x,0,0),8,100));
                            View(i==0?"Blade strip":"Canopy strip",new Vector3(x+4,1.7f,-2),new Vector3(x+4,.2f,24));}
                        break;
                    case 8:
                        foreach(float offset in new[]{0f,1000f,10000f,100000f}){
                            for(int i=0;i<4;i++){
                                int mode=i;float x=offset+i*5;string label=offset.ToString("0")+"m "+new[]{"FP32","Mixed","Relative","Mixed relative"}[i];
                                var s=Settings(256);s.clumpDensity=s.clumpHeight=s.clumpOrientation=0;
                                var a=System(label,s,Plane(label,new Vector3(x,0,0),4,5));tuning[a]=m=>Precision(m,(mode&1)!=0,(mode&2)!=0);
                                View(label,new Vector3(x+2,1.6f,-2),new Vector3(x+2,.2f,2));}}
                        break;
                    default:throw new ArgumentOutOfRangeException(nameof(index));
                }
            }
            internal void Benchmark(int index,bool lv,int precision)
            {
                var s=Settings();s.backends=GrassBackend.All;s.aggregateLOD=false;s.interactiveDeformation=false;s.useLightVolumes=lv;
                var fields=new List<GameObject>();
                switch(index)
                {
                    case 0:fields.Add(Plane("Dense field",new Vector3(-12,0,0),24,24));break;
                    case 1:fields.Add(Plane("Verge left",new Vector3(-5,0,0),2,64));fields.Add(Plane("Verge right",new Vector3(3,0,0),2,64));break;
                    case 2:for(int z=0;z<3;z++)for(int x=0;x<3;x++)fields.Add(Plane("Island "+x+" "+z,new Vector3(-14+x*12,0,z*12),4,4));break;
                    case 3:s.density=64;fields.Add(Plane("Large landscape",new Vector3(-48,0,0),96,48));break;
                    case 4:s.species=GrassSpeciesLibrary.Profiles();fields.Add(Plane("Mixed species",new Vector3(-12,0,0),24,24));break;
                    case 5:fields.Add(Plane("Lighting field",new Vector3(-12,0,0),24,24));Wall("Shadow caster",new Vector3(0,2,12),new Vector3(8,4,1));break;
                    default:throw new ArgumentOutOfRangeException(nameof(index));
                }
                var a=System("Benchmark grass",s,fields.ToArray());tuning[a]=m=>Precision(m,(precision&1)!=0,(precision&2)!=0);
                View("Entry",new Vector3(0,1.7f,-3),new Vector3(0,.3f,12));
                View("Inside",new Vector3(index==1?4:0,1.7f,9),new Vector3(index==1?4:0,.3f,22));
                View("Overview",new Vector3(0,10,-10),new Vector3(0,0,22));
            }
            internal void AttachRunner(Type type,string label,double bakeSeconds)
            {
                var patch=GrassSceneAuthoring.OwnedPatch(systems.Single());var root=patch.FindOutput();
                var runner=new GameObject("Standalone benchmark (not for VRChat)").AddComponent(type);
                var so=new SerializedObject(runner);
                so.FindProperty("grassRoot").objectReferenceValue=root.transform;
                so.FindProperty("benchmarkCamera").objectReferenceValue=cameras[0];
                so.FindProperty("runLabel").stringValue=label;
                // The sample may have been imported at an older version; require the current runner.
                if(so.FindProperty("storedRoots")==null)throw new InvalidOperationException("Reimport the current Standalone Renderer Benchmark sample.");
                so.FindProperty("storedRoots").intValue=patch.rootCount;
                so.FindProperty("storedBlocks").intValue=patch.blockCount;
                so.FindProperty("bakeSeconds").doubleValue=bakeSeconds;
                so.FindProperty("assetFileBytes").longValue=new FileInfo(AssetDatabase.GetAssetPath(patch)).Length;
                var views=so.FindProperty("views");views.arraySize=cameras.Count;
                for(int i=0;i<cameras.Count;i++){
                    var v=views.GetArrayElementAtIndex(i);v.FindPropertyRelative("name").stringValue=cameras[i].name;
                    v.FindPropertyRelative("position").vector3Value=cameras[i].transform.position;v.FindPropertyRelative("euler").vector3Value=cameras[i].transform.eulerAngles;}
                so.ApplyModifiedPropertiesWithoutUndo();
            }
        }
    }
}

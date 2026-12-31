using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEngine;
using UnityEngine.Profiling;

namespace SilkyGrass.Benchmark
{
    // Standalone desktop test only. Never add this behaviour to a VRChat world.
    [UnityEngine.Scripting.APIUpdating.MovedFrom(true, "WorldGrass.Benchmark", "Assembly-CSharp", "WorldGrassBenchmark")]
    public sealed class SilkyGrassBenchmark : MonoBehaviour
    {
        [Serializable] public struct View
        {
            public string name;
            public Vector3 position;
            [InspectorName("Rotation (Euler)")] public Vector3 euler;
        }
        [InspectorName("Grass root")] public Transform grassRoot;
        [InspectorName("Benchmark camera")] public Camera benchmarkCamera;
        public View[] views = {
            new View { name="meadow", position=new Vector3(0,1.7f,-12), euler=new Vector3(8,0,0) },
            new View { name="verge", position=new Vector3(84,1.7f,-28), euler=new Vector3(5,0,0) },
            new View { name="elevated", position=new Vector3(84,7.7f,0), euler=new Vector3(15,0,0) },
            new View { name="lod", position=new Vector3(-48,1.7f,10), euler=new Vector3(2,0,0) }
        };
        [Min(16)][InspectorName("Warmup frames")] public int warmupFrames=120;
        [Min(16)][InspectorName("Sample frames")] public int sampleFrames=240;
        [Range(1,10)] public int repeats=3;
        [InspectorName("Freeze animation")] public bool freezeAnimation=true;
        [Tooltip("Label for this run in environment.txt, for example FP32, mixed, relative or mixed-relative.")]
        [InspectorName("Run label")] public string runLabel="";
        [HideInInspector] public int storedRoots, storedBlocks;
        [HideInInspector] public double bakeSeconds;
        [HideInInspector] public long assetFileBytes;
        readonly List<string> materialProfiles=new List<string>();
        readonly List<string> geometryProfiles=new List<string>();
        static readonly string[] Modes={"Camera","Native","Regional","Baked"};
        readonly FrameTiming[] timings=new FrameTiming[1];
        struct Sample
        {
            public int view, mode, repeat, frame;
            public FrameTiming timing;
        }
        readonly List<Sample> samples=new List<Sample>();
        static readonly CultureInfo Invariant=CultureInfo.InvariantCulture;
        static string Csv(string s)=>"\""+(s??"").Replace("\"","\"\"")+"\"";
        static string Number(double value)=>value.ToString("R",Invariant);

        IEnumerator Start()
        {
            if(!grassRoot||!benchmarkCamera||views==null||views.Length==0)
            { Debug.LogError("Silky Grass benchmark: assign the built grass root, a camera and at least one view.");yield break; }
            var backends=new GameObject[Modes.Length];
            for(int i=0;i<Modes.Length;i++)
            {
                Transform child=grassRoot.Find(Modes[i]);
                if(!child){Debug.LogError("Silky Grass benchmark requires a build with all four renderers: missing "+Modes[i]+".");yield break;}
                backends[i]=child.gameObject;
            }
            if(!grassRoot.gameObject.activeInHierarchy||!benchmarkCamera.isActiveAndEnabled)
            { Debug.LogError("Silky Grass benchmark: grass root and camera must be active.");yield break; }
            if(Camera.allCamerasCount!=1 || Camera.allCameras[0]!=benchmarkCamera)
            { Debug.LogError("Silky Grass benchmark: enable only the assigned camera.");yield break; }
            if(!FrameTimingManager.IsFeatureEnabled())
            { Debug.LogError("Silky Grass benchmark: enable Frame Timing Stats or run a Development Player build.");yield break; }
            // Inspect shared materials before timing, including inactive comparison groups.
            // Record actual shader keywords rather than assuming the inspector float matches them.
            materialProfiles.Clear();
            geometryProfiles.Clear();
            for(int i=0;i<backends.Length;i++){DescribeMaterials(backends[i],Modes[i]);DescribeGeometry(backends[i],Modes[i]);}
            var aggregate=grassRoot.Find("Shared distant aggregate (optional)");
            bool aggregateActive=aggregate&&aggregate.gameObject.activeSelf;
            bool[] active=new bool[backends.Length];for(int i=0;i<active.Length;i++)active[i]=backends[i].activeSelf;
            int oldVsync=QualitySettings.vSyncCount,oldRate=Application.targetFrameRate;
            float oldScale=Time.timeScale; bool oldDynamic=benchmarkCamera.allowDynamicResolution;
            Vector3 oldPosition=benchmarkCamera.transform.position;Quaternion oldRotation=benchmarkCamera.transform.rotation;
            QualitySettings.vSyncCount=0;Application.targetFrameRate=-1;benchmarkCamera.allowDynamicResolution=false;
            if(freezeAnimation)Time.timeScale=0;
            if(aggregate)aggregate.gameObject.SetActive(false);
            int warmup=Mathf.Max(16,warmupFrames),frames=Mathf.Max(16,sampleFrames),rounds=Mathf.Clamp(repeats,1,10);
            samples.Capacity=checked(views.Length*5*rounds*frames);
            ulong lastTimestamp=0;
            try
            {
                for(int view=0;view<views.Length;view++)
                {
                    benchmarkCamera.transform.SetPositionAndRotation(views[view].position,Quaternion.Euler(views[view].euler));
                    for(int repeat=0;repeat<rounds;repeat++)
                    {
                        // Rotate order, including the no-grass baseline, to reduce order bias.
                        for(int run=0;run<5;run++)
                        {
                            int mode=(run+repeat)%5-1;
                            for(int i=0;i<backends.Length;i++)backends[i].SetActive(i==mode);
                            for(int f=0;f<warmup+8;f++){FrameTimingManager.CaptureFrameTimings();yield return null;}
                            int valid=0;
                            for(int f=0;f<frames;f++)
                            {
                                FrameTimingManager.CaptureFrameTimings();yield return null;
                                if(FrameTimingManager.GetLatestTimings(1,timings)==0)continue;
                                FrameTiming timing=timings[0];
                                if(timing.frameStartTimestamp==0||timing.frameStartTimestamp<=lastTimestamp)continue;
                                lastTimestamp=timing.frameStartTimestamp;
                                samples.Add(new Sample{view=view,mode=mode,repeat=repeat,frame=f,timing=timing});valid++;
                            }
                            Debug.Log($"Silky Grass benchmark: {views[view].name}, {ModeName(mode)}, repeat {repeat+1}: {valid}/{frames} timing records.");
                        }
                    }
                }
                WriteResults();
            }
            finally
            {
                for(int i=0;i<backends.Length;i++)backends[i].SetActive(active[i]);
                if(aggregate)aggregate.gameObject.SetActive(aggregateActive);
                QualitySettings.vSyncCount=oldVsync;Application.targetFrameRate=oldRate;Time.timeScale=oldScale;
                benchmarkCamera.allowDynamicResolution=oldDynamic;benchmarkCamera.transform.SetPositionAndRotation(oldPosition,oldRotation);
            }
        }
        void DescribeMaterials(GameObject backend,string mode)
        {
            var counts=new SortedDictionary<string,int>(StringComparer.Ordinal);
            foreach(var renderer in backend.GetComponentsInChildren<MeshRenderer>(true))
                foreach(var material in renderer.sharedMaterials)
                {
                    if(!material || !material.shader)continue;
                    string[] keywords=(string[])material.shaderKeywords.Clone();
                    Array.Sort(keywords,StringComparer.Ordinal);
                    string profile=material.shader.name+" | keywords="+string.Join(" ",keywords)+
                        " | MixedPrecision="+(material.HasProperty("_MixedPrecision")?Number(material.GetFloat("_MixedPrecision")):"n/a")+
                        " | RelativeGeometry="+(material.HasProperty("_RelativeGeometry")?Number(material.GetFloat("_RelativeGeometry")):"n/a");
                    counts.TryGetValue(profile,out int count);counts[profile]=count+1;
                }
            foreach(var pair in counts)materialProfiles.Add(mode+": "+pair.Value+" material slots | "+pair.Key);
        }
        void DescribeGeometry(GameObject backend,string mode)
        {
            var assets=new HashSet<UnityEngine.Object>();var meshes=new HashSet<Mesh>();
            long rendererVertices=0,rendererIndices=0,uniqueVertices=0;int rendererCount=0;
            foreach(var filter in backend.GetComponentsInChildren<MeshFilter>(true))
            {
                var mesh=filter.sharedMesh;var renderer=filter.GetComponent<MeshRenderer>();
                if(!mesh||!renderer)continue;
                rendererCount++;rendererVertices+=mesh.vertexCount;
                for(int i=0;i<mesh.subMeshCount;i++)rendererIndices+=mesh.GetIndexCount(i);
                if(meshes.Add(mesh))uniqueVertices+=mesh.vertexCount;
                assets.Add(mesh);
                foreach(var m in renderer.sharedMaterials)if(m)
                {assets.Add(m);foreach(var name in m.GetTexturePropertyNames()){var t=m.GetTexture(name);if(t)assets.Add(t);}}
            }
            long bytes=0;foreach(var asset in assets)bytes+=Profiler.GetRuntimeMemorySizeLong(asset);
            geometryProfiles.Add(string.Join(",",mode,rendererCount.ToString(Invariant),uniqueVertices.ToString(Invariant),rendererVertices.ToString(Invariant),rendererIndices.ToString(Invariant),bytes.ToString(Invariant)));
        }
        static string ModeName(int mode)=>mode<0?"Baseline":Modes[mode];
        void WriteResults()
        {
            string dir=Path.Combine(Application.persistentDataPath,"SilkyGrassBench_"+DateTime.UtcNow.ToString("yyyyMMdd_HHmmss_fff",Invariant)+"_"+Guid.NewGuid().ToString("N").Substring(0,8));
            Directory.CreateDirectory(dir);
            using(var file=new StreamWriter(Path.Combine(dir,"frames.csv")))
            {
                file.WriteLine("view_id,view,backend,repeat,frame,timestamp,gpu_ms,cpu_ms,main_ms,render_ms,present_wait_ms");
                foreach(var s in samples)
                {
                    var t=s.timing;
                    // Unsupported GPU timing is missing, not a zero-cost renderer.
                    string gpu=t.gpuFrameTime>0&&!double.IsInfinity(t.gpuFrameTime)&&!double.IsNaN(t.gpuFrameTime)?Number(t.gpuFrameTime):"";
                    file.WriteLine(string.Join(",",s.view.ToString(Invariant),Csv(views[s.view].name),ModeName(s.mode),s.repeat.ToString(Invariant),s.frame.ToString(Invariant),t.frameStartTimestamp.ToString(Invariant),gpu,Number(t.cpuFrameTime),Number(t.cpuMainThreadFrameTime),Number(t.cpuRenderThreadFrameTime),Number(t.cpuMainThreadPresentWaitTime)));
                }
            }
            File.WriteAllLines(Path.Combine(dir,"environment.txt"),new[]{
                "Run label="+runLabel,"Stored roots="+storedRoots,"Stored blocks="+storedBlocks,"Bake and save seconds="+Number(bakeSeconds),"Generated asset file bytes="+assetFileBytes,"Unity="+Application.unityVersion,"GPU="+SystemInfo.graphicsDeviceName,"Graphics API="+SystemInfo.graphicsDeviceType,
                "Graphics device version="+SystemInfo.graphicsDeviceVersion,"CPU="+SystemInfo.processorType,
                "Resolution="+benchmarkCamera.pixelWidth+"x"+benchmarkCamera.pixelHeight,"MSAA="+QualitySettings.antiAliasing,
                "Camera FOV="+Number(benchmarkCamera.fieldOfView),"Quality="+QualitySettings.names[QualitySettings.GetQualityLevel()],
                "Color space="+QualitySettings.activeColorSpace,"Animation frozen="+freezeAnimation,"Warmup="+warmupFrames,"Samples per run="+sampleFrames,"Repeats="+repeats,
                "Aggregate disabled; VSync off; dynamic resolution disabled; frame timing overhead included. Whole-frame timings, not isolated grass GPU timings."});
            File.AppendAllLines(Path.Combine(dir,"environment.txt"),materialProfiles);
            File.WriteAllLines(Path.Combine(dir,"geometry.csv"),new[]{"backend,renderer_count,unique_mesh_vertices,renderer_vertex_capacity,renderer_index_capacity,referenced_asset_memory_bytes"});
            File.AppendAllLines(Path.Combine(dir,"geometry.csv"),geometryProfiles);
            Debug.Log("Silky Grass benchmark results: "+dir);
        }
    }
}

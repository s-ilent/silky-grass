using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object=UnityEngine.Object;

namespace SilkyGrass.Editor
{
    public partial class GrassPatchEditor
    {
        internal static string BackendLabel(GrassBackend modes)
        {
            switch(modes)
            {
                case GrassBackend.Camera:return "Camera (recommended)";
                case GrassBackend.Native:return "Native instancing";
                case GrassBackend.Regional:return "Regional carriers";
                case GrassBackend.Baked:return "Baked geometry";
            }
            if(modes==0 || (modes&~GrassBackend.All)!=0)return "Invalid selection";
            return "Comparison ("+new[]{GrassBackend.Camera,GrassBackend.Native,GrassBackend.Regional,GrassBackend.Baked}.Count(mode=>(modes&mode)!=0)+" backends)";
        }
        void Rendering()
        {
            var backend=Settings.FindPropertyRelative("backends");
            EditorGUILayout.LabelField(Label("Renderer","Camera is recommended based on desktop benchmarks. Other backends are available under Advanced. This is independent of camera-relative projection in Appearance."),new GUIContent(BackendLabel((GrassBackend)backend.intValue)));
            Field("castShadows","Cast realtime shadows","Render the deformed grass into realtime light shadow maps. Disable to avoid additional shadow-map rendering work; the shader retains its camera depth pass.");
            Field("useLightVolumes","Receive Light Volumes","Use the optional VRC Light Volumes 3.x receiver shaders. Install that package first.");
            Field("receiveLightProbes","Receive scene Light Probes","Opt in to Unity's per-renderer interpolated light probes (including Enlighten realtime GI). Default is the scene ambient probe. Large procedural carriers share one sample per renderer. Rebuild to apply; no probe proxy volume or per-blade probe sampling.");
            Heading("Visibility distances");
            Field("nearDistance","Detailed blades (m)","Distance at which full-detail blades transition to simpler geometry.");
            Field("midDistance","Simplified blades (m)","Distance at which simplified blades transition to sparse triangles.");
            Field("farDistance","Grass distance (m)","Outer individual-blade distance; determines the camera lookup coverage.");
            EditorGUILayout.Space(8);
            // The disclosure is inspector state only; opening it never modifies the recipe.
            advancedRendering=EditorGUILayout.Foldout(advancedRendering,On("aggregateLOD")?"Advanced (canopy enabled)":"Advanced",true);
            if(!advancedRendering)return;
            Heading("Renderer comparison");
            var modes=new[]{(int)GrassBackend.Camera,(int)GrassBackend.Native,(int)GrassBackend.Regional,(int)GrassBackend.Baked,(int)GrassBackend.All};
            int selected=Array.IndexOf(modes,backend.intValue);if(selected<0)selected=4;
            int choice=EditorGUILayout.Popup(Label("Rendering method","Camera is the measured desktop default. Comparison builds several groups from identical roots; only the first starts enabled."),selected,new[]{"Camera (recommended)","Native instancing","Regional carriers","Baked geometry","Compare backends"}.Select(x=>new GUIContent(x)).ToArray());
            if(choice!=selected)backend.intValue=modes[choice];
            if(choice==4)Field("backends","Comparison modes","Choose which backends to build for benchmarking. Use one renderer for shipping.");
            Heading("Distant canopy");
            Field("aggregateLOD","Enable canopy (experimental)","Build an optional opaque approximation of dense grass beyond individual blades. Off by default.");
            using(new EditorGUI.DisabledScope(!On("aggregateLOD")))
            {
                Field("aggregateDistance","Canopy distance (m)","Outer visibility distance for the distant canopy.");Field("aggregateCellSize","Footprint size (m)","Maximum spatial cell size used to group roots within each source triangle.");
                Field("aggregateMinDensity","Minimum density (blades/m²)","Do not form a canopy from sparse patches below this density.");Field("aggregateMinRoots","Minimum roots","Reject groups containing fewer roots than this.");Field("aggregateHeight","Canopy height fraction","Canopy apex height relative to mean blade height.");
            }
            Heading("Allocation");
            Field("tileSize","Block width (m)","Horizontal root partition size; smaller blocks improve spatial rejection but add metadata.");Field("verticalSlice","Block height (m)","Vertical root partition size.");Field("cameraCellSize","Camera grid spacing (m)","Size of the offline camera lookup cells.");Field("capacity","Roots per block","Maximum number of roots in a block, power of two from 16 to 1024.");Field("regionTiles","Region width (blocks)","Maximum horizontal region size for regional and baked rendering.");
            Field("compactRoots","Compact root texture","Use one RGBA16 UNorm root record when supported.");Field("packAttributes","Pack attributes","Combine compatible root attributes into fewer texture fetches.");Field("specializeDataFormats","Specialise packed formats","Compile out unsupported legacy format paths for compatible materials.");Field("compactCameraLists","Compact camera lists","Share identical lookup lists and inline singleton blocks.");Field("splitPartialBlocks","Split partial blocks","Allow smaller carrier capacity classes for sparsely occupied blocks.");Field("adaptiveCarrierCapacity","Adaptive carrier sizing","Fit carriers to root occupancy independently at each LOD.");Field("tightCarrierBounds","Tight carrier bounds","Calculate conservative bounds for each draw rather than the whole region.");Field("partitionRegionalViews","Subdivide regional views","Split regional carriers when estimated frustum rejection improves.");Field("spatialLODOrder","Spatial LOD ordering","Distribute retained roots spatially when reducing density at distance.");
            Field("maxBlades","Maximum explicit roots","Safety limit on accepted explicit roots after thinning. Auto prefers procedural fields when compatible; fields have separate sample and camera-slot limits.");Field("maxLookupEntries","Maximum lookup entries","Safety limit on camera lookup allocation.");
        }
        void Output()
        {
            Heading("Generated assets");
            if(Authoring)
            {
                using(new EditorGUI.DisabledScope(true))EditorGUILayout.ObjectField("Grass data",Patch,typeof(GrassPatch),false);
                if(Patch && GUILayout.Button("Show grass data in Project"))EditorGUIUtility.PingObject(Patch);
            }
            if(Patch && PendingSave)
            {
                EditorGUILayout.HelpBox(Patch.cleanupNote??"Previous data is retained until the scene is saved and reference checks pass.",MessageType.Info);
                using(new EditorGUI.DisabledScope(!Patch.SceneIsOpen || SceneManager.GetActiveScene().isDirty))
                    if(GUILayout.Button("Check previous data"))Run(()=>Patch.RetireAfterSceneSave(SceneManager.GetActiveScene()));
            }
            if(!HasBake){EditorGUILayout.LabelField("Nothing built yet.");return;}
            EditorGUILayout.LabelField("Built placement",TriangleBake?"Triangle records":FieldBake?"Surface field":"Explicit roots");
            EditorGUILayout.LabelField(TriangleBake?"Triangle records":FieldBake?"Occupied field samples":"Blocks",Patch.blockCount.ToString("N0"));
            EditorGUILayout.LabelField("Meshes",generatedMeshCount.ToString("N0"));
            EditorGUILayout.LabelField("Textures",generatedTextureCount.ToString("N0"));
            EditorGUILayout.LabelField("Materials",generatedMaterialCount.ToString("N0"));
            if(GUILayout.Button("Select grass in scene"))Run(()=>{var go=Patch.FindOutput();if(!go)throw new InvalidOperationException("Generated grass not found. Rebuild to recreate it.");Selection.activeGameObject=go;EditorGUIUtility.PingObject(go);});
            if(GUILayout.Button("Select blade materials"))Selection.objects=Patch.Materials(false);
            using(new EditorGUI.DisabledScope(InspectorMaterials(true).Length==0))if(GUILayout.Button("Select canopy materials"))Selection.objects=Patch.Materials(true);
            EditorGUILayout.LabelField("Generated data is stored inside this patch. Save the scene after rebuilding or removing grass to release previous data.",EditorStyles.wordWrappedLabel);
            if(Authoring || !Patch.SceneManaged)
            {
                using(new EditorGUI.DisabledScope(!IsOpen))
                    if(GUILayout.Button(new GUIContent("Remove Grass","Remove the generated hierarchy, retaining the planting recipe. Old resources are released after scene save if unreferenced.")))
                        if(EditorUtility.DisplayDialog("Remove grass?","Remove generated grass and materials, keeping the planting and appearance settings and source objects. Save the scene to release unused resources. This is not an Undo operation; discarding scene changes restores the saved output.","Remove Grass","Cancel"))Run(()=>Patch.RemoveGrass());
            }
        }
    }
}

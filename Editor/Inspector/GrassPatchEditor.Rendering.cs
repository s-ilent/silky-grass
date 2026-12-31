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
            EditorGUILayout.LabelField(Label("Renderer","Camera is the recommended renderer. Other renderers are under Advanced. This is separate from Camera-relative projection in Appearance."),new GUIContent(BackendLabel((GrassBackend)backend.intValue)));
            Field("castShadows","Cast realtime shadows","Render grass into realtime shadow maps. Disable to skip shadow-map rendering; depth rendering is unchanged.");
            Field("useLightVolumes","Receive Light Volumes","Use the VRC Light Volumes 3.x receiver shaders. Requires the VRC Light Volumes package.");
            Field("receiveLightProbes","Receive scene Light Probes","Use interpolated Light Probes from the scene, including realtime GI, for grass lighting. Rebuild to apply.");
            Heading("Visibility distances");
            Field("nearDistance","Detailed blades (m)","Distance where full-detail blades switch to simplified geometry.");
            Field("midDistance","Simplified blades (m)","Distance where simplified blades switch to sparse triangles.");
            Field("farDistance","Grass distance (m)","Maximum distance for individual blades. Also sets the camera lookup range.");
            EditorGUILayout.Space(8);
            // The disclosure is inspector state only; opening it never modifies the recipe.
            advancedRendering=EditorGUILayout.Foldout(advancedRendering,On("aggregateLOD")?"Advanced (canopy enabled)":"Advanced",true);
            if(!advancedRendering)return;
            Heading("Renderer comparison");
            var modes=new[]{(int)GrassBackend.Camera,(int)GrassBackend.Native,(int)GrassBackend.Regional,(int)GrassBackend.Baked,(int)GrassBackend.All};
            int selected=Array.IndexOf(modes,backend.intValue);if(selected<0)selected=4;
            int choice=EditorGUILayout.Popup(Label("Rendering method","Camera is the tested desktop default. Comparison builds several renderers from the same roots; only the first is enabled initially."),selected,new[]{"Camera (recommended)","Native instancing","Regional carriers","Baked geometry","Compare renderers"}.Select(x=>new GUIContent(x)).ToArray());
            if(choice!=selected)backend.intValue=modes[choice];
            if(choice==4)Field("backends","Comparison modes","Choose which renderers to build for comparison. Use one renderer for shipping.");
            Heading("Distant canopy");
            Field("aggregateLOD","Enable canopy (experimental)","Build an opaque approximation of dense grass beyond individual blades. Off by default.");
            using(new EditorGUI.DisabledScope(!On("aggregateLOD")))
            {
                Field("aggregateDistance","Canopy distance (m)","Maximum distance for the distant canopy.");Field("aggregateCellSize","Footprint size (m)","Maximum area used to group roots into a canopy footprint.");
                Field("aggregateMinDensity","Minimum density (roots/m²)","Do not create a canopy where density is below this value.");Field("aggregateMinRoots","Minimum roots","Do not create a canopy from groups with fewer roots than this.");Field("aggregateHeight","Canopy height fraction","Canopy height relative to the average blade height.");
            }
            Heading("Allocation");
            Field("tileSize","Block width (m)","Horizontal root block size. Smaller blocks improve culling but add overhead.");Field("verticalSlice","Block height (m)","Vertical root block size.");Field("cameraCellSize","Camera grid spacing (m)","Size of the camera lookup grid cells.");Field("capacity","Roots per block","Maximum roots per block. Must be a power of two from 16 to 1024.");Field("regionTiles","Region width (blocks)","Maximum width of a region in blocks for Regional carriers and Baked geometry.");
            Field("compactRoots","Compact root texture","Use the compact root format where supported.");Field("packAttributes","Pack attributes","Combine compatible root attributes where possible.");Field("specializeDataFormats","Specialise packed formats","Use specialised shaders for compatible packed materials. Disable for comparison with legacy formats.");Field("compactCameraLists","Compact camera lists","Share identical camera lists and store single blocks inline.");Field("splitPartialBlocks","Split partial blocks","Allow smaller carrier groups for partly filled blocks.");Field("adaptiveCarrierCapacity","Adaptive carrier sizing","Size carrier groups to fit root occupancy at each LOD.");Field("tightCarrierBounds","Tight carrier bounds","Use tighter bounds per draw instead of per region.");Field("partitionRegionalViews","Subdivide regional views","Split regional carriers when it helps cull views.");Field("spatialLODOrder","Spatial LOD ordering","Spread retained roots evenly when reducing density at distance.");
            Field("maxBlades","Maximum explicit roots","Limit on accepted roots after thinning. Automatic placement uses a surface field when possible; fields have their own limits.");Field("maxLookupEntries","Maximum lookup entries","Limit on camera lookup storage.");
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
                EditorGUILayout.HelpBox(Patch.cleanupNote??"Previous grass data is kept until the scene is saved and reference checks pass.",MessageType.Info);
                using(new EditorGUI.DisabledScope(!Patch.SceneIsOpen || SceneManager.GetActiveScene().isDirty))
                    if(GUILayout.Button("Check previous data"))Run(()=>Patch.RetireAfterSceneSave(SceneManager.GetActiveScene()));
            }
            if(!HasBake){EditorGUILayout.LabelField("Nothing built yet.");return;}
            EditorGUILayout.LabelField("Placement",TriangleBake?"Triangle records":FieldBake?"Surface field":"Explicit roots");
            EditorGUILayout.LabelField(TriangleBake?"Triangle records":FieldBake?"Occupied field samples":"Blocks",Patch.blockCount.ToString("N0"));
            EditorGUILayout.LabelField("Meshes",generatedMeshCount.ToString("N0"));
            EditorGUILayout.LabelField("Textures",generatedTextureCount.ToString("N0"));
            EditorGUILayout.LabelField("Materials",generatedMaterialCount.ToString("N0"));
            if(GUILayout.Button("Select built grass"))Run(()=>{var go=Patch.FindOutput();if(!go)throw new InvalidOperationException("Generated grass not found. Rebuild to recreate it.");Selection.activeGameObject=go;EditorGUIUtility.PingObject(go);});
            if(GUILayout.Button("Select blade materials"))Selection.objects=Patch.Materials(false);
            using(new EditorGUI.DisabledScope(InspectorMaterials(true).Length==0))if(GUILayout.Button("Select canopy materials"))Selection.objects=Patch.Materials(true);
            EditorGUILayout.LabelField("Generated assets are stored in this Grass Patch. Save the scene after rebuilding or removing grass to release the previous assets.",EditorStyles.wordWrappedLabel);
            if(Authoring || !Patch.SceneManaged)
            {
                using(new EditorGUI.DisabledScope(!IsOpen))
                    if(GUILayout.Button(new GUIContent("Remove grass","Remove the built grass and its materials while keeping the planting recipe. Previous assets are released after you save the scene, if nothing else uses them.")))
                        if(EditorUtility.DisplayDialog("Remove grass?","This removes the generated grass and materials while keeping the planting recipe, appearance and source objects. Save the scene to release unused assets. This cannot be undone; discarding scene changes restores the saved output.","Remove grass","Cancel"))Run(()=>Patch.RemoveGrass());
            }
        }
    }
}

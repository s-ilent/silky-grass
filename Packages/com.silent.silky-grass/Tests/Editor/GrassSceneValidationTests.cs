using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace SilkyGrass.Editor.Tests
{
    public sealed class GrassRenderingInspectorTests
    {
        [Test]
        public void RendererSummaryIdentifiesAllSerializedModes()
        {
            Assert.AreEqual("Camera (recommended)", GrassPatchEditor.BackendLabel(GrassBackend.Camera));
            Assert.AreEqual("Native instancing", GrassPatchEditor.BackendLabel(GrassBackend.Native));
            Assert.AreEqual("Regional carriers", GrassPatchEditor.BackendLabel(GrassBackend.Regional));
            Assert.AreEqual("Baked geometry", GrassPatchEditor.BackendLabel(GrassBackend.Baked));
            Assert.AreEqual("Comparison (2 backends)", GrassPatchEditor.BackendLabel(GrassBackend.Camera | GrassBackend.Baked));
            Assert.AreEqual("Comparison (4 backends)", GrassPatchEditor.BackendLabel(GrassBackend.All));
            Assert.AreEqual("Invalid selection", GrassPatchEditor.BackendLabel((GrassBackend)0));
            Assert.AreEqual("Invalid selection", GrassPatchEditor.BackendLabel((GrassBackend)16));
        }
    }

    // Opens each shipped sample scene in Unity and checks the serialized objects that the editor
    // and baker will actually consume. This is intentionally independent of the offline YAML checks.
    public sealed class GrassSceneValidationTests
    {
        string TestRangeFolder, BenchmarkFolder;
        SceneSetup[] previous;
        bool openedFixture;
        static readonly string[] Stations =
        {
            "01 Density", "02 Species", "03 Slopes and layers", "04 Placement and inheritance",
            "05 Wind shelter", "06 Interaction - optional SDK", "07 Lighting", "08 LOD and canopy",
            "09 Large coordinates", "10 Plant geometry"
        };

        [SetUp]
        public void NewScene()
        {
            openedFixture = false;
            if (EditorApplication.isPlayingOrWillChangePlaymode) Assert.Ignore("Run outside Play Mode.");
            if (PrefabStageUtility.GetCurrentPrefabStage() != null) Assert.Ignore("Exit Prefab Mode before running scene tests.");
            for (int i = 0; i < SceneManager.sceneCount; i++)
                if (SceneManager.GetSceneAt(i).isDirty) Assert.Ignore("Save open scenes before running scene tests.");
            previous = EditorSceneManager.GetSceneManagerSetup();
            // Support both the explicit validation fixture directory and the Package Manager import path.
            const string fixture = "Assets/SilkyGrassSamples";
            var package = UnityEditor.PackageManager.PackageInfo.FindForAssembly(typeof(GrassPatch).Assembly);
            string imported = "Assets/Samples/Silky Grass/" + (package != null ? package.version : "0.31.0-preview.11");
            TestRangeFolder = AssetDatabase.IsValidFolder(fixture + "/TestRange") ? fixture + "/TestRange" : imported + "/Silky Grass Visual Test Range";
            BenchmarkFolder = AssetDatabase.IsValidFolder(fixture + "/RendererBenchmark") ? fixture + "/RendererBenchmark" : imported + "/Silky Grass Renderer Benchmark (not for VRChat)";
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            openedFixture = true;
        }

        [TearDown]
        public void Cleanup()
        {
            if (!openedFixture) return;
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            if (previous != null && previous.Length > 0 && previous.All(s => !string.IsNullOrEmpty(s.path)))
                EditorSceneManager.RestoreSceneManagerSetup(previous);
            openedFixture = false;
        }

        void AssertSceneReferenceIntegrity(string label)
        {
            var scene = SceneManager.GetActiveScene();
            Assert.IsTrue(scene.IsValid() && scene.isLoaded, label + ": scene did not load");
            var roots = scene.GetRootGameObjects();
            Assert.IsNotEmpty(roots, label + ": no roots loaded");
            foreach (var root in roots)
            foreach (var component in root.GetComponentsInChildren<Component>(true))
                Assert.IsNotNull(component, label + ": missing script or component on " + root.name);
            foreach (var filter in Object.FindObjectsByType<MeshFilter>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                Assert.IsTrue(filter && filter.sharedMesh, label + ": MeshFilter has no mesh on " + (filter ? filter.name : "<missing>"));
                Assert.IsTrue(filter.sharedMesh.isReadable, label + ": source mesh is not readable: " + filter.sharedMesh.name);
            }
            foreach (var renderer in Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                Assert.IsTrue(renderer && renderer.sharedMaterials.Length > 0 && renderer.sharedMaterials.All(m => m),
                    label + ": MeshRenderer has missing material on " + (renderer ? renderer.name : "<missing>"));
            foreach (var camera in Object.FindObjectsByType<Camera>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                Assert.IsNotNull(camera, label + ": missing Camera");
                Assert.IsNotNull(camera.transform, label + ": Camera without transform");
            }
            foreach (var patch in AssetDatabase.FindAssets("t:GrassPatch", new[] { TestRangeFolder, BenchmarkFolder }.Where(AssetDatabase.IsValidFolder).ToArray())
                         .Select(g => AssetDatabase.LoadAssetAtPath<GrassPatch>(AssetDatabase.GUIDToAssetPath(g))))
                Assert.IsNotNull(patch, label + ": unresolved GrassPatch asset");
        }

        static SilkyGrassAuthoring[] AuthoringInScene()
        {
            return SceneManager.GetActiveScene().GetRootGameObjects()
                .SelectMany(g => g.GetComponentsInChildren<SilkyGrassAuthoring>(true)).ToArray();
        }

        static void AssertAuthoringResolves(string label, SilkyGrassAuthoring authoring)
        {
            Assert.IsNotNull(authoring, label + ": null Grass System");
            var scene = authoring.gameObject.scene;
            Assert.IsTrue(scene.IsValid() && scene.isLoaded, label + ": Grass System outside loaded scene");
            Assert.Greater(authoring.surfaces.Length, 0, label + ": no planting surfaces: " + authoring.name);
            foreach (var surface in authoring.surfaces)
            {
                Assert.IsNotNull(surface, label + ": missing planting surface on " + authoring.name);
                Assert.AreEqual(scene, surface.scene, label + ": planting surface in a different scene: " + authoring.name);
            }
            foreach (var shelter in authoring.shelters)
            {
                Assert.IsNotNull(shelter, label + ": missing wind occluder on " + authoring.name);
                Assert.AreEqual(scene, shelter.scene, label + ": wind occluder in a different scene: " + authoring.name);
            }
            Assert.IsNull(GrassSceneAuthoring.BuildBlocker(authoring, true),
                label + ": scene component has a build blocker: " + authoring.name);
            var filters = GrassPatch.Filters(authoring.surfaces, authoring.includeChildren);
            Assert.Greater(filters.Length, 0, label + ": no eligible MeshFilters on " + authoring.name);
            Assert.IsFalse(authoring.GetComponentsInChildren<MeshFilter>(true).Any(GrassPatch.IsGrass),
                label + ": authoring component is inside generated grass hierarchy: " + authoring.name);
            Assert.AreEqual(0, authoring.settings.windOccluders.Length,
                label + ": scene component should not serialize a duplicate shelter object array");
        }

        [Test]
        public void TestRangeSceneResolvesAllSerializedReferences()
        {
            string path = TestRangeFolder + "/Silky Grass Test Range.unity";
            if (!AssetDatabase.IsValidFolder(TestRangeFolder)) Assert.Ignore("Import the Visual Test Range package sample first.");
            Assert.IsTrue(System.IO.File.Exists(path), "Test Range scene is missing: " + path);
            var scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
            Assert.IsTrue(scene.IsValid());
            AssertSceneReferenceIntegrity("Test Range");
            foreach (var station in Stations)
                Assert.IsTrue(scene.GetRootGameObjects().Any(g => g.name == station), "Missing station root: " + station);
            var systems = AuthoringInScene();
            Assert.AreEqual(51, systems.Length, "Test Range must contain 51 Grass System components");
            foreach (var system in systems) AssertAuthoringResolves("Test Range", system);
            var cameras = Object.FindObjectsByType<Camera>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            Assert.AreEqual(55, cameras.Length, "Test Range should retain its 55 supplied cameras");
            var enabled = cameras.Where(c => c.enabled && c.gameObject.activeInHierarchy).ToArray();
            Assert.AreEqual(1, enabled.Length, "Exactly the first supplied inspection camera should start enabled");
            int variants = Object.FindObjectsByType<SilkyGrassAuthoring>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .Count(a => a.settings.species != null && a.settings.species.Length > 0);
            Assert.GreaterOrEqual(variants, 7, "Expected the six species plots plus the mixture to have profiles");
            int densities = systems.Count(a => a.settings.density > 0);
            Assert.GreaterOrEqual(densities, 51);
            Assert.AreEqual(1,systems.Count(a=>(a.settings.paintStamps?.Length??0)==2));
            Assert.AreEqual(1,systems.Count(a=>a.settings.maskSource==GrassMaskSource.Texture && a.settings.placementMask));
            Assert.AreEqual(1,systems.Count(a=>a.settings.maskSource==GrassMaskSource.VertexColors));
            Assert.AreEqual(1,systems.Count(a=>a.exclusions.Length>0 && a.exclusions.All(g=>g && g.GetComponent<BoxCollider>())));
            Debug.Log($"Silky Grass baseline: Test Range opened with {systems.Length} systems, {cameras.Length} cameras, {variants} species-configured systems.");
        }

        [Test]
        public void EveryBenchmarkSceneResolvesReferencesAndConfiguration()
        {
            string folder = BenchmarkFolder;
            if (!AssetDatabase.IsValidFolder(folder)) Assert.Ignore("Import the Standalone Renderer Benchmark package sample first.");
            var scenes = AssetDatabase.FindAssets("t:SceneAsset", new[] { folder }).Select(AssetDatabase.GUIDToAssetPath)
                .Where(p => p.EndsWith(".unity", StringComparison.OrdinalIgnoreCase) && p.StartsWith(folder + "/", StringComparison.Ordinal))
                .OrderBy(p => p, StringComparer.Ordinal).ToArray();
            Assert.AreEqual(6, scenes.Length, "Expected six saved benchmark scenes");
            foreach (var path in scenes)
            {
                var scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
                AssertSceneReferenceIntegrity(path);
                var systems = AuthoringInScene();
                Assert.AreEqual(1, systems.Length, path + ": expected one Grass System");
                var system = systems[0];
                AssertAuthoringResolves(path, system);
                Assert.AreEqual(GrassBackend.All, system.settings.backends, path + ": benchmark must request all four backends");
                Assert.IsFalse(system.settings.aggregateLOD, path + ": optional canopy must be disabled in benchmark scenes");
                Assert.IsFalse(system.settings.interactiveDeformation, path + ": optional interaction must be disabled in benchmark scenes");
                var bench = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<MonoBehaviour>(true))
                    .FirstOrDefault(c => c && c.GetType().FullName == "SilkyGrass.Benchmark.SilkyGrassBenchmark");
                Assert.IsNotNull(bench, path + ": missing benchmark runner component");
                var benchType = bench.GetType();
                const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
                var cameraField = benchType.GetField("benchmarkCamera", flags);
                var viewsField = benchType.GetField("views", flags);
                var rootField = benchType.GetField("grassRoot", flags);
                Assert.IsNotNull(cameraField, path + ": missing benchmarkCamera field");
                Assert.IsNotNull(viewsField, path + ": missing views field");
                Assert.IsNotNull(rootField, path + ": missing grassRoot field");
                var benchCamera = cameraField.GetValue(bench) as Camera;
                var views = viewsField.GetValue(bench) as Array;
                Assert.IsNotNull(benchCamera, path + ": missing benchmark camera");
                Assert.IsNotNull(views, path + ": missing benchmark views");
                Assert.GreaterOrEqual(views.Length, 3, path + ": expected fixed benchmark views");
                Assert.IsNull(rootField.GetValue(bench), path + ": shipped benchmark scene should start unbuilt and unassigned");
                var cameras = Object.FindObjectsByType<Camera>(FindObjectsInactive.Include, FindObjectsSortMode.None);
                Assert.AreEqual(1, cameras.Length, path + ": expected one benchmark camera");
                Assert.AreEqual(cameras[0], benchCamera, path + ": runner camera does not match scene camera");
                Assert.IsTrue(cameras[0].enabled && cameras[0].gameObject.activeInHierarchy, path + ": benchmark camera is not enabled");
                Debug.Log($"Silky Grass baseline: {System.IO.Path.GetFileName(path)} resolved: {system.surfaces.Length} surfaces, {views.Length} views.");
            }
        }

        [Test]
        public void GeneratedAssetStorageSmokeTest()
        {
            var type = typeof(GrassPatch).Assembly.GetType("SilkyGrass.Editor.GrassStorageDiagnostics");
            Assert.IsNotNull(type);
            var method = type.GetMethod("TestStorage", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);
            Assert.IsNotNull(method);
            var log = new List<string>();
            void Capture(string condition, string stackTrace, LogType t) { if (t == LogType.Exception || t == LogType.Error || t == LogType.Assert) log.Add(condition); }
            Application.logMessageReceived += Capture;
            try { method.Invoke(null, null); }
            finally { Application.logMessageReceived -= Capture; }
            Assert.IsEmpty(log, "Storage smoke test logged an error: " + string.Join("; ", log));
            var leftover = AssetDatabase.FindAssets("Silky Grass Storage Test");
            Assert.IsEmpty(leftover, "Storage smoke test left a temporary asset behind");
        }
    }
}
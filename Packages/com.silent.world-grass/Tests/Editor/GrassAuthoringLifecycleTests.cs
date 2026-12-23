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

namespace WorldGrass.Editor.Tests
{
    // Exercises the scene authoring, generation ownership, cleanup and live-material contracts
    // against real Unity asset and scene APIs in an isolated fixture folder.
    public sealed class GrassAuthoringLifecycleTests
    {
        string folder, scenePath, assetPath;
        SceneSetup[] previous;
        WorldGrassAuthoring authoring;

        [SetUp]
        public void Setup()
        {
            previous = EditorSceneManager.GetSceneManagerSetup();
            for (int i = 0; i < SceneManager.sceneCount; i++)
                if (SceneManager.GetSceneAt(i).isDirty) Assert.Ignore("Save open scenes before running World Grass authoring tests.");
            if (PrefabStageUtility.GetCurrentPrefabStage() != null) Assert.Ignore("Exit Prefab Mode before running tests.");
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) Assert.Ignore("Requires a graphics device.");
            string name = "World Grass Authoring " + Guid.NewGuid().ToString("N");
            folder = AssetDatabase.GUIDToAssetPath(AssetDatabase.CreateFolder("Assets", name));
            scenePath = folder + "/Authoring.unity";
            assetPath = folder + "/Grass.asset";
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var mesh = new Mesh { name = "Test quad" };
            mesh.vertices = new[] { Vector3.zero, Vector3.right, Vector3.forward, Vector3.right + Vector3.forward };
            mesh.triangles = new[] { 0, 2, 1, 1, 2, 3 };
            mesh.RecalculateNormals(); mesh.RecalculateBounds();
            AssetDatabase.CreateAsset(mesh, folder + "/Quad.asset");
            var mat = new Material(Shader.Find("Standard")); AssetDatabase.CreateAsset(mat, folder + "/Ground.mat");
            var ground = new GameObject("Ground");
            ground.AddComponent<MeshFilter>().sharedMesh = mesh;
            ground.AddComponent<MeshRenderer>().sharedMaterial = mat;
            authoring = new GameObject("System").AddComponent<WorldGrassAuthoring>();
            authoring.surfaces = new[] { ground }; authoring.includeChildren = false;
            authoring.settings = new GrassSettings { density = 32, clumpDensity = 0, clumpOrientation = 0, maxBlades = 1024, nearDistance = 4, midDistance = 8, farDistance = 16, backends = GrassBackend.Camera };
            Assert.IsTrue(EditorSceneManager.SaveScene(scene, scenePath));
        }

        [TearDown]
        public void Teardown()
        {
            if (string.IsNullOrEmpty(folder)) return;
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            AssetDatabase.DeleteAsset(folder);
            if (previous != null && previous.Length > 0 && previous.All(s => !string.IsNullOrEmpty(s.path)))
                EditorSceneManager.RestoreSceneManagerSetup(previous);
            folder = null;
        }

        Scene Active => SceneManager.GetActiveScene();

        GrassPatch Bake(Action<string, float> progress = null, string path = null)
        {
            GrassSceneAuthoring.Build(authoring, progress, path ?? assetPath);
            var patch = GrassSceneAuthoring.OwnedPatch(authoring);
            Assert.IsNotNull(patch);
            Assert.IsTrue(patch.HasBake);
            Assert.IsTrue(patch.OutputIsCurrent(patch.FindOutput()));
            return patch;
        }

        void Save() => Assert.IsTrue(EditorSceneManager.SaveScene(Active));

        void Reload()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
            authoring = Object.FindObjectOfType<WorldGrassAuthoring>();
            Assert.IsNotNull(authoring);
        }

        static MethodInfo CleanupMethod(string name) => typeof(GrassAssetCleanup).GetMethod(name, BindingFlags.Static | BindingFlags.NonPublic);
        static bool CanTrash(GrassPatch patch)
        {
            var method = CleanupMethod("CanTrash");
            Assert.IsNotNull(method, "GrassAssetCleanup.CanTrash should remain available");
            return (bool)method.Invoke(null, new object[] { patch });
        }

        [Test]
        public void RepeatedRebuildsRetainThenReleaseOnlyObsoleteGenerations()
        {
            var patch = Bake(); Save();
            var generations = new List<Object[]> { patch.generated.ToArray() };
            for (int i = 0; i < 3; i++)
            {
                authoring.settings.seed += 1;
                EditorUtility.SetDirty(authoring);
                Bake();
                var current = patch.generated.ToArray();
                Assert.IsFalse(generations.Any(g => g.SequenceEqual(current)), "Rebuild must allocate a distinct generation");
                Assert.IsTrue(patch.PendingSceneSave, "Old generation must survive until the scene is saved");
                Assert.IsTrue(generations.SelectMany(g => g).All(o => o != null), "Previous generations must remain valid before scene save");
                generations.Add(current);
            }
            var old = generations.Take(generations.Count - 1).SelectMany(g => g).ToArray();
            Assert.AreEqual(1 + generations.Sum(g => g.Length), AssetDatabase.LoadAllAssetsAtPath(assetPath).Length,
                "A dirty scene must retain old and current sub-assets, with no orphaned duplicate sub-assets");
            Save();
            patch.RetireAfterSceneSave(Active);
            Assert.IsFalse(patch.PendingSceneSave, patch.cleanupNote);
            Assert.IsTrue(old.All(o => o == null), "Retired generations should be destroyed after the owning scene is saved and verified clean");
            var remaining = AssetDatabase.LoadAllAssetsAtPath(assetPath);
            Assert.AreEqual(1 + patch.generated.Length, remaining.Length);
            Assert.AreEqual(patch, AssetDatabase.LoadMainAssetAtPath(assetPath));
            Assert.IsTrue(patch.generated.All(o => o && AssetDatabase.IsSubAsset(o) && AssetDatabase.GetAssetPath(o) == assetPath));
        }

        [Test]
        public void RebuildCancellationAtEveryStagePreservesPreviousOutput()
        {
            var patch = Bake(); Save();
            var old = patch.generated.ToArray(); var oldRoot = patch.FindOutput();
            string[] stages =
            {
                "Planting surface 1 of 1", "Organising planted roots", "Packing placement textures",
                "Building Camera renderer", "Saving generated assets"
            };
            foreach (var stage in stages)
            {
                authoring.settings.seed += 1;
                EditorUtility.SetDirty(authoring);
                bool cancelled = false;
                Assert.Catch<OperationCanceledException>(() => GrassSceneAuthoring.Build(authoring, (message, fraction) =>
                {
                    if (!cancelled && message.StartsWith(stage, StringComparison.Ordinal))
                    {
                        cancelled = true;
                        throw new OperationCanceledException();
                    }
                }, assetPath));
                Assert.IsTrue(cancelled, "Cancellation callback was not reached: " + stage);
                Assert.IsTrue(oldRoot, "Old output disappeared after cancelling at " + stage);
                Assert.IsTrue(patch.OutputIsCurrent(oldRoot), "Old output is no longer current after cancelling at " + stage);
                CollectionAssert.AreEquivalent(old, patch.generated, "Old generation metadata changed after cancelling at " + stage);
                Assert.IsFalse(patch.PendingSceneSave, "Cancelled bake should not leave a pending retirement: " + stage);
                Assert.IsTrue(old.All(o => o != null), "Old assets were destroyed after cancelling at " + stage);
                Assert.AreEqual(1 + old.Length, AssetDatabase.LoadAllAssetsAtPath(assetPath).Length, "Cancelled bake leaked sub-assets at " + stage);
            }
            Assert.IsTrue(patch.OutputIsCurrent(patch.FindOutput()));
        }

        [Test]
        public void FirstBuildCancellationLeavesNoAssetOrOutput()
        {
            foreach (var stage in new[] { "Packing placement textures", "Saving generated assets" })
            {
                string path = folder + "/Cancelled_" + stage.Replace(' ', '_') + ".asset";
                bool cancelled = false;
                Assert.Catch<OperationCanceledException>(() => GrassSceneAuthoring.Build(authoring, (message, fraction) =>
                {
                    if (!cancelled && message.StartsWith(stage, StringComparison.Ordinal))
                    {
                        cancelled = true;
                        throw new OperationCanceledException();
                    }
                }, path));
                Assert.IsTrue(cancelled);
                Assert.IsNull(AssetDatabase.LoadMainAssetAtPath(path), "Cancelled first build must remove its temporary container");
                Assert.IsFalse(System.IO.File.Exists(path));
                Assert.IsNull(GrassSceneAuthoring.OwnedPatch(authoring));
                Assert.IsTrue(scriptSceneHasNoDirtyGrass(), "Cancelled first build must not leave a generated root in the scene");
            }

            bool scriptSceneHasNoDirtyGrass()
            {
                return Active.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<MeshFilter>(true)).All(f => !GrassPatch.IsGrass(f));
            }
        }

        [Test]
        public void RemoveGrassDiscardRestoresSavedGeneration()
        {
            var patch = Bake(); Save();
            var old = patch.generated.ToArray(); var oldRoot = patch.FindOutput();
            patch.RemoveGrass();
            Assert.IsFalse(patch.HasBake);
            Assert.IsTrue(patch.PendingSceneSave);
            Assert.IsTrue(old.All(o => o != null), "Removed grass assets must survive until the scene save");
            Assert.IsNull(patch.FindOutput());
            Reload();
            patch = GrassSceneAuthoring.OwnedPatch(authoring);
            Assert.IsNotNull(patch);
            patch.RetireAfterSceneSave(Active);
            Assert.IsFalse(patch.PendingSceneSave, patch.cleanupNote);
            CollectionAssert.AreEquivalent(old, patch.generated, "Discarding Remove Grass must restore the last saved generation");
            Assert.IsTrue(patch.OutputIsCurrent(patch.FindOutput()));
        }

        [Test]
        public void DuplicateSceneProtectsOriginalAssetsAndBuildsIndependentData()
        {
            var original = Bake(); Save();
            var originalAssets = original.generated.ToArray(); var originalRoot = original.FindOutput();
            string duplicatePath = folder + "/Duplicate.unity";
            Assert.IsTrue(EditorSceneManager.SaveScene(Active, duplicatePath));
            Assert.AreEqual(duplicatePath, Active.path);
            authoring = Object.FindObjectOfType<WorldGrassAuthoring>();
            Assert.IsNotNull(authoring);
            var oldMeshes = new HashSet<Mesh>(originalAssets.OfType<Mesh>());
            var copiedRoot = Active.GetRootGameObjects().FirstOrDefault(go => go.GetComponentsInChildren<MeshFilter>(true).Any(f => oldMeshes.Contains(f.sharedMesh)));
            Assert.IsNotNull(copiedRoot, "Duplicated scene should contain the copied rendered root");

            var refused = Assert.Throws<InvalidOperationException>(() => GrassSceneAuthoring.Build(authoring, null, folder + "/Copy.asset"));
            StringAssert.Contains("copied scene", refused.Message);
            Assert.IsNull(GrassSceneAuthoring.OwnedPatch(authoring));
            Assert.IsTrue(originalAssets.All(o => o && AssetDatabase.IsSubAsset(o) && AssetDatabase.GetAssetPath(o) == assetPath),
                "Refused duplicate must not overwrite or remove the original generation");

            Object.DestroyImmediate(copiedRoot);
            Save();
            GrassSceneAuthoring.Build(authoring, null, folder + "/Copy.asset");
            var copy = GrassSceneAuthoring.OwnedPatch(authoring);
            Assert.IsNotNull(copy);
            Assert.AreNotSame(original, copy);
            Assert.AreEqual(duplicatePath, copy.ScenePath);
            Assert.AreEqual(folder + "/Copy.asset", AssetDatabase.GetAssetPath(copy));
            Assert.IsTrue(copy.generated.All(o => o && AssetDatabase.IsSubAsset(o) && AssetDatabase.GetAssetPath(o) == folder + "/Copy.asset"));
            Assert.IsTrue(originalAssets.All(o => o && AssetDatabase.IsSubAsset(o) && AssetDatabase.GetAssetPath(o) == assetPath),
                "Building the duplicate scene must leave the original scene asset unchanged");

            EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
            var savedOriginal = AssetDatabase.LoadAssetAtPath<GrassPatch>(assetPath);
            Assert.IsNotNull(savedOriginal);
            Assert.IsTrue(savedOriginal.OutputIsCurrent(savedOriginal.FindOutput()),
                "Original saved scene must still resolve and render its own generation");
        }

        [Test]
        public void ExternalClosedScenePrefabAndLoadedReferencesProtectGrassData()
        {
            var patch = Bake(); Save();
            var old = patch.generated.ToArray();
            authoring.settings.seed += 1;
            Bake(); Save();
            Assert.IsTrue(patch.PendingSceneSave, "Saved rebuild should have retired the previous generation");
            Assert.IsTrue(old.All(o => o != null));
            var oldMaterial = old.OfType<Material>().First();

            // A saved, closed scene referencing a retired material protects the whole container.
            var externalScene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            var holder = new GameObject("External material holder");
            SceneManager.MoveGameObjectToScene(holder, externalScene);
            holder.AddComponent<MeshRenderer>().sharedMaterial = oldMaterial;
            string externalPath = folder + "/External.unity";
            Assert.IsTrue(EditorSceneManager.SaveScene(externalScene, externalPath));
            AssetDatabase.SaveAssets();
            SceneManager.SetActiveScene(Active);
            Assert.IsTrue(EditorSceneManager.CloseScene(externalScene, true));
            patch.RetireAfterSceneSave(Active);
            Assert.IsTrue(patch.PendingSceneSave, "A closed scene reference must defer retirement");
            StringAssert.Contains("Previous data retained", patch.cleanupNote);
            Assert.IsTrue(old.All(o => o != null), "Retired assets must remain while a closed scene references them");
            Assert.IsFalse(CanTrash(patch), "Whole-container cleanup must protect referenced data");

            // A prefab reference is likewise protected by Unity's dependency database.
            AssetDatabase.DeleteAsset(externalPath);
            AssetDatabase.SaveAssets();
            var holderPrefab = new GameObject("External prefab holder");
            holderPrefab.AddComponent<MeshRenderer>().sharedMaterial = oldMaterial;
            string prefabPath = folder + "/External.prefab";
            PrefabUtility.SaveAsPrefabAsset(holderPrefab, prefabPath);
            Object.DestroyImmediate(holderPrefab);
            AssetDatabase.SaveAssets();
            patch.RetireAfterSceneSave(Active);
            Assert.IsTrue(patch.PendingSceneSave, "A prefab reference must defer retirement");
            Assert.IsTrue(old.All(o => o != null));

            // An unsaved loaded-scene component also defers retirement until removed and saved.
            AssetDatabase.DeleteAsset(prefabPath);
            AssetDatabase.SaveAssets();
            var loadedHolder = new GameObject("Loaded reference holder");
            loadedHolder.AddComponent<MeshRenderer>().sharedMaterial = oldMaterial;
            Save();
            patch.RetireAfterSceneSave(Active);
            Assert.IsTrue(patch.PendingSceneSave, "A loaded component referencing retired data must defer retirement");
            Assert.IsTrue(old.All(o => o != null));

            Object.DestroyImmediate(loadedHolder);
            Save();
            patch.RetireAfterSceneSave(Active);
            Assert.IsFalse(patch.PendingSceneSave, patch.cleanupNote);
            Assert.IsTrue(old.All(o => o == null), "Retired assets should retire after all references are gone");
        }

        [Test]
        public void DuplicateComponentRequiresIndependentBuildAndUndoRestoresState()
        {
            var patch = Bake(); Save();
            var originalAssets = patch.generated.ToArray();
            var copyObject = Object.Instantiate(authoring.gameObject);
            var copy = copyObject.GetComponent<WorldGrassAuthoring>();
            Undo.RegisterCreatedObjectUndo(copyObject, "Duplicate Grass System");
            Save();
            Assert.IsTrue(originalAssets.All(o => o && AssetDatabase.GetAssetPath(o) == assetPath));
            var copyBlocker = GrassSceneAuthoring.BuildBlocker(copy, true);
            Assert.IsNull(copyBlocker, "A same-scene duplicate should be buildable once it targets a new asset");
            Assert.Throws<InvalidOperationException>(() => GrassSceneAuthoring.Build(copy, null, assetPath),
                "A duplicate must not overwrite the original scene-owned asset");
            Assert.IsTrue(originalAssets.All(o => o), "Original generation must survive duplicate's rejected build");
            GrassSceneAuthoring.Build(copy, null, folder + "/Copy.asset");
            var copyPatch = GrassSceneAuthoring.OwnedPatch(copy);
            Assert.IsNotNull(copyPatch);
            Assert.AreNotSame(patch, copyPatch);
            Assert.AreEqual(folder + "/Copy.asset", AssetDatabase.GetAssetPath(copyPatch));
            var copyOutput = copyPatch.FindOutput();
            if (copyOutput) Object.DestroyImmediate(copyOutput);
            Object.DestroyImmediate(copyObject);
            Save();

            // Undo/redo of ordinary recipe edits and component deletion must keep references intact.
            Undo.IncrementCurrentGroup();
            Undo.RecordObject(authoring, "Change density");
            authoring.settings.density = 64;
            EditorUtility.SetDirty(authoring);
            Undo.FlushUndoRecordObjects();
            Undo.PerformUndo();
            Assert.AreEqual(32f, authoring.settings.density);
            Undo.PerformRedo();
            Assert.AreEqual(64f, authoring.settings.density);
            Assert.IsTrue(patch.OutputIsCurrent(patch.FindOutput()));
            Undo.PerformUndo();
            Assert.AreEqual(32f, authoring.settings.density);

            Undo.IncrementCurrentGroup();
            Undo.RecordObject(authoring, "Edit species");
            authoring.settings.species = new[] { new GrassSpecies { name = "Undo species", weight = 1 } };
            EditorUtility.SetDirty(authoring);
            Undo.FlushUndoRecordObjects();
            Undo.PerformUndo();
            Assert.IsEmpty(authoring.settings.species);
            Undo.PerformRedo();
            Assert.AreEqual(1, authoring.settings.species.Length);

            Undo.IncrementCurrentGroup();
            Undo.DestroyObjectImmediate(authoring);
            Assert.IsNull(Object.FindObjectOfType<WorldGrassAuthoring>());
            Assert.IsTrue(patch.OutputIsCurrent(patch.FindOutput()),
                "Deleting the authoring component must leave its existing renderer hierarchy valid");
            Undo.PerformUndo();
            var restored = Object.FindObjectOfType<WorldGrassAuthoring>();
            Assert.IsNotNull(restored);
            var restoredPatch = GrassSceneAuthoring.OwnedPatch(restored);
            Assert.IsNotNull(restoredPatch);
            Assert.AreSame(patch, restoredPatch);
            Assert.IsTrue(restoredPatch.OutputIsCurrent(restoredPatch.FindOutput()));
        }

        [Test]
        public void LiveAppearanceOverridesSurviveRebuildAndSpeciesStayIndependent()
        {
            var patch = Bake(); Save();
            var blade = patch.Materials(false).FirstOrDefault();
            Assert.IsNotNull(blade);
            blade.SetFloat("_Specular", 0);
            blade.DisableKeyword("WG_SPECULAR");
            blade.EnableKeyword("WG_TRANSMISSION");
            blade.SetFloat("_Transmission", 1);
            blade.SetFloat("_TransmissionStrength", 0.73f);
            blade.SetColor("_TransmissionColor", new Color(0.9f, 0.5f, 0.2f, 1f));
            blade.SetFloat("_GroundColorInfluence", 0.42f);
            blade.SetVector("_WindDirection", new Vector4(0, 0, 1, 0));
            blade.SetFloat("_WindStrength", 0.44f);
            // Appearance is now authoritative; commit these patch-wide edits to the recipe.
            GrassMaterialGUI.SaveAppearance(authoring, false, blade, false);

            authoring.settings.rootColor = new Color(0.2f, 0.4f, 0.1f, 1f);
            authoring.settings.tipColor = new Color(0.6f, 0.8f, 0.3f, 1f);
            var rebuilt = Bake();
            var fresh = rebuilt.Materials(false).FirstOrDefault();
            Assert.IsNotNull(fresh);
            Assert.AreNotSame(blade, fresh);
            Assert.AreEqual(0f, fresh.GetFloat("_Specular"));
            Assert.IsFalse(fresh.IsKeywordEnabled("WG_SPECULAR"));
            Assert.IsTrue(fresh.IsKeywordEnabled("WG_TRANSMISSION"));
            Assert.AreEqual(1f, fresh.GetFloat("_Transmission"));
            Assert.AreEqual(0.73f, fresh.GetFloat("_TransmissionStrength"), 1e-4f);
            AssertColor(new Color(0.9f, 0.5f, 0.2f, 1f), fresh.GetColor("_TransmissionColor"));
            Assert.AreEqual(0.42f, fresh.GetFloat("_GroundColorInfluence"), 1e-4f);
            AssertVector(new Vector4(0, 0, 1, 0), fresh.GetVector("_WindDirection"));
            Assert.AreEqual(0.44f, fresh.GetFloat("_WindStrength"), 1e-4f);
            AssertColor(authoring.settings.rootColor, fresh.GetColor("_RootColor"));
            AssertColor(authoring.settings.tipColor, fresh.GetColor("_TipColor"));

            var libraryA = GrassSpeciesLibrary.Profiles();
            var libraryB = GrassSpeciesLibrary.Profiles();
            Assert.AreEqual(6, libraryA.Length);
            Assert.AreEqual(6, libraryB.Length);
            Assert.AreNotSame(libraryA[0], libraryB[0]);
            var edited = JsonUtility.FromJson<GrassSpecies>(JsonUtility.ToJson(libraryA[0]));
            edited.name = "Edited meadow";
            edited.heightMax = 0.9f;
            Assert.AreEqual(0.12f, libraryA[0].heightMax, 1e-5f, "Editing a copy must not change bundled profiles");

            authoring.settings.defaultSpeciesWeight = 0;
            authoring.settings.species = new[] { edited, JsonUtility.FromJson<GrassSpecies>(JsonUtility.ToJson(libraryA[1])) };
            var mixed = Bake(); Save();
            Assert.AreEqual(32, mixed.rootCount);
            Assert.IsTrue(mixed.Materials(false).Any(m => m.IsKeywordEnabled("WG_TRAITS")), "Mixed species bake should enable trait lookup");
            Assert.IsTrue(mixed.generated.OfType<Texture2D>().Any(t => t.name == "speciesPalette"), "Mixed species bake should store a species palette");
            Reload();
            var reopened = GrassSceneAuthoring.OwnedPatch(authoring);
            Assert.IsNotNull(reopened);
            Assert.AreEqual(0f, reopened.settings.defaultSpeciesWeight);
            Assert.AreEqual(2, reopened.settings.species.Length);
            Assert.AreEqual("Edited meadow", reopened.settings.species[0].name);
            Assert.AreEqual(0.9f, reopened.settings.species[0].heightMax, 1e-5f);
            Assert.AreEqual("Lush meadow", reopened.settings.species[1].name);
            Assert.IsTrue(reopened.OutputIsCurrent(reopened.FindOutput()));
        }

        [Test]
        public void UnusedSceneAssetIsEligibleForTrashOnlyWhenUnreferenced()
        {
            var patch = Bake(); Save();
            var old = patch.generated.ToArray();
            Object.DestroyImmediate(authoring);
            Save();
            var root = old.OfType<Mesh>().SelectMany(m => Active.GetRootGameObjects().Where(g => g.GetComponentsInChildren<MeshFilter>(true).Any(f => f.sharedMesh == m))).Distinct().ToArray();
            Assert.AreEqual(1, root.Length, "Generated root should remain after deleting only the authoring component");
            Assert.IsTrue(root[0].GetComponentsInChildren<MeshRenderer>(true).All(r => r.sharedMaterials.All(m => m && AssetDatabase.GetAssetPath(m) == assetPath)));
            Object.DestroyImmediate(root[0]);
            Save();
            var savedPatch = AssetDatabase.LoadAssetAtPath<GrassPatch>(assetPath);
            Assert.IsNotNull(savedPatch);
            Assert.IsTrue(CanTrash(savedPatch), "Unreferenced scene-managed data should be eligible for cleanup");
            Assert.IsTrue(AssetDatabase.MoveAssetToTrash(assetPath));
            AssetDatabase.Refresh();
            Assert.IsNull(AssetDatabase.LoadMainAssetAtPath(assetPath));
            Assert.IsFalse(System.IO.File.Exists(assetPath));
        }

        static void AssertColor(Color expected, Color actual)
        {
            Assert.AreEqual(expected.r, actual.r, 1e-4f);
            Assert.AreEqual(expected.g, actual.g, 1e-4f);
            Assert.AreEqual(expected.b, actual.b, 1e-4f);
            Assert.AreEqual(expected.a, actual.a, 1e-4f);
        }

        static void AssertVector(Vector4 expected, Vector4 actual)
        {
            for (int i = 0; i < 4; i++) Assert.AreEqual(expected[i], actual[i], 1e-4f);
        }
    }
}
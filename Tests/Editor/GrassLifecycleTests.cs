using System;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object=UnityEngine.Object;

namespace SilkyGrass.Editor.Tests
{
    // Run in a disposable Built-in project with a real graphics device, not -nographics.
    public sealed class GrassLifecycleTests
    {
        string folder,scenePath,assetPath;
        SceneSetup[] previous;
        SilkyGrassAuthoring authoring;
        [SetUp] public void Setup()
        {
            previous=EditorSceneManager.GetSceneManagerSetup();
            for(int i=0;i<SceneManager.sceneCount;i++)
                if(SceneManager.GetSceneAt(i).isDirty)Assert.Ignore("Save open scenes before running Silky Grass lifecycle tests.");
            if(PrefabStageUtility.GetCurrentPrefabStage()!=null)Assert.Ignore("Exit Prefab Mode before running tests.");
            if(SystemInfo.graphicsDeviceType==UnityEngine.Rendering.GraphicsDeviceType.Null)Assert.Ignore("Requires a graphics device.");
            string name="Silky Grass Test "+Guid.NewGuid().ToString("N");
            folder=AssetDatabase.GUIDToAssetPath(AssetDatabase.CreateFolder("Assets",name));
            scenePath=folder+"/Test.unity";assetPath=folder+"/Grass.asset";
            var scene=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
            var mesh=new Mesh{name="Test quad"};mesh.vertices=new[]{Vector3.zero,Vector3.right,Vector3.forward,Vector3.right+Vector3.forward};
            mesh.triangles=new[]{0,2,1,1,2,3};mesh.RecalculateNormals();mesh.RecalculateBounds();AssetDatabase.CreateAsset(mesh,folder+"/Quad.asset");
            var mat=new Material(Shader.Find("Standard"));AssetDatabase.CreateAsset(mat,folder+"/Ground.mat");
            var ground=new GameObject("Ground");ground.AddComponent<MeshFilter>().sharedMesh=mesh;ground.AddComponent<MeshRenderer>().sharedMaterial=mat;
            authoring=new GameObject("System").AddComponent<SilkyGrassAuthoring>();authoring.surfaces=new[]{ground};authoring.includeChildren=false;
            authoring.settings=new GrassSettings{placementStorage=GrassPlacementStorage.ExplicitRoots,density=32,clumpDensity=0,maxBlades=1024,nearDistance=4,midDistance=8,farDistance=16};
            Assert.IsTrue(EditorSceneManager.SaveScene(scene,scenePath));
        }
        [TearDown] public void Teardown()
        {
            if(string.IsNullOrEmpty(folder))return;
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
            // Only our uniquely allocated fixture folder is removed.
            AssetDatabase.DeleteAsset(folder);
            if(previous!=null && previous.Length>0 && previous.All(s=>!string.IsNullOrEmpty(s.path)))EditorSceneManager.RestoreSceneManagerSetup(previous);
            folder=null;
        }
        GrassPatch Bake()
        {
            GrassSceneAuthoring.Build(authoring,null,assetPath);
            var patch=GrassSceneAuthoring.OwnedPatch(authoring);Assert.IsNotNull(patch);Assert.IsTrue(patch.HasBake);
            Assert.AreEqual(32,patch.rootCount);Assert.IsTrue(patch.generated.All(o=>o && AssetDatabase.IsSubAsset(o) && AssetDatabase.GetAssetPath(o)==assetPath));
            Assert.IsTrue(patch.OutputIsCurrent(patch.FindOutput()));return patch;
        }
        void Save()=>Assert.IsTrue(EditorSceneManager.SaveScene(SceneManager.GetActiveScene()));
        void Reload()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
            EditorSceneManager.OpenScene(scenePath,OpenSceneMode.Single);
            authoring=Object.FindFirstObjectByType<SilkyGrassAuthoring>();Assert.IsNotNull(authoring);
        }
        [Test] public void FirstBuildAndReopen()
        {
            Bake();Save();Reload();var patch=GrassSceneAuthoring.OwnedPatch(authoring);
            Assert.IsNotNull(patch);Assert.AreEqual(32,patch.rootCount);Assert.IsTrue(patch.OutputIsCurrent(patch.FindOutput()));
        }
        [Test] public void RebuildSaveAndRetire()
        {
            var patch=Bake();Save();var old=patch.generated.ToArray();Bake();Assert.IsTrue(patch.PendingSceneSave);
            Assert.IsTrue(old.All(o=>o));Save();patch.RetireAfterSceneSave(SceneManager.GetActiveScene());
            Assert.IsFalse(patch.PendingSceneSave,patch.cleanupNote);Assert.IsTrue(patch.OutputIsCurrent(patch.FindOutput()));
        }
        [Test] public void DiscardRebuildRecoversSavedGeneration()
        {
            var patch=Bake();Save();var old=patch.generated.ToArray();Bake();Assert.IsTrue(patch.PendingSceneSave);
            Reload();patch=GrassSceneAuthoring.OwnedPatch(authoring);patch.RetireAfterSceneSave(SceneManager.GetActiveScene());
            Assert.IsFalse(patch.PendingSceneSave,patch.cleanupNote);CollectionAssert.AreEquivalent(old,patch.generated);Assert.IsTrue(patch.OutputIsCurrent(patch.FindOutput()));
        }
        [Test] public void RemoveAndRebuild()
        {
            var patch=Bake();Save();patch.RemoveGrass();Assert.IsFalse(patch.HasBake);Assert.IsTrue(patch.PendingSceneSave);
            Save();patch.RetireAfterSceneSave(SceneManager.GetActiveScene());Assert.IsFalse(patch.PendingSceneSave,patch.cleanupNote);Bake();
        }
        [Test] public void SuccessfulBuildExposesCommittedSourceAnalysis()
        {
            var patch=Bake();Assert.IsNotNull(patch.lastBuildAnalysis);
            Assert.AreEqual(patch.bakedSourceFingerprint,patch.lastBuildAnalysis.fingerprint);
            Assert.AreEqual(32,patch.lastBuildAnalysis.candidates,1e-5);
            Assert.IsNotNull(patch.lastBuildSettings);
            Save();
            var prior=patch.lastBuildAnalysis;
            Assert.Throws<OperationCanceledException>(()=>GrassSceneAuthoring.Build(authoring,(message,fraction)=>{throw new OperationCanceledException();},assetPath));
            Assert.AreSame(prior,patch.lastBuildAnalysis);
        }
        [Test] public void GeneratedTexturesReloadWithoutCpuReadability()
        {
            if(!SystemInfo.supportsAsyncGPUReadback)Assert.Ignore("Requires GPU readback for exact texture verification.");
            var patch=Bake();
            var expected=patch.generated.OfType<Texture2D>().Select(t=>(t.name,data:GrassStorageDiagnostics.ReadRaw<byte>(t))).ToArray();
            Assert.IsNotEmpty(expected);Save();Reload();patch=GrassSceneAuthoring.OwnedPatch(authoring);
            AssetDatabase.ImportAsset(assetPath,ImportAssetOptions.ForceUpdate|ImportAssetOptions.ForceSynchronousImport);
            patch=GrassSceneAuthoring.OwnedPatch(authoring);Assert.IsNotNull(patch);
            var actual=patch.generated.OfType<Texture2D>().ToArray();Assert.AreEqual(expected.Length,actual.Length);
            for(int i=0;i<actual.Length;i++)
            {
                Assert.AreEqual(expected[i].name,actual[i].name);
                Assert.IsFalse(GrassStorageDiagnostics.SerializedReadable(actual[i]));
                CollectionAssert.AreEqual(expected[i].data,GrassStorageDiagnostics.ReadRaw<byte>(actual[i]));
            }
            // Mesh readability remains unchanged, including UV-encoded baked carriers.
            Assert.IsTrue(patch.generated.OfType<Mesh>().All(m=>m.isReadable));
        }
        [Test] public void GroundColourTogglePreservesAuthoredInfluence()
        {
            authoring.settings.inheritGroundColor=false;
            var patch=Bake();Save();
            Assert.AreEqual(0f,patch.Materials(false)[0].GetFloat("_GroundColorInfluence"));
            Assert.IsFalse(authoring.appearance.blades.values.Any(v=>v.name=="_GroundColorInfluence"));
            authoring.settings.inheritGroundColor=true;patch=Bake();Save();
            var mat=patch.Materials(false)[0];Assert.AreEqual(.65f,mat.GetFloat("_GroundColorInfluence"),1e-5f);
            foreach(float desired in new[]{.42f,0f})
            {
                mat.SetFloat("_GroundColorInfluence",desired);
                GrassMaterialGUI.SaveAppearance(authoring,false,mat,false,true);
                authoring.settings.inheritGroundColor=false;patch=Bake();Save();
                mat=patch.Materials(false)[0];Assert.AreEqual(0f,mat.GetFloat("_GroundColorInfluence"));
                mat.SetFloat("_Ambient",.8f);GrassMaterialGUI.SaveAppearance(authoring,false,mat,false,false);
                authoring.settings.inheritGroundColor=true;patch=Bake();Save();
                mat=patch.Materials(false)[0];Assert.AreEqual(desired,mat.GetFloat("_GroundColorInfluence"),1e-5f);
            }
        }
        [Test] public void AppearanceBeforeBuildAndAfterRemoval()
        {
            var preview=GrassMaterialGUI.Preview(false,authoring.settings);
            try
            {
                preview.SetFloat("_SpecularRoughness",.73f);
                preview.SetColor("_TransmissionColor",new Color(.2f,.6f,.8f,1));
                preview.SetFloat("_Transmission",1);preview.EnableKeyword("WG_TRANSMISSION");
                GrassMaterialGUI.SaveAppearance(authoring,false,preview,false);
            }
            finally{Object.DestroyImmediate(preview);}
            Save();Reload();
            var patch=Bake();
            AssertAppearance(patch);Save();patch.RemoveGrass();Save();patch.RetireAfterSceneSave(SceneManager.GetActiveScene());
            Reload();patch=Bake();AssertAppearance(patch);
        }
        static void AssertAppearance(GrassPatch patch)
        {
            foreach(var m in patch.Materials(false))
            {
                Assert.AreEqual(.73f,m.GetFloat("_SpecularRoughness"),.0001f);
                Assert.AreEqual(new Color(.2f,.6f,.8f,1),m.GetColor("_TransmissionColor"));
                Assert.IsTrue(m.IsKeywordEnabled("WG_TRANSMISSION"));
            }
        }
        [Test] public void AppearanceDuplicateDoesNotShareRecipe()
        {
            var patch=Bake();var m=patch.Materials(false)[0];
            m.SetFloat("_SpecularRoughness",.73f);m.SetColor("_TransmissionColor",new Color(.2f,.6f,.8f,1));
            m.SetFloat("_Transmission",1);m.EnableKeyword("WG_TRANSMISSION");
            GrassMaterialGUI.SaveAppearance(authoring,false,m,false);Save();
            var duplicate=Object.Instantiate(authoring.gameObject).GetComponent<SilkyGrassAuthoring>();Save();
            GrassSceneAuthoring.Build(duplicate,null,folder+"/Duplicate.asset");
            AssertAppearance(GrassSceneAuthoring.OwnedPatch(duplicate));
            Assert.AreNotSame(authoring.appearance,duplicate.appearance);
        }
        [Test] public void LegacyAppearanceSurvivesRemoval()
        {
            var patch=Bake();authoring.appearance=new GrassAppearance();
            var m=patch.Materials(false)[0];m.SetFloat("_SpecularRoughness",.73f);
            m.SetColor("_TransmissionColor",new Color(.2f,.6f,.8f,1));m.SetFloat("_Transmission",1);m.EnableKeyword("WG_TRANSMISSION");
            Save();patch.RemoveGrass();Save();patch.RetireAfterSceneSave(SceneManager.GetActiveScene());
            AssertAppearance(Bake());
        }
        [Test] public void FailedRebuildPreservesPreviousOutput()
        {
            var patch=Bake();Save();var old=patch.generated.ToArray();var root=patch.FindOutput();authoring.settings.density=0;
            Assert.Throws<ArgumentException>(()=>GrassSceneAuthoring.Build(authoring,null,assetPath));
            CollectionAssert.AreEquivalent(old,patch.generated);Assert.AreEqual(root,patch.FindOutput());Assert.IsTrue(patch.OutputIsCurrent(root));
        }
        [Test] public void DuplicateCannotOverwriteOriginalAsset()
        {
            var patch=Bake();Save();var duplicate=Object.Instantiate(authoring.gameObject).GetComponent<SilkyGrassAuthoring>();Save();
            Assert.IsNull(GrassSceneAuthoring.OwnedPatch(duplicate));
            Assert.Throws<InvalidOperationException>(()=>GrassSceneAuthoring.Build(duplicate,null,assetPath));
            Assert.IsTrue(patch.OutputIsCurrent(patch.FindOutput()));
            GrassSceneAuthoring.Build(duplicate,null,folder+"/Duplicate.asset");
            Assert.AreNotEqual(patch,GrassSceneAuthoring.OwnedPatch(duplicate));
        }
    }
}

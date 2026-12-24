using System;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace WorldGrass.Editor.Tests
{
    // GPU rendering regression: Unity 2022.3 D3D11 compiled chained min16float tint expressions into
    // near-black blades. This renders the real World Grass shader and compares output brightness.
    public sealed class GrassRenderingRegressionTests
    {
        string folder, scenePath, assetPath;
        SceneSetup[] previous;
        WorldGrassAuthoring authoring;
        GrassPatch patch;
        Camera capture;

        [SetUp]
        public void Setup()
        {
            previous = EditorSceneManager.GetSceneManagerSetup();
            for (int i = 0; i < SceneManager.sceneCount; i++)
                if (SceneManager.GetSceneAt(i).isDirty) Assert.Ignore("Save open scenes before running World Grass rendering tests.");
            if (PrefabStageUtility.GetCurrentPrefabStage() != null) Assert.Ignore("Exit Prefab Mode before running tests.");
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) Assert.Ignore("Requires a graphics device.");
            string name = "World Grass Rendering " + Guid.NewGuid().ToString("N");
            folder = AssetDatabase.GUIDToAssetPath(AssetDatabase.CreateFolder("Assets", name));
            scenePath = folder + "/Rendering.unity";
            assetPath = folder + "/Grass.asset";
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.35f, 0.38f, 0.42f);
            RenderSettings.fog = false;
            var lightGo = new GameObject("Sun");
            var light = lightGo.AddComponent<Light>();
            light.type = LightType.Directional;
            light.color = Color.white;
            light.intensity = 1.25f;
            light.shadows = LightShadows.Soft;
            lightGo.transform.rotation = Quaternion.Euler(42f, -35f, 0f);

            var mesh = new Mesh { name = "Plot" };
            mesh.vertices = new[] { new Vector3(-2, 0, -2), new Vector3(2, 0, -2), new Vector3(-2, 0, 2), new Vector3(2, 0, 2) };
            mesh.triangles = new[] { 0, 2, 1, 1, 2, 3 };
            mesh.RecalculateNormals(); mesh.RecalculateBounds();
            AssetDatabase.CreateAsset(mesh, folder + "/Plot.asset");
            var groundMaterial = new Material(Shader.Find("Standard")) { name = "Ground", color = new Color(0.25f, 0.31f, 0.15f, 1f) };
            AssetDatabase.CreateAsset(groundMaterial, folder + "/Ground.mat");
            var ground = new GameObject("Ground");
            ground.AddComponent<MeshFilter>().sharedMesh = mesh;
            ground.AddComponent<MeshRenderer>().sharedMaterial = groundMaterial;

            authoring = new GameObject("System").AddComponent<WorldGrassAuthoring>();
            authoring.surfaces = new[] { ground }; authoring.includeChildren = false;
            authoring.settings = new GrassSettings
            {
                density = 96, clumpDensity = 0, clumpOrientation = 0, maxBlades = 4096,
                nearDistance = 12, midDistance = 24, farDistance = 48, backends = GrassBackend.Camera
            };
            Assert.IsTrue(EditorSceneManager.SaveScene(scene, scenePath));
            GrassSceneAuthoring.Build(authoring, null, assetPath);
            patch = GrassSceneAuthoring.OwnedPatch(authoring);
            Assert.IsNotNull(patch, "Bake did not create owned grass data");
            Assert.IsTrue(patch.OutputIsCurrent(patch.FindOutput()));

            var camGo = new GameObject("Capture");
            capture = camGo.AddComponent<Camera>();
            capture.clearFlags = CameraClearFlags.SolidColor;
            capture.backgroundColor = new Color(0.45f, 0.58f, 0.70f, 1f);
            capture.fieldOfView = 50f;
            capture.nearClipPlane = 0.05f;
            capture.farClipPlane = 100f;
            capture.transform.position = new Vector3(0f, 1.6f, -5f);
            capture.transform.rotation = Quaternion.Euler(14f, 0f, 0f);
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

        double RenderCropLuma(out double meanR, out double meanG, out double meanB)
        {
            const int width = 512, height = 512;
            var rt = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32);
            rt.Create();
            capture.targetTexture = rt;
            capture.enabled = true;
            capture.Render();
            var old = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(width, height, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, width, height), 0, 0, false);
            tex.Apply(false, false);
            RenderTexture.active = old;
            capture.targetTexture = null;
            var pixels = tex.GetPixels32();
            double sr = 0, sg = 0, sb = 0, sum = 0; long count = 0;
            for (int y = height * 22 / 100; y < height * 55 / 100; y++)
            for (int x = width * 3 / 10; x < width * 7 / 10; x++)
            {
                var p = pixels[y * width + x];
                double luma = (0.2126 * p.r + 0.7152 * p.g + 0.0722 * p.b) / 255.0;
                sr += p.r; sg += p.g; sb += p.b; sum += luma; count++;
            }
            meanR = sr / count / 255.0; meanG = sg / count / 255.0; meanB = sb / count / 255.0;
            Object.DestroyImmediate(tex);
            rt.Release(); Object.DestroyImmediate(rt);
            return sum / count;
        }

        int CountMagentaPixels()
        {
            var rt=new RenderTexture(512,512,24,RenderTextureFormat.ARGB32);Texture2D pixels=null;var old=RenderTexture.active;
            try
            {
                rt.Create();capture.targetTexture=rt;capture.Render();RenderTexture.active=rt;
                pixels=new Texture2D(512,512,TextureFormat.RGB24,false);pixels.ReadPixels(new Rect(0,0,512,512),0,0,false);pixels.Apply(false,false);
                return pixels.GetPixels32().Count(p=>p.r>80 && p.b>80 && p.r>p.g+30 && p.b>p.g+30);
            }
            finally
            {
                capture.targetTexture=null;RenderTexture.active=old;if(pixels)Object.DestroyImmediate(pixels);rt.Release();Object.DestroyImmediate(rt);
            }
        }

        [TestCase("World Grass/Opaque Comparative")]
        [TestCase("World Grass/Opaque Custom Plant")]
        [TestCase("World Grass/Opaque Surface Field")]
        [TestCase("World Grass/Opaque Triangle Records")]
        [TestCase("World Grass/Opaque Aggregate")]
        public void ShaderHasShadowCaster(string shaderName)
        {
            var shader=Shader.Find(shaderName);
            Assert.IsNotNull(shader,shaderName);
            Assert.IsFalse(ShaderUtil.ShaderHasError(shader),shaderName);
            var material=new Material(shader);
            try { Assert.GreaterOrEqual(material.FindPass("ShadowCaster"),0,shaderName); }
            finally { Object.DestroyImmediate(material); }
        }

        [TestCase(GrassPlacementStorage.ExplicitRoots)]
        [TestCase(GrassPlacementStorage.SurfaceField)]
        [TestCase(GrassPlacementStorage.TriangleRecords)]
        public void CastShadowsSettingSurvivesRebuild(GrassPlacementStorage storage)
        {
            authoring.settings.placementStorage=storage;
            foreach(bool enabled in new[]{true,false})
            {
                authoring.settings.castShadows=enabled;
                Assert.IsTrue(EditorSceneManager.SaveScene(SceneManager.GetActiveScene()));
                GrassSceneAuthoring.Build(authoring,null,assetPath);
                patch=GrassSceneAuthoring.OwnedPatch(authoring);
                var renderers=patch.FindOutput().GetComponentsInChildren<MeshRenderer>(true);
                Assert.IsNotEmpty(renderers);
                foreach(var renderer in renderers)
                {
                    Assert.AreEqual(enabled?ShadowCastingMode.On:ShadowCastingMode.Off,renderer.shadowCastingMode);
                    Assert.GreaterOrEqual(renderer.sharedMaterial.FindPass("ShadowCaster"),0);
                }
            }
        }

        [TestCase(GrassPlacementStorage.ExplicitRoots)]
        [TestCase(GrassPlacementStorage.SurfaceField)]
        [TestCase(GrassPlacementStorage.TriangleRecords)]
        public void HDRGroundLightmapIsBakedAndRemovedWithSource(GrassPlacementStorage storage)
        {
            if(!SystemInfo.SupportsTextureFormat(TextureFormat.RGBAHalf) || !SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.ARGBHalf))Assert.Ignore("Requires HDR texture support.");
            var ground=authoring.surfaces[0].GetComponent<MeshRenderer>();
            var mesh=ground.GetComponent<MeshFilter>().sharedMesh;
            mesh.uv2=new[]{Vector2.zero,Vector2.right,Vector2.up,Vector2.one};
            var atlas=new Texture2D(4,4,TextureFormat.RGBAHalf,false,true){name="Synthetic HDR lightmap"};
            atlas.SetPixels(Enumerable.Repeat(new Color(3,1.5f,.5f,1),16).ToArray());atlas.Apply();
            AssetDatabase.CreateAsset(atlas,folder+"/SyntheticLight.asset");
            var previousMaps=LightmapSettings.lightmaps;var previousMode=LightmapSettings.lightmapsMode;
            try
            {
                LightmapSettings.lightmapsMode=LightmapsMode.NonDirectional;
                LightmapSettings.lightmaps=new[]{new LightmapData{lightmapColor=atlas}};
                ground.lightmapIndex=0;ground.lightmapScaleOffset=new Vector4(.5f,.5f,.25f,.25f);
                authoring.settings.placementStorage=storage;
                GrassSceneAuthoring.Build(authoring,null,assetPath);patch=GrassSceneAuthoring.OwnedPatch(authoring);
                var materials=patch.Materials(false).ToArray();Assert.IsNotEmpty(materials);
                foreach(var material in materials)
                {
                    Assert.IsTrue(material.IsKeywordEnabled("WG_GROUND_LIGHTMAP"));
                    var tex=material.GetTexture("_GroundLightmap") as Texture2D;Assert.IsNotNull(tex);
                    var valid=tex.GetPixels().Where(c=>c.a>.5f).ToArray();Assert.IsNotEmpty(valid);
                    Assert.AreEqual(3,valid[0].r,.02f);Assert.AreEqual(1.5f,valid[0].g,.02f);
                }
                capture.Render();Assert.IsTrue(materials.All(m=>!ShaderUtil.ShaderHasError(m.shader)));
                ground.lightmapIndex=-1;LightmapSettings.lightmaps=Array.Empty<LightmapData>();
                GrassSceneAuthoring.Build(authoring,null,assetPath);patch=GrassSceneAuthoring.OwnedPatch(authoring);
                Assert.IsTrue(patch.Materials(false).All(m=>!m.IsKeywordEnabled("WG_GROUND_LIGHTMAP")));
            }
            finally {LightmapSettings.lightmapsMode=previousMode;LightmapSettings.lightmaps=previousMaps;}
        }

        [TestCase(GrassPlacementStorage.ExplicitRoots)]
        [TestCase(GrassPlacementStorage.SurfaceField)]
        [TestCase(GrassPlacementStorage.TriangleRecords)]
        public void GroundRoughnessIsBakedAndRemovedWhenMetallic(GrassPlacementStorage storage)
        {
            if(!SystemInfo.SupportsTextureFormat(TextureFormat.R8))Assert.Ignore("Requires R8 texture support.");
            var ground=authoring.surfaces[0].GetComponent<MeshRenderer>().sharedMaterial;
            ground.SetFloat("_Glossiness",.2f);ground.SetFloat("_Metallic",0);
            authoring.settings.inheritGroundColor=true;authoring.settings.placementStorage=storage;
            GrassSceneAuthoring.Build(authoring,null,assetPath);patch=GrassSceneAuthoring.OwnedPatch(authoring);
            var materials=patch.Materials(false).ToArray();Assert.IsNotEmpty(materials);
            foreach(var m in materials)
            {
                Assert.IsTrue(m.IsKeywordEnabled("WG_GROUND_REFLECTANCE"));
                var tex=m.GetTexture("_GroundReflectance") as Texture2D;Assert.IsNotNull(tex);
                Assert.AreEqual(TextureFormat.R8,tex.format);
                var valid=tex.GetPixelData<byte>(0).ToArray().Where(v=>v!=0).ToArray();Assert.IsNotEmpty(valid);
                Assert.IsTrue(valid.All(v=>v==GrassGroundReflectance.Encode(.8f)));
            }
            capture.Render();Assert.IsTrue(materials.All(m=>!ShaderUtil.ShaderHasError(m.shader)));
            ground.SetFloat("_Metallic",1);
            GrassSceneAuthoring.Build(authoring,null,assetPath);patch=GrassSceneAuthoring.OwnedPatch(authoring);
            Assert.IsTrue(patch.Materials(false).All(m=>!m.IsKeywordEnabled("WG_GROUND_REFLECTANCE")));
        }

        [Test]
        public void MappedRoughnessUsesAlphaAndRejectsMetallicSamples()
        {
            var image=new GrassSurfaceSampler.Image{width=2,height=1,pixels=new[]{new Color32(0,0,0,128),new Color32(255,0,0,255)},point=true};
            var source=new GrassGroundReflectance.Source{descriptor=new GrassGroundReflectance.Descriptor{valid=true,smoothness=.5f,scale=Vector2.one},gloss=image};
            Assert.AreEqual(GrassGroundReflectance.Encode(1-.5f*128/255),source.Sample(new Vector2(.25f,.5f)));
            Assert.AreEqual(0,source.Sample(new Vector2(.75f,.5f)));
        }

        [Test]
        public void DirectionalGroundLightmapUsesSurfaceNormalAndBlackIsValid()
        {
            var color=new GrassGroundLightmap.Image{width=1,height=1,pixels=new[]{new Color(4,2,1,1)}};
            var direction=new GrassGroundLightmap.Image{width=1,height=1,pixels=new[]{new Color(.5f,1,.5f,1)}};
            var source=new GrassGroundLightmap.Source{color=color,direction=direction,st=new Vector4(1,1,0,0)};
            Assert.AreEqual(new Color(4,2,1,1),source.Sample(Vector2.zero,Vector3.up));
            Assert.AreEqual(new Color(0,0,0,1),source.Sample(Vector2.zero,Vector3.down));
            Assert.AreEqual(0,default(GrassGroundLightmap.Source).Sample(Vector2.zero,Vector3.up).a);
        }

        [Test]
        public void FlowerPigmentRendersIndependentlyFromGroundColour()
        {
            var profile=GrassSpeciesLibrary.Profiles().First(p=>p.geometry==GrassGeometryFamily.Flower);
            profile.heightMin=.28f;profile.heightMax=.36f;profile.widthMin=.14f;profile.widthMax=.18f;profile.bloomColor=Color.magenta;
            authoring.settings.defaultSpeciesWeight=0;authoring.settings.species=new[]{profile};authoring.settings.density=48;
            capture.transform.position=new Vector3(0,3,-3);capture.transform.rotation=Quaternion.Euler(45,0,0);
            Assert.IsTrue(EditorSceneManager.SaveScene(SceneManager.GetActiveScene()));
            GrassSceneAuthoring.Build(authoring,null,assetPath);patch=GrassSceneAuthoring.OwnedPatch(authoring);
            Assert.IsTrue(patch.Materials(false).All(m=>m.IsKeywordEnabled("WG_PLANT")));
            int magenta=CountMagentaPixels();Assert.Greater(magenta,16,"Expected visible flower pigment, not ground-tinted petals.");
            Assert.IsTrue(EditorSceneManager.SaveScene(SceneManager.GetActiveScene()));
            authoring.settings.species[0].bloomColor=Color.green;GrassSceneAuthoring.Build(authoring,null,assetPath);
            int green=CountMagentaPixels();Assert.Less(green,magenta*.2,"Changing bloom pigment should remove magenta pixels.");
        }

        [Test]
        public void AuthoredPlantVertexPigmentRendersWithoutGroundTint()
        {
            var mesh=new Mesh{name="Custom pigment test",vertices=new[]{Vector3.zero,new Vector3(-.08f,.3f,-.08f),new Vector3(.08f,.3f,-.08f),new Vector3(.08f,.3f,.08f),new Vector3(-.08f,.3f,.08f)},triangles=new[]{1,4,3,1,3,2,0,1,2}};
            mesh.RecalculateNormals();mesh.colors=Enumerable.Repeat(new Color(1,0,1,0),mesh.vertexCount).ToArray();AssetDatabase.CreateAsset(mesh,folder+"/Custom mesh.asset");
            var template=ScriptableObject.CreateInstance<GrassPlantTemplate>();template.lod0=mesh;AssetDatabase.CreateAsset(template,folder+"/Custom plant.asset");
            authoring.settings.defaultSpeciesWeight=0;authoring.settings.species=new[]{new GrassSpecies{geometry=GrassGeometryFamily.Custom,plantTemplate=template,heightMin=.25f,heightMax=.35f,widthMin=.16f,widthMax=.2f,bend=.02f}};authoring.settings.density=48;
            capture.transform.position=new Vector3(0,3,-3);capture.transform.rotation=Quaternion.Euler(45,0,0);
            Assert.IsTrue(EditorSceneManager.SaveScene(SceneManager.GetActiveScene()));GrassSceneAuthoring.Build(authoring,null,assetPath);patch=GrassSceneAuthoring.OwnedPatch(authoring);
            Assert.IsTrue(patch.Materials(false).All(m=>m.shader.name=="World Grass/Opaque Custom Plant"));
            int magenta=CountMagentaPixels();Assert.Greater(magenta,16);
            Assert.IsTrue(EditorSceneManager.SaveScene(SceneManager.GetActiveScene()));mesh.colors=Enumerable.Repeat(new Color(0,1,0,0),mesh.vertexCount).ToArray();GrassSceneAuthoring.Build(authoring,null,assetPath);
            Assert.Less(CountMagentaPixels(),magenta*.2);
        }

        [TestCase(GrassPlacementStorage.ExplicitRoots)]
        [TestCase(GrassPlacementStorage.SurfaceField)]
        [TestCase(GrassPlacementStorage.TriangleRecords)]
        public void SpecularComparisonModesRender(GrassPlacementStorage storage)
        {
            authoring.settings.placementStorage=storage;
            Object.FindObjectOfType<Light>().transform.rotation=Quaternion.Euler(8f,-35f,0f);
            Assert.IsTrue(EditorSceneManager.SaveScene(SceneManager.GetActiveScene()));
            GrassSceneAuthoring.Build(authoring,null,assetPath);
            patch=GrassSceneAuthoring.OwnedPatch(authoring);
            var materials=patch.Materials(false);
            Assert.IsNotEmpty(materials);
            foreach(var m in materials)
            {
                Assert.IsTrue(m.HasProperty("_SpecularModel"));
                Assert.AreEqual(1f,m.GetFloat("_SpecularModel"));
                m.SetFloat("_Specular",1f);m.EnableKeyword("WG_SPECULAR");
                m.SetFloat("_SpecularFiltering",1f);
            }
            foreach(float mode in new[]{0f,1f,2f})
            {
                foreach(var m in materials)m.SetFloat("_SpecularModel",mode);
                double r,g,b;
                var luma=RenderCropLuma(out r,out g,out b);
                Assert.Greater(luma,.01,"Unexpected dark output for mode "+mode);
                Assert.AreEqual(0,CountMagentaPixels(),"Possible shader compilation failure for mode "+mode);
                Assert.IsTrue(materials.All(m=>!ShaderUtil.ShaderHasError(m.shader)));
            }
        }

        [Test]
        public void MixedPrecisionTintMatchesFp32Brightness()
        {
            var mats = patch.Materials(false);
            Assert.IsNotEmpty(mats, "Expected generated blade materials");
            double r, g, b;
            double fp32 = RenderCropLuma(out r, out g, out b);
            Assert.Greater(fp32, 0.08, "FP32 baseline render is unexpectedly dark");

            foreach (var m in mats) { m.SetFloat("_MixedPrecision", 1f); m.EnableKeyword("WG_MIXED_PRECISION"); EditorUtility.SetDirty(m); }
            double mixed = RenderCropLuma(out r, out g, out b);
            double mixedRatio = mixed / fp32;
            Debug.Log($"World Grass rendering regression: FP32 luma={fp32:F4}, mixed luma={mixed:F4}, ratio={mixedRatio:F3}");
            Assert.That(mixedRatio, Is.InRange(0.9, 1.1),
                $"WG_MIXED_PRECISION must preserve blade brightness (FP32 {fp32:F4}, mixed {mixed:F4}, ratio {mixedRatio:F3})");

            foreach (var m in mats) { m.SetFloat("_RelativeGeometry", 1f); m.EnableKeyword("WG_RELATIVE_GEOMETRY"); EditorUtility.SetDirty(m); }
            double combined = RenderCropLuma(out r, out g, out b);
            double combinedRatio = combined / fp32;
            Debug.Log($"World Grass rendering regression: mixed+relative luma={combined:F4}, ratio={combinedRatio:F3}");
            Assert.That(combinedRatio, Is.InRange(0.9, 1.1),
                $"WG_MIXED_PRECISION with camera-relative projection must preserve blade brightness (FP32 {fp32:F4}, combined {combined:F4}, ratio {combinedRatio:F3})");
            Assert.IsTrue(mats.All(m => m.IsKeywordEnabled("WG_MIXED_PRECISION") && m.IsKeywordEnabled("WG_RELATIVE_GEOMETRY")));
        }
    }
}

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
    // Exercises the scene authoring, generation ownership, cleanup and live-material contracts
    // against real Unity asset and scene APIs in an isolated fixture folder.
    public sealed class GrassAuthoringLifecycleTests
    {
        string folder, scenePath, assetPath;
        SceneSetup[] previous;
        SilkyGrassAuthoring authoring;

        [SetUp]
        public void Setup()
        {
            previous = EditorSceneManager.GetSceneManagerSetup();
            for (int i = 0; i < SceneManager.sceneCount; i++)
                if (SceneManager.GetSceneAt(i).isDirty) Assert.Ignore("Save open scenes before running Silky Grass authoring tests.");
            if (PrefabStageUtility.GetCurrentPrefabStage() != null) Assert.Ignore("Exit Prefab Mode before running tests.");
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) Assert.Ignore("Requires a graphics device.");
            string name = "Silky Grass Authoring " + Guid.NewGuid().ToString("N");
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
            authoring = new GameObject("System").AddComponent<SilkyGrassAuthoring>();
            authoring.surfaces = new[] { ground }; authoring.includeChildren = false;
            authoring.settings = new GrassSettings { placementStorage=GrassPlacementStorage.ExplicitRoots, density = 32, clumpDensity = 0, clumpOrientation = 0, maxBlades = 1024, nearDistance = 4, midDistance = 8, farDistance = 16, backends = GrassBackend.Camera };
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
            Assert.AreEqual(authoring.transform,patch.FindOutput().transform.parent);
            return patch;
        }

        void Save() => Assert.IsTrue(EditorSceneManager.SaveScene(Active));

        void Reload()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
            authoring = Object.FindFirstObjectByType<SilkyGrassAuthoring>();
            Assert.IsNotNull(authoring);
        }

        static MethodInfo CleanupMethod(string name) => typeof(GrassAssetCleanup).GetMethod(name, BindingFlags.Static | BindingFlags.NonPublic);
        static bool CanTrash(GrassPatch patch)
        {
            var method = CleanupMethod("CanTrash");
            Assert.IsNotNull(method, "GrassAssetCleanup.CanTrash should remain available");
            return (bool)method.Invoke(null, new object[] { patch });
        }

        GrassSourceAnalysis Analyze()
        {
            var s=JsonUtility.FromJson<GrassSettings>(JsonUtility.ToJson(authoring.settings));
            s.windOccluders=authoring.shelters;s.exclusionVolumes=authoring.exclusions;
            return GrassSourceAnalysis.Capture(GrassPatch.Filters(authoring.surfaces,authoring.includeChildren),s,GrassPatch.Terrains(authoring.surfaces,authoring.includeChildren));
        }

        Terrain CreateTerrain()
        {
            var data=new TerrainData{heightmapResolution=33,alphamapResolution=32,size=new Vector3(8,4,8)};
            AssetDatabase.CreateAsset(data,folder+"/Terrain.asset");
            var go=Terrain.CreateTerrainGameObject(data);go.name="Planting terrain";go.transform.position=new Vector3(10,3,20);
            var heights=new float[33,33];for(int z=0;z<33;z++)for(int x=0;x<33;x++)heights[z,x]=.25f;
            data.SetHeights(0,0,heights);
            return go.GetComponent<Terrain>();
        }
        [Test]
        public void PreviewPatchUsesCurrentChildMaterialsWithoutResolvingSceneIds()
        {
            Assert.IsNull(GrassSceneAuthoring.PreviewPatch(authoring));
            var patch=Bake();Save();
            Assert.AreSame(patch,GrassSceneAuthoring.PreviewPatch(authoring));
            var savedOwner=patch.sceneOwnerId;
            // Preview must not depend on the edit-time ID surviving a Play Mode
            // scene reload, and must never repair the saved ownership metadata.
            patch.sceneOwnerId="Unavailable in Play Mode";
            Assert.AreSame(patch,GrassSceneAuthoring.PreviewPatch(authoring));
            Assert.AreEqual("Unavailable in Play Mode",patch.sceneOwnerId);
            patch.sceneOwnerId=savedOwner;
            var other=new GameObject("Unbuilt linked system").AddComponent<SilkyGrassAuthoring>();
            other.outputAsset=patch;
            Assert.IsNull(GrassSceneAuthoring.PreviewPatch(other));
            // A nested system's generated material is not its parent's output.
            authoring.transform.SetParent(other.transform);
            Assert.IsNull(GrassSceneAuthoring.PreviewPatch(other));
            Assert.AreSame(patch,GrassSceneAuthoring.PreviewPatch(authoring));
        }
        [Test]
        public void LargeLandscapePlanKeepsDensityAndCameraBudgetIndependentOfArea()
        {
            var s=new GrassSettings();
            if(GrassSurfaceField.Unsupported(s)!=null)Assert.Ignore(GrassSurfaceField.Unsupported(s));
            var a=new GrassSourceAnalysis{area=361196.3,candidates=184932506,hasBounds=true,minUp=1,bounds=new Bounds(new Vector3(300.5f,0,300.5f),new Vector3(601,0,601))};
            Assert.IsTrue(GrassSurfaceField.Requested(s,a));var p=GrassSurfaceField.MakePlan(s,a);
            Assert.AreEqual(.5f,p.resolution);Assert.AreEqual(1202,p.width);Assert.AreEqual(1202,p.height);
            Assert.Less(p.Bytes(s),23L*1048576);Assert.Less(p.Slots,900000);
            a.bounds=new Bounds(new Vector3(50,0,50),new Vector3(100,0,100));
            var small=GrassSurfaceField.MakePlan(s,a);Assert.AreEqual(p.Slots,small.Slots);
            Assert.AreEqual(512,s.density);
        }
        [TestCase(33)]
        [TestCase(513)]
        public void TerrainAreaScanMatchesTriangleTraversal(int resolution)
        {
            var t=CreateTerrain();var data=t.terrainData;
            data.heightmapResolution=resolution;data.size=new Vector3(64,16,32);
            var heights=new float[resolution,resolution];
            var holes=new bool[resolution-1,resolution-1];
            for(int z=0;z<resolution;z++)for(int x=0;x<resolution;x++)
            {
                heights[z,x]=x<resolution/3?.25f:(x%13)*.02f+(z%7)*.01f;
                if(x<resolution-1 && z<resolution-1)holes[z,x]=x>0 && (x+z)%11!=0;
            }
            data.SetHeights(0,0,heights);data.SetHoles(0,0,holes);
            var terrain=new GrassTerrainSource(t,new GrassSettings());
            float slope=Mathf.Cos(50*Mathf.Deg2Rad);
            double area=0;float minUp=1;bool any=false;
            Vector3 lo=Vector3.zero,hi=Vector3.zero;
            foreach(var tri in terrain.Triangles())
            {
                var cross=tri.Cross;float mag=cross.magnitude;
                if(!SilkyGrassBaker.AcceptTriangle(cross,mag,false,slope))continue;
                area+=(double)mag*.5;minUp=Mathf.Min(minUp,cross.y/mag);
                var a=Vector3.Min(tri.a,Vector3.Min(tri.b,tri.c));
                var b=Vector3.Max(tri.a,Vector3.Max(tri.b,tri.c));
                lo=any?Vector3.Min(lo,a):a;hi=any?Vector3.Max(hi,b):b;any=true;
            }
            var serial=new GrassSourceAnalysis();terrain.Analyze(serial,slope,false);
            var automatic=new GrassSourceAnalysis();terrain.Analyze(automatic,slope);
            Assert.IsTrue(any);Assert.IsTrue(serial.hasBounds);
            Assert.AreEqual(area,serial.area,Math.Max(1e-8,area*1e-10));
            Assert.AreEqual(minUp,serial.minUp,1e-6f);
            Assert.Less((lo-serial.bounds.min).magnitude,1e-4f);
            Assert.Less((hi-serial.bounds.max).magnitude,1e-4f);
            Assert.AreEqual(serial.area,automatic.area);
            Assert.AreEqual(serial.minUp,automatic.minUp);
            Assert.AreEqual(serial.bounds,automatic.bounds);
            data.SetHoles(0,0,new bool[resolution-1,resolution-1]);
            var empty=new GrassSourceAnalysis();new GrassTerrainSource(t,new GrassSettings()).Analyze(empty,slope);
            Assert.IsFalse(empty.hasBounds);Assert.AreEqual(0,empty.area);
        }
        [Test]
        public void FieldTerrainEnumerationSkipsOnlyCellsWithoutSampleCentres()
        {
            var t=CreateTerrain();var terrain=new GrassTerrainSource(t,new GrassSettings());
            var origin=new Vector2(10,20);const float resolution=.5f;const int width=16,height=16;
            bool ReachesField(GrassTerrainSource.Triangle tri)
            {
                var lo=Vector3.Min(tri.a,Vector3.Min(tri.b,tri.c));var hi=Vector3.Max(tri.a,Vector3.Max(tri.b,tri.c));
                return Mathf.Max(0,Mathf.CeilToInt((lo.x-origin.x)/resolution-.5f))<=Mathf.Min(width-1,Mathf.FloorToInt((hi.x-origin.x)/resolution-.5f)) &&
                    Mathf.Max(0,Mathf.CeilToInt((lo.z-origin.y)/resolution-.5f))<=Mathf.Min(height-1,Mathf.FloorToInt((hi.z-origin.y)/resolution-.5f));
            }
            var expected=terrain.Triangles().Where(ReachesField).Select(tri=>tri.a).ToArray();
            var filtered=terrain.FieldTriangles(origin,resolution,width,height).ToArray();
            CollectionAssert.AreEqual(expected,filtered.Where(ReachesField).Select(tri=>tri.a).ToArray());
            Assert.LessOrEqual(filtered.Length,terrain.Triangles().Count());
            // A centre on a shared edge must retain both adjacent source cells.
            CollectionAssert.AreEqual(new[]{0,1},GrassTerrainSource.FieldAxis(0,.25f,2,0,.5f,1));
        }
        [Test]
        public void FieldLargeAutoBudgetKeepsExplicitBenchmarkResolution()
        {
            var s=new GrassSettings();if(GrassSurfaceField.Unsupported(s)!=null)Assert.Ignore(GrassSurfaceField.Unsupported(s));
            var a=new GrassSourceAnalysis{area=360000,hasBounds=true,minUp=1,bounds=new Bounds(new Vector3(300,0,300),new Vector3(600,0,600))};
            var p=GrassSurfaceField.MakePlan(s,a);Assert.AreEqual(.5f,p.resolution);Assert.AreEqual(1440000,p.Samples);
            s.placementStorage=GrassPlacementStorage.SurfaceField;s.fieldResolution=.25f;
            if(SystemInfo.maxTextureSize<2400)Assert.Ignore("Requires a 2400-pixel field texture");
            var fine=GrassSurfaceField.MakePlan(s,a);Assert.AreEqual(.25f,fine.resolution);Assert.AreEqual(5760000,fine.Samples);Assert.AreEqual(p.spacing,fine.spacing);
        }
        [Test]
        public void AutoSurfaceFieldBakesMeshWithoutExplicitRootAtlas()
        {
            var s=authoring.settings;s.placementStorage=GrassPlacementStorage.Auto;s.maxBlades=1024*1024;s.inheritGroundColor=false;s.rootOffset=0;
            if(GrassSurfaceField.Unsupported(s)!=null)Assert.Ignore(GrassSurfaceField.Unsupported(s));
            authoring.surfaces[0].transform.localScale=new Vector3(8,1,8);Save();
            var a=Analyze();Assert.AreEqual(2048,a.candidates,1e-5);Assert.IsTrue(GrassSurfaceField.Requested(s,a));
            var patch=Bake();Assert.AreEqual(2048,patch.rootCount);Assert.AreEqual(4096,patch.blockCount);
            Assert.IsFalse(patch.generated.Any(o=>o.name=="roots"));
            var tex=patch.generated.OfType<Texture2D>().Single(t=>t.name=="fieldGeometry");
            Assert.AreEqual(64,tex.width);Assert.AreEqual(64,tex.height);
            var words=GrassStorageDiagnostics.ReadRaw<ushort>(tex);int stride=tex.graphicsFormat==UnityEngine.Experimental.Rendering.GraphicsFormat.R16G16_UNorm?2:4;for(int i=stride-1;i<words.Length;i+=stride)Assert.AreEqual(255,words[i]&255);
            Assert.IsTrue(patch.Materials(false).All(GrassSurfaceField.IsMaterial));
            Assert.AreEqual(a.fingerprint,patch.bakedSourceFingerprint);
            Save();Reload();patch=GrassSceneAuthoring.OwnedPatch(authoring);Assert.IsTrue(patch.OutputIsCurrent(patch.FindOutput()));
            Assert.IsTrue(patch.Materials(false).All(GrassSurfaceField.IsMaterial));
        }
        [Test]
        public void AutoPrefersFineFieldForOrdinaryLawnsAndPreservesLegacyFeatures()
        {
            var s=new GrassSettings();
            if(GrassSurfaceField.Unsupported(s)!=null)Assert.Ignore(GrassSurfaceField.Unsupported(s));
            var a=new GrassSourceAnalysis{area=5184,candidates=2654208,hasBounds=true,minUp=1,bounds=new Bounds(new Vector3(36,0,36),new Vector3(72,0,72))};
            Assert.Less(a.candidates,s.maxBlades);Assert.IsTrue(GrassSurfaceField.Requested(s,a));
            var plan=GrassSurfaceField.MakePlan(s,a);Assert.AreEqual(.125f,plan.resolution);Assert.AreEqual(576,plan.width);
            a.bounds=new Bounds(new Vector3(.5f,0,.5f),new Vector3(1,0,1));
            var small=GrassSurfaceField.MakePlan(s,a);Assert.IsTrue(small.windows.All(w=>w.direct));
            Assert.Less(small.Slots,GrassSurfaceField.Windows(s,small.spacing).Sum(w=>w.Slots)/100);
            s.bakeWindExposure=true;Assert.IsFalse(GrassSurfaceField.Requested(s,a));Assert.IsNotNull(GrassTrianglePlacement.Unsupported(s));
            s.bakeWindExposure=false;s.aggregateLOD=true;Assert.IsFalse(GrassSurfaceField.Requested(s,a));
            s.aggregateLOD=false;s.placementStorage=GrassPlacementStorage.ExplicitRoots;Assert.IsFalse(GrassSurfaceField.Requested(s,a));
            s.placementStorage=GrassPlacementStorage.SurfaceField;Assert.AreEqual(.25f,GrassSurfaceField.MakePlan(s,a).resolution);
        }
        [Test]
        public void AutoFallsBackToTrianglesForSubTexelVerge()
        {
            var s=authoring.settings;s.placementStorage=GrassPlacementStorage.Auto;s.density=512;
            if(GrassSurfaceField.Unsupported(s)!=null)Assert.Ignore(GrassSurfaceField.Unsupported(s));
            authoring.surfaces[0].transform.localScale=new Vector3(.04f,1,2);Save();
            var patch=Bake();Assert.Greater(patch.rootCount,0);
            Assert.IsTrue(patch.Materials(false).All(GrassTrianglePlacement.IsMaterial));
        }
        [Test]
        public void SharedCarrierBoundsSurviveRotatedScaledHierarchyAndReload()
        {
            var s=authoring.settings;s.placementStorage=GrassPlacementStorage.SurfaceField;
            if(GrassSurfaceField.Unsupported(s)!=null)Assert.Ignore(GrassSurfaceField.Unsupported(s));
            s.density=512;s.nearDistance=12;s.midDistance=24;s.farDistance=48;
            authoring.surfaces[0].transform.localScale=new Vector3(40,1,40);
            var parent=new GameObject("Scaled parent");parent.transform.localScale=new Vector3(2,.7f,3);parent.transform.rotation=Quaternion.Euler(18,42,12);
            authoring.transform.SetParent(parent.transform,false);authoring.transform.localRotation=Quaternion.Euler(7,21,11);Save();
            var patch=Bake();
            void Verify(GrassPatch p)
            {
                var filters=p.FindOutput().GetComponentsInChildren<MeshFilter>();
                Assert.Less(filters.Select(f=>f.sharedMesh).Distinct().Count(),filters.Length);
                foreach(var f in filters)
                {
                    Assert.AreEqual(Vector3.one,f.sharedMesh.bounds.size);
                    var b=f.GetComponent<MeshRenderer>().bounds;b.Expand(.02f);
                    foreach(float x in new[]{0f,40f})foreach(float z in new[]{0f,40f})
                        Assert.IsTrue(b.Contains(new Vector3(x,0,z)),f.name+" bounds "+b);
                    if(SystemInfo.SupportsVertexAttributeFormat(UnityEngine.Rendering.VertexAttributeFormat.Float16,4))
                    {
                        Assert.AreEqual(UnityEngine.Rendering.VertexAttributeFormat.Float16,f.sharedMesh.GetVertexAttributeFormat(UnityEngine.Rendering.VertexAttribute.Position));
                        Assert.AreEqual(8,f.sharedMesh.GetVertexBufferStride(0));
                        foreach(var v in f.sharedMesh.vertices.Take(64))Assert.AreEqual(v.x*256,Mathf.Round(v.x*256));
                    }
                }
            }
            Verify(patch);Save();Reload();Verify(GrassSceneAuthoring.OwnedPatch(authoring));
        }
        [Test]
        public void LargeFieldConsolidatesWindowsAndPreservesCarrierDispatchAfterReload()
        {
            var s=authoring.settings;s.placementStorage=GrassPlacementStorage.SurfaceField;
            if(GrassSurfaceField.Unsupported(s)!=null)Assert.Ignore(GrassSurfaceField.Unsupported(s));
            if(!SystemInfo.supports32bitsIndexBuffer)Assert.Ignore("Requires 32-bit mesh indices.");
            s.density=512;s.nearDistance=12;s.midDistance=24;s.farDistance=48;
            authoring.surfaces[0].transform.localScale=new Vector3(72,1,72);Save();
            var plan=GrassSurfaceField.MakePlan(s,Analyze());
            var expected=plan.windows.GroupBy(w=>w.lod).ToDictionary(g=>g.Key,g=>g.Sum(w=>w.Slots));
            var patch=Bake();
            void Verify(GrassPatch p)
            {
                var renderers=p.FindOutput().GetComponentsInChildren<MeshRenderer>();
                Assert.IsTrue(renderers.Any(r=>r.GetComponent<MeshFilter>().sharedMesh.indexFormat==UnityEngine.Rendering.IndexFormat.UInt32));
                Assert.IsTrue(renderers.All(r=>!r.sharedMaterial.enableInstancing));
                Assert.IsTrue(renderers.All(r=>r.GetComponent<MeshFilter>().sharedMesh.subMeshCount==1));
                Assert.IsTrue(renderers.All(r=>r.GetComponent<MeshFilter>().sharedMesh.bounds.size==Vector3.one));
                var lods=renderers.GroupBy(r=>Mathf.RoundToInt(r.GetComponent<MeshFilter>().sharedMesh.vertices[0].z*32)/8);
                int count=0;
                foreach(var lod in lods)
                {
                    int v=7-2*lod.Key;long total=expected[lod.Key];
                    int draws=GrassSurfaceField.CarrierDraws(total,v,GrassSurfaceField.FieldRibbonVertexLimit);
                    Assert.AreEqual(draws,lod.Count());count+=draws;
                    var ordered=lod.OrderBy(r=>r.sharedMaterial.GetVector("_FieldWindow").w).ToArray();
                    var mesh=ordered[0].GetComponent<MeshFilter>().sharedMesh;
                    Assert.IsTrue(ordered.All(r=>r.GetComponent<MeshFilter>().sharedMesh==mesh));
                    int slots=mesh.vertexCount/v;long end=0;
                    foreach(var r in ordered)
                    {
                        Assert.AreEqual(end,r.sharedMaterial.GetVector("_FieldWindow").w);
                        Assert.AreEqual(total,r.sharedMaterial.GetVector("_FieldDispatch").z);
                        end+=slots;
                    }
                    Assert.GreaterOrEqual(end,total);Assert.Less(end-total,draws);
                    var last=mesh.vertices[mesh.vertexCount-1];
                    Assert.AreEqual(slots-1,Mathf.RoundToInt(last.x*256)+256*Mathf.RoundToInt(last.y*256));
                    Assert.AreEqual(mesh.vertexCount-1,mesh.GetIndices(0).Max());
                }
                Assert.AreEqual(count,renderers.Length);Assert.LessOrEqual(count,12);
            }
            Verify(patch);Save();Reload();Verify(GrassSceneAuthoring.OwnedPatch(authoring));
        }
        [Test]
        public void FieldRibbonPairPlannerKeepsEveryRangeAndPaintedSpeciesSeparate()
        {
            var random=new System.Random(512);
            for(int trial=0;trial<150;trial++)
            {
                int lod=random.Next(3),v=7-2*lod,limit=trial%2==0?65535:524288,stride=trial%2==0?12:8;
                var ranges=Enumerable.Range(0,random.Next(1,12)).Select(p=>new GrassFieldDispatch.Range{profile=p,slots=random.Next(1,200000),pairable=random.Next(4)>0}).ToArray();
                var counts=ranges.ToDictionary(r=>r.profile,r=>r.slots);
                var draws=GrassFieldDispatch.Plan(ranges,lod,limit,stride);
                Assert.LessOrEqual(draws.Count,ranges.Sum(r=>GrassSurfaceField.CarrierDraws(r.slots,v,limit)));
                long bytes=ranges.Select(r=>GrassSurfaceField.CarrierSlots(r.slots,v,limit)).Distinct().Sum(q=>GrassFieldDispatch.MeshBytes(q,lod,stride));
                Assert.LessOrEqual(draws.Select(d=>d.slots).Distinct().Sum(q=>GrassFieldDispatch.MeshBytes(q,lod,stride)),bytes+Math.Max(1048576L,bytes/4));
                var intervals=ranges.ToDictionary(r=>r.profile,r=>new List<(int start,int end)>());
                foreach(var d in draws)
                {
                    Assert.LessOrEqual(d.slots*v,limit);
                    if(d.Paired)
                    {
                        Assert.IsTrue(ranges[d.profile].pairable && ranges[d.secondProfile].pairable);
                        Assert.That(d.split,Is.InRange(1,d.slots-1));
                        Assert.AreEqual(counts[d.profile],d.start+d.split);
                        intervals[d.profile].Add((d.start,d.start+d.split));
                        intervals[d.secondProfile].Add((0,Math.Min(counts[d.secondProfile],d.slots-d.split)));
                    }
                    else intervals[d.profile].Add((d.start,Math.Min(counts[d.profile],d.start+d.slots)));
                }
                foreach(var r in ranges)
                {
                    int end=0;
                    foreach(var interval in intervals[r.profile].OrderBy(i=>i.start))
                    {Assert.AreEqual(end,interval.start);Assert.Greater(interval.end,interval.start);end=interval.end;}
                    Assert.AreEqual(r.slots,end);
                }
            }
        }
        [Test]
        public void FieldRibbonPairMaterialPreservesIndependentProfilesAfterReload()
        {
            var s=authoring.settings;s.placementStorage=GrassPlacementStorage.SurfaceField;s.inheritGroundColor=false;
            if(GrassSurfaceField.Unsupported(s)!=null)Assert.Ignore(GrassSurfaceField.Unsupported(s));
            s.independentSpeciesDensities=true;s.defaultSpeciesWeight=384;s.defaultBladeDetail=.2f;
            var profile=new GrassSpecies{name="Second ribbon",geometry=GrassGeometryFamily.Ribbon,weight=128,heightMin=.2f,heightMax=.6f,widthMin=.02f,widthMax=.04f,bend=.31f,windResponse=.7f,rootColor=Color.magenta,tipColor=Color.cyan,bladeDetail=.85f};
            s.species=new[]{profile};Save();
            var patch=Bake();
            void Verify(GrassPatch p)
            {
                var renderers=p.FindOutput().GetComponentsInChildren<MeshRenderer>();Assert.AreEqual(3,renderers.Length);
                foreach(var r in renderers)
                {
                    var mat=r.sharedMaterial;Assert.IsTrue(mat.IsKeywordEnabled("WG_FIELD_PAIR"));
                    Assert.IsFalse(mat.enableInstancing);Assert.IsFalse(mat.IsKeywordEnabled("WG_FIELD_PAINT"));
                    Assert.AreEqual(0,mat.GetFloat("_FieldSpecies"));
                    var info=mat.GetVector("_FieldPairInfo");Assert.AreEqual(profile.heightMax,info.x,1e-6);Assert.AreEqual(1,info.y);
                    Assert.AreEqual(mat.GetVector("_FieldDispatch").z,info.z);
                    var a=mat.GetVector("_FieldLattice");var b=mat.GetVector("_FieldPairLattice");Assert.Greater(b.x,a.x);
                    Assert.AreEqual(profile.heightMin,b.w,1e-6);Assert.AreNotEqual(new Vector2(a.y,a.z),new Vector2(b.y,b.z));
                    Assert.AreEqual(new Vector4(profile.widthMin,profile.widthMax,profile.bend,profile.windResponse),mat.GetVector("_FieldPairProfile"));
                    Assert.AreEqual(profile.rootColor,mat.GetColor("_FieldPairRootColor"));Assert.AreEqual(profile.tipColor,mat.GetColor("_FieldPairTipColor"));
                    var mesh=r.GetComponent<MeshFilter>().sharedMesh;int lod=Mathf.RoundToInt(mesh.vertices[0].z*32)/8;
                    Assert.AreEqual(.2f,mat.GetFloat("_BladeDetail"),1e-6);
                    Assert.AreEqual(profile.bladeDetail,mat.GetFloat("_FieldPairBladeDetail"),1e-6);
                    Assert.AreEqual(lod==0,mat.IsKeywordEnabled("WG_BLADE_DETAIL"));
                    Assert.AreEqual(info.z+mat.GetVector("_FieldPairDispatch").z,mesh.vertexCount/(7-2*lod));
                }
            }
            Verify(patch);Save();Reload();Verify(GrassSceneAuthoring.OwnedPatch(authoring));
            authoring.settings.species[0].paintStamps=new[]{new GrassPaintStamp{center=new Vector3(.5f,0,.5f),radius=.35f,strength=1,erase=true}};
            patch=Bake();Assert.IsTrue(patch.Materials(false).Any(m=>m.IsKeywordEnabled("WG_FIELD_PAINT")));
            Assert.IsFalse(patch.Materials(false).Any(m=>m.IsKeywordEnabled("WG_FIELD_PAIR")));
        }
        [Test]
        public void LargeRibbonCarriersShareAcrossSystemsWithoutSharingOwnership()
        {
            var settings=authoring.settings;settings.placementStorage=GrassPlacementStorage.SurfaceField;
            if(GrassSurfaceField.Unsupported(settings)!=null)Assert.Ignore(GrassSurfaceField.Unsupported(settings));
            if(!SystemInfo.supports32bitsIndexBuffer)Assert.Ignore("Requires 32-bit mesh indices.");
            settings.density=512;settings.nearDistance=12;settings.midDistance=24;settings.farDistance=48;
            authoring.surfaces[0].transform.localScale=new Vector3(24,1,24);
            var other=new GameObject("Other system").AddComponent<SilkyGrassAuthoring>();
            other.settings=JsonUtility.FromJson<GrassSettings>(JsonUtility.ToJson(settings));
            other.surfaces=authoring.surfaces;other.includeChildren=false;Save();
            var first=Bake();Save();
            GrassSceneAuthoring.Build(other,null,folder+"/Other.asset");
            var second=GrassSceneAuthoring.OwnedPatch(other);
            Assert.IsNotNull(second);Assert.AreNotEqual(first,second);
            var shared=first.generated.OfType<Mesh>().Where(GrassCarrierCache.IsShared).ToArray();
            Assert.IsNotEmpty(shared,"Expected large project-shared ribbon carriers.");
            CollectionAssert.AreEquivalent(shared,second.generated.OfType<Mesh>().Where(GrassCarrierCache.IsShared));
            Assert.IsFalse(first.generated.OfType<Material>().Intersect(second.generated.OfType<Material>()).Any());
            Assert.AreEqual(authoring.transform,first.FindOutput().transform.parent);
            var otherOutput=second.FindOutput();Assert.AreEqual(other.transform,otherOutput.transform.parent);
            Save();
            // A duplicated hierarchy still has private materials and must be rejected,
            // while another system with the same meshes is not a duplicate.
            var copy=Object.Instantiate(first.FindOutput());copy.name="Copied output";
            Assert.Throws<InvalidOperationException>(()=>first.FindOutput());Object.DestroyImmediate(copy);
            var old=first.generated.ToArray();Bake();Assert.AreSame(otherOutput,second.FindOutput());
            Assert.IsTrue(shared.All(m=>m && GrassCarrierCache.IsShared(m)));
            Reload();first=GrassSceneAuthoring.OwnedPatch(Object.FindObjectsByType<SilkyGrassAuthoring>(FindObjectsSortMode.None).Single(a=>a.name=="System"));
            second=GrassSceneAuthoring.OwnedPatch(Object.FindObjectsByType<SilkyGrassAuthoring>(FindObjectsSortMode.None).Single(a=>a.name=="Other system"));
            Assert.IsNotNull(first);Assert.IsNotNull(second);
            first.RetireAfterSceneSave(Active);CollectionAssert.AreEquivalent(old,first.generated);
            first.RemoveGrass();Save();first.RetireAfterSceneSave(Active);
            Assert.IsFalse(first.HasBake);Assert.IsTrue(second.OutputIsCurrent(second.FindOutput()));
            Assert.IsTrue(shared.All(m=>m && GrassCarrierCache.IsShared(m)));
            var unused=(Mesh[])CleanupMethod("UnusedCarriers").Invoke(null,null);
            Assert.IsFalse(unused.Intersect(shared).Any(),"Another system still references these carriers.");
        }
        [Test]
        public void TriangleDispatchGroupsKeepExactIndexBudget()
        {
            var windows=new[]{
                new GrassSurfaceField.Window{x=-2,z=0,width=2,height=2,lod=0},
                new GrassSurfaceField.Window{x=0,z=0,width=2,height=2,lod=0},
                new GrassSurfaceField.Window{x=2,z=0,width=2,height=2,lod=0},
                new GrassSurfaceField.Window{x=0,z=0,width=1,height=1,lod=1}};
            // Each near rectangle is individually valid, but two would overflow the exact index range.
            var groups=GrassTrianglePlacement.DispatchGroups(windows,8192,256).ToArray();
            Assert.AreEqual(4,groups.Length);
            CollectionAssert.AreEqual(windows,groups.SelectMany(g=>g));
            Assert.IsTrue(groups.All(g=>g.Sum(w=>w.Slots)*8192L*(256>>(2*g[0].lod))<GrassTrianglePlacement.MaxExactIndex));
        }
        [Test]
        public void NullReportBuildStripRemovesAuthoringButNotRenderedChildren()
        {
            var patch=Bake();var output=patch.FindOutput();var owner=authoring.gameObject;
            var meshes=output.GetComponentsInChildren<MeshFilter>().Select(f=>f.sharedMesh).ToArray();
            new GrassAuthoringBuildStrip().OnProcessScene(Active,null);
            Assert.IsTrue(owner);Assert.IsTrue(output);Assert.IsFalse(owner.GetComponent<SilkyGrassAuthoring>());
            CollectionAssert.AreEqual(meshes,output.GetComponentsInChildren<MeshFilter>().Select(f=>f.sharedMesh).ToArray());
        }
        [Test]
        public void GeneratedChildMigratesLegacyRootAndPreservesOtherChildren()
        {
            authoring.transform.position=new Vector3(3,2,7);Save();
            var patch=Bake();var old=patch.FindOutput();
            old.transform.SetParent(null,true);
            var unrelated=new GameObject("User child");unrelated.transform.SetParent(authoring.transform,false);Save();
            Assert.AreEqual(old,patch.FindOutput());
            patch=Bake();Assert.IsTrue(old==null);Assert.IsTrue(unrelated);
            Assert.AreEqual(authoring.transform,patch.FindOutput().transform.parent);
            Assert.That(patch.FindOutput().transform.position,Is.EqualTo(Vector3.zero));
            patch.RemoveGrass();Assert.IsTrue(authoring);Assert.IsTrue(unrelated);Assert.IsNull(patch.FindOutput());
        }
        [Test]
        public void AutoFieldSupportsChangingToNonRibbonAndMixedSpecies()
        {
            var s=authoring.settings;s.placementStorage=GrassPlacementStorage.Auto;s.maxBlades=1024*1024;s.inheritGroundColor=false;
            if(GrassSurfaceField.Unsupported(s)!=null)Assert.Ignore(GrassSurfaceField.Unsupported(s));
            authoring.surfaces[0].transform.localScale=new Vector3(8,1,8);Save();
            var p=GrassSpeciesLibrary.Profiles().First(x=>x.geometry!=GrassGeometryFamily.Ribbon && x.geometry!=GrassGeometryFamily.Custom);
            p.weight=1;s.defaultSpeciesWeight=0;s.species=new[]{p};
            var patch=Bake();Assert.IsTrue(patch.Materials(false).All(m=>GrassSurfaceField.IsMaterial(m)&&m.IsKeywordEnabled("WG_PLANT")));
            Assert.IsFalse(patch.generated.Any(o=>o.name=="roots"));Save();
            s.defaultSpeciesWeight=9;patch=Bake();
            Assert.IsTrue(patch.Materials(false).All(m=>GrassSurfaceField.IsMaterial(m)&&!m.IsKeywordEnabled("WG_FIELD_MIXTURE")));
            Assert.IsTrue(patch.Materials(false).Any(m=>m.IsKeywordEnabled("WG_PLANT")));
            Assert.IsTrue(patch.Materials(false).Any(m=>!m.IsKeywordEnabled("WG_PLANT")));
            Assert.IsFalse(patch.generated.Any(o=>o.name=="fieldSpeciesWeights"));
            Assert.IsFalse(patch.generated.Any(o=>o.name=="fieldMixtureIds"));
        }
        [Test]
        public void FieldConstantChannelsIgnoreEmptyCellsButNotOccupiedDifferences()
        {
            var g=new ushort[]{100,32768,32767,255, 200,0,0,0xFF00, 900,32768,32767,0x80FF};
            var a=new[]{new Color32(128,128,255,0),new Color32(0,0,0,0),new Color32(128,128,255,0)};
            var c=new[]{new Color32(50,100,150,255),new Color32(0,0,0,0),new Color32(50,100,150,255)};
            var k=GrassSurfaceField.ConstantChannels(g,a,c);
            Assert.AreEqual(0,k.first);Assert.IsTrue(k.planar);Assert.IsTrue(k.attributes);Assert.IsTrue(k.color);
            g[10]++;a[2].a=1;c[2].a=254;
            k=GrassSurfaceField.ConstantChannels(g,a,c);
            Assert.IsFalse(k.planar);Assert.IsFalse(k.attributes);Assert.IsFalse(k.color);
        }
        [Test]
        public void SparseFieldPackingPreservesExactCellsAndPartialTiles()
        {
            const int w=129,h=145;var source=new ushort[w*h*4];
            foreach(int cell in new[]{0,41*w+27,144*w+128})
            {source[cell*4]=(ushort)cell;source[cell*4+1]=32768;source[cell*4+2]=12345;source[cell*4+3]=0xABFF;}
            var layout=GrassSurfaceField.SparseLayout.Choose(w,h,source,1024);Assert.IsNotNull(layout);
            var packed=layout.Pack(source,w,h,4);int live=0;
            for(int y=0;y<h;y++)for(int x=0;x<w;x++)
            {
                int old=(y*w+x)*4,tile=layout.map[(y/16)*layout.mapWidth+x/16]-1;
                if(tile<0){Assert.AreEqual(0,source[old+3]&255);continue;}
                int px=(tile%layout.columns)*16+(x&15),py=(tile/layout.columns)*16+(y&15),index=(py*layout.width+px)*4;
                for(int c=0;c<4;c++)Assert.AreEqual(source[old+c],packed[index+c]);
                if((packed[index+3]&255)!=0)live++;
            }
            Assert.AreEqual(3,live);
            Assert.AreEqual(3,Enumerable.Range(0,packed.Length/4).Count(i=>(packed[i*4+3]&255)!=0));
            Assert.IsNull(GrassSurfaceField.SparseLayout.Choose(16,16,Enumerable.Repeat((ushort)255,16*16*4).ToArray(),1024));
        }
        [Test]
        public void SparseRasterPreservesAllPayloadsAndOriginalAtlasOrder()
        {
            const int w=129,h=145;
            var staging=new GrassSurfaceField.RasterStorage(w,h,true,true,true);
            var g=new ushort[w*h*4];var a=new Color32[w*h];var c=new Color32[w*h];var m=new Color32[w*h];var light=new Color[w*h];
            // The second tile has a first occupied cell in an earlier row than
            // the first tile. Partial edge tile and out-of-order writes matter.
            var points=new[]{new Vector2Int(0,15),new Vector2Int(17,0),new Vector2Int(128,144),new Vector2Int(50,35),new Vector2Int(0,14)};
            for(int i=0;i<points.Length;i++)
            {
                int x=points[i].x,z=points[i].y,k=z*w+x;var tile=staging.Cell(x,z,out int cell);
                for(int j=0;j<4;j++)tile.geometry[cell*4+j]=g[k*4+j]=(ushort)(j==3?0xABFF:i*123+j);
                tile.attributes[cell]=a[k]=new Color32(32,64,128,255);
                tile.colors[cell]=c[k]=new Color32((byte)i,20,50,255);
                tile.mixtures[cell]=m[k]=new Color32((byte)i,1,0,255);
                if(i%2==0){light[k]=new Color(x/(float)w,z/(float)h,.5f,1);staging.SetLight(tile,cell,light[k]);}
            }
            Assert.AreEqual(4*256,staging.AllocatedCells);
            var expected=GrassSurfaceField.SparseLayout.Choose(w,h,g,1024);
            var layout=staging.Choose(points.Length,1024,true);Assert.IsNotNull(layout);
            CollectionAssert.AreEqual(expected.map,layout.map);
            var packed=staging.Pack(layout);
            CollectionAssert.AreEqual(expected.Pack(g,w,h,4),packed.geometry);
            CollectionAssert.AreEqual(expected.Pack(a,w,h,1),packed.attributes);
            CollectionAssert.AreEqual(expected.Pack(c,w,h,1),packed.colors);
            CollectionAssert.AreEqual(expected.Pack(m,w,h,1),packed.mixtures);
            CollectionAssert.AreEqual(expected.Pack(light,w,h,1),packed.light);
            var index=layout.LogicalIndex(w);
            foreach(int i in Enumerable.Range(0,packed.attributes.Length).Where(i=>(packed.geometry[i*4+3]&255)!=0))
                Assert.AreEqual(g[index(i)*4],packed.geometry[i*4]);
        }
        [Test]
        public void SparseRasterPromotionAndDenseFallbackKeepEverySample()
        {
            const int w=65,h=71;
            foreach(bool forceFallback in new[]{false,true})
            {
                var staging=new GrassSurfaceField.RasterStorage(w,h,true,true,true);
                var g=new ushort[w*h*4];var a=new Color32[w*h];var light=new Color[w*h];int count=0;
                for(int z=0;z<h;z+=16)for(int x=0;x<w;x+=16)
                {
                    if(forceFallback && count>=3)continue;
                    int k=z*w+x;var tile=staging.Cell(x,z,out int i);
                    tile.geometry[4*i]=g[4*k]=(ushort)k;tile.geometry[4*i+3]=g[4*k+3]=255;
                    tile.attributes[i]=a[k]=new Color32((byte)x,(byte)z,33,255);
                    if(count%2==0){light[k]=new Color(x/(float)w,z/(float)h,.5f,1);staging.SetLight(tile,i,light[k]);}
                    count++;
                }
                Assert.AreEqual(forceFallback?3*256:w*h,staging.AllocatedCells);
                var layout=staging.Choose(count,1024,!forceFallback);Assert.IsNull(layout);
                var packed=staging.Pack(layout);
                CollectionAssert.AreEqual(g,packed.geometry);CollectionAssert.AreEqual(a,packed.attributes);CollectionAssert.AreEqual(light,packed.light);
            }
        }
        [Test]
        public void SparseRasterAffineFitMatchesLogicalGridIncludingTies()
        {
            const int w=128,h=128;
            var previousMaps=LightmapSettings.lightmaps;var previousMode=LightmapSettings.lightmapsMode;
            try
            {
                var texture=new Texture2D(64,64,TextureFormat.RGBAHalf,false,true);
                AssetDatabase.CreateAsset(texture,folder+"/Lightmap.asset");
                LightmapSettings.lightmapsMode=LightmapsMode.NonDirectional;
                LightmapSettings.lightmaps=new[]{new LightmapData{lightmapColor=texture}};
                var lm=new GrassGroundLightmap();var source=lm.Get(0,new Vector4(1,1,0,0),true);
                Assert.IsTrue(source.Valid);
                var g=new ushort[w*h*4];var a=new Color32[w*h];var light=new Color[w*h];
                foreach(var cell in new[]{new Vector2Int(0,0),new Vector2Int(127,0),new Vector2Int(0,127),new Vector2Int(127,127),new Vector2Int(10,6),new Vector2Int(70,73)})
                {
                    int i=cell.y*w+cell.x;g[4*i+3]=255;
                    light[i]=source.Sample(new Vector2(.125f+cell.x/256f,.25f+cell.y/256f),Vector3.up);
                }
                var layout=GrassSurfaceField.SparseLayout.Choose(w,h,g,1024);Assert.IsNotNull(layout);
                var dense=lm.TryAffine(w,g,a,light);
                var sparse=lm.TryAffine(w,layout.Pack(g,w,h,4),layout.Pack(a,w,h,1),layout.Pack(light,w,h,1),layout.LogicalIndex(w));
                Assert.IsTrue(dense.Valid);Assert.AreEqual(dense.slot,sparse.slot);Assert.AreEqual(dense.u,sparse.u);Assert.AreEqual(dense.v,sparse.v);
                light[127*w+127]=default;
                Assert.IsFalse(lm.TryAffine(w,layout.Pack(g,w,h,4),layout.Pack(a,w,h,1),layout.Pack(light,w,h,1),layout.LogicalIndex(w)).Valid);
            }
            finally{LightmapSettings.lightmapsMode=previousMode;LightmapSettings.lightmaps=previousMaps;}
        }
        [Test]
        public void SparseWorkPlannerPreservesEveryCandidateBlockAcrossCameraBins()
        {
            const int w=1200,h=1200;const float res=.5f;
            float spacing=Mathf.Sqrt(1f/512);var distances=new Vector3(12,24,48);
            var map=new ushort[75*75];map[0]=1;map[74]=2;map[74*75]=3;map[75*75-1]=4;
            var layout=new GrassSurfaceField.SparseLayout{mapWidth=75,mapHeight=75,map=map};
            var field=new GrassSurfaceField.Plan{width=w,height=h,resolution=res};
            var windows=GrassSurfaceField.PlacementWindows(field,distances,spacing);
            var random=new System.Random(5101);
            for(int lod=0;lod<3;lod++)
            {
                int baseline=(int)windows.Where(x=>x.lod==lod).Sum(x=>x.Slots);
                float inner=lod==0?0:distances[lod-1],outer=distances[lod];
                var work=GrassSparseDispatch.Choose(layout,w,h,res,spacing,lod,inner,outer,baseline,16384,GrassSparseDispatch.MaxBytes);
                Assert.IsNotNull(work);Assert.LessOrEqual(work.slots,baseline*3/4);Assert.LessOrEqual(work.Bytes,GrassSparseDispatch.MaxBytes);
                int blockSide=1<<work.shift;float world=blockSide*(1<<lod)*spacing;
                for(int i=0;i<1000;i++)
                {
                    float x=(random.Next(2)==0?0:592)+(float)random.NextDouble()*8;
                    float z=(random.Next(2)==0?0:592)+(float)random.NextDouble()*8;
                    float radius=inner+(outer-inner)*(float)random.NextDouble(),angle=(float)(random.NextDouble()*Math.PI*2);
                    float cx=x+radius*Mathf.Cos(angle),cz=z+radius*Mathf.Sin(angle);
                    int start=0,count=work.slots/(blockSide*blockSide);
                    if(work.binSize!=0)
                    {
                        int bx=Mathf.FloorToInt(cx/work.binSize)-work.binX,bz=Mathf.FloorToInt(cz/work.binSize)-work.binZ;
                        Assert.IsTrue(bx>=0&&bz>=0&&bx<work.width&&bz<work.height);
                        uint word=work.data[bz*work.width+bx];start=(int)(word&131071u);count=(int)(word>>17);
                    }
                    uint wanted=GrassSparseDispatch.BlockWord(new Vector2Int(Mathf.FloorToInt(x/world),Mathf.FloorToInt(z/world)));
                    var seen=new HashSet<uint>();bool found=false;
                    for(int j=0;j<count;j++){uint word=work.data[start+j];Assert.IsTrue(seen.Add(word));found|=word==wanted;}
                    Assert.IsTrue(found);Assert.LessOrEqual(count*blockSide*blockSide,work.slots);
                }
            }
        }
        [Test]
        public void SparseFieldIslandAtlasSurvivesReload()
        {
            var s=authoring.settings;s.placementStorage=GrassPlacementStorage.SurfaceField;s.fieldResolution=.25f;
            s.inheritGroundColor=false;s.clumpDensity=0;s.clumpOrientation=0;
            if(GrassSurfaceField.Unsupported(s)!=null)Assert.Ignore(GrassSurfaceField.Unsupported(s));
            if(!GrassTextureFormats.SupportsSampling(UnityEngine.Experimental.Rendering.GraphicsFormat.R16_UNorm) ||
               !GrassTextureFormats.SupportsSampling(UnityEngine.Experimental.Rendering.GraphicsFormat.R16G16_UNorm))Assert.Ignore("Requires R16/RG16 sampling");
            if(!SystemInfo.supportsAsyncGPUReadback)Assert.Ignore("Requires raw texture readback");
            var ground=authoring.surfaces[0];ground.transform.localScale=new Vector3(4,1,4);
            var other=Object.Instantiate(ground);other.transform.position=new Vector3(64,0,64);
            authoring.surfaces=new[]{ground,other};Save();var patch=Bake();
            void Verify(GrassPatch p)
            {
                var map=p.generated.OfType<Texture2D>().Single(t=>t.name=="fieldTileMap");
                var geo=p.generated.OfType<Texture2D>().Single(t=>t.name=="fieldGeometry");
                Assert.AreEqual(17,map.width);Assert.AreEqual(17,map.height);
                Assert.AreEqual(32,geo.width);Assert.AreEqual(16,geo.height);
                var ids=GrassStorageDiagnostics.ReadRaw<ushort>(map);
                Assert.AreEqual(1,ids[0]);Assert.AreEqual(2,ids[288]);Assert.AreEqual(0,ids[144]);
                Assert.AreEqual(2,ids.Count(id=>id!=0));
                var words=GrassStorageDiagnostics.ReadRaw<ushort>(geo);
                Assert.AreEqual(512,Enumerable.Range(0,words.Length/2).Count(i=>(words[i*2+1]&255)!=0));
                bool supportsWork=GrassTextureFormats.SupportsSampling(UnityEngine.Experimental.Rendering.GraphicsFormat.R32_UInt);
                var workMaterials=p.Materials(false).Where(m=>m.IsKeywordEnabled("WG_FIELD_WORK")).ToArray();
                if(supportsWork)Assert.IsNotEmpty(workMaterials);
                foreach(var m in workMaterials)
                {
                    var tex=(Texture2D)m.GetTexture("_FieldWork");Assert.IsNotNull(tex);
                    Assert.AreEqual(UnityEngine.Experimental.Rendering.GraphicsFormat.R32_UInt,tex.graphicsFormat);
                    CollectionAssert.Contains(p.generated,tex);
                    Assert.IsTrue(GrassStorageDiagnostics.ReadRaw<uint>(tex).Any(word=>word!=0));
                }
                foreach(var m in p.Materials(false))
                {
                    Assert.IsTrue(m.IsKeywordEnabled("WG_FIELD_SPARSE"));Assert.AreEqual(map,m.GetTexture("_FieldTileMap"));
                    Assert.AreEqual(1,m.GetFloat("_FieldTileShift"));Assert.AreEqual(272,m.GetVector("_FieldSize").x);
                    Assert.AreEqual(272,m.GetVector("_FieldSize").y);Assert.IsFalse(m.enableInstancing);
                }
            }
            Verify(patch);Save();Reload();Verify(GrassSceneAuthoring.OwnedPatch(authoring));
        }
        [TestCase(false)]
        [TestCase(true)]
        public void IncrementalFieldRetainsPackedTexturesAcrossReloadAndDispatchChanges(bool sparsePaint)
        {
            var s=authoring.settings;s.placementStorage=GrassPlacementStorage.SurfaceField;s.fieldResolution=.25f;
            if(GrassSurfaceField.Unsupported(s)!=null)Assert.Ignore(GrassSurfaceField.Unsupported(s));
            s.inheritGroundColor=false;s.clumpDensity=0;s.clumpOrientation=0;
            var ground=authoring.surfaces[0];ground.transform.localScale=new Vector3(4,1,4);
            if(sparsePaint)
            {
                if(!GrassTextureFormats.SupportsSampling(UnityEngine.Experimental.Rendering.GraphicsFormat.R16_UNorm))Assert.Ignore("Requires sparse tile sampling");
                var other=Object.Instantiate(ground);other.transform.position=new Vector3(64,0,64);
                authoring.surfaces=new[]{ground,other};
                s.defaultSpeciesPaintStamps=new[]{new GrassPaintStamp{center=new Vector3(2,0,2),radius=1,strength=1,erase=true}};
            }
            Save();var patch=Bake();Save();Reload();patch=GrassSceneAuthoring.OwnedPatch(authoring);
            Assert.IsNotNull(patch.fieldCache);Assert.IsTrue(patch.fieldCache.prototype);
            var prototype=patch.fieldCache.prototype;
            string path=AssetDatabase.GetAssetPath(patch);
            Assert.AreEqual(HideFlags.None,prototype.hideFlags);
            Assert.IsTrue(EditorUtility.IsPersistent(prototype));
            Assert.IsTrue(AssetDatabase.IsSubAsset(prototype));
            Assert.AreEqual(path,AssetDatabase.GetAssetPath(prototype));
            Assert.AreSame(patch,AssetDatabase.LoadMainAssetAtPath(path));
            CollectionAssert.Contains(AssetDatabase.LoadAllAssetsAtPath(path),prototype);
            CollectionAssert.DoesNotContain(patch.Materials(false),prototype);
            if(sparsePaint){Assert.IsNotNull(patch.fieldCache.Sparse());Assert.IsNotEmpty(patch.fieldCache.Paint());}
            var assets=patch.fieldCache.assets.ToArray();var old=patch.generated.ToArray();var before=patch.FindOutput();
            Assert.IsTrue(before.GetComponentsInChildren<MeshRenderer>(true).All(r=>r.lightProbeUsage==UnityEngine.Rendering.LightProbeUsage.Off));
            var geometry=patch.Materials(false)[0].GetTexture("_FieldGeom");int roots=patch.rootCount;
            s=authoring.settings;s.farDistance=20;s.widthMax=.04f;s.rootOffset=-.02f;s.castShadows=false;s.receiveLightProbes=true;
            Assert.Throws<OperationCanceledException>(()=>Bake((message,fraction)=>{if(message=="Saving generated surface field")throw new OperationCanceledException();}));
            CollectionAssert.AreEqual(old,patch.generated);Assert.AreSame(before,patch.FindOutput());
            var messages=new List<string>();Bake((message,fraction)=>messages.Add(message));
            CollectionAssert.Contains(messages,"Reusing verified packed surface field");
            CollectionAssert.DoesNotContain(messages,"Rasterizing compact surface field");
            CollectionAssert.DoesNotContain(messages,"Packing surface field textures");
            Assert.AreEqual(roots,patch.rootCount);CollectionAssert.AreEqual(assets,patch.fieldCache.assets);
            foreach(var mat in patch.Materials(false))
            {
                Assert.AreEqual(geometry,mat.GetTexture("_FieldGeom"));Assert.AreEqual(-.02f,mat.GetVector("_FieldHeight").w);
                Assert.AreEqual(20,mat.GetVector("_Distances").z);Assert.AreEqual(.04f,mat.GetVector("_WidthRange").y);
            }
            Assert.IsTrue(patch.FindOutput().GetComponentsInChildren<MeshRenderer>(true).All(r=>r.shadowCastingMode==UnityEngine.Rendering.ShadowCastingMode.Off));
            Assert.IsTrue(patch.FindOutput().GetComponentsInChildren<MeshRenderer>(true).All(r=>r.lightProbeUsage==UnityEngine.Rendering.LightProbeUsage.BlendProbes));
            // Discard the new scene output: its predecessor still owns the shared textures.
            Reload();patch=GrassSceneAuthoring.OwnedPatch(authoring);patch.RetireAfterSceneSave(Active);
            CollectionAssert.AreEquivalent(old,patch.generated);Assert.IsTrue(assets.All(o=>o));
            Assert.IsTrue(patch.FindOutput().GetComponentsInChildren<MeshRenderer>(true).All(r=>r.lightProbeUsage==UnityEngine.Rendering.LightProbeUsage.Off));
            Assert.AreEqual(geometry,patch.Materials(false)[0].GetTexture("_FieldGeom"));
            // Change source geometry along with a render setting. Reuse must be rejected.
            authoring.surfaces[0].transform.position+=Vector3.up;
            authoring.settings.farDistance=20;messages.Clear();Bake((message,fraction)=>messages.Add(message));
            CollectionAssert.Contains(messages,"Rasterizing compact surface field");
            CollectionAssert.DoesNotContain(messages,"Reusing verified packed surface field");
            Assert.AreNotEqual(geometry,patch.Materials(false)[0].GetTexture("_FieldGeom"));
        }
        [Test]
        public void SceneProbeOptionPersistsWithoutChangingPlacementRecipe()
        {
            var s=authoring.settings;
            var recipe=GrassPlacementMask.RecipeSettings(s);
            var field=GrassPlacementMask.RecipeSettings(s,true);
            StringAssert.DoesNotContain("receiveLightProbes",recipe);
            s.receiveLightProbes=true;
            Assert.AreNotEqual(recipe,GrassPlacementMask.RecipeSettings(s));
            Assert.AreEqual(field,GrassPlacementMask.RecipeSettings(s,true));
            var patch=Bake();Save();Reload();
            Assert.IsTrue(authoring.settings.receiveLightProbes);
            patch=GrassSceneAuthoring.OwnedPatch(authoring);
            Assert.IsTrue(patch.settings.receiveLightProbes);
            Assert.IsTrue(patch.FindOutput().GetComponentsInChildren<MeshRenderer>(true).All(r=>r.lightProbeUsage==UnityEngine.Rendering.LightProbeUsage.BlendProbes));
        }
        [Test]
        public void EnergyBalanceAppearancePersistsAcrossBake()
        {
            var patch=Bake();Save();
            var material=patch.Materials(false)[0];
            Assert.IsFalse(material.IsKeywordEnabled("WG_ENERGY_BALANCED"));
            material.SetFloat("_EnergyBalance",1);material.EnableKeyword("WG_ENERGY_BALANCED");
            GrassMaterialGUI.SaveAppearance(authoring,false,material);
            Bake();
            Assert.IsTrue(patch.Materials(false).All(m=>m.IsKeywordEnabled("WG_ENERGY_BALANCED") && m.GetFloat("_EnergyBalance")==1));
            Save();Reload();patch=GrassSceneAuthoring.OwnedPatch(authoring);
            Assert.IsTrue(patch.Materials(false).All(m=>m.IsKeywordEnabled("WG_ENERGY_BALANCED")));
        }
        [Test]
        public void BladeDetailIsOptInAndDoesNotInvalidatePackedField()
        {
            var s=authoring.settings;
            s.placementStorage=GrassPlacementStorage.SurfaceField;s.fieldResolution=.25f;
            if(GrassSurfaceField.Unsupported(s)!=null)Assert.Ignore(GrassSurfaceField.Unsupported(s));
            s.inheritGroundColor=false;
            Save();var patch=Bake();Save();
            Assert.IsTrue(patch.Materials(false).All(m=>!m.IsKeywordEnabled("WG_BLADE_DETAIL")));
            var original=patch.fieldCache.assets.ToArray();
            var key=GrassPlacementMask.RecipeSettings(s,true);
            s.defaultBladeDetail=.7f;
            Assert.AreEqual(key,GrassPlacementMask.RecipeSettings(s,true));
            Bake();CollectionAssert.AreEqual(original,patch.fieldCache.assets);
            var materials=patch.Materials(false);
            Assert.IsTrue(materials.Any(m=>m.IsKeywordEnabled("WG_BLADE_DETAIL") && Mathf.Approximately(m.GetFloat("_BladeDetail"),.7f)));
            Assert.IsTrue(materials.Any(m=>!m.IsKeywordEnabled("WG_BLADE_DETAIL")));
            Save();Reload();patch=GrassSceneAuthoring.OwnedPatch(authoring);
            Assert.AreEqual(.7f,authoring.settings.defaultBladeDetail);
            Assert.IsTrue(patch.Materials(false).Any(m=>m.IsKeywordEnabled("WG_BLADE_DETAIL")));
        }
        [Test]
        public void FieldPlacementRecipeDistinguishesSourceAffectingSettings()
        {
            var s=new GrassSettings();var key=GrassPlacementMask.RecipeSettings(s,true);
            s.farDistance=64;s.castShadows=false;s.interactiveDeformation=true;s.rootOffset=-.05f;s.clumpHeight=.8f;s.widthMax=.06f;
            Assert.AreEqual(key,GrassPlacementMask.RecipeSettings(s,true));
            s.rootColor=Color.red;Assert.AreNotEqual(key,GrassPlacementMask.RecipeSettings(s,true));
            s=new GrassSettings();s.seed++;Assert.AreNotEqual(key,GrassPlacementMask.RecipeSettings(s,true));
            s=new GrassSettings();s.density*=2;Assert.AreNotEqual(key,GrassPlacementMask.RecipeSettings(s,true));
            s=new GrassSettings();s.maxSlope=45;Assert.AreNotEqual(key,GrassPlacementMask.RecipeSettings(s,true));
        }
        [Test]
        public void FieldConstantStorageSurvivesSceneReload()
        {
            var s=authoring.settings;s.placementStorage=GrassPlacementStorage.SurfaceField;s.inheritGroundColor=true;s.sampleAlbedoTexture=false;
            if(GrassSurfaceField.Unsupported(s)!=null)Assert.Ignore(GrassSurfaceField.Unsupported(s));
            if(!GrassTextureFormats.SupportsSampling(UnityEngine.Experimental.Rendering.GraphicsFormat.R16G16_UNorm))Assert.Ignore("Requires RG16 sampling");
            Save();var patch=Bake();
            void Verify(GrassPatch p)
            {
                var geo=p.generated.OfType<Texture2D>().Single(t=>t.name=="fieldGeometry");
                Assert.AreEqual(UnityEngine.Experimental.Rendering.GraphicsFormat.R16G16_UNorm,geo.graphicsFormat);
                Assert.IsFalse(p.generated.Any(t=>t.name=="fieldAttributes" || t.name=="fieldSurface"));
                foreach(var m in p.Materials(false))
                {
                    Assert.IsTrue(m.IsKeywordEnabled("WG_FIELD_PLANAR_UNIFORM"));Assert.IsTrue(m.IsKeywordEnabled("WG_FIELD_CONSTANT_COLOR"));
                    Assert.IsFalse(m.IsKeywordEnabled("WG_SURFACE"));Assert.AreEqual(32768/65535f,m.GetVector("_FieldPlane").x,1e-6);
                    Assert.AreEqual(1,m.GetVector("_FieldUniformAttr").z,1e-6);
                    Assert.AreEqual(1,m.GetVector("_FieldUniformColor").w,1e-6);
                }
                var words=GrassStorageDiagnostics.ReadRaw<ushort>(geo);for(int i=1;i<words.Length;i+=2)Assert.AreEqual(255,words[i]&255);
            }
            Verify(patch);Save();Reload();Verify(GrassSceneAuthoring.OwnedPatch(authoring));
        }
        [Test]
        public void ParallelBlockPreparationMatchesSerialForMixedCoverageAndPadding()
        {
            const int w=259,h=263;
            var geom=new ushort[w*h*4];var colors=new Color32[w*h];var rng=new System.Random(62);
            for(int i=0;i<colors.Length;i++)
            {
                geom[i*4+3]=(ushort)(rng.Next(4)==0?0:rng.Next(1,256));
                colors[i]=new Color32((byte)rng.Next(256),(byte)rng.Next(256),(byte)rng.Next(256),(byte)rng.Next(256));
            }
            CollectionAssert.AreEqual(GrassSurfaceField.SurfaceBlockPixels(w,h,geom,colors,false),
                GrassSurfaceField.SurfaceBlockPixels(w,h,geom,colors));
        }
        [Test]
        public void CachedFieldOrientationMatchesScalarAcrossCellBoundaries()
        {
            foreach(float size in new[]{.125f,1.2f,8f})
            foreach(int seed in new[]{-19,0,46})
            {
                var cache=new SilkyGrassBaker.FieldOrientationCache(seed);
                for(int z=-17;z<18;z++)for(int k=0;k<140;k++)
                {
                    int x=z%2==0?k-70:69-k;
                    var p=new Vector3(x*.5f+.25f,0,z*.5f+.25f);
                    Assert.AreEqual(SilkyGrassBaker.Orientation(p,size,seed,1,0),cache.Sample(p,size));
                }
            }
        }
        [Test]
        public void TerrainAttributeWorkerPreparationMatchesSerial()
        {
            var terrain=CreateTerrain();var data=terrain.terrainData;
            var layers=new TerrainLayer[2];
            for(int i=0;i<layers.Length;i++)
            {
                var tex=new Texture2D(4,4,TextureFormat.RGBA32,false,true);
                tex.SetPixels32(Enumerable.Range(0,16).Select(x=>new Color32((byte)(x*11),(byte)(i*120),(byte)(255-x*9),255)).ToArray());
                tex.Apply();AssetDatabase.CreateAsset(tex,folder+"/Layer"+i+".asset");
                layers[i]=new TerrainLayer{diffuseTexture=tex,tileSize=new Vector2(2+i,3+i)};
                AssetDatabase.CreateAsset(layers[i],folder+"/TerrainLayer"+i+".terrainlayer");
            }
            data.terrainLayers=layers;
            var alpha=new float[32,32,2];
            for(int z=0;z<32;z++)for(int x=0;x<32;x++){alpha[z,x,0]=(x+z)/62f;alpha[z,x,1]=1-alpha[z,x,0];}
            data.SetAlphamaps(0,0,alpha);
            var settings=new GrassSettings{inheritGroundColor=true,sampleAlbedoTexture=true};
            var snapshot=new GrassTerrainSource(terrain,settings,new GrassSurfaceSampler(settings));
            var a=new GrassSurfaceField.TerrainAttributeSample[32768];var rng=new System.Random(62);
            for(int i=0;i<a.Length;i++)
            {
                var uv=new Vector2((float)rng.NextDouble(),(float)rng.NextDouble());
                a[i]=new GrassSurfaceField.TerrainAttributeSample{uv=uv,position=snapshot.origin+new Vector3(uv.x*8,1,uv.y*8),normal=snapshot.Normal(uv),height=(byte)rng.Next(256)};
            }
            var b=(GrassSurfaceField.TerrainAttributeSample[])a.Clone();
            GrassSurfaceField.PackTerrainAttributes(a,a.Length,snapshot,true,true,settings.clumpSize,settings.seed,false);
            GrassSurfaceField.PackTerrainAttributes(b,b.Length,snapshot,true,true,settings.clumpSize,settings.seed);
            for(int i=0;i<a.Length;i++)
            {
                Assert.AreEqual(a[i].attributes,b[i].attributes);
                Assert.AreEqual(a[i].color,b[i].color);
                Assert.AreEqual(snapshot.ColorAt(a[i].uv),b[i].color);
                var n=GrassSurfaceSampler.EncodeNormal(a[i].normal);
                Assert.AreEqual(new Color32(n.r,n.g,a[i].height,SilkyGrassBaker.Orientation(a[i].position,settings.clumpSize,settings.seed,1,0)),b[i].attributes);
            }
        }
        [TestCase(false)]
        [TestCase(true)]
        public void BulkTerrainCoverageMatchesScalarField(bool uneven)
        {
            if(Environment.ProcessorCount<=2)Assert.Ignore("Requires more than two logical processors for the bulk path.");
            var terrain=CreateTerrain();var data=terrain.terrainData;
            data.heightmapResolution=65;data.size=new Vector3(32,4,32);
            var heights=new float[65,65];var holes=new bool[64,64];
            for(int z=0;z<65;z++)for(int x=0;x<65;x++)
            {
                heights[z,x]=uneven && x>=24?.25f+(x-24)/256f+(z%5)/512f:.25f;
                if(x<64 && z<64)holes[z,x]=(x+z)%31!=0;
            }
            data.SetHeights(0,0,heights);data.SetHoles(0,0,holes);
            var settings=new GrassSettings{inheritSurfaceNormal=true,inheritGroundColor=true,clumpDensity=.5f,clumpOrientation=.5f};
            if(GrassSurfaceField.Unsupported(settings)!=null)Assert.Ignore(GrassSurfaceField.Unsupported(settings));
            var plan=new GrassSurfaceField.Plan{width=256,height=256,resolution=.125f,spacing=.04f,baseY=3,rangeY=4,gradient=2,
                origin=new Vector2(10,20),likelyDense=true};
            var snapshot=new GrassTerrainSource(terrain,settings);
            var grid=snapshot.CaptureFieldHeights(plan);
            Assert.IsNotNull(grid);Assert.AreEqual(65536,grid.Count);
            Assert.IsFalse(grid.TryHeight(-1,0,out _));Assert.IsFalse(grid.TryHeight(256,0,out _));
            Assert.AreEqual(!uneven,snapshot.AllHeightsEqual());
            for(int z=0;z<256;z+=7)for(int x=0;x<256;x+=5)
            {
                var p=new Vector3(10+(x+.5f)*.125f,0,20+(z+.5f)*.125f);
                var uv=snapshot.UV(p);
                Assert.IsTrue(grid.TryHeight(x,z,out float y));
                Assert.AreEqual(snapshot.Height(uv),y,.01f);
                if(snapshot.FlatNormalAt(uv))Assert.Less(Vector3.Angle(Vector3.up,snapshot.Normal(uv)),.01f);
            }
            GrassSurfaceField Create(bool bulk)
            {
                var sampler=new GrassSurfaceSampler(settings);
                var field=new GrassSurfaceField(plan,settings,sampler,new GrassPlacementMask(settings,sampler),null);
                field.Fill(Array.Empty<MeshFilter>(),new[]{terrain},null,bulk);
                return field;
            }
            var scalar=Create(false);var fast=Create(true);
            Assert.AreEqual(0,scalar.bulkHeightSamples+scalar.constantHeightSamples);
            Assert.AreEqual(uneven?65536:0,fast.bulkHeightSamples);
            Assert.AreEqual(uneven?0:65536,fast.constantHeightSamples);
            Assert.AreEqual(scalar.occupied,fast.occupied);Assert.AreEqual(scalar.coveredSamples,fast.coveredSamples);
            Assert.AreEqual(scalar.expectedRoots,fast.expectedRoots);Assert.Greater(fast.parallelCoverageSamples,0);
            Assert.Greater(fast.flatNormalSamples,0);
            if(!uneven)Assert.AreEqual(fast.occupied,fast.flatNormalSamples);
            var storage=typeof(GrassSurfaceField).GetField("raster",BindingFlags.Instance|BindingFlags.NonPublic);
            var a=((GrassSurfaceField.RasterStorage)storage.GetValue(scalar)).Pack(null);
            var b=((GrassSurfaceField.RasterStorage)storage.GetValue(fast)).Pack(null);
            for(int i=0;i<a.geometry.Length;i++)
            {
                if((i&3)==0)Assert.LessOrEqual(Math.Abs((int)a.geometry[i]-b.geometry[i])*plan.rangeY/65535f,.0101f);
                else Assert.AreEqual(a.geometry[i],b.geometry[i]);
            }
            CollectionAssert.AreEqual(a.attributes,b.attributes);CollectionAssert.AreEqual(a.colors,b.colors);
        }
        [TestCase(257)] // samples lie on the face diagonal
        [TestCase(513)] // samples lie on four-cell boundaries
        public void DirectTerrainFieldMatchesTriangleCoverage(int resolution)
        {
            if(Environment.ProcessorCount<=2)Assert.Ignore("Requires more than two logical processors for the bulk path.");
            var terrain=CreateTerrain();var data=terrain.terrainData;
            data.heightmapResolution=resolution;data.size=new Vector3(32,4,32);
            var heights=new float[resolution,resolution];var holes=new bool[resolution-1,resolution-1];
            for(int z=0;z<resolution;z++)for(int x=0;x<resolution;x++)
            {
                heights[z,x]=.25f+(x%13)*.001f+(z%7)*.001f;
                if(x<resolution-1 && z<resolution-1)holes[z,x]=(x+z)%11!=0;
            }
            data.SetHeights(0,0,heights);data.SetHoles(0,0,holes);
            var settings=new GrassSettings{inheritSurfaceNormal=true,inheritGroundColor=true,clumpDensity=.5f,clumpOrientation=.5f};
            if(GrassSurfaceField.Unsupported(settings)!=null)Assert.Ignore(GrassSurfaceField.Unsupported(settings));
            var plan=new GrassSurfaceField.Plan{width=256,height=256,resolution=.125f,spacing=.04f,baseY=3,rangeY=4,gradient=2,
                origin=new Vector2(10,20),likelyDense=true};
            GrassSurfaceField Create(bool direct)
            {
                var sampler=new GrassSurfaceSampler(settings);
                var field=new GrassSurfaceField(plan,settings,sampler,new GrassPlacementMask(settings,sampler),null);
                field.Fill(Array.Empty<MeshFilter>(),new[]{terrain},null,true,direct);
                return field;
            }
            var reference=Create(false);var fast=Create(true);
            Assert.AreEqual(0,reference.directTerrainSamples);Assert.AreEqual(65536,fast.directTerrainSamples);
            Assert.AreEqual(reference.coveredSamples,fast.coveredSamples);Assert.AreEqual(reference.occupied,fast.occupied);
            Assert.AreEqual(reference.expectedRoots,fast.expectedRoots,Math.Max(1e-8,reference.expectedRoots*1e-10));
            var storage=typeof(GrassSurfaceField).GetField("raster",BindingFlags.Instance|BindingFlags.NonPublic);
            var a=((GrassSurfaceField.RasterStorage)storage.GetValue(reference)).Pack(null);
            var b=((GrassSurfaceField.RasterStorage)storage.GetValue(fast)).Pack(null);
            CollectionAssert.AreEqual(a.geometry,b.geometry);
            CollectionAssert.AreEqual(a.attributes,b.attributes);CollectionAssert.AreEqual(a.colors,b.colors);
        }
        [Test]
        public void SurfaceCompressionPaddingPreservesOccupiedTexelsAndAOClassification()
        {
            const int w=5,h=6;
            var geom=new ushort[w*h*4];var c=new Color32[w*h];
            int a=0,b=5*w+4; // two occupied samples in different BC blocks
            geom[a*4+3]=255;geom[b*4+3]=1;
            c[a]=new Color32(31,92,11,255);c[b]=new Color32(90,41,50,255);
            Assert.IsTrue(GrassSurfaceField.OpaqueSurface(geom,c));
            var padded=GrassSurfaceField.SurfaceBlockPixels(w,h,geom,c);
            Assert.AreEqual(64,padded.Length);
            Assert.AreEqual(c[a],padded[3*8+3]);Assert.AreEqual(c[b],padded[7*8+7]);
            Assert.AreEqual(c[b],padded[5*8+4]);
            Assert.IsTrue(padded.All(v=>v.a==255));
            c[b].a=254;Assert.IsFalse(GrassSurfaceField.OpaqueSurface(geom,c));
            padded=GrassSurfaceField.SurfaceBlockPixels(w,h,geom,c);
            Assert.AreEqual(c[b],padded[7*8+7]);
            Assert.AreEqual(32,GrassSurfaceField.SurfaceBlockBytes(w,h,TextureFormat.DXT1));
            Assert.AreEqual(64,GrassSurfaceField.SurfaceBlockBytes(w,h,TextureFormat.BC7));
            Assert.IsNull(GrassSurfaceField.CompressSurface(1,1,new ushort[]{0,0,0,255},new[]{c[a]}));
        }
        [TestCase(false,TextureFormat.DXT1)]
        [TestCase(true,TextureFormat.BC7)]
        public void FieldCompressedSurfaceSurvivesReload(bool ao,TextureFormat format)
        {
            var s=authoring.settings;s.placementStorage=GrassPlacementStorage.SurfaceField;s.fieldResolution=.25f;
            s.inheritGroundColor=true;s.sampleAlbedoTexture=false;s.vertexColorsAreSRGB=false;
            s.vertexColors=ao?GrassVertexColorMode.AlbedoAndAmbientOcclusionAlpha:GrassVertexColorMode.Albedo;
            if(GrassSurfaceField.Unsupported(s)!=null)Assert.Ignore(GrassSurfaceField.Unsupported(s));
            if(!GrassSurfaceField.CanCompressSurface(format))Assert.Ignore("Requires "+format+" sampling");
            var ground=authoring.surfaces[0];ground.transform.localScale=new Vector3(1.25f,1,1.5f);
            var mesh=ground.GetComponent<MeshFilter>().sharedMesh;
            var left=new Color(.25f,.35f,.2f,ao ? .35f : 1);var right=new Color(.65f,.55f,.4f,ao ? .85f : 1);
            mesh.colors=new[]{left,right,left,right};EditorUtility.SetDirty(mesh);
            var groundMaterial=ground.GetComponent<MeshRenderer>().sharedMaterial;groundMaterial.color=Color.white;EditorUtility.SetDirty(groundMaterial);
            AssetDatabase.SaveAssets();Save();var patch=Bake();
            void Verify(GrassPatch p)
            {
                var tex=p.generated.OfType<Texture2D>().Single(t=>t.name=="fieldSurface");
                Assert.AreEqual(format,tex.format);
                Assert.AreEqual(UnityEngine.Experimental.Rendering.GraphicsFormatUtility.GetGraphicsFormat(format,false),tex.graphicsFormat);
                Assert.AreEqual(8,tex.width);Assert.AreEqual(8,tex.height);Assert.AreEqual(1,tex.mipmapCount);
                Assert.AreEqual(FilterMode.Point,tex.filterMode);Assert.AreEqual(TextureWrapMode.Clamp,tex.wrapMode);
                Assert.IsFalse(GrassStorageDiagnostics.SerializedReadable(tex));
                foreach(var m in p.Materials(false))
                {
                    Assert.IsTrue(m.IsKeywordEnabled("WG_SURFACE"));Assert.AreEqual(tex,m.GetTexture("_FieldColor"));
                    Assert.AreEqual(5,m.GetVector("_FieldSize").x);Assert.AreEqual(6,m.GetVector("_FieldSize").y);
                }
                // Sample the actual uploaded BC texture, not its uncompressed staging data.
                var previous=RenderTexture.active;bool srgb=GL.sRGBWrite;
                var rt=RenderTexture.GetTemporary(8,8,0,RenderTextureFormat.ARGB32,RenderTextureReadWrite.Linear);
                var read=new Texture2D(8,8,TextureFormat.RGBA32,false,true);
                try
                {
                    GL.sRGBWrite=false;Graphics.Blit(tex,rt);RenderTexture.active=rt;
                    read.ReadPixels(new Rect(0,0,8,8),0,0,false);read.Apply(false,false);
                    for(int z=0;z<6;z++)for(int x=0;x<5;x++)
                    {
                        var actual=read.GetPixel(x,z);var expected=Color.Lerp(left,right,(x+.5f)/5);
                        Assert.AreEqual(expected.r,actual.r,.08f);Assert.AreEqual(expected.g,actual.g,.08f);Assert.AreEqual(expected.b,actual.b,.08f);
                        Assert.AreEqual(expected.a,actual.a,ao ? .08f : 1f/255);
                    }
                }
                finally{RenderTexture.active=previous;GL.sRGBWrite=srgb;RenderTexture.ReleaseTemporary(rt);Object.DestroyImmediate(read);}
            }
            Verify(patch);Save();Reload();Verify(GrassSceneAuthoring.OwnedPatch(authoring));
        }
        [Test]
        public void FieldBC5CodecAndErrorGate()
        {
            Assert.AreEqual(120/255f,GrassSurfaceField.DecodeBC4(140,0,2),1e-6f);
            Assert.AreEqual(20/255f,GrassSurfaceField.DecodeBC4(0,100,2),1e-6f);
            Assert.AreEqual(0,GrassSurfaceField.DecodeBC4(0,100,6));
            Assert.AreEqual(1,GrassSurfaceField.DecodeBC4(0,100,7));
            Assert.IsTrue(GrassSurfaceField.NormalWithinLimit(new Color32(128,128,255,0),128/255f,128/255f));
            Assert.IsTrue(GrassSurfaceField.NormalWithinLimit(new Color32(128,128,255,0),.55f,.55f));
            Assert.IsFalse(GrassSurfaceField.NormalWithinLimit(new Color32(128,128,255,0),.8f,.8f));
            var geom=new ushort[8*8*4];var attr=new Color32[64];
            for(int i=0;i<64;i++)
            {
                geom[4*i+1]=(ushort)(32768+(i%2)*128);geom[4*i+2]=32768;geom[4*i+3]=255;
                attr[i]=new Color32((byte)(128+i%2),128,255,0);
            }
            if(!GrassSurfaceField.CanCompressSurface(TextureFormat.BC5))Assert.Ignore("Requires BC5 sampling");
            Texture2D g=null,n=null;
            try
            {
                g=GrassSurfaceField.CompressGradients(8,8,geom,1,.25f,out var mapping);
                Assert.IsNotNull(g,"Two close exact endpoint slopes should fit the error budget");
                n=GrassSurfaceField.CompressNormals(8,8,geom,attr);Assert.IsNotNull(n);
                Assert.AreEqual(TextureFormat.BC5,g.format);Assert.AreEqual(TextureFormat.BC5,n.format);
                Assert.AreEqual(64,g.GetRawTextureData<byte>().Length);Assert.AreEqual(64,n.GetRawTextureData<byte>().Length);
                Assert.AreEqual(32768/65535f*2-1,mapping.x,1e-6f);
                Assert.AreEqual(128/65535f*2,mapping.z,1e-6f);
                // Too large a gradient span even for the decoder rounding allowance.
                geom[1]=0;geom[2]=0;geom[5]=65535;geom[6]=65535;
                Assert.IsNull(GrassSurfaceField.CompressGradients(8,8,geom,100,.25f,out _));
            }
            finally{if(g)Object.DestroyImmediate(g);if(n)Object.DestroyImmediate(n);}
        }
        [Test]
        public void FieldBC5GradientsKeepExactHeightAndCoverageAfterReload()
        {
            var s=authoring.settings;s.placementStorage=GrassPlacementStorage.SurfaceField;s.fieldResolution=.25f;s.inheritGroundColor=false;
            if(GrassSurfaceField.Unsupported(s)!=null)Assert.Ignore(GrassSurfaceField.Unsupported(s));
            if(!GrassSurfaceField.CanCompressSurface(TextureFormat.BC5) || !GrassTextureFormats.SupportsSampling(UnityEngine.Experimental.Rendering.GraphicsFormat.R16G16_UNorm))Assert.Ignore("Requires BC5/RG16 sampling");
            var ground=authoring.surfaces[0];ground.transform.localScale=new Vector3(8,1,8);
            var mesh=ground.GetComponent<MeshFilter>().sharedMesh;var vertices=mesh.vertices;vertices[3].y=.08f;
            mesh.vertices=vertices;mesh.RecalculateNormals();mesh.RecalculateBounds();EditorUtility.SetDirty(mesh);
            AssetDatabase.SaveAssets();Save();var patch=Bake();
            void Verify(GrassPatch p)
            {
                var g=p.generated.OfType<Texture2D>().Single(t=>t.name=="fieldGradients");
                var geometry=p.generated.OfType<Texture2D>().Single(t=>t.name=="fieldGeometry");
                Assert.AreEqual(TextureFormat.BC5,g.format);
                Assert.AreEqual(UnityEngine.Experimental.Rendering.GraphicsFormat.R16G16_UNorm,geometry.graphicsFormat);
                Assert.AreEqual(32,g.width);Assert.AreEqual(32,g.height);Assert.IsFalse(GrassStorageDiagnostics.SerializedReadable(g));
                foreach(var m in p.Materials(false))
                {
                    Assert.IsTrue(m.IsKeywordEnabled("WG_FIELD_GRADIENT_BC5"));Assert.AreEqual(g,m.GetTexture("_FieldGradient"));
                    Assert.AreEqual(32,m.GetVector("_FieldSize").x);Assert.AreEqual(32,m.GetVector("_FieldSize").y);
                    var map=m.GetVector("_FieldGradientRange");Assert.AreEqual(0,map.x,4e-5f);Assert.AreEqual(.01f,map.z,4e-5f);
                }
                var words=GrassStorageDiagnostics.ReadRaw<ushort>(geometry);
                Assert.AreEqual(0,words[0]);Assert.AreEqual(255,words[1]&255);
                Assert.Greater(words[2*(32*32-1)],60000);
                Assert.AreEqual(255,words[2*32*32-1]&255);
            }
            Verify(patch);Save();Reload();Verify(GrassSceneAuthoring.OwnedPatch(authoring));
        }
        [Test]
        public void FieldConstantNormalsKeepVaryingOrientationInRG8()
        {
            var s=authoring.settings;s.placementStorage=GrassPlacementStorage.SurfaceField;s.fieldResolution=.25f;s.clumpOrientation=.5f;s.inheritGroundColor=false;
            if(GrassSurfaceField.Unsupported(s)!=null)Assert.Ignore(GrassSurfaceField.Unsupported(s));
            if(!GrassTextureFormats.SupportsSampling(UnityEngine.Experimental.Rendering.GraphicsFormat.R8G8_UNorm))Assert.Ignore("Requires RG8 sampling");
            authoring.surfaces[0].transform.localScale=new Vector3(8,1,8);Save();var patch=Bake();
            var attr=patch.generated.OfType<Texture2D>().Single(t=>t.name=="fieldAttributes");
            Assert.AreEqual(UnityEngine.Experimental.Rendering.GraphicsFormat.R8G8_UNorm,attr.graphicsFormat);
            foreach(var m in patch.Materials(false))
            {
                Assert.IsTrue(m.IsKeywordEnabled("WG_FIELD_NORMAL_CONSTANT"));Assert.AreEqual(attr,m.GetTexture("_FieldAttr"));
                Assert.AreEqual(128/255f,m.GetVector("_FieldAttributePair").x,1e-6f);
            }
            var bytes=GrassStorageDiagnostics.ReadRaw<byte>(attr);
            Assert.IsTrue(bytes.Where((v,i)=>i%2==0).All(v=>v==255));
            Assert.Greater(bytes.Where((v,i)=>i%2==1).Distinct().Count(),1);
        }
        [Test]
        public void FieldVaryingShapeAndNormalsCanUseBC7WithoutNewShaderVariant()
        {
            var s=authoring.settings;s.placementStorage=GrassPlacementStorage.SurfaceField;s.fieldResolution=.25f;
            s.clumpOrientation=.5f;s.inheritGroundColor=false;s.inheritSurfaceNormal=true;
            if(GrassSurfaceField.Unsupported(s)!=null)Assert.Ignore(GrassSurfaceField.Unsupported(s));
            if(!GrassSurfaceField.CanCompressSurface(TextureFormat.BC7))Assert.Ignore("Requires BC7 sampling");
            var ground=authoring.surfaces[0];ground.transform.localScale=new Vector3(8,1,8);
            var mesh=ground.GetComponent<MeshFilter>().sharedMesh;
            mesh.normals=new[]{Vector3.up,new Vector3(.4f,1,0).normalized,new Vector3(0,1,.4f).normalized,new Vector3(.4f,1,.4f).normalized};
            EditorUtility.SetDirty(mesh);AssetDatabase.SaveAssets();Save();var patch=Bake();
            void Verify(GrassPatch p)
            {
                var attr=p.generated.OfType<Texture2D>().Single(t=>t.name=="fieldAttributes");
                Assert.AreEqual(TextureFormat.BC7,attr.format);Assert.AreEqual(32,attr.width);Assert.AreEqual(32,attr.height);
                foreach(var m in p.Materials(false))
                {
                    Assert.AreEqual(attr,m.GetTexture("_FieldAttr"));
                    Assert.IsFalse(m.IsKeywordEnabled("WG_FIELD_NORMAL_CONSTANT"));Assert.IsFalse(m.IsKeywordEnabled("WG_FIELD_NORMAL_BC5"));
                }
            }
            Verify(patch);Save();Reload();Verify(GrassSceneAuthoring.OwnedPatch(authoring));
        }
        [Test]
        public void FieldDifferentMaterialMixturesRetainLookup()
        {
            var s=authoring.settings;s.placementStorage=GrassPlacementStorage.SurfaceField;s.inheritGroundColor=false;
            if(GrassSurfaceField.Unsupported(s)!=null)Assert.Ignore(GrassSurfaceField.Unsupported(s));
            var first=authoring.surfaces[0];var second=Object.Instantiate(first);second.name="Other planting surface";second.transform.position=Vector3.right;
            var mat=new Material(Shader.Find("Standard")){name="Special mixture"};AssetDatabase.CreateAsset(mat,folder+"/Special.mat");second.GetComponent<MeshRenderer>().sharedMaterial=mat;
            authoring.surfaces=new[]{first,second};
            var profile=GrassSpeciesLibrary.Profiles().First(x=>x.geometry!=GrassGeometryFamily.Ribbon && x.geometry!=GrassGeometryFamily.Custom);
            profile.weight=1;profile.materialFilter="Special";s.defaultSpeciesWeight=1;s.species=new[]{profile};Save();
            var patch=Bake();Assert.IsTrue(patch.Materials(false).All(m=>m.IsKeywordEnabled("WG_FIELD_MIXTURE")));
            var ids=patch.generated.OfType<Texture2D>().Single(t=>t.name=="fieldMixtureIds");
            var weights=patch.generated.OfType<Texture2D>().Single(t=>t.name=="fieldSpeciesWeights");
            if(GrassTextureFormats.SupportsSampling(UnityEngine.Experimental.Rendering.GraphicsFormat.R8_UNorm))Assert.AreEqual(UnityEngine.Experimental.Rendering.GraphicsFormat.R8_UNorm,ids.graphicsFormat);
            if(GrassTextureFormats.SupportsSampling(UnityEngine.Experimental.Rendering.GraphicsFormat.R32_SFloat))Assert.AreEqual(UnityEngine.Experimental.Rendering.GraphicsFormat.R32_SFloat,weights.graphicsFormat);
        }
        [Test]
        public void SurfaceFieldTerrainHoleAndHeightAreStored()
        {
            var t=CreateTerrain();t.terrainData.SetHoles(0,0,new bool[1,1]);authoring.surfaces=new[]{t.gameObject};
            var s=authoring.settings;s.placementStorage=GrassPlacementStorage.SurfaceField;s.rootOffset=0;s.inheritGroundColor=false;
            if(GrassSurfaceField.Unsupported(s)!=null)Assert.Ignore(GrassSurfaceField.Unsupported(s));
            Save();var patch=Bake();var tex=patch.generated.OfType<Texture2D>().Single(x=>x.name=="fieldGeometry");
            var words=GrassStorageDiagnostics.ReadRaw<ushort>(tex);int stride=tex.graphicsFormat==UnityEngine.Experimental.Rendering.GraphicsFormat.R16G16_UNorm?2:4;Assert.AreEqual(0,words[stride-1]&255);Assert.AreEqual(255,words[2*stride-1]&255);
            Assert.AreEqual(1023,patch.blockCount);Assert.AreEqual(2046,patch.rootCount);
            Assert.AreEqual(4f,patch.Materials(false)[0].GetVector("_FieldHeight").x,1e-5);
        }
        [Test]
        public void ExplicitRootBudgetCountsAcceptedRootsNotCandidates()
        {
            var s=authoring.settings;s.placementStorage=GrassPlacementStorage.ExplicitRoots;
            s.density=512;s.maxBlades=128;s.paintFromEmpty=true;s.inheritGroundColor=false;
            authoring.surfaces[0].transform.localScale=new Vector3(8,1,8);
            s.paintStamps=new[]{new GrassPaintStamp{center=new Vector3(4,0,4),radius=.25f,strength=1}};
            Save();Assert.Greater(Analyze().candidates,s.maxBlades);var patch=Bake();
            Assert.Greater(patch.rootCount,0);Assert.LessOrEqual(patch.rootCount,s.maxBlades);
            Assert.IsFalse(patch.Materials(false).Any(GrassSurfaceField.IsMaterial));
        }
        [Test]
        public void SurfaceFieldRefusesStackedPlanting()
        {
            var s=authoring.settings;s.placementStorage=GrassPlacementStorage.SurfaceField;s.inheritGroundColor=false;
            if(GrassSurfaceField.Unsupported(s)!=null)Assert.Ignore(GrassSurfaceField.Unsupported(s));
            var copy=Object.Instantiate(authoring.surfaces[0]);copy.transform.position=Vector3.up;
            authoring.surfaces=new[]{authoring.surfaces[0],copy};Save();
            var ex=Assert.Throws<GrassSurfaceField.OverlappingSurfacesException>(()=>Bake());StringAssert.Contains("overlapping planting surfaces",ex.Message);
        }
        [Test]
        public void TriangleOccupancyPlannerIsLosslessAndDoesNotIncreaseGrassDraws()
        {
            var bucket=new GrassTrianglePlacement.Bucket{profile=0,capacity=64};
            int id=0;
            for(int x=0;x<40;x++)for(int z=0;z<40;z++)
            {
                var list=new List<GrassTrianglePlacement.Work>();
                int n=x==0&&z==0?128:1;
                for(int j=0;j<n;j++)list.Add(new GrassTrianglePlacement.Work{triangle=id++,first=64*j});
                bucket.tiles.Add(new Vector2Int(x,z),list);
            }
            var rings=GrassTrianglePlacement.Windows(new Vector3(12,24,48));var verts=new[]{7,5,3};
            var old=GrassTrianglePlacement.Cost(bucket,rings,verts,65535);
            var plan=GrassTrianglePlacement.PlanBuckets(bucket,rings,verts,65535,false);
            Assert.AreEqual(2,plan.Length);
            var costs=plan.Select(p=>GrassTrianglePlacement.Cost(p,rings,verts,65535)).ToArray();
            Assert.That(costs.Sum(c=>c.vertices),Is.LessThan(old.vertices/10));
            Assert.That(costs.Sum(c=>c.draws),Is.LessThanOrEqualTo(old.draws));
            CollectionAssert.AreEquivalent(bucket.tiles.Keys,plan.SelectMany(p=>p.tiles.Keys));
            foreach(var p in plan)foreach(var e in p.tiles)Assert.AreSame(bucket.tiles[e.Key],e.Value);
            // A uniformly populated region has no useful occupancy split.
            foreach(var e in bucket.tiles)e.Value.RemoveRange(1,e.Value.Count-1);
            Assert.AreSame(bucket,GrassTrianglePlacement.PlanBuckets(bucket,rings,verts,65535,false).Single());
        }
        [Test]
        public void TriangleOccupancyPlannerSeparatesDistantIslands()
        {
            var bucket=new GrassTrianglePlacement.Bucket{profile=0,capacity=64};
            foreach(int origin in new[]{0,80})for(int x=origin;x<origin+3;x++)for(int z=0;z<3;z++)
                bucket.tiles.Add(new Vector2Int(x,z),Enumerable.Range(0,4).Select(i=>new GrassTrianglePlacement.Work{triangle=i,first=64*i}).ToList());
            var rings=GrassTrianglePlacement.Windows(new Vector3(12,24,48));var verts=new[]{7,5,3};
            var old=GrassTrianglePlacement.Cost(bucket,rings,verts,65535);
            var plan=GrassTrianglePlacement.PlanBuckets(bucket,rings,verts,65535,false);
            Assert.AreEqual(2,plan.Length);
            Assert.That(plan.Sum(p=>GrassTrianglePlacement.Cost(p,rings,verts,65535).vertices),Is.LessThan(old.vertices));
            Assert.That(plan.Sum(p=>GrassTrianglePlacement.Cost(p,rings,verts,65535).draws),Is.LessThanOrEqualTo(old.draws));
        }
        [Test]
        public void TriangleBlockPlannerReducesRoundedCapacityWithoutChangingRanks()
        {
            var source=new GrassTrianglePlacement.RangeBucket{profile=0};
            var old=new GrassTrianglePlacement.Bucket{profile=0,capacity=256};
            int id=0;
            for(int x=0;x<40;x++)for(int z=0;z<40;z++)
            {
                var key=new Vector2Int(x,z);var ranges=new List<GrassTrianglePlacement.RankRange>();var work=new List<GrassTrianglePlacement.Work>();
                for(int i=0;i<64;i++){ranges.Add(new GrassTrianglePlacement.RankRange{triangle=id,end=129+i%15});work.Add(new GrassTrianglePlacement.Work{triangle=id++,first=0});}
                source.tiles.Add(key,ranges);old.tiles.Add(key,work);
            }
            var visibility=new Vector3(12,24,48);var verts=new[]{7,5,3};
            var baseline=GrassTrianglePlacement.Cost(old,GrassTrianglePlacement.Windows(visibility),verts,65535);
            var plan=GrassTrianglePlacement.PlanRanges(source,visibility,verts,65535,false);
            Assert.IsTrue(plan.cost.valid);Assert.Less(plan.cost.vertices,baseline.vertices*.7);Assert.LessOrEqual(plan.cost.draws,baseline.draws);
            foreach(var range in source.tiles[Vector2Int.zero])
            {
                var blocks=plan.buckets.Where(b=>b.tiles.ContainsKey(Vector2Int.zero)).SelectMany(b=>b.tiles[Vector2Int.zero].Where(w=>w.triangle==range.triangle).Select(w=>(w.first,b.capacity))).OrderBy(b=>b.first).ToArray();
                int end=0;foreach(var block in blocks){Assert.AreEqual(end,block.first);end+=block.capacity;}Assert.GreaterOrEqual(end,range.end);
            }
        }
        [Test]
        public void TrianglePlacementExceedsLegacyRootBudgetAndKeepsStableOutput()
        {
            var s=authoring.settings;s.placementStorage=GrassPlacementStorage.TriangleRecords;
            s.maxBlades=32;s.density=512;s.inheritGroundColor=false;s.rootOffset=0;
            authoring.surfaces[0].transform.localScale=new Vector3(8,1,8);Save();
            var patch=Bake();Assert.AreEqual(32768,patch.rootCount);
            Assert.Less(patch.blockCount,patch.rootCount);Assert.IsFalse(patch.generated.Any(o=>o.name=="roots"));
            Assert.IsTrue(patch.Materials(false).All(GrassTrianglePlacement.IsMaterial));
            var tex=patch.generated.OfType<Texture2D>().Single(t=>t.name=="triangleRecords");
            var data=GrassStorageDiagnostics.ReadRaw<float>(tex);double area=0;int count=0;
            for(int i=0;i<patch.blockCount;i++)
            {
                int k=i*GrassTrianglePlacement.RecordTexels*4;
                var e=new Vector3(data[k+4],data[k+5],data[k+6]);var f=new Vector3(data[k+8],data[k+9],data[k+10]);
                area+=Vector3.Cross(e,f).magnitude*.5;count+=(int)data[k+3];
            }
            Assert.AreEqual(64,area,1e-5);Assert.AreEqual(32768,count);
            Save();Reload();patch=GrassSceneAuthoring.OwnedPatch(authoring);Assert.IsTrue(patch.OutputIsCurrent(patch.FindOutput()));
            Assert.IsTrue(patch.Materials(false).All(GrassTrianglePlacement.IsMaterial));
        }
        [Test]
        public void TriangleMixtureSharesSurfaceRecordsAndRebuildsSingleSpecies()
        {
            var s=authoring.settings;s.placementStorage=GrassPlacementStorage.TriangleRecords;
            s.inheritGroundColor=false;s.rootOffset=0;s.density=64;s.defaultSpeciesWeight=1;
            var p=GrassSpeciesLibrary.Profiles().First(x=>x.geometry!=GrassGeometryFamily.Ribbon && x.geometry!=GrassGeometryFamily.Custom);
            p.weight=1;s.species=new[]{p};Save();
            var patch=Bake();Assert.AreEqual(64,patch.rootCount);Assert.AreEqual(2,patch.blockCount);
            var materials=patch.Materials(false);Assert.IsTrue(materials.All(m=>m.GetVector("_FieldLattice").x==-8));
            var tex=patch.generated.OfType<Texture2D>().Single(t=>t.name=="triangleRecords");
            var data=GrassStorageDiagnostics.ReadRaw<float>(tex);
            // Two geometry records, four profile descriptors (two per surface).
            for(int i=0;i<4;i++)
            {
                int k=(8+i)*4;Assert.AreEqual(i/2,(int)data[k]);Assert.AreEqual(16,(int)data[k+1]);
                Assert.That((int)data[k+2],Is.InRange(0,1048575));
            }
            Save();string guid=AssetDatabase.AssetPathToGUID(assetPath);
            s.species=Array.Empty<GrassSpecies>();Assert.AreSame(patch,Bake());
            Assert.AreEqual(64,patch.rootCount);Assert.AreEqual(2,patch.blockCount);
            Assert.IsTrue(patch.Materials(false).All(m=>m.GetVector("_FieldLattice").x==0));
            Assert.AreEqual(guid,AssetDatabase.AssetPathToGUID(assetPath));
        }
        [Test]
        public void AutoSmallStackedMeshUsesTrianglesInsteadOfExplicitRoots()
        {
            var s=authoring.settings;s.placementStorage=GrassPlacementStorage.Auto;s.maxBlades=1024*1024;s.inheritGroundColor=false;s.rootOffset=0;
            if(GrassSurfaceField.Unsupported(s)!=null)Assert.Ignore(GrassSurfaceField.Unsupported(s));
            var copy=Object.Instantiate(authoring.surfaces[0]);copy.transform.position=Vector3.up;
            authoring.surfaces=new[]{authoring.surfaces[0],copy};Save();
            var patch=Bake();Assert.AreEqual(64,patch.rootCount);
            Assert.IsTrue(patch.Materials(false).All(GrassTrianglePlacement.IsMaterial));
            var tex=patch.generated.OfType<Texture2D>().Single(t=>t.name=="triangleRecords");var data=GrassStorageDiagnostics.ReadRaw<float>(tex);
            var elevations=Enumerable.Range(0,patch.blockCount).Select(i=>data[i*GrassTrianglePlacement.RecordTexels*4+1]).Distinct().ToArray();
            CollectionAssert.AreEquivalent(new[]{0f,1f},elevations);
        }
        [Test]
        public void TrianglePlacementSupportsMixedSpeciesAndNativeTerrainHoles()
        {
            var t=CreateTerrain();t.terrainData.SetHoles(0,0,new bool[1,1]);authoring.surfaces=new[]{t.gameObject};
            var s=authoring.settings;s.placementStorage=GrassPlacementStorage.TriangleRecords;s.inheritGroundColor=false;s.rootOffset=0;
            var p=GrassSpeciesLibrary.Profiles().First(x=>x.geometry!=GrassGeometryFamily.Ribbon && x.geometry!=GrassGeometryFamily.Custom);
            p.weight=1;s.defaultSpeciesWeight=1;s.species=new[]{p};s.density=64;Save();
            var patch=Bake();Assert.AreEqual(4092,patch.rootCount);
            Assert.IsTrue(patch.Materials(false).All(GrassTrianglePlacement.IsMaterial));
            Assert.IsTrue(patch.Materials(false).Any(m=>m.IsKeywordEnabled("WG_PLANT")));
            Assert.IsTrue(patch.Materials(false).Any(m=>!m.IsKeywordEnabled("WG_PLANT")));
        }
        [Test]
        public void TerrainAndMeshBakeTogetherRespectHolesAndWorldHeight()
        {
            var terrain=CreateTerrain();var data=terrain.terrainData;
            // One hole is 0.25 x 0.25 metres. Density 32 gives one root per triangle.
            data.SetHoles(0,0,new bool[1,1]);
            authoring.surfaces=new[]{authoring.surfaces[0],terrain.gameObject};
            authoring.settings.maxBlades=4096;authoring.settings.rootOffset=0;authoring.settings.inheritGroundColor=false;
            var a=Analyze();Assert.AreEqual(1,a.meshes);Assert.AreEqual(1,a.terrains);Assert.AreEqual(2078,a.candidates,1e-6);
            var meshes=GrassPatch.Filters(authoring.surfaces,false);var terrains=GrassPatch.Terrains(authoring.surfaces,false);
            var roots=SilkyGrassBaker.PreviewRoots(meshes,authoring.settings,a.candidates,out _,out _,terrains);
            Assert.AreEqual(2078,roots.Count);
            foreach(var r in roots.Where(r=>r.root.x>9))
            {
                Assert.AreEqual(4,r.root.y,1e-4);Assert.IsFalse(r.root.x<10.25f && r.root.z<20.25f);
            }
            Save();var patch=Bake();Assert.AreEqual(roots.Count,patch.rootCount);Assert.AreEqual(a.fingerprint,patch.bakedSourceFingerprint);
            Save();Reload();Assert.AreEqual(1,GrassPatch.Terrains(authoring.surfaces,false).Length);
        }
        [Test]
        public void TerrainBrushAndFingerprintTrackHeightHolesAndSlopes()
        {
            var t=CreateTerrain();var data=t.terrainData;authoring.surfaces=new[]{t.gameObject};
            var s=authoring.settings;var terrains=new[]{t};var meshes=Array.Empty<MeshFilter>();
            Object.DestroyImmediate(t.GetComponent<TerrainCollider>());
            var picker=new GrassBrushPicker(meshes,s,terrains);
            var ray=new Ray(new Vector3(10.125f,10,20.125f),Vector3.down);
            Assert.IsTrue(picker.Hit(ray,out var hit,out var normal));Assert.AreEqual(4,hit.y,1e-4);Assert.AreEqual(Vector3.up,normal);
            string fp=Analyze().fingerprint;data.SetHoles(0,0,new bool[1,1]);Assert.AreNotEqual(fp,Analyze().fingerprint);
            Assert.IsFalse(new GrassBrushPicker(meshes,s,terrains).Hit(ray,out _,out _));
            fp=Analyze().fingerprint;var heights=new float[33,33];for(int z=0;z<33;z++)for(int x=0;x<33;x++)heights[z,x]=x/32f;
            data.SetHeights(0,0,heights);Assert.AreNotEqual(fp,Analyze().fingerprint);
            s.maxSlope=10;Assert.AreEqual(0,Analyze().area,1e-6);
        }
        [Test]
        public void TerrainLayerFilterAndColourUsePaintedWeights()
        {
            var t=CreateTerrain();var d=t.terrainData;authoring.surfaces=new[]{t.gameObject};
            Texture2D SolidTexture(string name,Color color)
            {
                var texture=new Texture2D(2,2,TextureFormat.RGBA32,false,true);texture.SetPixels(Enumerable.Repeat(color,4).ToArray());texture.Apply();
                AssetDatabase.CreateAsset(texture,folder+"/"+name+".asset");return texture;
            }
            var grass=new TerrainLayer{name="Meadow",diffuseTexture=SolidTexture("Green",Color.green),diffuseRemapMax=Vector4.one};
            var rock=new TerrainLayer{name="Rock",diffuseTexture=SolidTexture("Red",Color.red),diffuseRemapMax=Vector4.one};
            AssetDatabase.CreateAsset(grass,folder+"/Meadow.terrainlayer");AssetDatabase.CreateAsset(rock,folder+"/Rock.terrainlayer");
            d.terrainLayers=new[]{grass,rock};var map=new float[32,32,2];
            for(int z=0;z<32;z++)for(int x=0;x<32;x++)map[z,x,x<16?0:1]=1;
            d.SetAlphamaps(0,0,map);var s=authoring.settings;s.terrainLayerFilter="meadow";s.inheritGroundColor=true;s.maxBlades=4096;
            var a=Analyze();var roots=SilkyGrassBaker.PreviewRoots(Array.Empty<MeshFilter>(),s,a.candidates,out _,out _,new[]{t});
            Assert.Greater(roots.Count,800);Assert.Less(roots.Count,1200);Assert.IsTrue(roots.All(r=>r.root.x<14.1251f));
            var snapshot=new GrassTerrainSource(t,s,new GrassSurfaceSampler(s));
            var green=(Color)snapshot.ColorAt(new Vector2(.1f,.5f));var red=(Color)snapshot.ColorAt(new Vector2(.9f,.5f));
            Assert.Greater(green.g,.9f);Assert.Less(green.r,.1f);Assert.Greater(red.r,.9f);Assert.Less(red.g,.1f);
            string fp=a.fingerprint;map[0,0,0]=0;map[0,0,1]=1;d.SetAlphamaps(0,0,map);Assert.AreNotEqual(fp,Analyze().fingerprint);
            s.terrainLayerFilter="missing";Assert.AreEqual(0,Analyze().area);s.maskSource=GrassMaskSource.VertexColors;
            Assert.Throws<InvalidOperationException>(()=>Analyze());
        }

        [Test]
        public void WholePlantTemplatesAreIndexedNondegenerateAndFitCarriers()
        {
            var expected=new Dictionary<GrassGeometryFamily,int>{{GrassGeometryFamily.FoldedBlade,10},{GrassGeometryFamily.Tuft,25},{GrassGeometryFamily.SeedHead,48},{GrassGeometryFamily.Flower,60},{GrassGeometryFamily.Rosette,25}};
            foreach(var pair in expected)
            {
                var m=GrassPlantGeometry.Get(pair.Key,0);
                Assert.AreEqual(pair.Value,m.vertices.Count,pair.Key.ToString());
                Assert.AreEqual(m.vertices.Count,m.normals.Count);
                Assert.LessOrEqual(m.vertices.Count*1024,65535);
                Assert.AreEqual(0,m.indices.Count%3);
                Assert.IsTrue(m.vertices.All(v=>v.y>=0 && v.y<=1 && new Vector2(v.x,v.z).magnitude<=.65f));
                Assert.IsTrue(m.normals.All(n=>Mathf.Abs(n.sqrMagnitude-1)<.001f));
                for(int i=0;i<m.indices.Count;i+=3)
                {
                    int a=m.indices[i],b=m.indices[i+1],c=m.indices[i+2];
                    Assert.That(a,Is.InRange(0,m.vertices.Count-1));Assert.That(b,Is.InRange(0,m.vertices.Count-1));Assert.That(c,Is.InRange(0,m.vertices.Count-1));
                    Assert.Greater(Vector3.Cross((Vector3)m.vertices[b]-(Vector3)m.vertices[a],(Vector3)m.vertices[c]-(Vector3)m.vertices[a]).sqrMagnitude,1e-10f);
                }
                Assert.AreSame(m,GrassPlantGeometry.Get(pair.Key,1));Assert.AreSame(m,GrassPlantGeometry.Get(pair.Key,2));
            }
        }

        [Test]
        public void MixedFamiliesBakeThroughAllFourBackends()
        {
            authoring.settings.density=512;authoring.settings.backends=GrassBackend.All;
            authoring.settings.species=GrassSpeciesLibrary.Profiles().Where(p=>p.geometry!=GrassGeometryFamily.Ribbon).ToArray();
            foreach(var p in authoring.settings.species)p.weight=1;
            var patch=Bake();Assert.AreEqual(512,patch.rootCount);
            var output=patch.FindOutput();Assert.IsTrue(output);
            foreach(var mode in new[]{GrassBackend.Camera,GrassBackend.Native,GrassBackend.Regional,GrassBackend.Baked})
            {
                var group=output.transform.Find(mode.ToString());Assert.IsNotNull(group);
                foreach(GrassGeometryFamily family in Enum.GetValues(typeof(GrassGeometryFamily)).Cast<GrassGeometryFamily>().Where(f=>f!=GrassGeometryFamily.Custom))
                {
                    var f=group.Find(family.ToString());Assert.IsNotNull(f,mode+" "+family);
                    var renderers=f.GetComponentsInChildren<MeshRenderer>(true);Assert.IsNotEmpty(renderers);
                    foreach(var renderer in renderers)
                    {
                        bool plant=family!=GrassGeometryFamily.Ribbon;
                        Assert.AreEqual(plant,renderer.sharedMaterial.IsKeywordEnabled("WG_PLANT"));
                        var mesh=renderer.GetComponent<MeshFilter>().sharedMesh;
                        var uv=new List<Vector4>();mesh.GetUVs(5,uv);
                        Assert.AreEqual(plant?mesh.vertexCount:0,uv.Count);
                        Assert.LessOrEqual(mesh.vertexCount,65535);
                    }
                }
            }
            Assert.AreEqual(1,patch.generated.OfType<Texture2D>().Count(t=>t.name=="speciesPalette"));
            Save();Reload();Assert.IsTrue(GrassSceneAuthoring.OwnedPatch(authoring).OutputIsCurrent(GrassSceneAuthoring.OwnedPatch(authoring).FindOutput()));
        }

        GrassPlantTemplate ImportPlantLab(string name)
        {
            var package=UnityEditor.PackageManager.PackageInfo.FindForAssembly(typeof(GrassPatch).Assembly);
            Assert.IsNotNull(package);
            string source=System.IO.Path.Combine(package.resolvedPath,"Samples~/TestRange/Custom Plants/Plant Lab "+name+".sgplant");
            string dest=folder+"/"+name+".sgplant";
            System.IO.File.Copy(source,dest,true);AssetDatabase.ImportAsset(dest,ImportAssetOptions.ForceSynchronousImport);
            var template=AssetDatabase.LoadAssetAtPath<GrassPlantTemplate>(dest);Assert.IsNotNull(template);return template;
        }
        [Test]
        public void CustomPlantAssetsBakeAndShareByTemplateAcrossAllBackends()
        {
            var poppy=ImportPlantLab("Poppy");var rosette=ImportPlantLab("Rosette");
            Assert.AreEqual(87,poppy.lod0.vertexCount);Assert.AreEqual(60,rosette.lod0.vertexCount);
            var simplified=new Mesh{name="Simplified poppy",vertices=new[]{Vector3.zero,new Vector3(.02f,.12f,0),new Vector3(0,.25f,0)},triangles=new[]{0,1,2}};
            simplified.RecalculateNormals();AssetDatabase.CreateAsset(simplified,folder+"/Simple.asset");
            var template=ScriptableObject.CreateInstance<GrassPlantTemplate>();template.lod0=poppy.lod0;template.lod1=simplified;AssetDatabase.CreateAsset(template,folder+"/Poppy.asset");
            var templates=GrassCustomPlants.Load(template);Assert.AreEqual(512,GrassCustomPlants.Capacity(1024,templates));Assert.AreEqual(3,templates[2].vertices.Count);
            GrassSpecies Profile(string name,GrassPlantTemplate asset)=>new GrassSpecies{name=name,geometry=GrassGeometryFamily.Custom,plantTemplate=asset,weight=1,heightMin=.22f,heightMax=.3f,widthMin=.12f,widthMax=.2f};
            authoring.settings.density=768;authoring.settings.capacity=1024;authoring.settings.backends=GrassBackend.All;
            authoring.settings.species=new[]{Profile("Poppy A",template),Profile("Poppy B",template),Profile("Rosette",rosette)};
            var patch=Bake();Assert.AreEqual(768,patch.rootCount);
            foreach(var mode in new[]{GrassBackend.Camera,GrassBackend.Native,GrassBackend.Regional,GrassBackend.Baked})
            {
                var parent=patch.FindOutput().transform.Find(mode.ToString());Assert.IsNotNull(parent);
                Assert.IsNotNull(parent.Find("Ribbon"));Assert.IsNotNull(parent.Find("Custom_1"));Assert.IsNotNull(parent.Find("Custom_3"));Assert.IsNull(parent.Find("Custom_2"));
                foreach(var renderer in parent.GetComponentsInChildren<MeshRenderer>(true))
                {
                    var mesh=renderer.GetComponent<MeshFilter>().sharedMesh;var colors=new List<Vector4>();mesh.GetUVs(7,colors);
                    bool custom=renderer.sharedMaterial.shader.name=="Silky Grass/Opaque Custom Plant";
                    Assert.AreEqual(custom?mesh.vertexCount:0,colors.Count);Assert.LessOrEqual(mesh.vertexCount,65535);
                    if(!custom)Assert.AreEqual("Silky Grass/Opaque Comparative",renderer.sharedMaterial.shader.name);
                }
                var nearAndFar=parent.Find("Custom_1").GetComponentsInChildren<MeshFilter>(true);
                Assert.IsTrue(nearAndFar.Any(f=>f.sharedMesh.vertexCount%87==0));Assert.IsTrue(nearAndFar.Any(f=>f.sharedMesh.vertexCount%3==0));
            }
            using(var preview=new GrassPlantingPreview(GrassPatch.Filters(authoring.surfaces,authoring.includeChildren),authoring.settings,Analyze()))Assert.Greater(preview.Count,0);
            Save();Reload();var reopened=GrassSceneAuthoring.OwnedPatch(authoring);Assert.IsFalse(GrassSceneAuthoring.SettingsChanged(authoring,reopened));Assert.AreEqual(template,authoring.settings.species[0].plantTemplate);
            var before=Analyze().fingerprint;var c=simplified.colors; simplified.colors=Enumerable.Repeat(Color.magenta,simplified.vertexCount).ToArray();Assert.AreNotEqual(before,Analyze().fingerprint);simplified.colors=c;
        }
        [TestCase(GrassPlacementStorage.SurfaceField)]
        [TestCase(GrassPlacementStorage.TriangleRecords)]
        public void PackedPlantCarriersKeepVertexStreamsAfterSceneReload(GrassPlacementStorage storage)
        {
            var plant=ImportPlantLab("Poppy");var templates=GrassCustomPlants.Load(plant);
            if(templates.Any(t=>!SilkyGrassBaker.CanPackPlant(t,true)))Assert.Ignore("Packed plant vertex formats unavailable or source precision requires floats.");
            var s=authoring.settings;s.placementStorage=storage;s.defaultSpeciesWeight=0;s.density=32;
            s.species=new[]{new GrassSpecies{name="Poppy",geometry=GrassGeometryFamily.Custom,plantTemplate=plant,weight=1,heightMin=.22f,heightMax=.3f,widthMin=.12f,widthMax=.2f}};
            var unsupported=storage==GrassPlacementStorage.SurfaceField?GrassSurfaceField.Unsupported(s):GrassTrianglePlacement.Unsupported(s);
            if(unsupported!=null)Assert.Ignore(unsupported);
            Save();var patch=Bake();
            void Verify(GrassPatch data)
            {
                var meshes=data.FindOutput().GetComponentsInChildren<MeshFilter>().Select(f=>f.sharedMesh).Distinct().ToArray();
                Assert.IsNotEmpty(meshes);
                foreach(var mesh in meshes)
                {
                    Assert.AreEqual(24,mesh.GetVertexBufferStride(0));
                    Assert.AreEqual(UnityEngine.Rendering.VertexAttributeFormat.Float16,mesh.GetVertexAttributeFormat(UnityEngine.Rendering.VertexAttribute.Position));
                    Assert.AreEqual(UnityEngine.Rendering.VertexAttributeFormat.SNorm16,mesh.GetVertexAttributeFormat(UnityEngine.Rendering.VertexAttribute.TexCoord5));
                    Assert.AreEqual(UnityEngine.Rendering.VertexAttributeFormat.SNorm8,mesh.GetVertexAttributeFormat(UnityEngine.Rendering.VertexAttribute.TexCoord6));
                    Assert.AreEqual(UnityEngine.Rendering.VertexAttributeFormat.UNorm8,mesh.GetVertexAttributeFormat(UnityEngine.Rendering.VertexAttribute.TexCoord7));
                    var pos=mesh.vertices;int lod=Mathf.RoundToInt(pos[0].z*4);var t=templates[lod];int count=t.vertices.Count;
                    Assert.AreEqual(0,mesh.vertexCount%count);
                    var shape=new List<Vector4>();var normal=new List<Vector4>();var color=new List<Vector4>();
                    mesh.GetUVs(5,shape);mesh.GetUVs(6,normal);mesh.GetUVs(7,color);
                    Assert.AreEqual(mesh.vertexCount,shape.Count);Assert.AreEqual(mesh.vertexCount,normal.Count);Assert.AreEqual(mesh.vertexCount,color.Count);
                    for(int i=0;i<mesh.vertexCount;i++)
                    {
                        int slot=i/count,j=i%count;
                        Assert.AreEqual(new Vector3((slot%256)/256f,(slot/256)/256f,lod/4f),pos[i]);
                        for(int k=0;k<4;k++)Assert.That(shape[i][k],Is.EqualTo(t.vertices[j][k]).Within(.5f/32767+1e-7f));
                        for(int k=0;k<3;k++)Assert.That(normal[i][k],Is.EqualTo(t.normals[j][k]).Within(.5f/127+1e-7f));
                        for(int k=0;k<4;k++)Assert.That(color[i][k],Is.EqualTo(t.colors[j][k]).Within(.5f/255+1e-7f));
                    }
                }
            }
            Verify(patch);Save();Reload();Verify(GrassSceneAuthoring.OwnedPatch(authoring));
        }
        [Test]
        public void PackedPlantRejectsTriangleCollapsedByQuantization()
        {
            var t=new GrassPlantGeometry.Template();
            t.Add(Vector3.zero);t.Add(Vector3.right);t.Add(Vector3.up);t.Tri(0,1,2);t.Finish();
            if(!SilkyGrassBaker.CanPackPlant(t,false))Assert.Ignore("Packed plant vertex formats unavailable.");
            t.vertices[1]=new Vector4(.000001f,0,0,0);
            Assert.IsFalse(SilkyGrassBaker.CanPackPlant(t,false));
        }
        [Test]
        public void DisabledCustomPlantDoesNotChangeRibbonBuffersOrVariants()
        {
            authoring.settings.backends=GrassBackend.All;authoring.settings.clumpOrientation=0;
            var baseline=Bake();var textures=baseline.generated.OfType<Texture2D>().Select(t=>(t.name,data:GrassStorageDiagnostics.ReadRaw<byte>(t))).ToArray();
            var meshes=baseline.generated.OfType<Mesh>().Select(m=>(m.name,verts:m.vertices,indices:m.GetIndices(0))).ToArray();
            var mats=baseline.Materials(false).Select(m=>(m.shader.name,keywords:string.Join(";",m.shaderKeywords.OrderBy(k=>k)))).ToArray();
            int count=baseline.FindOutput().GetComponentsInChildren<MeshRenderer>(true).Length;Save();
            authoring.settings.species=new[]{new GrassSpecies{geometry=GrassGeometryFamily.Custom,weight=0,heightMax=3,widthMax=.8f}};
            var next=Bake();Assert.AreEqual(count,next.FindOutput().GetComponentsInChildren<MeshRenderer>(true).Length);
            var nextTextures=next.generated.OfType<Texture2D>().ToArray();Assert.AreEqual(textures.Length,nextTextures.Length);
            for(int i=0;i<textures.Length;i++){Assert.AreEqual(textures[i].name,nextTextures[i].name);CollectionAssert.AreEqual(textures[i].data,GrassStorageDiagnostics.ReadRaw<byte>(nextTextures[i]));}
            var nextMeshes=next.generated.OfType<Mesh>().ToArray();Assert.AreEqual(meshes.Length,nextMeshes.Length);
            for(int i=0;i<meshes.Length;i++){Assert.AreEqual(meshes[i].name,nextMeshes[i].name);CollectionAssert.AreEqual(meshes[i].verts,nextMeshes[i].vertices);CollectionAssert.AreEqual(meshes[i].indices,nextMeshes[i].GetIndices(0));}
            CollectionAssert.AreEqual(mats,next.Materials(false).Select(m=>(m.shader.name,keywords:string.Join(";",m.shaderKeywords.OrderBy(k=>k)))).ToArray());
        }
        [Test]
        public void InvalidCustomTemplateFailsBeforeReplacingGrass()
        {
            var old=Bake();var output=old.FindOutput();Save();
            var template=ScriptableObject.CreateInstance<GrassPlantTemplate>();AssetDatabase.CreateAsset(template,folder+"/Broken.asset");
            authoring.settings.species=new[]{new GrassSpecies{geometry=GrassGeometryFamily.Custom,plantTemplate=template}};
            Assert.Throws<InvalidOperationException>(()=>Bake());Assert.AreSame(output,old.FindOutput());
        }

        [Test]
        public void FlowerPreviewUsesWholeTemplateAndIndependentBloomColour()
        {
            var s=authoring.settings;s.defaultSpeciesWeight=0;s.species=new[]{GrassSpeciesLibrary.Profiles().First(p=>p.geometry==GrassGeometryFamily.Flower)};
            s.species[0].bloomColor=Color.magenta;
            var sources=GrassPatch.Filters(authoring.surfaces,authoring.includeChildren);
            using(var preview=new GrassPlantingPreview(sources,s,Analyze()))
            {
                Assert.Greater(preview.Count,0);
                Assert.AreEqual(preview.Count*GrassPlantGeometry.VertexCount(GrassGeometryFamily.Flower,0),preview.Mesh.vertexCount);
                Assert.IsTrue(preview.Mesh.colors.Any(c=>c.r>.8f && c.b>.8f && c.g<.1f));
            }
        }

        [Test]
        public void PaintedDensityIndexedOrderMatchesSequentialReference()
        {
            var random=new System.Random(123);var s=authoring.settings;s.paintFromEmpty=true;
            s.paintStamps=Enumerable.Range(0,200).Select(i=>new GrassPaintStamp{
                center=new Vector3((float)random.NextDouble()*4-2,(float)random.NextDouble(),(float)random.NextDouble()*4-2),
                radius=.1f+(float)random.NextDouble()*3,strength=(float)random.NextDouble(),erase=i%3==0}).ToArray();
            var mask=new GrassPaintMask(s);
            for(int i=0;i<1000;i++)
            {
                var point=new Vector3((float)random.NextDouble()*8-4,(float)random.NextDouble()*3-1,(float)random.NextDouble()*8-4);
                float expected=0;foreach(var stamp in s.paintStamps)expected=GrassPaintMask.Apply(expected,stamp,point);
                Assert.AreEqual(expected,mask.Density(point),1e-6f);
            }
        }
        [Test]
        public void PaintedDensityPreviewAndBakeAgreeAcrossReload()
        {
            var s=authoring.settings;var filters=GrassPatch.Filters(authoring.surfaces,false);
            var before=Analyze().fingerprint;
            s.paintStamps=new[]{new GrassPaintStamp{center=new Vector3(.5f,0,.5f),radius=2,strength=1,erase=true},
                new GrassPaintStamp{center=new Vector3(.5f,0,.5f),radius=.4f,strength=1}};
            var fp=Analyze().fingerprint;Assert.AreNotEqual(before,fp);
            var preview=SilkyGrassBaker.PreviewRoots(filters,s,Analyze().candidates,out _,out _);
            Assert.Greater(preview.Count,0);Assert.Less(preview.Count,32);
            Assert.IsTrue(preview.All(x=>Vector2.Distance(new Vector2(x.root.x,x.root.z),new Vector2(.5f,.5f))<.4f));
            Assert.AreEqual(preview.Count,Bake().rootCount);Save();Reload();
            Assert.AreEqual(fp,Analyze().fingerprint);Assert.AreEqual(2,authoring.settings.paintStamps.Length);
            Assert.AreEqual(preview.Count,GrassSceneAuthoring.OwnedPatch(authoring).rootCount);
        }
        [Test]
        public void PaintedDensityUndoAndFullClearPreservePreviousBake()
        {
            var patch=Bake();Save();var output=patch.FindOutput();
            Undo.IncrementCurrentGroup();Undo.RegisterCompleteObjectUndo(authoring,"Clear grass mask");
            authoring.settings.paintFromEmpty=true;GrassSceneAuthoring.Dirty(authoring);Undo.FlushUndoRecordObjects();
            Assert.AreEqual(0,new GrassPaintMask(authoring.settings).Density(Vector3.zero));
            Assert.Throws<InvalidOperationException>(()=>Bake());Assert.AreEqual(output,patch.FindOutput());
            Undo.PerformUndo();Assert.IsFalse(authoring.settings.paintFromEmpty);
            Assert.AreEqual(1,new GrassPaintMask(authoring.settings).Density(Vector3.zero));
            Assert.AreEqual(output,patch.FindOutput());
        }
        [Test]
        public void BrushPickerUsesEligibleTrianglesWithoutColliders()
        {
            var filters=GrassPatch.Filters(authoring.surfaces,false);var s=authoring.settings;
            var ray=new Ray(new Vector3(.25f,2,.25f),Vector3.down);
            var picker=new GrassBrushPicker(filters,s);
            Assert.IsTrue(picker.Hit(ray,out var hit,out var normal));Assert.AreEqual(new Vector3(.25f,0,.25f),hit);Assert.AreEqual(Vector3.up,normal);
            Assert.IsFalse(picker.Hit(new Ray(new Vector3(2,2,2),Vector3.down),out _,out _));
            s.materialFilter="not a ground material";Assert.IsFalse(new GrassBrushPicker(filters,s).Hit(ray,out _,out _));
            Assert.IsNull(filters[0].GetComponent<Collider>());
        }

        [Test]
        public void PreviewUsesBakePlacementAndDisposesTransientMesh()
        {
            var s=authoring.settings;var filters=GrassPatch.Filters(authoring.surfaces,authoring.includeChildren);
            var analysis=Analyze();var before=AssetDatabase.GetAllAssetPaths();int objects=Active.rootCount;
            Mesh mesh;
            using(var preview=new GrassPlantingPreview(filters,s,analysis))
            {
                Assert.AreEqual(32,preview.Count);Assert.AreEqual(1d,preview.DensityScale);
                mesh=preview.Mesh;Assert.IsTrue(mesh);Assert.AreEqual(32*7,mesh.vertexCount);
                Assert.IsFalse(EditorUtility.IsPersistent(mesh));Assert.AreEqual(HideFlags.HideAndDontSave,mesh.hideFlags);
            }
            Assert.IsFalse(mesh);Assert.AreEqual(objects,Active.rootCount);
            CollectionAssert.AreEquivalent(before,AssetDatabase.GetAllAssetPaths());Assert.IsFalse(authoring.outputAsset);
            var a=SilkyGrassBaker.PreviewRoots(filters,s,analysis.candidates,out _,out _);
            var b=SilkyGrassBaker.PreviewRoots(filters,s,analysis.candidates,out _,out _);
            CollectionAssert.AreEqual(a.Select(x=>x.root),b.Select(x=>x.root));
            Assert.AreEqual(a.Count,Bake().rootCount);
        }

        [Test]
        public void PreviewRespectsMasksHeightAndExclusions()
        {
            var s=authoring.settings;var filters=GrassPatch.Filters(authoring.surfaces,authoring.includeChildren);
            var mesh=filters[0].sharedMesh;s.maskSource=GrassMaskSource.VertexColors;s.maskHeight=true;
            s.heightMin=s.heightMax=.4f;s.maskMinimumHeight=.25f;
            mesh.colors=Enumerable.Repeat(new Color(1,0,0,1),4).ToArray();
            var blades=SilkyGrassBaker.PreviewRoots(filters,s,Analyze().candidates,out _,out _);
            Assert.AreEqual(32,blades.Count);Assert.IsTrue(blades.All(b=>Mathf.Abs(b.height-.1f)<1e-6f));
            var go=new GameObject("Preview exclusion");var box=go.AddComponent<BoxCollider>();box.enabled=false;
            go.transform.position=new Vector3(.5f,0,.5f);box.size=new Vector3(.5f,1,2);go.transform.rotation=Quaternion.Euler(0,30,0);
            authoring.exclusions=new[]{go};s.exclusionVolumes=authoring.exclusions;
            var mask=new GrassPlacementMask(s,new GrassSurfaceSampler(s));
            blades=SilkyGrassBaker.PreviewRoots(filters,s,Analyze().candidates,out _,out _);
            Assert.Greater(blades.Count,0);Assert.Less(blades.Count,32);
            Assert.IsTrue(blades.All(b=>mask.Allows(b.root-Vector3.up*s.rootOffset,Color.white,0)));
            mesh.colors=Enumerable.Repeat(Color.black,4).ToArray();
            using(var preview=new GrassPlantingPreview(filters,s,Analyze())){Assert.AreEqual(0,preview.Count);Assert.IsFalse(preview.Mesh);}
        }

        [Test]
        public void PreviewBudgetBoundsCandidateWorkEvenForDenseFields()
        {
            var s=authoring.settings;s.density=1000000;
            var filters=GrassPatch.Filters(authoring.surfaces,authoring.includeChildren);
            var blades=SilkyGrassBaker.PreviewRoots(filters,s,Analyze().candidates,out var scale,out var visited);
            Assert.Less(scale,1d);Assert.LessOrEqual(visited,SilkyGrassBaker.PreviewCandidateLimit);
            Assert.Greater(blades.Count,5000);Assert.LessOrEqual(blades.Count,visited);
        }

        [Test]
        public void VertexMaskPreservesWhiteRootsAndRejectsBlackWithoutDestroyingOldBake()
        {
            var patch=Bake();Save();var mesh=authoring.surfaces[0].GetComponent<MeshFilter>().sharedMesh;
            mesh.colors=Enumerable.Repeat(Color.white,4).ToArray();
            authoring.settings.maskSource=GrassMaskSource.VertexColors;
            patch=Bake();Assert.AreEqual(32,patch.rootCount);Save();var old=patch.generated.ToArray();var fingerprint=Analyze().fingerprint;
            mesh.colors=Enumerable.Repeat(Color.black,4).ToArray();
            Assert.AreNotEqual(fingerprint,Analyze().fingerprint);
            Assert.Throws<InvalidOperationException>(()=>Bake());
            CollectionAssert.AreEquivalent(old,patch.generated);Assert.IsTrue(patch.OutputIsCurrent(patch.FindOutput()));
        }

        [Test]
        public void TextureMaskUsesLinearChannelsAndSurvivesSceneReload()
        {
            var mesh=authoring.surfaces[0].GetComponent<MeshFilter>().sharedMesh;
            mesh.uv=new[]{Vector2.zero,Vector2.right,Vector2.up,Vector2.one};EditorUtility.SetDirty(mesh);
            var tex=new Texture2D(2,2,TextureFormat.RGBA32,false,true);tex.SetPixels(Enumerable.Repeat(Color.red,4).ToArray());tex.Apply();
            AssetDatabase.CreateAsset(tex,folder+"/Mask.asset");
            var s=authoring.settings;s.maskSource=GrassMaskSource.Texture;s.placementMask=tex;s.maskHeight=true;s.maskMinimumHeight=.25f;
            var mask=new GrassPlacementMask(s,new GrassSurfaceSampler(s));var value=mask.Sample(new Vector2(.5f,.5f),Color.white);
            Assert.AreEqual(1f,value.r,.01f);Assert.AreEqual(.25f,mask.HeightScale(value),.01f);Assert.IsTrue(mask.Allows(Vector3.zero,value,.999));
            Save();var patch=Bake();Save();Assert.AreEqual(32,patch.rootCount);var fp=Analyze().fingerprint;
            Reload();Assert.IsNotNull(authoring.settings.placementMask);Assert.AreEqual(fp,Analyze().fingerprint);
            patch=GrassSceneAuthoring.OwnedPatch(authoring);Assert.IsFalse(GrassSceneAuthoring.SettingsChanged(authoring,patch));
            tex=authoring.settings.placementMask;tex.SetPixel(0,0,Color.black);tex.Apply();Assert.AreNotEqual(fp,Analyze().fingerprint);
        }

        [Test]
        public void RotatedDisabledBoxExcludesOnlyItsInteriorAndTracksChanges()
        {
            var go=new GameObject("Exclusion");var box=go.AddComponent<BoxCollider>();box.enabled=false;box.size=new Vector3(.5f,1,2);
            go.transform.position=new Vector3(.5f,0,.5f);go.transform.rotation=Quaternion.Euler(0,30,0);
            authoring.exclusions=new[]{go};var s=authoring.settings;s.exclusionVolumes=authoring.exclusions;
            var mask=new GrassPlacementMask(s,new GrassSurfaceSampler(s));
            Assert.IsFalse(mask.Allows(go.transform.position,Color.white,0));
            Assert.IsTrue(mask.Allows(go.transform.TransformPoint(Vector3.right),Color.white,0));
            Save();var patch=Bake();Save();Assert.Greater(patch.rootCount,0);Assert.Less(patch.rootCount,32);
            var original=Analyze().fingerprint;go.transform.position+=Vector3.right*5;Assert.AreNotEqual(original,Analyze().fingerprint);
            patch=Bake();Assert.AreEqual(32,patch.rootCount);Reload();patch=GrassSceneAuthoring.OwnedPatch(authoring);patch.RetireAfterSceneSave(Active);
            Assert.AreEqual(original,patch.bakedSourceFingerprint);Assert.AreEqual(original,Analyze().fingerprint);
        }

        [Test]
        public void StaticModelBlockerUsesTriangleFootprintAndTracksChildGeometry()
        {
            var parent=new GameObject("Model blocker group");
            var child=new GameObject("Triangular roof");child.transform.SetParent(parent.transform,false);
            child.transform.localPosition=new Vector3(0,.25f,0);
            var mesh=new Mesh{name="Non-readable blocker"};
            mesh.vertices=new[]{Vector3.zero,Vector3.right,Vector3.forward};mesh.triangles=new[]{0,1,2};mesh.RecalculateBounds();
            AssetDatabase.CreateAsset(mesh,folder+"/Blocker.asset");
            child.AddComponent<MeshFilter>().sharedMesh=mesh;child.AddComponent<MeshRenderer>();
            // A collider on the model is intentionally not its exclusion shape.
            parent.AddComponent<BoxCollider>().size=new Vector3(2,2,2);
            mesh.UploadMeshData(true);
            authoring.exclusions=new[]{parent};var s=authoring.settings;s.exclusionVolumes=authoring.exclusions;
            Assert.IsTrue(GrassModelBlockers.IsSupported(parent));
            Assert.AreEqual(0,GrassPlacementMask.Boxes(s).Length);
            var mask=new GrassPlacementMask(s,new GrassSurfaceSampler(s));
            Assert.IsFalse(mask.Allows(new Vector3(.2f,0,.2f),Color.white,0));
            Assert.IsTrue(mask.Allows(new Vector3(.8f,0,.8f),Color.white,0),"Outside the projected triangle, even inside the collider.");
            Assert.IsTrue(mask.Allows(new Vector3(.2f,.5f,.2f),Color.white,0),"A model below the surface does not block it.");
            Assert.IsTrue(mask.ModelMayOverlap(Vector3.zero,Vector3.right,Vector3.forward));
            Assert.IsFalse(mask.ModelMayOverlap(Vector3.one*5,Vector3.one*6,Vector3.one*7));
            Assert.IsFalse(mask.RequiresAttributeSubdivision,"A local model must not globally refine triangle records.");
            Save();var before=Analyze().fingerprint;child.transform.localPosition+=Vector3.right*3;
            Assert.AreNotEqual(before,Analyze().fingerprint);
            mask=new GrassPlacementMask(s,new GrassSurfaceSampler(s));
            Assert.IsTrue(mask.Allows(new Vector3(.2f,0,.2f),Color.white,0));
        }

        [Test]
        public void EstimateUsesWorldAreaSlopeAndMaterialSpeciesEligibility()
        {
            var ground=authoring.surfaces[0];
            var a=Analyze();Assert.AreEqual(1d,a.area,1e-6);Assert.AreEqual(32d,a.candidates,1e-6);
            ground.transform.localScale=new Vector3(2,1,3);
            a=Analyze();Assert.AreEqual(6d,a.area,1e-6);Assert.AreEqual(192d,a.candidates,1e-6);
            ground.transform.rotation=Quaternion.Euler(0,0,60);
            Assert.AreEqual(0d,Analyze().candidates,1e-6);
            ground.transform.rotation=Quaternion.identity;
            ground.transform.localScale=new Vector3(-2,1,3);
            Assert.AreEqual(192d,Analyze().candidates,1e-6,"Mirrored meshes use the same winding correction as the baker.");
            var s=authoring.settings;s.materialFilter="no match";
            Assert.AreEqual(0d,Analyze().candidates,1e-6);
            s.materialFilter="";s.defaultSpeciesWeight=0;
            s.species=new[]{new GrassSpecies{weight=1,materialFilter="no match"}};
            Assert.AreEqual(0d,Analyze().candidates,1e-6);
            s.species[0].materialFilter=ground.GetComponent<MeshRenderer>().sharedMaterial.name;
            Assert.AreEqual(192d,Analyze().candidates,1e-6);
            s.maxBlades=100;Assert.IsTrue(Analyze().ExceedsCandidateBudget(s));
        }

        [Test]
        public void PlacementPayloadMatchesRootAndAttributeFormats()
        {
            var s=new GrassSettings{inheritGroundColor=false,inheritSurfaceNormal=false,clumpOrientation=0};
            Assert.AreEqual(8,GrassSourceAnalysis.BytesPerRoot(s,true));
            s.inheritGroundColor=true;s.inheritSurfaceNormal=true;s.clumpOrientation=.35f;
            Assert.AreEqual(16,GrassSourceAnalysis.BytesPerRoot(s,true));
            Assert.AreEqual(16,GrassSourceAnalysis.BytesPerRoot(s,false));
            s.bakeWindExposure=true;Assert.AreEqual(20,GrassSourceAnalysis.BytesPerRoot(s,true));
            s.packAttributes=false;Assert.AreEqual(24,GrassSourceAnalysis.BytesPerRoot(s,false));
        }

        [Test]
        public void SourceFingerprintTracksTransformsAndMeshEditsWithoutBoundsChanges()
        {
            var patch=Bake();Save();var original=patch.bakedSourceFingerprint;
            Assert.IsNotEmpty(original);Assert.AreEqual(original,Analyze().fingerprint);
            Reload();Assert.AreEqual(original,Analyze().fingerprint,"Stable across scene reload.");
            var ground=authoring.surfaces[0];ground.transform.position=Vector3.right;
            Assert.AreNotEqual(original,Analyze().fingerprint);
            ground.transform.position=Vector3.zero;Assert.AreEqual(original,Analyze().fingerprint);
            var mesh=ground.GetComponent<MeshFilter>().sharedMesh;var bounds=mesh.bounds;
            var vertices=mesh.vertices;vertices[3]=new Vector3(.7f,0,1);mesh.vertices=vertices;mesh.RecalculateBounds();
            Assert.AreEqual(bounds,mesh.bounds);
            Assert.AreNotEqual(original,Analyze().fingerprint,"Content edits must be detected even when the mesh reference and bounds are unchanged.");
        }

        [Test]
        public void SourceFingerprintTracksInheritedMaterialAndTextureEdits()
        {
            var ground=authoring.surfaces[0];var mesh=ground.GetComponent<MeshFilter>().sharedMesh;
            mesh.uv=new[]{Vector2.zero,Vector2.right,Vector2.up,Vector2.one};
            var material=ground.GetComponent<MeshRenderer>().sharedMaterial;
            var texture=new Texture2D(2,2,TextureFormat.RGBA32,false,true);
            try
            {
                texture.SetPixels(new[]{Color.white,Color.white,Color.white,Color.white});texture.Apply();
                material.SetTexture("_MainTex",texture);
                var baseline=Analyze().fingerprint;
                material.SetColor("_Color",Color.red);var tint=Analyze().fingerprint;Assert.AreNotEqual(baseline,tint);
                material.SetTextureScale("_MainTex",new Vector2(2,1));var scale=Analyze().fingerprint;Assert.AreNotEqual(tint,scale);
                texture.SetPixel(0,0,Color.black);texture.Apply();Assert.AreNotEqual(scale,Analyze().fingerprint);
                authoring.settings.inheritGroundColor=false;var ignored=Analyze().fingerprint;
                material.SetColor("_Color",Color.blue);Assert.AreEqual(ignored,Analyze().fingerprint);
            }
            finally{material.SetTexture("_MainTex",null);Object.DestroyImmediate(texture);}
        }

        [Test]
        public void SourceFingerprintTracksEnabledWindOccludersAndDiscardRestoresOldFingerprint()
        {
            var shelter=GameObject.CreatePrimitive(PrimitiveType.Cube);shelter.name="Shelter";
            shelter.transform.position=new Vector3(3,0,0);
            authoring.shelters=new[]{shelter};authoring.settings.bakeWindExposure=true;
            // Unity's primitive mesh may be non-readable in some editor configurations.
            shelter.GetComponent<MeshFilter>().sharedMesh=authoring.surfaces[0].GetComponent<MeshFilter>().sharedMesh;
            Save();var patch=Bake();Save();var old=patch.bakedSourceFingerprint;
            shelter.transform.position+=Vector3.right;
            Assert.AreNotEqual(old,Analyze().fingerprint);
            shelter.GetComponent<MeshRenderer>().enabled=false;var disabled=Analyze().fingerprint;
            shelter.transform.position+=Vector3.right;Assert.AreEqual(disabled,Analyze().fingerprint);
            shelter.GetComponent<MeshRenderer>().enabled=true;
            Bake();Assert.AreNotEqual(old,patch.bakedSourceFingerprint);
            Reload();patch=GrassSceneAuthoring.OwnedPatch(authoring);patch.RetireAfterSceneSave(Active);
            Assert.AreEqual(old,patch.bakedSourceFingerprint);Assert.AreEqual(old,Analyze().fingerprint);
        }

        [Test]
        public void RebuildSwitchesPlacementBackendsInSameAsset()
        {
            var patch=Bake();Save();string guid=AssetDatabase.AssetPathToGUID(assetPath);
            var previous=patch.FindOutput();var original=patch.generated.ToArray();
            authoring.settings.placementStorage=GrassPlacementStorage.SurfaceField;
            Assert.AreSame(patch,Bake(path:folder+"/MustNotBeCreated.asset"));
            Assert.IsFalse(previous);Assert.IsTrue(patch.Materials(false).All(GrassSurfaceField.IsMaterial));
            Assert.IsTrue(original.All(o=>o));Assert.IsTrue(patch.PendingSceneSave);
            authoring.settings.placementStorage=GrassPlacementStorage.TriangleRecords;
            Assert.AreSame(patch,Bake());Assert.IsTrue(patch.Materials(false).All(GrassTrianglePlacement.IsMaterial));
            Assert.AreEqual(guid,AssetDatabase.AssetPathToGUID(assetPath));
            Assert.AreEqual(assetPath,AssetDatabase.GetAssetPath(patch));
            Assert.IsNull(AssetDatabase.LoadMainAssetAtPath(folder+"/MustNotBeCreated.asset"));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void RebuildRecoversStaleOwnershipWithExistingChild(bool keepLink)
        {
            var patch=Bake();Save();var old=patch.FindOutput();string guid=AssetDatabase.AssetPathToGUID(assetPath);
            patch.sceneOwnerId="stale owner";EditorUtility.SetDirty(patch);AssetDatabase.SaveAssets();
            if(!keepLink)authoring.outputAsset=null;
            Assert.IsNull(GrassSceneAuthoring.OwnedPatch(authoring));
            Assert.AreSame(patch,Bake(path:folder+"/MustNotBeCreated.asset"));
            Assert.IsFalse(old);Assert.AreEqual(GrassSceneAuthoring.OwnerId(authoring),patch.sceneOwnerId);
            Assert.AreEqual(guid,AssetDatabase.AssetPathToGUID(assetPath));
            Assert.IsNull(AssetDatabase.LoadMainAssetAtPath(folder+"/MustNotBeCreated.asset"));
            Save();Reload();Assert.AreEqual(guid,AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(GrassSceneAuthoring.OwnedPatch(authoring))));
        }

        [Test]
        public void ExistingLegacyAssetCanBeSelectedAndMigratedInPlace()
        {
            var patch=Bake();Save();var old=patch.FindOutput();old.transform.SetParent(null,true);
            patch.sceneOwnerId="";authoring.outputAsset=null;EditorUtility.SetDirty(patch);AssetDatabase.SaveAssets();
            var replacement=Object.Instantiate(authoring.surfaces[0]);replacement.name="Replacement ground";
            authoring.surfaces=new[]{replacement};GrassSceneAuthoring.Dirty(authoring);Save();
            string guid=AssetDatabase.AssetPathToGUID(assetPath);
            Assert.AreSame(patch,Bake());Assert.IsFalse(old);Assert.AreEqual(guid,AssetDatabase.AssetPathToGUID(assetPath));
        }

        [Test]
        public void CancelledRecoveryDoesNotClaimOrDeleteExistingAsset()
        {
            var patch=Bake();Save();var old=patch.FindOutput();var original=patch.generated.ToArray();
            patch.sceneOwnerId="stale owner";EditorUtility.SetDirty(patch);AssetDatabase.SaveAssets();
            Assert.Throws<OperationCanceledException>(()=>GrassSceneAuthoring.Build(authoring,(message,fraction)=>throw new OperationCanceledException(),assetPath));
            Assert.AreEqual("stale owner",patch.sceneOwnerId);Assert.AreSame(patch,authoring.outputAsset);
            Assert.IsTrue(old);CollectionAssert.AreEqual(original,patch.generated);Assert.IsTrue(original.All(o=>o));
            Assert.AreSame(patch,AssetDatabase.LoadMainAssetAtPath(assetPath));
        }

        [Test]
        public void ExistingNonGrassAssetCannotBeOverwritten()
        {
            string meshPath=folder+"/Quad.asset";var mesh=AssetDatabase.LoadMainAssetAtPath(meshPath);
            Assert.Throws<InvalidOperationException>(()=>GrassSceneAuthoring.Build(authoring,null,meshPath));
            Assert.AreSame(mesh,AssetDatabase.LoadMainAssetAtPath(meshPath));
            Assert.IsNull(authoring.outputAsset);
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
            authoring = Object.FindFirstObjectByType<SilkyGrassAuthoring>();
            Assert.IsNotNull(authoring);
            var oldMeshes = new HashSet<Mesh>(originalAssets.OfType<Mesh>());
            var copiedRoot = authoring.transform.Cast<Transform>().Select(t=>t.gameObject).FirstOrDefault(go => go.GetComponentsInChildren<MeshFilter>(true).Any(f => oldMeshes.Contains(f.sharedMesh)));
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
            var copy = copyObject.GetComponent<SilkyGrassAuthoring>();
            Undo.RegisterCreatedObjectUndo(copyObject, "Duplicate Grass System");
            Save();
            Assert.IsTrue(originalAssets.All(o => o && AssetDatabase.GetAssetPath(o) == assetPath));
            var copyBlocker = GrassSceneAuthoring.BuildBlocker(copy, true);
            StringAssert.Contains("copied grass output",copyBlocker);
            var copiedOutput=copy.transform.Cast<Transform>().Select(t=>t.gameObject).Single(g=>g.GetComponentsInChildren<MeshFilter>(true).Any(GrassPatch.IsGrass));
            Object.DestroyImmediate(copiedOutput);Save();
            Assert.IsNull(GrassSceneAuthoring.BuildBlocker(copy,true));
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
            Assert.IsNull(Object.FindFirstObjectByType<SilkyGrassAuthoring>());
            Assert.IsTrue(patch.OutputIsCurrent(patch.FindOutput()),
                "Deleting the authoring component must leave its existing renderer hierarchy valid");
            Undo.PerformUndo();
            var restored = Object.FindFirstObjectByType<SilkyGrassAuthoring>();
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
            Assert.AreEqual(12, libraryA.Length);
            Assert.AreEqual(12, libraryB.Length);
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
        public void BundledFlowersUsePublicTemplatesAndCanBakeTogether()
        {
            var profiles=GrassFlowerLibrary.Profiles().ToArray();
            Assert.AreEqual(13,profiles.Length,"All thirteen package templates must import successfully");
            foreach(var profile in profiles)
            {
                Assert.AreEqual(GrassGeometryFamily.Custom,profile.geometry);
                Assert.IsTrue(profile.plantTemplate);
                var meshes=GrassCustomPlants.Load(profile.plantTemplate);
                Assert.AreEqual(3,meshes.Length);
                Assert.Greater(meshes[0].indices.Count,meshes[1].indices.Count);
                Assert.Greater(meshes[1].indices.Count,meshes[2].indices.Count);
                Assert.IsTrue(meshes.All(m=>m.colors.Count==m.vertices.Count));
                Assert.AreEqual(1f,profile.rootColor.r,1e-6f);
                profile.weight=1f;
            }
            authoring.settings.defaultSpeciesWeight=0;
            authoring.settings.density=128;
            authoring.settings.species=profiles;
            var patch=Bake(); Save();
            Assert.AreEqual(128,patch.rootCount);
            Assert.IsTrue(patch.Materials(false).All(m=>m.shader.name.Contains("Custom Plant")));
            Reload();
            Assert.AreEqual(13,authoring.settings.species.Length);
            Assert.IsTrue(authoring.settings.species.All(s=>s.plantTemplate));
        }

        [Test]
        public void LegacyDensityMigrationKeepsUnfilteredCountsAndAddingSpeciesDoesNotRenormalize()
        {
            var s=new GrassSettings{density=240,defaultSpeciesWeight=3,species=new[]{new GrassSpecies{weight=1}}};
            s.MakeSpeciesDensitiesIndependent();
            Assert.AreEqual(180,s.defaultSpeciesWeight,1e-4);Assert.AreEqual(60,s.species[0].weight,1e-4);
            s.MakeSpeciesDensitiesIndependent();Assert.AreEqual(240,s.TotalDensity,1e-4);
            s.species[0].weight=4;Assert.AreEqual(184,s.TotalDensity,1e-4);Assert.AreEqual(180,s.defaultSpeciesWeight,1e-4);
            var copy=JsonUtility.FromJson<GrassSettings>(JsonUtility.ToJson(s));Assert.IsTrue(copy.independentSpeciesDensities);Assert.AreEqual(184,copy.TotalDensity,1e-4);
        }
        [TestCase(GrassPlacementStorage.ExplicitRoots)]
        [TestCase(GrassPlacementStorage.SurfaceField)]
        [TestCase(GrassPlacementStorage.TriangleRecords)]
        public void SpeciesPaintIsIndependentAcrossPlacementModes(GrassPlacementStorage storage)
        {
            var s=authoring.settings;s.placementStorage=storage;s.independentSpeciesDensities=true;s.defaultSpeciesWeight=64;
            s.species=new[]{new GrassSpecies{name="Flower",weight=64,geometry=GrassGeometryFamily.Flower,paintFromEmpty=true}};
            if(storage==GrassPlacementStorage.SurfaceField && GrassSurfaceField.Unsupported(s)!=null)Assert.Ignore(GrassSurfaceField.Unsupported(s));
            // An entirely cleared flower mask leaves the base species intact.
            var patch=Bake();Assert.That(patch.rootCount,Is.InRange(32,96));Save();
            s.species[0].paintStamps=new[]{new GrassPaintStamp{center=new Vector3(.5f,0,.5f),radius=2,strength=1}};
            patch=Bake();Assert.That(patch.rootCount,Is.InRange(112,144));
            if(storage==GrassPlacementStorage.SurfaceField)
            {
                Assert.IsTrue(patch.Materials(false).Any(m=>m.IsKeywordEnabled("WG_FIELD_PAINT")));
                Assert.IsTrue(patch.Materials(false).Any(m=>!m.IsKeywordEnabled("WG_FIELD_PAINT")));
                Assert.AreEqual(1,patch.generated.OfType<Texture2D>().Count(t=>t.name.StartsWith("fieldSpeciesPaint_")));
            }
            Save();Reload();Assert.IsTrue(authoring.settings.species[0].paintFromEmpty);Assert.AreEqual(1,authoring.settings.species[0].paintStamps.Length);
        }
        [TestCase(GrassPlacementStorage.ExplicitRoots)]
        [TestCase(GrassPlacementStorage.SurfaceField)]
        [TestCase(GrassPlacementStorage.TriangleRecords)]
        public void ExpensiveSpeciesUseMatchingReducedDistancesAcrossBackends(GrassPlacementStorage storage)
        {
            var s=authoring.settings;s.placementStorage=storage;s.independentSpeciesDensities=true;s.defaultSpeciesWeight=64;
            var flower=GrassFlowerLibrary.Profiles().First(p=>p.name=="Common Daisy");flower.weight=64;s.species=new[]{flower};
            if(storage==GrassPlacementStorage.SurfaceField && GrassSurfaceField.Unsupported(s)!=null)Assert.Ignore(GrassSurfaceField.Unsupported(s));
            var grass=GrassSpeciesVisibility.Full(s);var reduced=GrassSpeciesVisibility.Distances(s,flower);
            Assert.Less(reduced.z,grass.z);Assert.AreEqual(grass,GrassSpeciesVisibility.Distances(s,GrassGeometryFamily.Ribbon));
            var patch=Bake();var materials=patch.Materials(false).ToArray();
            Assert.IsTrue(materials.Any(m=>m.GetVector("_Distances")==GrassSpeciesVisibility.Uniform(grass)));
            Assert.IsTrue(materials.Any(m=>m.GetVector("_Distances")==GrassSpeciesVisibility.Uniform(reduced)));
            Assert.IsTrue(materials.All(m=>m.GetVector("_Distances")==GrassSpeciesVisibility.Uniform(grass)||m.GetVector("_Distances")==GrassSpeciesVisibility.Uniform(reduced)));
            Assert.AreEqual(128f,s.TotalDensity);
        }

        [Test]
        public void CuratedMixturesAreIndependentAndPreserveOtherSettings()
        {
            var presets=GrassMixtureLibrary.Presets();
            Assert.AreEqual(6,presets.Length);
            foreach(var mixture in presets)
            {
                var profiles=GrassMixtureLibrary.Resolve(mixture);
                Assert.AreEqual(mixture.Density,profiles.Sum(p=>p.weight),1e-5f);
                Assert.AreEqual(profiles.Length,profiles.Select(p=>p.name).Distinct().Count());
                Assert.IsTrue(profiles.All(p=>p.weight>0 && (p.geometry!=GrassGeometryFamily.Custom || p.plantTemplate)));
                profiles[0].weight=0;
                Assert.Greater(GrassMixtureLibrary.Resolve(mixture)[0].weight,0);
            }
            var s=authoring.settings;
            s.seed=42;s.maxSlope=37;s.heightMin=.11f;
            var original=JsonUtility.ToJson(s);
            Assert.Throws<InvalidOperationException>(()=>GrassMixtureLibrary.Apply(s,new GrassMixtureLibrary.Mixture("Invalid",("Fine lawn",5),("Missing",1))));
            Assert.AreEqual(original,JsonUtility.ToJson(s));
            GrassMixtureLibrary.Apply(s,presets[0]);
            Assert.AreEqual(0,s.defaultSpeciesWeight);
            Assert.AreEqual(presets[0].Density,s.density);
            Assert.AreEqual(42,s.seed);Assert.AreEqual(37,s.maxSlope);Assert.AreEqual(.11f,s.heightMin);
            var patch=Bake();Save();Reload();
            Assert.AreEqual(presets[0].Density,authoring.settings.density);
            Assert.IsTrue(authoring.settings.species.Where(p=>p.geometry==GrassGeometryFamily.Custom).All(p=>p.plantTemplate));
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
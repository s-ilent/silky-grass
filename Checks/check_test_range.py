"""Offline test-range contracts, not Unity compilation or execution."""
import json, re, unittest, hashlib
from pathlib import Path
P=Path(__file__).resolve().parents[1]/'Packages/com.silent.world-grass'
G=(P/'Editor/GrassTestRange.cs').read_text()
B=(P/'Samples~/RendererBenchmark/WorldGrassBenchmark.cs').read_text()
A=(P/'Editor/GrassSceneAuthoring.cs').read_text()
T=(P/'Tests/Editor/GrassLifecycleTests.cs').read_text()
class TestRange(unittest.TestCase):
    def test_cases(self):
        for key,n in [('VisualCases',9),('BenchCases',6)]:
            row=re.search(key+r'=\{([^}]+)\}',G).group(1)
            self.assertEqual(len(re.findall(r'"[^"]+"',row)),n)
        for density in ['64,128,256,512,1024','0,25,45,55,70','0f,1000f,10000f,100000f']:
            self.assertIn(density,G)
    def test_safe_generation(self):
        self.assertIn('SaveCurrentModifiedScenesIfUserWantsTo()',G)
        self.assertIn('GenerateUniqueAssetPath',G)
        self.assertLess(G.index('EditorSceneManager.SaveScene(scene,path)'),G.index('GrassSceneAuthoring.Build(a,'))
        self.assertIn('newAssetPath??EditorUtility.SaveFilePanelInProject',A)
        self.assertIn('System.IO.File.Exists(path)',A)
        self.assertNotIn('AssetDatabase.DeleteAsset',G)
    def test_benchmark_setup(self):
        self.assertIn('s.backends=GrassBackend.All',G)
        self.assertIn('s.aggregateLOD=false;s.interactiveDeformation=false',G)
        self.assertIn('c.enabled=cameras.Count==0',G)
        self.assertIn('Camera.allCamerasCount!=1',B)
        for field in ['grassRoot','benchmarkCamera','runLabel','storedRoots','storedBlocks','bakeSeconds','assetFileBytes','views']:
            self.assertIn('FindProperty("'+field+'")',G)
            self.assertIn(field,B)
    def test_benchmark_metrics(self):
        self.assertIn('Profiler.GetRuntimeMemorySizeLong',B)
        self.assertIn('HashSet<UnityEngine.Object>',B)
        self.assertIn('geometry.csv',B)
        self.assertIn('renderer_vertex_capacity',B)
        self.assertIn('gpuFrameTime>0',B)
        self.assertIn('int mode=(run+repeat)%5-1',B)
    def test_optional_dependency(self):
        self.assertNotRegex(G,r'using (?:VRC|Udon|WorldGrass\.Benchmark)')
        manifest=json.loads((P/'package.json').read_text())
        self.assertEqual(manifest['version'],'0.30.0')
        for sample in manifest['samples']: self.assertTrue((P/sample['path']).is_dir())
        self.assertIn('if(lv)GrassLightVolumes.Generate()',G)
    def test_lifecycle_assembly(self):
        d=json.loads((P/'Tests/Editor/WorldGrass.Editor.Tests.asmdef').read_text())
        self.assertEqual(d['includePlatforms'],['Editor'])
        self.assertIn('TestAssemblies',d['optionalUnityReferences'])
        self.assertEqual(T.count('[Test]'),6)
        for path in ['Editor/AssemblyInfo.cs','Runtime/AssemblyInfo.cs']:
            self.assertIn('InternalsVisibleTo("WorldGrass.Editor.Tests")',(P/path).read_text())
        self.assertIn('Guid.NewGuid()',T)
        self.assertIn('AssetDatabase.DeleteAsset(folder)',T)
    def test_no_shader_changes(self):
        hashes=json.loads((Path(__file__).parent/'shader_026_sha256.json').read_text())
        for n,h in hashes.items():self.assertEqual(hashlib.sha256((P/'Shaders'/n).read_bytes()).hexdigest(),h,n)
if __name__=='__main__':unittest.main(verbosity=2)

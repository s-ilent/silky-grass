from plant_variant import without_plants
"""Offline serialized sample contracts; not a Unity import or bake test."""
import json,re,unittest,hashlib,struct
from pathlib import Path
P=Path(__file__).resolve().parents[1]/'Packages/com.silent.silky-grass'
V=P/'Samples~/TestRange'; R=P/'Samples~/RendererBenchmark'
B=(R/'SilkyGrassBenchmark.cs').read_text()
A=(P/'Editor/GrassSceneAuthoring.cs').read_text()
T=(P/'Tests/Editor/GrassLifecycleTests.cs').read_text()
AUTHOR='4ad16b87a0f84c498d0d205cb8fc1936';RUNNER='f306e278ada15e84887f9848b29ccc96'
class TestRange(unittest.TestCase):
    def test_visual_scene(self):
        f=V/'Silky Grass Test Range.unity';s=f.read_text()
        for i,n in enumerate(['Density','Species','Slopes and layers','Placement and inheritance','Wind shelter','Interaction - optional SDK','Lighting','LOD and canopy','Large coordinates','Plant geometry'],1):
            self.assertIn(f'm_Name: "{i:02d} {n}"',s)
        self.assertEqual(s.count('guid: '+AUTHOR),51)
        self.assertEqual(len(re.findall(r'^--- !u!20 ',s,re.M)),55)
        for d in [64,128,256,512,1024]:self.assertIn(f'density: {d}\n',s)
        for p in [1000,10000,100000]:self.assertIn(f'm_Name: "{p}m FP32"',s)
        self.assertIn('vertexColors: 3',s); self.assertIn('aggregateLOD: 1',s);self.assertIn('bakeWindExposure: 1',s)
    def test_no_example_menus(self):
        self.assertFalse((P/'Editor/GrassTestRange.cs').exists())
        self.assertFalse((P/'Editor/SilkyGrassSamples.cs').exists())
        for f in (P/'Editor').glob('*.cs'):self.assertNotIn('MenuItem("Tools/Silky Grass/Examples/',f.read_text())
        self.assertNotIn('guid: '+RUNNER,(V/'Silky Grass Test Range.unity').read_text())
    def test_benchmark_scenes(self):
        scenes=sorted(R.glob('*.unity'));self.assertEqual(len(scenes),6)
        for f in scenes:
            s=f.read_text();self.assertEqual(s.count('guid: '+AUTHOR),1);self.assertEqual(s.count('guid: '+RUNNER),1)
            self.assertIn('backends: 15',s);self.assertIn('grassRoot: {fileID: 0}',s)
            self.assertEqual(len(re.findall(r'^--- !u!20 ',s,re.M)),1)
            for label in ['Entry','Inside','Overview']:self.assertIn(f'- name: "{label}"',s)
            self.assertIn('aggregateLOD: 0',s);self.assertIn('interactiveDeformation: 0',s)
        self.assertIn('Camera.allCamerasCount!=1',B)
    def test_asset_references(self):
        for folder in [V,R]:
            metas={re.search(r'^guid: ([a-f0-9]{32})$',f.read_text(),re.M).group(1) for f in folder.rglob('*.meta')}
            for f in list(folder.rglob('*.unity'))+list(folder.rglob('*.asset'))+list(folder.rglob('*.mat')):
                s=f.read_text();ids=re.findall(r'^--- !u!\d+ &(\d+)',s,re.M);self.assertEqual(len(ids),len(set(ids)),f)
                for id in re.findall(r'\{fileID: (\d+)\}',s):self.assertTrue(id=='0' or id in ids,(f,id))
                for g in re.findall(r'guid: ([a-f0-9]{32})',s):self.assertTrue(g in metas or g in [AUTHOR,RUNNER,'0000000000000000e000000000000000','0000000000000000f000000000000000'],(f,g))
                self.assertTrue(f.with_name(f.name+'.meta').exists())
            s=(folder/'Source Assets/Planting Quad.asset').read_text();b=bytes.fromhex(re.search(r'_typelessdata: ([0-9a-f]+)',s).group(1));self.assertEqual(len(b),144)
            self.assertEqual([struct.unpack_from('<6f4B2f',b,i*36)[9] for i in range(4)],[77,255,77,255])
    def test_benchmark_metrics(self):
        for key in ['Profiler.GetRuntimeMemorySizeLong','HashSet<UnityEngine.Object>','geometry.csv','renderer_vertex_capacity','gpuFrameTime>0','int mode=(run+repeat)%5-1']:self.assertIn(key,B)
    def test_lifecycle_assembly(self):
        d=json.loads((P/'Tests/Editor/SilkyGrass.Editor.Tests.asmdef').read_text());self.assertEqual(d['includePlatforms'],['Editor']);self.assertIn('TestAssemblies',d['optionalUnityReferences']);self.assertGreaterEqual(T.count('[Test]'),6)
        for path in ['Editor/AssemblyInfo.cs','Runtime/AssemblyInfo.cs']:self.assertIn('InternalsVisibleTo("SilkyGrass.Editor.Tests")',(P/path).read_text())
        self.assertIn('Guid.NewGuid()',T);self.assertIn('AssetDatabase.DeleteAsset(folder)',T)
        self.assertIn('newAssetPath??EditorUtility.SaveFilePanelInProject',A)
        manifest=json.loads((P/'package.json').read_text());self.assertRegex(manifest['version'],r'^\d+\.\d+\.\d+(?:-[a-zA-Z0-9.-]+)?$')
        for sample in manifest['samples']:self.assertTrue((P/sample['path']).is_dir())
    def test_no_shader_changes(self):
        hashes=json.loads((Path(__file__).parent/'shader_026_sha256.json').read_text())
        for n,h in hashes.items():self.assertEqual(hashlib.sha256(without_plants((P/'Shaders'/n).read_text()).replace("SilkyGrass","WorldGrass").replace("Silky Grass","World Grass").replace("silky-grass","world-grass").replace("SG_","WG_").encode()).hexdigest(),h,n)
if __name__=='__main__':unittest.main(verbosity=2)

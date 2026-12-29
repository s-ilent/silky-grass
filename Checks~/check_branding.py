"""Source contracts for the complete Silky Grass rename, not Unity migration execution."""
from source_view import read_source
import json, re, unittest
from pathlib import Path
ROOT=Path(__file__).resolve().parents[1]
P=ROOT
class Branding(unittest.TestCase):
    def test_package_and_assembly_identities(self):
        manifest=json.loads(read_source((P/'package.json')))
        self.assertEqual(manifest['name'],'com.silent.silky-grass')
        self.assertEqual(manifest['displayName'],'Silky Grass')
        self.assertTrue((P/manifest['icon']).is_file())
        self.assertFalse((ROOT/'Packages/com.silent.world-grass').exists())
        for name in ('Runtime/SilkyGrass.Authoring','Editor/SilkyGrass.Editor','Tests/Editor/SilkyGrass.Editor.Tests'):
            data=json.loads(read_source((P/(name+'.asmdef'))))
            self.assertEqual(data['name'],name.split('/')[-1]);self.assertFalse(any('WorldGrass' in r for r in data.get('references',[])))
    def test_serialized_authoring_identity_and_icon(self):
        p=P/'Runtime/Authoring/SilkyGrassAuthoring.cs'
        self.assertIn('namespace SilkyGrass',read_source(p))
        self.assertIn('MovedFrom(true, "WorldGrass", "WorldGrass.Authoring", "WorldGrassAuthoring")',read_source(p))
        meta=read_source(Path(str(p)+'.meta'))
        self.assertIn('guid: 4ad16b87a0f84c498d0d205cb8fc1936',meta)
        icon=read_source((P/'Editor/Branding/SilkyGrass.png.meta'))
        self.assertIn(re.search(r'^guid: (\w+)',icon,re.M)[1],meta)
    def test_template_extension_and_legacy_compatibility(self):
        self.assertIn('[ScriptedImporter(1,new[]{"sgplant","wgplant"})]',read_source((P/'Editor/Plants/GrassPlantFileImporter.cs')))
        self.assertEqual(len(list((P/'Editor/Flower Library').glob('*.sgplant'))),13)
        self.assertFalse(list(P.rglob('*.wgplant')))
    def test_generated_light_volume_migration(self):
        code=read_source((P/'Editor/Lighting/GrassLightVolumes.cs'))
        self.assertIn('Assets/SilkyGrassGeneratedShaders',code)
        self.assertIn('AssetDatabase.MoveAsset(legacy,path)',code)
        self.assertIn('if(!IsGenerated(legacy))',code)
        self.assertIn('if(File.Exists(path))throw new InvalidOperationException("Both old and new generated shaders exist.',code)
        self.assertIn('Packages/'+''+'"+PackageName+"/Shaders/',code)
    def test_current_package_paths(self):
        self.assertFalse(any('WorldGrass' in f.name or 'World Grass' in f.name for f in P.rglob('*')))
        for shader in (P/'Shaders').glob('*.shader'):
            code=read_source(shader)
            self.assertIn('Shader "Silky Grass/',code)
            self.assertNotIn('Packages/com.silent.world-grass/',code)
            self.assertNotIn('CustomEditor "WorldGrass.',code)
            for path in re.findall(r'#include "Packages/com.silent.silky-grass/([^"]+)"',code):self.assertTrue((P/path).is_file(),path)
if __name__=='__main__':unittest.main(verbosity=2)

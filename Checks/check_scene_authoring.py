from plant_variant import without_plants
"""Source contracts for the scene authoring workflow. No Unity API execution."""
import json, re, unittest, zipfile, hashlib
from pathlib import Path
P=Path(__file__).resolve().parents[1]/'Packages/com.silent.silky-grass'
C=(P/'Runtime/SilkyGrassAuthoring.cs').read_text()
S=(P/'Editor/GrassSceneAuthoring.cs').read_text()
I=(P/'Editor/GrassPatchEditor.cs').read_text()
A=(P/'Editor/GrassPatch.cs').read_text()
class SceneAuthoring(unittest.TestCase):
    def test_serialized_scene_recipe(self):
        for field in ['GrassSettings settings','bool includeChildren','GameObject[] surfaces','GameObject[] shelters','ScriptableObject outputAsset']:
            self.assertIn(field,C)
        self.assertIn('[AddComponentMenu("Silky Grass/Grass System")]',C)
        self.assertIn('GetComponentInChildren<MeshFilter>()',C)
        self.assertNotRegex(C,r'\b(?:Update|LateUpdate|FixedUpdate|Start|Awake|OnEnable)\s*\(')
        self.assertNotIn('using UnityEditor',C)
        self.assertNotIn('UnityEditor.',(P/'Runtime/GrassSettings.cs').read_text())
    def test_assembly_and_stable_script(self):
        rt=json.loads((P/'Runtime/SilkyGrass.Authoring.asmdef').read_text()); ed=json.loads((P/'Editor/SilkyGrass.Editor.asmdef').read_text())
        self.assertIn(rt['name'],ed['references']); self.assertEqual(ed['includePlatforms'],['Editor'])
        self.assertRegex((P/'Runtime/SilkyGrassAuthoring.cs.meta').read_text(),r'guid: [a-f0-9]{32}')
        self.assertIn('InternalsVisibleTo("SilkyGrass.Editor")',(P/'Runtime/AssemblyInfo.cs').read_text())
    def test_shared_inspector_and_navigation(self):
        self.assertIn('[CustomEditor(typeof(SilkyGrassAuthoring))]',I)
        self.assertIn('GrassSystemEditor : GrassPatchEditor',I)
        self.assertIn('Authoring ? Authoring.settings : Patch.settings',I)
        self.assertIn('if(Authoring){SceneObjects(shelter);return;}',I)
        self.assertIn('if(Authoring)GrassSceneAuthoring.Build',I)
        self.assertIn('Select grass system',I);self.assertIn('Show grass data in Project',I)
        self.assertIn('Selection.activeGameObject=owner.gameObject',I)
        self.assertIn('GameObject/Silky Grass/Create Grass System',S)
    def test_owner_and_copy_safety(self):
        self.assertIn('GetGlobalObjectIdSlow(a)',S)
        self.assertIn('p.sceneOwnerId==id && p.ScenePath==a.gameObject.scene.path',S)
        self.assertIn('if(!p || !CanRecover(a,p,true))throw',S)
        self.assertIn('if(owner && owner!=a)return false',S)
        self.assertIn('other!=a && other.outputAsset==p',S)
        self.assertIn('p.sceneOwnerId=oldOwner;p.sceneGuid=oldGuid',S)
        self.assertIn('if(System.IO.File.Exists(path) || System.IO.File.Exists(path+".meta"))throw',S)
        self.assertIn('linked.ScenePath!=a.gameObject.scene.path',S)
        self.assertIn('if(SceneManaged)throw',A)
        self.assertIn('SceneOwner.outputAsset!=this',A)
        self.assertIn('x.sceneOwnerId==owner && x.ScenePath==a.gameObject.scene.path',S)
    def test_build_transaction(self):
        build=S.split('internal static void Build(',1)[1].split('internal static IEnumerable<GrassPatch>',1)[0]
        self.assertLess(build.index('SilkyGrassBaker.BakePatch'),build.index('a.outputAsset=p;Dirty(a)'))
        self.assertIn('if(created)AssetDatabase.DeleteAsset',build)
        self.assertIn('p.settings=oldSettings;p.surfaceIds=oldSurfaces;p.shelterIds=oldShelters',build)
        self.assertIn('s.windOccluders=Array.Empty<GameObject>()',S)
        self.assertIn('p.shelterIds=Objects(a,true).Select(GrassPatch.ObjectId)',build)
    def test_strip_component_only(self):
        strip=S.split('class GrassAuthoringBuildStrip',1)[1]
        self.assertIn('IProcessSceneWithReport',strip)
        self.assertIn('if(report==null && !BuildPipeline.isBuildingPlayer && EditorApplication.isPlayingOrWillChangePlaymode)return',strip)
        self.assertIn('GetComponentsInChildren<SilkyGrassAuthoring>(true)',strip)
        self.assertIn('Object.DestroyImmediate(a);',strip)
        self.assertNotIn('DestroyImmediate(a.gameObject)',strip)
    def test_selected_system_utilities(self):
        for name in ['GrassDataSpecialization.cs','GrassLightVolumes.cs','GrassInteractionTools.cs']:
            self.assertIn('GrassSceneAuthoring.SelectedPatches()', (P/'Editor'/name).read_text())
    def test_no_rendering_change(self):
        hashes=json.loads((Path(__file__).parent/'shader_026_sha256.json').read_text())
        for n,h in hashes.items():self.assertEqual(hashlib.sha256(without_plants((P/'Shaders'/n).read_text()).replace("SilkyGrass","WorldGrass").replace("Silky Grass","World Grass").replace("silky-grass","world-grass").replace("SG_","WG_").encode()).hexdigest(),h,n)
if __name__=='__main__':unittest.main(verbosity=2)

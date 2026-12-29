from source_view import read_source
from plant_variant import without_plants
"""Source-contract checks for 0.24 editor authoring; not Unity API execution."""
import unittest, re, hashlib
from check_specular import without_specular
from pathlib import Path
P=Path(__file__).resolve().parents[1]
B=read_source((P/'Editor/Baking/SilkyGrassBaker.cs'))
A=read_source((P/'Editor/Authoring/GrassPatch.cs'))
I=read_source((P/'Editor/Inspector/GrassPatchEditor.cs'))
M=read_source((P/'Editor/Inspector/GrassMaterialGUI.cs'))
class Authoring(unittest.TestCase):
    def test_every_bake_field_exposed_or_owned_by_list(self):
        settings=read_source((P/'Runtime/Settings/GrassSettings.cs')).split('public sealed class GrassSettings',1)[1].split('public sealed class GrassSpecies',1)[0]
        fields=set()
        # Only declaration segments, strip attribute arguments and initializers (including Color and arrays).
        for line in settings.splitlines():
            m=re.search(r'\bpublic\s+\w+(?:\[\])?\s+(.+);',line)
            if not m or "=>" in line or "{ get" in line:continue
            depth=0;part='';parts=[]
            for c in m[1]:
                if c in '(<[{':depth+=1
                elif c in ')>]}':depth-=1
                if c==',' and depth==0:parts.append(part);part=''
                else:part+=c
            parts.append(part)
            fields.update(x.split('=')[0].strip() for x in parts)
        shown=set(re.findall(r'Field\("(\w+)"',I))|{'species','windOccluders','exclusionVolumes','paintFromEmpty','paintStamps','defaultSpeciesPaintFromEmpty','defaultSpeciesPaintStamps'}
        # Representation is an implementation detail; only the benchmark menu
        # owns the hidden override. Former field spacing is retained for serialized recipes.
        internal={'placementStorage','fieldResolution','independentSpeciesDensities'}
        self.assertEqual(fields-shown,internal)
        for name in internal:
            self.assertRegex(settings,r'\[HideInInspector[^\]]*\] public \w+ '+name)
        bench=read_source((P/'Editor/Comparison/GrassPlacementBenchmark.cs'))
        self.assertIn('recipe.placementStorage=mode',bench)
        self.assertNotIn('Field("placementStorage"',I)
        self.assertNotIn('Field("fieldResolution"',I)
        paint=read_source((P/'Editor/Inspector/GrassPatchEditor.Paint.cs'))
        self.assertIn('RecipeSettings.paintFromEmpty=fromEmpty;RecipeSettings.paintStamps=stamps',paint)
    def test_shader_public_controls_grouped(self):
        controls=set(re.findall(r'C\("(_\w+)"',M))
        for name in ['SilkyGrass.shader','SilkyGrassAggregate.shader']:
            src=read_source((P/'Shaders'/name)).split('SubShader',1)[0]
            props={m.group(1) for l in src.splitlines() if 'HideInInspector' not in l for m in [re.search(r'(_\w+)\("',l)] if m}
            self.assertEqual(props-controls,set(),name)
        lv=read_source((P/'Editor/Lighting/GrassLightVolumes.cs')).split('const string Properties',1)[1].split('static readonly',1)[0]
        self.assertEqual(set(re.findall(r'(_LV\w+)\(',lv))-controls,set())
    def test_no_disposable_hashed_bakes(self):
        self.assertNotIn('Guid.NewGuid',B)
        self.assertNotIn('AssetDatabase.CreateAsset(m,',B)
        self.assertIn('pending.Add(a)',B)
        self.assertIn('AssetDatabase.AddObjectToAsset(o,path)',A)
        self.assertIn('GrassPatch.Create(path,objects,s,false)',B)
        self.assertIn('GlobalObjectId.GetGlobalObjectIdSlow',A)
    def test_commit_order_and_rollback(self):
        commit=A.split('internal void Commit',1)[1].split('internal bool OutputIsCurrent',1)[0]
        self.assertLess(commit.index('StorePending(pending,false)'),commit.index('AssetDatabase.SaveAssetIfDirty(this)'))
        self.assertLess(commit.index('AssetDatabase.SaveAssetIfDirty(this)'),commit.index('DestroyImmediate(previous)'))
        self.assertIn('retired=oldRetired',commit)
        self.assertNotIn('RemoveObjectFromAsset',commit)
        self.assertIn('if(committed)',B)
        self.assertIn('objectPath==patchPath && o!=patch && !AssetDatabase.IsMainAsset(o)',B)
    def test_retirement_requires_saved_current_scene(self):
        retire=A.split('internal void RetireAfterSceneSave',1)[1].split('internal Material[]',1)[0]
        self.assertIn('scene.isDirty',retire)
        self.assertIn('!OutputIsCurrent(output)',retire)
        self.assertIn('GrassAssetCleanup.Retire(this,scene)',retire)
        cleanup=read_source((P/'Editor/Authoring/GrassAssetCleanup.cs'))
        self.assertIn('LoadedReferences(candidates,path,scene)',cleanup)
        self.assertIn('AssetDatabase.GetAssetPath(o)==path',cleanup)
        self.assertIn('EditorSceneManager.sceneSaved+=Saved',A)
    def test_distinct_workflows_and_live_controls(self):
        self.assertIn('"Placement","Species","Wind","Appearance","Rendering","Output"',I)
        self.assertNotIn('PropertyField(so.FindProperty("settings"),true)',B)
        self.assertLess(I.index('"Build Grass"'),I.index('GUILayout.SelectionGrid'))
        self.assertIn('GrassMaterialGUI.Draw',I)
        self.assertIn('Undo.RecordObject(Patch',I)
        self.assertIn('SceneView.duringSceneGui',I)
        self.assertIn('if(!advancedRendering)return;',I)
    def test_shader_programs_unchanged_when_transmission_disabled(self):
        # Hashes of the 0.23 shader programs, excluding inspector and opt-in transmission additions.
        # Remove only the new keyword-gated blocks; retain the original #else body verbatim.
        import json
        expected=json.loads(read_source((Path(__file__).parent/'shader_023_sha256.json')))
        for name,sha in expected.items():
            data=without_specular(without_plants(read_source((P/'Shaders'/name)))).replace('    CustomEditor "SilkyGrass.Editor.GrassMaterialGUI"\n','')
            data=re.sub(r'^.*\b_Transmission\w*\("[^\n]*\n','',data,flags=re.M)
            data=re.sub(r'^\s*#pragma shader_feature_local _ WG_TRANSMISSION\n','',data,flags=re.M)
            data=re.sub(r'^// Adapted from Crispy Foliage[^\n]*\n// Copyright \(c\) 2021 s-ilent[^\n]*\n','',data,flags=re.M)
            def disabled(m):
                parts=re.split(r'^\s*#else\s*\n',m[1],flags=re.M)
                return parts[-1] if len(parts)>1 else ''
            data=re.sub(r'^[ \t]*#if defined\(WG_TRANSMISSION\)\n(.*?)^[ \t]*#endif\n',disabled,data,flags=re.M|re.S)
            if name=='GrassLighting.cginc':data=data.replace('\n\n// Legacy SH','\n// Legacy SH',1)
            self.assertEqual(hashlib.sha256(data.replace("SilkyGrass","WorldGrass").replace("Silky Grass","World Grass").replace("silky-grass","world-grass").replace("SG_","WG_").encode()).hexdigest(),sha,name)
if __name__=='__main__':unittest.main(verbosity=2)

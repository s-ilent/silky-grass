"""0.29 source contracts: no IMGUI execution or visual validation."""
from source_view import read_source
import re, unittest
from pathlib import Path
P=Path(__file__).resolve().parents[1]
I=read_source((P/'Editor/Inspector/GrassPatchEditor.cs'))
M=read_source((P/'Editor/Inspector/GrassMaterialGUI.cs'))
L=read_source((P/'Editor/Plants/GrassSpeciesLibrary.cs'))
class InspectorRefinement(unittest.TestCase):
    def test_custom_inspector_method_ownership(self):
        # Check the actual split files, not only the combined historical source view.
        inspector = (P/'Editor/Inspector/GrassPatchEditor.cs').read_text()
        split = inspector.split('    [CustomEditor(typeof(SilkyGrassAuthoring))]', 1)
        self.assertEqual(len(split), 2)
        self.assertEqual(split[0].count('public override void OnInspectorGUI()'), 1)
        self.assertNotIn('internal static void DrawProfile(', split[0])
        self.assertIn('public sealed class GrassSystemEditor : GrassPatchEditor { }', split[1])
        preset = split[1].split('public sealed class GrassSpeciesPresetEditor : UnityEditor.Editor', 1)[1]
        self.assertEqual(preset.count('public override void OnInspectorGUI()'), 1)
        self.assertIn('internal static void DrawProfile(', preset)
        for part in (P/'Editor/Inspector').glob('GrassPatchEditor.*.cs'):
            self.assertNotIn('public override void OnInspectorGUI()', part.read_text())
            self.assertNotIn('class GrassSpeciesPresetEditor', part.read_text())
    def test_inspector_snapshots(self):
        source = (P/'Editor/Inspector/GrassPatchEditor.cs').read_text()
        placement = (P/'Editor/Inspector/GrassPatchEditor.Placement.cs').read_text()
        gui = source.split('void DrawInspector()',1)[1].split('void SetBuiltGrassVisibility',1)[0]
        self.assertIn('RefreshInspectorStatus(hasBake)',gui)
        self.assertNotIn('GrassSceneAuthoring.SettingsChanged',gui)
        self.assertNotIn('FindOutput()',gui)
        self.assertIn('now<nextStatusRefresh',source)
        self.assertIn('now<nextSummaryRefresh',source)
        self.assertIn('InvalidateInspectorSnapshots()',source)
        section = placement.split('void Placement()',1)[1]
        self.assertIn('RefreshSourceSummary()',section)
        self.assertNotIn('GrassPatch.Filters(',section)
        self.assertNotIn('GrassPatch.Terrains(',section)
        self.assertIn('GrassScenePicking.SetOutputVisibility(output,hide)',source)
    def test_unbuilt_and_idle_inspector(self):
        authoring = (P/'Editor/Authoring/GrassSceneAuthoring.cs').read_text()
        owned = authoring.split('internal static GrassPatch OwnedPatch',1)[1].split('static bool UsesGeneratedChild',1)[0]
        self.assertLess(owned.index('if(!p ||'),owned.index('string id=OwnerId(a)'))
        source = (P/'Editor/Inspector/GrassPatchEditor.cs').read_text()
        scene = source.split('void DrawSceneBounds',1)[1].split('void DrawActiveSceneTools',1)[0]
        self.assertLess(scene.index('if(brushMode==0 && !showPreview && !showBounds)return;'),scene.index('!IsOpen'))
        self.assertIn('Silky Grass.Inspector.GUI',source)
        self.assertIn('Silky Grass.Inspector.Ownership',source)
    def test_passive_editor_work_is_cached(self):
        source = (P/'Editor/Inspector/GrassPatchEditor.cs').read_text()
        appearance = (P/'Editor/Inspector/GrassPatchEditor.Appearance.cs').read_text()
        output = (P/'Editor/Inspector/GrassPatchEditor.Rendering.cs').read_text()
        ownership = source.split('GrassPatch ResolveInspectorPatch()',1)[1].split('static readonly ProfilerMarker',1)[0]
        self.assertIn('!PassiveGuiEvent(Event.current.type)',ownership)
        self.assertIn('ownedLink!=link',ownership)
        self.assertIn('ownershipValid=false;generatedValid=false;appearanceOutputValid=false;boundsDirty=true;',source)
        self.assertIn('ReferenceEquals(generatedAssets,assets)',source)
        self.assertNotIn('Patch.generated.OfType',output)
        self.assertNotIn('JsonUtility.ToJson(RecipeSettings)',appearance)
        self.assertIn('!PassiveGuiEvent(Event.current.type)',appearance)
        bounds = source.split('void DrawActiveSceneTools',1)[1].split('static GUIContent Label',1)[0]
        self.assertIn('RefreshBoundsTargets()',bounds)
        self.assertNotIn('GrassPatch.Filters(',bounds)
        self.assertNotIn('GetComponentsInChildren',bounds)
        self.assertIn('propertyByName.TryGetValue(field.name',M)
        self.assertIn('keywords.Clear()',M)
    def test_play_mode_bypasses_scene_persistence(self):
        scene=(P/'Editor/Authoring/GrassSceneAuthoring.cs').read_text()
        patch=(P/'Editor/Authoring/GrassPatch.cs').read_text()
        inspector=(P/'Editor/Inspector/GrassPatchEditor.cs').read_text()
        preview=scene.split('internal static GrassPatch PreviewPatch',1)[1].split('static bool UsesGeneratedChild',1)[0]
        self.assertNotIn('GlobalObjectId',preview)
        self.assertNotIn('OwnerId(',preview)
        self.assertIn('renderer.sharedMaterials.Any(materials.Contains)',preview)
        dirty=scene.split('internal static void Dirty',1)[1].split('internal static string Recipe',1)[0]
        self.assertLess(dirty.index('if(PlayMode)return;'),dirty.index('EditorSceneManager.MarkSceneDirty'))
        self.assertIn('if(PlayMode || !a',scene)
        self.assertIn('!GrassSceneAuthoring.PlayMode && GlobalObjectId.TryParse',patch)
        self.assertIn('if(GrassSceneAuthoring.PlayMode || !GlobalObjectId.TryParse',patch)
        gui=inspector.split('void DrawInspector()',1)[1].split('void DrawPlayModeInspector()',1)[0]
        self.assertLess(gui.index('if(GrassSceneAuthoring.PlayMode)'),gui.index('RefreshInspectorStatus'))
        play=inspector.split('void DrawPlayModeInspector()',1)[1].split('void SetBuiltGrassVisibility',1)[0]
        self.assertIn('Appearance();',play)
        for forbidden in ('RefreshInspectorStatus','BuildBlocker','FindOutput','GrassPatch.Resolve','GlobalObjectId'):
            self.assertNotIn(forbidden,play)
    def test_header_stable_when_settings_changed(self):
        header=I.split('            // Fixed header layout.',1)[1].split('nextTab=GUILayout.SelectionGrid',1)[0]
        self.assertNotIn('EditorGUILayout.HelpBox(', '\n'.join(l for l in header.splitlines() if not l.strip().startswith('//')))
        self.assertIn('bool settingsChanged=hasBake &&',header)
        self.assertIn('EditorGUILayout.LabelField(new GUIContent("Status",statusTip),new GUIContent(status,statusTip))',header)
        self.assertIn('hasBake?"Rebuild Grass":"Build Grass"',header)
        self.assertIn('GUILayout.Height(27)',header)
        self.assertNotRegex(header,r'if\s*\(\s*settingsChanged\s*\)')
        self.assertIn('DisabledScope(blocker!=null)',header)
    def test_notices_follow_editable_fields(self):
        gui=I.split('public override void OnInspectorGUI()',1)[1].split('void Objects(',1)[0]
        self.assertLess(gui.index('switch(tab)'),gui.index('if(blocker!=null)EditorGUILayout.HelpBox'))
        self.assertLess(gui.index('switch(tab)'),gui.index('if(!string.IsNullOrEmpty(error))EditorGUILayout.HelpBox'))
        self.assertIn('GUIUtility.ExitGUI();',gui)
    def test_flat_sections_shared(self):
        draw=M.split('internal static void Draw(',1)[1].split('internal static void CopyTransmission',1)[0]
        self.assertNotIn('GUILayout.Toolbar',draw)
        self.assertIn('for(int group=0;group<Groups.Length;group++)',draw)
        self.assertIn('EditorGUILayout.LabelField(Headings[group],EditorStyles.boldLabel)',draw)
        self.assertIn('EditorGUILayout.LabelField("Other",EditorStyles.boldLabel)',draw)
        self.assertIn('GrassMaterialGUI.Draw((MaterialEditor)materialEditor,MaterialEditor.GetMaterialProperties(mats),true,inheritGroundColor)',I)
        self.assertNotIn('materialTab',I)
    def test_feature_toggles_do_not_remove_control_rows(self):
        draw=M.split('internal static void Draw(',1)[1].split('internal static void CopyTransmission',1)[0]
        for keyword in ['WG_SPECULAR','WG_TRANSMISSION','WG_WIND_EXPOSURE','WG_INTERACTION','WG_NORMALS']:
            self.assertIn('!AnyKeyword("'+keyword+'")',draw)
            self.assertNotRegex(draw,r'[^\n]*'+keyword+r'[^\n]*continue;')
        self.assertIn('using(new EditorGUI.DisabledScope(inactive))',draw)
        self.assertIn('GrassLightVolumes.SpecializeMode(m)',draw)
    def test_bundled_profile_values(self):
        rows=re.findall(r'Profile\("([^\"]+)",([^\n]+?)new Color\(([^)]+)\),new Color\(([^)]+)\)\)',L)
        self.assertEqual(len(rows),6)
        self.assertEqual(len({r[0] for r in rows}),6)
        for name,values,root,tip in rows:
            vals=[float(v.strip().rstrip('f')) for v in values.strip().rstrip(',').split(',')]
            weight,h0,h1,w0,w1,bend,wind=vals
            self.assertTrue(0<weight<=10000 and .01<=h0<=h1<=4 and 0<w0<=w1<=1 and 0<=bend<=.45 and 0<=wind<=2,name)
            self.assertTrue(all(0<=float(v.strip().rstrip('f'))<=1 for v in (root+','+tip).split(',')),name)
        self.assertIn('Profiles()=>new[]{',L)
        self.assertIn('return new GrassSpecies{',L)
        self.assertNotIn('AssetDatabase',L)
    def test_menu_copies_without_creating_assets(self):
        self.assertIn('GrassSpeciesLibrary.Profiles()',I)
        self.assertIn('Run(()=>AddSpecies(selected))',I)
        self.assertIn('menu.DropDown(presetRect)',I)
        add=I.split('void AddSpecies(GrassSpecies profile)',1)[1].split('void Wind()',1)[0]
        self.assertIn('Undo.RecordObject(target',add)
        self.assertIn('JsonUtility.FromJson<GrassSpecies>(JsonUtility.ToJson(profile))',add)
        self.assertIn('current.Length>=255',add)
        self.assertNotIn('AssetDatabase',add)
        self.assertNotIn('defaultSpeciesWeight=',add)
        self.assertNotIn('density=',add)
    def test_production_rendering_view(self):
        rendering=I.split('void Rendering()',1)[1].split('void Output()',1)[0]
        normal,advanced=rendering.split('if(!advancedRendering)return;',1)
        for field in ['useLightVolumes','nearDistance','midDistance','farDistance']:
            self.assertIn('Field("'+field+'"',normal)
        self.assertIn('BackendLabel((GrassBackend)backend.intValue)',normal)
        self.assertIn('EditorGUILayout.Foldout(advancedRendering',normal)
        self.assertIn('Advanced (canopy enabled)',normal)
        self.assertNotIn('backend.intValue=',normal)
        self.assertNotIn('EditorGUILayout.Popup',normal)
        self.assertNotIn('GUILayout.Toolbar',rendering)
        self.assertIn('if(choice!=selected)backend.intValue=modes[choice]',advanced)
        self.assertIn('Field("backends"',advanced)
    def test_advanced_controls_retained(self):
        advanced=I.split('if(!advancedRendering)return;',1)[1].split('void Output()',1)[0]
        for field in ['aggregateLOD','aggregateDistance','aggregateCellSize','aggregateMinDensity','aggregateMinRoots','aggregateHeight','tileSize','verticalSlice','cameraCellSize','capacity','regionTiles','compactRoots','packAttributes','specializeDataFormats','compactCameraLists','splitPartialBlocks','adaptiveCarrierCapacity','tightCarrierBounds','partitionRegionalViews','spatialLODOrder','maxBlades','maxLookupEntries']:
            self.assertIn('Field("'+field+'"',advanced)
        self.assertIn('using(new EditorGUI.DisabledScope(!On("aggregateLOD")))',advanced)
        self.assertNotIn('if(On("aggregateLOD"))',advanced)
    def test_production_defaults_unchanged(self):
        settings=read_source((P/'Runtime/Settings/GrassSettings.cs'))
        shader=read_source((P/'Shaders/SilkyGrass.shader'))
        self.assertIn('backends=GrassBackend.Camera',settings)
        self.assertIn('DenseDensity=512',settings)
        self.assertIn('nearDistance=12, midDistance=24, farDistance=48',settings)
        self.assertIn('aggregateLOD=false',settings)
        self.assertIn('useLightVolumes=false',settings)
        for prop in ['_MixedPrecision','_RelativeGeometry','_Transmission']:
            self.assertRegex(shader, r'(?m)^.*'+prop+r'\s*\([^\n]+?=\s*0\s*$')
if __name__=='__main__':unittest.main(verbosity=2)

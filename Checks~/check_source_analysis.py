"""Source contracts only; numeric and Unity API tests live in GrassAuthoringLifecycleTests."""
from source_view import read_source
import unittest
from pathlib import Path
P=Path(__file__).resolve().parents[1]
A=read_source((P/'Editor/Placement/GrassSourceAnalysis.cs'))
B=read_source((P/'Editor/Baking/SilkyGrassBaker.cs'))
W=read_source((P/'Editor/Placement/GrassWindExposure.cs'))
G=read_source((P/'Editor/Authoring/GrassPatch.cs'))
I=read_source((P/'Editor/Inspector/GrassPatchEditor.cs'))
class SourceAnalysis(unittest.TestCase):
    def test_shared_eligibility(self):
        for name in ['OrderedSources','MaterialTokens','MaterialAllowed','AcceptTriangle']:
            self.assertIn('SilkyGrassBaker.'+name+'(',A)
            self.assertGreaterEqual(B.count(name+'('),2)
        self.assertIn('GrassWindExposure.OccluderFilters(s)',A)
        self.assertIn('foreach(var filter in OccluderFilters(s))',W)
    def test_content_not_just_asset_identity(self):
        for name in ['localToWorldMatrix','mesh.vertices','mesh.GetTriangles(sm)','mesh.uv','mesh.normals','mesh.colors','material.GetColor','GetTextureScale','GetTextureOffset','imageContentsHash','GetRawTextureData<byte>']:
            self.assertIn(name,A)
        self.assertNotIn('GetInstanceID()',A)
    def test_generation_metadata_transaction(self):
        self.assertIn('sourceFingerprint=bakedSourceFingerprint',G)
        self.assertIn('bakedSourceFingerprint=g.sourceFingerprint',G)
        self.assertIn('bakedSourceFingerprint=sourceFingerprint',G)
        self.assertLess(B.index('GrassSourceAnalysis.Capture(filters,s,terrains,terrainSnapshots)'),B.index('patch.Commit(b.root'))
        self.assertIn('sourceAnalysis.fingerprint);committed=true',B)
        self.assertIn('SetGeneration(oldGeneration)',G)
        self.assertIn('SetGeneration(saved)',G)
    def test_analysis_not_in_gui_repaint(self):
        self.assertIn('EditorApplication.update+=UpdateAnalysis',I)
        self.assertIn('EditorApplication.update-=UpdateAnalysis',I)
        self.assertIn('void MarkAnalysisStale(){analysisStale=true;InvalidateInspectorSnapshots();}',I)
        self.assertIn('void RequestAnalysis(){analysisPending=true;Repaint();}',I)
        self.assertEqual(I.count('RequestAnalysis();'),2)
        self.assertIn('EditorApplication.hierarchyChanged+=MarkAnalysisStale',I)
        self.assertIn('SourcesEdited(ref ObjectChangeEventStream stream)=>MarkAnalysisStale()',I)
        self.assertIn('EditorGUIUtility.editingTextField || GUIUtility.hotControl!=0',I)
        self.assertEqual(I.count('GrassSourceAnalysis.Capture('),1)
        self.assertLess(I.index('switch(tab)'),I.index('if(tab==0)DrawEstimate();'))
    def test_build_reuses_committed_analysis(self):
        self.assertIn('patch.RememberBuildAnalysis(sourceAnalysis,s)',B)
        self.assertIn('patch.RememberBuildAnalysis(analysis,s,plan)',B)
        self.assertIn('analysis=Patch.lastBuildAnalysis',I)
        self.assertIn('seedBuild:true',I)
        self.assertIn('analysisPending=false;analysisStale=false;analysisFromBake=true;',I)
        self.assertNotIn('analysis==null||analysisStale?"Check sources"',I)
        self.assertIn('PendingSave?"Save scene":"Built"',I)
        self.assertIn('get{RefreshGeneratedSnapshot();return generatedPendingSave;}',I)
        self.assertIn('if(retired!=null)foreach(var asset in retired)if(asset){generatedPendingSave=true;break;}',I)
    def test_estimate_scope_is_explicit(self):
        self.assertIn('result.candidates=result.area*s.TotalDensity',A)
        self.assertIn('result.placementBytes=result.candidates*result.bytesPerRoot',A)
        self.assertIn('before stochastic rounding and clump thinning',I)
        self.assertIn('Excludes block headers, lookup tables, meshes, materials and CPU copies',I)
    def test_legacy_requires_rebuild_and_no_new_menu(self):
        self.assertIn('string.IsNullOrEmpty(Patch.bakedSourceFingerprint)',I)
        self.assertIn('settingsChanged||sourcesChanged||legacy?"Rebuild needed"',I)
        self.assertNotIn('[MenuItem(',A)
        self.assertNotIn('AssetDatabase.CreateAsset',A)
if __name__=='__main__':unittest.main(verbosity=2)

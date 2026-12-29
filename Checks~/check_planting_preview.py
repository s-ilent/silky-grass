"""Preview source contracts; actual mesh lifetime and scatter tests run in Unity."""
from source_view import read_source
import unittest
from pathlib import Path
P=Path(__file__).resolve().parents[1]
B=read_source((P/'Editor/Baking/SilkyGrassBaker.cs')); I=read_source((P/'Editor/Inspector/GrassPatchEditor.cs')); V=read_source((P/'Editor/Inspector/GrassPlantingPreview.cs'))
class PlantingPreview(unittest.TestCase):
    def test_shared_scatter(self):
        self.assertEqual(B.count('ScatterRoots('),3)
        self.assertIn('progress,1d,0,out _',B)
        self.assertIn('null,densityScale,candidateLimit,out visited',B)
        # Both mesh and heightfield branches are shared by preview and bake.
        self.assertEqual(B.count('placement.Allows(surfacePoint'),2)
        self.assertIn('OrderedTerrains(terrains)',B)
    def test_budget_bounds_candidates(self):
        self.assertIn('PreviewCandidateLimit=8192',B)
        self.assertIn('n=Math.Min(n,candidateLimit-visited)',B)
        self.assertIn('if(candidateLimit>0)visited++;',B)
        self.assertIn('visited>=candidateLimit)return tiles',B)
        self.assertLess(8192*7,65535)
    def test_transient_resources(self):
        self.assertEqual(V.count('HideFlags.HideAndDontSave'),2)
        for token in ['AssetDatabase','new GameObject','MenuItem','Undo.']:
            self.assertNotIn(token,V)
        self.assertIn('Object.DestroyImmediate(Mesh)',V);self.assertIn('Object.DestroyImmediate(material)',V)
        self.assertIn('catch{Dispose();throw;}',V)
    def test_manual_refresh_and_lifecycle(self):
        self.assertEqual(I.count('new GrassPlantingPreview('),1)
        self.assertIn('if(showPreview && !analysisPending)plantingPreview?.Draw()',I)
        self.assertIn('AssemblyReloadEvents.beforeAssemblyReload+=ClearPlantingPreview',I)
        self.assertIn('AssemblyReloadEvents.beforeAssemblyReload-=ClearPlantingPreview',I)
        self.assertIn('showPreview=false;ClearPlantingPreview()',I)
        self.assertIn('else ClearPlantingPreview()',I)
        self.assertIn('if(tab==0)DrawPreviewStatus();',I)
if __name__=='__main__':unittest.main(verbosity=2)

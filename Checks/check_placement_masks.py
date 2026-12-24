"""Offline placement mask source/fixture contracts; Unity tests exercise real bake APIs."""
import unittest,re,math
from pathlib import Path
P=Path(__file__).resolve().parents[1]/'Packages/com.silent.world-grass'
M=(P/'Editor/GrassPlacementMask.cs').read_text();B=(P/'Editor/WorldGrassBaker.cs').read_text();A=(P/'Editor/GrassSourceAnalysis.cs').read_text();I=(P/'Editor/GrassPatchEditor.cs').read_text()
class PlacementMasks(unittest.TestCase):
    def test_density_and_height_independent(self):
        self.assertIn('draw<Density(surfacePoint,mask)',M)
        self.assertIn('settings.maskSource==GrassMaskSource.None?1:Mathf.Clamp01(mask.r)',M)
        self.assertIn('Mathf.Lerp(settings.maskMinimumHeight,1,Mathf.Clamp01(mask.g))',M)
        self.assertIn('placement.HeightScale(mask)',B)
    def test_separate_random_stream_and_no_empty_tiles(self):
        self.assertIn('maskRandom.NextDouble()',B)
        self.assertLess(B.index('placement.Allows(surfacePoint'),B.index('if(!tiles.TryGetValue(k,out var list))'))
        self.assertLess(B.index('byte angle=b.useTraits'),B.index('placement.Allows(surfacePoint'))
    def test_local_space_boxes_and_canopy_guard(self):
        self.assertIn('worldToLocal.MultiplyPoint3x4(world)-center',M)
        self.assertIn('worldToLocal=matrix.inverse,center=c.center,size=size',M)
        self.assertNotIn('c.enabled',M)
        self.assertIn('canopy footprints can bridge gaps',M)
    def test_fingerprint_and_storage(self):
        for token in ['WriteTexture(w,s.placementMask)','WriteTransform(w,box.worldToLocal)','Write(w,box.center)','Write(w,box.size)','s.maskSource==GrassMaskSource.VertexColors']:
            self.assertIn(token,A)
        self.assertIn('TryGetGUIDAndLocalFileIdentifier',M)
        self.assertIn('p.exclusionIds=oldExclusions',(P/'Editor/GrassSceneAuthoring.cs').read_text())
    def test_existing_sample_and_no_menu(self):
        scene=(P/'Samples~/TestRange/World Grass Test Range.unity').read_text()
        for name in ['Texture density and height','Vertex colour density and height','Rotated exclusion box']:
            self.assertIn('m_Name: "'+name+'"',scene)
        self.assertIn('maskSource: 1',scene);self.assertIn('maskSource: 2',scene);self.assertIn('  exclusions:',scene)
        self.assertNotIn('MenuItem(',M)
        self.assertIn('Heading("Exclusion volumes");Exclusions();',I)
if __name__=='__main__':unittest.main(verbosity=2)

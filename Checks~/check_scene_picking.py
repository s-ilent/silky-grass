"""Editor-only selection and staged raster contracts; Unity execution is separate."""
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]


class ScenePicking(unittest.TestCase):
    def test_editor_only_picking(self):
        source = (ROOT / 'Editor/Authoring/GrassScenePicking.cs').read_text()
        self.assertIn('[InitializeOnLoad]', source)
        self.assertIn('EditorSelectedRenderState.Hidden', source)
        self.assertIn('visibility.DisablePicking(unpickable.ToArray(), false)', source)
        self.assertIn('renderer.GetComponent<SilkyGrassAuthoring>()', source)
        self.assertIn('seen.Contains(renderer)', source)
        self.assertNotIn('SceneView.duringSceneGui', source)
        self.assertNotIn('EditorApplication.update', source)
        self.assertNotIn('sharedMesh.vertices', source)
        self.assertIn('GrassScenePicking.QueueRefresh();', (ROOT / 'Editor/Authoring/GrassPatch.cs').read_text())
        for folder in ('Runtime', 'Shaders'):
            for path in (ROOT / folder).rglob('*'):
                if path.suffix in ('.cs', '.shader', '.cginc'):
                    self.assertNotIn('GrassScenePicking', path.read_text())

    def test_surface_attributes_after_coverage(self):
        source = (ROOT / 'Editor/Placement/GrassSurfaceField.Raster.cs').read_text()
        raster = source.split('void Raster<T>', 1)[1].split('internal void Fill', 1)[0]
        attr = raster.index('source.Attributes(ref q,u,v)')
        for rejection in ('if(density<=0)continue', 'if(weight==0)continue', 'throw new OverlappingSurfacesException()'):
            self.assertLess(raster.index(rejection), attr)
        self.assertLess(attr, raster.index('tile.attributes[cell]'))
        for name in ('MeshRasterSource', 'TerrainRasterSource'):
            section = source.split('struct ' + name, 1)[1]
            coverage = section.split('public Sample Coverage', 1)[1].split('public void Attributes', 1)[0]
            for call in ('sampler.Sample(', 'terrain.ColorAt(', 'terrain.Normal(', 'lightmap.Sample('):
                self.assertNotIn(call, coverage)
        self.assertIn('where T:struct,IRasterSource', raster)
        self.assertNotIn('Func<Vector3,float,float,Sample>', source)


if __name__ == '__main__':
    unittest.main(verbosity=2)

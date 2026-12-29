"""Terrain integration source contracts. Unity API execution is covered by EditMode tests."""
from source_view import read_source
import unittest
from pathlib import Path
P=Path(__file__).resolve().parents[1]
def read(f):return read_source((P/f))
T=read('Editor/Placement/GrassTerrainSource.cs');B=read('Editor/Baking/SilkyGrassBaker.cs');A=read('Editor/Placement/GrassSourceAnalysis.cs');I=read('Editor/Inspector/GrassPatchEditor.cs')
class TerrainContracts(unittest.TestCase):
    def test_native_heightfield_no_generated_source_mesh(self):
        for api in ('GetHeights(', 'GetHoles(', 'GetInterpolatedHeight(', 'GetInterpolatedNormal(', 'GetAlphamaps('):self.assertIn(api,T)
        for forbidden in ('new Mesh(', 'new GameObject(', 'AddComponent<', 'SetHeights(', 'SetAlphamaps(', 'SetHoles('):self.assertNotIn(forbidden,T)
        self.assertIn('if(!Solid(x,z))continue',T)
        self.assertIn('terrain.Height(texUV)',B)
    def test_shared_bake_preview_and_estimates(self):
        self.assertIn('terrain.Triangles()',A);self.assertIn('terrain.Triangles()',B)
        self.assertIn('terrain.Eligible(s)',A);self.assertIn('terrain.Eligible(s)',B)
        self.assertIn('GrassSourceAnalysis.Capture(filters,s,terrains,terrainSnapshots)',B)
        self.assertIn('OrderedTerrains(terrains)',B)
        self.assertIn('terrain.Density(texUV)',B)
        self.assertIn('terrain.ColorAt(texUV)',B)
    def test_fingerprints_and_editor(self):
        for token in ('WriteFloats(w,heights)', 'foreach(bool solid in holes)', 'WriteFloats(w,alpha)', 'writeTexture(w,l.diffuseTexture)'):self.assertIn(token,T)
        for event in ('heightmapChanged','textureChanged'):
            self.assertIn('TerrainCallbacks.'+event+'+=',I);self.assertIn('TerrainCallbacks.'+event+'-=',I)
        self.assertIn('GrassPatch.Terrains',read('Editor/Authoring/GrassSceneAuthoring.cs'))
        self.assertIn('GrassPatch.Terrains',read('Editor/Inspector/GrassPatchEditor.Paint.cs'))
        self.assertIn('terrain.Hit(ray,terrainSlope',read('Editor/Inspector/GrassBrushPicker.cs'))
        self.assertIn('while(x>=0 && x<cells && z>=0 && z<cells',T)
if __name__=='__main__':unittest.main(verbosity=2)

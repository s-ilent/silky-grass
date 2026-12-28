"""Reference checks for preview.39 review fixes. Not a Unity rendering test."""
import unittest, math
from pathlib import Path
P=Path(__file__).resolve().parents[1]/'Packages/com.silent.silky-grass'
class ReviewRegressions(unittest.TestCase):
    def test_height_visibility(self):
        def visibility(y,far,transition=.18):
            x=min(1,max(0,(abs(y)-far*(1-transition))/(far*transition)))
            return 1-x*x*(3-2*x)
        for far in (4,48,512):
            self.assertEqual(visibility(0,far),1)
            self.assertEqual(visibility(.5,far),1)
            self.assertEqual(visibility(far,far),0)
            self.assertEqual(visibility(-3000,far),0)
            values=[visibility(far*i/100,far) for i in range(101)]
            self.assertTrue(all(a>=b for a,b in zip(values,values[1:])))
        for name in ('SilkyGrass','SilkyGrassField','SilkyGrassTriangles','SilkyGrassCustomPlant','SilkyGrassAggregate'):
            for suffix in ('.shader','Shadow.cginc'):
                self.assertIn('weight*=GrassHeightVisibility', (P/'Shaders'/(name+suffix)).read_text())
        for name in ('GrassField','GrassTriangles'):
            s=(P/'Shaders'/(name+'.cginc')).read_text()
            self.assertIn('if(abs(root.y-camera.y)>=_Distances.z)return false;',s)
    def test_ground_colour_capture(self):
        s=(P/'Editor/GrassMaterialGUI.cs').read_text()
        capture=s.split('GrassAppearance.Profile Capture(',1)[1].split('internal static bool Apply',1)[0]
        self.assertIn('if(c.name=="_GroundColorInfluence"&&!inheritGroundColor)continue;',capture)
        self.assertIn('values[c.name]=new GrassAppearance.Value',capture)
        self.assertIn('live?Patch.bakedInheritGroundColor:RecipeSettings.inheritGroundColor',(P/'Editor/GrassPatchEditor.cs').read_text())
    def test_terrain_texel_centres(self):
        for size in (1,2,16,512):
            for uv in (0,.125,.5,.875,1):
                actual=(uv*(size-1)+.5)/size*size-.5
                self.assertAlmostEqual(actual,uv*(size-1),places=10)
        self.assertIn('Mathf.Clamp01(uv.x)*(w-1)',(P/'Editor/GrassTerrainSource.cs').read_text())
    def test_missing_lightmap_uv_warning(self):
        s=(P/'Editor/GrassGroundLightmap.cs').read_text()
        self.assertIn('missingUV.Add(renderer)',s)
        self.assertIn('no complete UV2 channel',s)
        self.assertIn('if(!hasUV || data==null',s)
if __name__=='__main__':unittest.main(verbosity=2)

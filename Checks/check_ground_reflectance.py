"""CPU arithmetic and integration contracts for optional inherited ground roughness."""
import math, subprocess, unittest
from pathlib import Path
P=Path(__file__).resolve().parents[1]/'Packages/com.silent.world-grass'
def encode(r):return 1+round(254*min(1,max(0,r)))
def decode(v):return (v-1)/254 if v else None
def roughness(r, f, inherited):
    r=max(.4,min(1,r));orig=r+(1-r)*f
    if inherited is None:return orig
    target=max(.4,min(1,inherited))
    return max(r+(target-r)*f,.4+.45*f)
class Reflectance(unittest.TestCase):
    def test_pack(self):
        self.assertIsNone(decode(0));self.assertEqual(encode(0),1);self.assertEqual(encode(1),255)
        for i in range(1001):self.assertLessEqual(abs(decode(encode(i/1000))-i/1000),.5/254+1e-9)
    def test_roughness_bound_and_missing(self):
        for r in (.1,.48,.8,1):
            for f in (0,.25,.5,1):
                self.assertEqual(roughness(r,f,None),max(.4,r)+(1-max(.4,r))*f)
                for target in (0,.5,1):
                    x=roughness(r,f,target);self.assertGreaterEqual(x,.4+.45*f);self.assertLessEqual(x,1)
        self.assertAlmostEqual(roughness(.48,1,0),.85);self.assertEqual(roughness(.48,1,1),1)
    def test_blended_layers(self):
        self.assertAlmostEqual(.25*(1-.8)+.75*(1-.2),.65)
    def test_source_contract(self):
        e=P/'Editor'; sh=P/'Shaders'
        adapter=(e/'GrassGroundReflectance.cs').read_text();self.assertIn('TextureFormat.R8',adapter);self.assertIn('if(!descriptor.valid)return 0',adapter);self.assertIn('smoothness*=c.a',adapter);self.assertIn('c.r>.05f',adapter)
        for n in ('WorldGrassBaker','GrassSurfaceField','GrassTrianglePlacement'):
            s=(e/(n+'.cs')).read_text();self.assertIn('source.reflectance.Sample(',s);self.assertIn('terrain.ReflectanceAt(',s)
        self.assertIn('GrassGroundReflectance.WriteFingerprint',(e/'GrassSourceAnalysis.cs').read_text())
        for n in ('WorldGrass','WorldGrassCustomPlant','WorldGrassField','WorldGrassTriangles'):
            s=(sh/(n+'.shader')).read_text();self.assertIn('#pragma shader_feature_local_vertex _ WG_GROUND_REFLECTANCE',s)
            self.assertIn('GrassLoadGroundReflectance(',s);self.assertNotIn('WG_GROUND_REFLECTANCE',(sh/(n+'Shadow.cginc')).read_text())
        for n in ('GrassField','GrassTriangles'):
            self.assertIn('defined(WG_GROUND_LIGHTMAP) || defined(WG_GROUND_REFLECTANCE)',(sh/(n+'.cginc')).read_text())
        self.assertIn('float F=.04+.96*f2*f2*f;',(sh/'GrassLighting.cginc').read_text())
        self.assertIn('if(readReflectance)',(e/'GrassSurfaceSampler.cs').read_text())
        self.assertIn('readColorLayers&&readReflectance',(e/'GrassTerrainSource.cs').read_text())
if __name__=='__main__':unittest.main(verbosity=2)

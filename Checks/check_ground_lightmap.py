"""Reference math and integration contracts for optional ground lightmap inheritance."""
import random
import unittest, math, struct
from pathlib import Path
from plant_variant import forward_only
P=Path(__file__).resolve().parents[1]/'Packages/com.silent.silky-grass'

def sample(uv,st):return tuple(uv[i]*st[i]+st[i+2] for i in range(2))
def directional(rgb, direction, normal):
    f=max(0,sum((direction[i]-.5)*normal[i] for i in range(3))+.5)/max(direction[3],1e-4)
    return tuple(c*f for c in rgb)
def hemisphere(ground, blade, view, detail):
    dot=lambda a,b:sum(x*y for x,y in zip(a,b))
    sat=lambda x:max(0,min(1,x))
    facing=max(-1,min(1,dot(blade,view)*8))
    upper=sat(.5+.5*dot(ground,blade)*facing)
    aggregate=1-sat(-dot(ground,view)*8)
    upper=sat(upper+.5*aggregate)
    return .15+.85*(aggregate+(upper-aggregate)*sat(detail))
def lighting(probe, baked, lv, enabled, additive, influence, factor=1):
    base=tuple(c*factor for c in baked[:3]) if baked[3] else probe
    direct=0 if baked[3]==2 else 1
    if enabled:
        if additive:base=tuple(a+b*influence for a,b in zip(base,lv))
        else:
            base=tuple(a*(1-influence)+b*influence for a,b in zip(base,lv))
            direct=direct*(1-influence)+influence
    return base,direct

class GroundLight(unittest.TestCase):
    def test_atlas_transform(self):self.assertEqual(sample((.5,.25),(.5,.5,.25,.5)),(.5,.625))
    def test_directional_decode(self):
        self.assertEqual(directional((4,2,1),(.5,1,.5,1),(0,1,0)),(4,2,1))
        self.assertEqual(directional((4,2,1),(.5,1,.5,1),(0,-1,0)),(0,0,0))
        self.assertEqual(directional((4,2,1),(.5,.5,.5,.5),(0,1,0)),(4,2,1))
    def test_black_is_valid(self):self.assertEqual(lighting((1,1,1),(0,0,0,1),(5,5,5),False,False,1),((0,0,0),1))
    def test_lv_precedence(self):
        self.assertEqual(lighting((1,1,1),(0,0,0,2),(5,5,5),True,False,1),((5,5,5),1))
        self.assertEqual(lighting((1,1,1),(2,2,2,2),(5,5,5),True,True,1),((7,7,7),0))
        self.assertEqual(lighting((1,1,1),(0,0,0,0),(5,5,5),False,False,1),((1,1,1),1))
    def test_baked_hemisphere(self):
        up=(0,1,0); down=(0,-1,0); side=(1,0,0)
        for detail in (0,.25,.5,1):
            self.assertAlmostEqual(hemisphere(up,up,up,detail),1)
            self.assertAlmostEqual(hemisphere(up,up,down,detail),.15)
            self.assertAlmostEqual(hemisphere(up,down,down,detail),.15)
            self.assertAlmostEqual(hemisphere(side,side,side,detail),1)
            self.assertAlmostEqual(hemisphere(side,side,(-1,0,0),detail),.15)
        self.assertAlmostEqual(hemisphere(up,side,side,1),1)
        self.assertAlmostEqual(hemisphere(up,side,(.6,-.8,0),1),.575)
        self.assertAlmostEqual(hemisphere(up,side,(.6,.8,0),1),1)
        self.assertAlmostEqual(hemisphere(up,up,side,0),1)
        for y in (-.1,-.01,0,.01,.1):
            v=(math.sqrt(1-y*y),y,0)
            self.assertAlmostEqual(hemisphere(up,up,v,1),hemisphere(up,down,v,1))
    def test_above_ground_fill_preserves_below_ground(self):
        up=(0,1,0); rng=random.Random(721)
        for _ in range(1000):
            angle=rng.uniform(-math.pi,math.pi); blade=(math.cos(angle),math.sin(angle),0)
            angle=rng.uniform(-math.pi,math.pi); view=(math.cos(angle),math.sin(angle),0)
            d=rng.random(); facing=max(-1,min(1,8*sum(a*b for a,b in zip(blade,view))))
            upper=max(0,min(1,.5+.5*blade[1]*facing)); aggregate=1-max(0,min(1,-8*view[1]))
            old=.15+.85*(aggregate+(upper-aggregate)*d)
            new=hemisphere(up,blade,view,d)
            self.assertGreaterEqual(new+1e-12,old); self.assertLessEqual(new,1+1e-12)
            if view[1]<=-.125: self.assertAlmostEqual(new,old)
    def test_only_inherited_base_is_filtered(self):
        baked=(4,2,1,2); probe=(1,1,1); lv=(2,3,4)
        self.assertEqual(lighting(probe,(0,0,0,0),lv,False,False,1,.15),(probe,1))
        self.assertEqual(lighting(probe,baked,lv,True,False,1,.15),(lv,1))
        base,direct=lighting(probe,baked,lv,True,True,1,.15)
        self.assertEqual(direct,0)
        for a,b in zip(base,(2.6,3.3,4.15)):self.assertAlmostEqual(a,b)
    def test_hdr_half(self):
        for v in (0,.25,1,4,20,65504):self.assertEqual(struct.unpack('<e',struct.pack('<e',v))[0],v)
    def test_atlas_address_equivalence(self):
        # Root and triangle atlases use power-of-two widths; the field uses
        # arbitrary rectangular dimensions. All addresses identify the same texel.
        rng=random.Random(938)
        for shift in range(11):
            w=1<<shift
            for i in (0,w-1,w,w+1,16777215,*[rng.randrange(1<<24) for _ in range(1000)]):
                self.assertEqual((i&(w-1),i>>shift),(i%w,i//w))
        for w in (1,3,17,256,257,2404,8192):
            for _ in range(1000):
                x=rng.randrange(w);y=rng.randrange(8192);i=y*w+x
                self.assertEqual((x,y),(i%w,i//w))
    def test_source_contract(self):
        e=P/'Editor'; sh=P/'Shaders'; sampler=(e/'GrassGroundLightmap.cs').read_text();baker=(e/'SilkyGrassBaker.cs').read_text();field=(e/'GrassSurfaceField.cs').read_text();tri=(e/'GrassTrianglePlacement.cs').read_text();analysis=(e/'GrassSourceAnalysis.cs').read_text()
        for s in (baker,field,tri):
            for snippet in ('.uv2','lightmapScaleOffset','lightmapIndex','bakedLight=lm.Sample' if s==tri else 'lm.Sample'):
                self.assertIn(snippet,s)
        self.assertIn('if(lightData==null)',baker);self.assertIn('if(bakedLight==null)bakedLight=new Color',field)
        self.assertIn('for(int j=0;j<geometryId;j++)bakedLight.Add(default)',tri)
        self.assertIn('if(!texture)return;',sampler);self.assertIn('TextureFormat.RGBAHalf',sampler)
        self.assertIn('WriteLightmap',analysis);self.assertIn('GetAssetDependencyHash',analysis)
        for name in ('SilkyGrass','SilkyGrassCustomPlant','SilkyGrassField','SilkyGrassTriangles'):
            s=(sh/(name+'.shader')).read_text();shadow=(sh/(name+'Shadow.cginc')).read_text()
            self.assertIn('#pragma shader_feature_local_vertex _ WG_GROUND_LIGHTMAP',s)
            self.assertIn('bakedLight,bakedView,directScale',s);self.assertIn('unity_OrthoParams.w>.5 ? UNITY_MATRIX_V[2].xyz',s);self.assertIn('o.direct*=directScale',s);self.assertNotIn('GrassLoadGroundLightmap',shadow)
            self.assertNotIn('WG_GROUND_LIGHTMAP',forward_only(s))
        self.assertIn('if(bakedLight.a>.5)probe=bakedLight.rgb*GrassBakedHemisphere', (sh/'GrassLighting.cginc').read_text())
        self.assertIn('bakedLightIndex=geometryId',(sh/'GrassTriangles.cginc').read_text())
        self.assertIn('bakedLightCell=cell',(sh/'GrassField.cginc').read_text())
        self.assertIn('GrassLoadGroundLightmap(bakedLightCell)',(sh/'SilkyGrassField.shader').read_text())
        self.assertIn('index & (width-1u),index >> (uint)firstbithigh(width)',(sh/'GrassLighting.cginc').read_text())
        self.assertIn('return _GroundLightmap.Load(int3(cell,0))',(sh/'GrassLighting.cginc').read_text())
if __name__=='__main__':unittest.main(verbosity=2)

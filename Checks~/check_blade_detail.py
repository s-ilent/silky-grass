"""Numerical reference for local screen-footprint blade detail filtering.
This models a uniformly interpolated cross-blade coordinate; not a GPU render.
"""
import math
import unittest
from pathlib import Path
P=Path(__file__).resolve().parents[1]

def sat(x):
    return min(1,max(0,x))

def smooth(a,b,x):
    t=sat((x-a)/(b-a))
    return t*t*(3-2*t)

def factors(x,footprint,strength=1):
    x=abs(x)
    s=strength*(1-smooth(.125,.5,footprint))
    mid=.0625+(sat(1-x*8)-.0625)*(1-smooth(.0625,.25,footprint))
    lateral=(sat(1-abs(x-.5)*16)-.0625)*(1-smooth(.03125,.0625,footprint))
    edge=smooth(.68,1,x)
    return sat(1-s*(.1*(1-mid)+.075*edge-.035*lateral)),1-.2*s*mid

def legacy(x):
    x=abs(x)
    mid=sat(1-x*8)
    return 1-(.1*(1-mid)+.075*smooth(.68,1,x)),1-.2*mid

def deviation(values):
    m=sum(values)/len(values)
    return math.sqrt(sum((v-m)**2 for v in values)/len(values))

def phase_deviation(width,filtered,channel):
    means=[]
    for phase in range(256):
        p=(phase+.5)/256
        xs=(-1+2*(i+p)/width for i in range(width))
        means.append(sum((factors(x,2/width) if filtered else legacy(x))[channel] for x in xs)/width)
    return deviation(means)

class BladeDetail(unittest.TestCase):
    def test_disabled_unresolved_and_bounds(self):
        for width in (1,2,3,4,6,8,12,16,24,32,48,64,128):
            for i in range(257):
                x=-1+2*i/256
                for strength in (0,.25,.5,1):
                    tint,trans=factors(x,2/width,strength)
                    self.assertTrue(0<=tint<=1 and 0<=trans<=1)
                    self.assertEqual((tint,trans),factors(-x,2/width,strength))
                    if strength==0 or width<=4:
                        self.assertEqual((tint,trans),(1,1))

    def test_narrow_features_preserve_their_mean(self):
        # The paired tents and the central tent each cover 1/16 of the
        # normalized cross-section in the mean, independent of contrast fade.
        for fp in (.001,.03125,.05,.0625,.125,.2,.25):
            mids=[];laterals=[]
            for i in range(8192):
                x=abs(-1+2*(i+.5)/8192)
                mids.append(.0625+(sat(1-x*8)-.0625)*(1-smooth(.0625,.25,fp)))
                laterals.append((sat(1-abs(x-.5)*16)-.0625)*(1-smooth(.03125,.0625,fp)))
            self.assertAlmostEqual(sum(mids)/len(mids),.0625,places=10)
            self.assertAlmostEqual(sum(laterals)/len(laterals),0,places=10)

    def test_subpixel_phase_stability(self):
        for width in (3,4,6,8,10,12):
            for channel in (0,1):
                self.assertLess(phase_deviation(width,True,channel),phase_deviation(width,False,channel))

    def test_closeup_veins_and_transmission(self):
        for x in (.5,-.5):
            self.assertGreater(factors(x,2/64)[0],factors(x+.12,2/64)[0])
        self.assertLess(factors(0,2/64)[1],factors(.5,2/64)[1])

    def test_source_contract(self):
        light=(P/'Shaders/GrassLighting.cginc').read_text()
        helper=light.split('half2 GrassBladeDetailFactors(half2 detail)',1)[1].split('// SG_BAKED_LIGHT_SHARED_BEGIN',1)[0]
        self.assertEqual(helper.count('fwidth('),1)
        self.assertLess(helper.index('fwidth((float)detail.x)'),helper.index('abs(detail.x)'))
        self.assertIn('half transmission=1-.2*strength*midrib;',helper)
        self.assertNotIn('SampleLevel',helper)
        for family in ('SilkyGrass','SilkyGrassField','SilkyGrassTriangles'):
            program=(P/'Shaders'/(family+'Program.cginc')).read_text()
            shader=(P/'Shaders'/(family+'.shader')).read_text()
            self.assertEqual(program.count('GrassBladeDetailFactors(i.bladeDetail)'),1)
            self.assertIn('i.transmission*=detailFactors.y;',program)
            self.assertNotIn('WG_BLADE_DETAIL',shader.split('// SG_SHADOW_PASS_BEGIN',1)[1])

if __name__=='__main__':
    unittest.main(verbosity=2)

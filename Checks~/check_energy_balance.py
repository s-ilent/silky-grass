"""CPU numerical reference for thin-leaf SH and directional lobe budgeting.
Does not compile HLSL, render in Unity or measure GPU cost.
"""
import math
import random
import unittest
from pathlib import Path

P=Path(__file__).resolve().parents[1]

def dot(a,b):
    return sum(x*y for x,y in zip(a,b))

def mix(a,b,w):
    return tuple(x+(y-x)*w for x,y in zip(a,b))

def basis(n):
    x,y,z=n
    return (x,y,z,1,x*y,y*z,z*z,z*x,x*x-y*y)

def balanced_basis(g,n,w,facing,share,tint):
    reflected=1-share
    transmitted=share*tint
    even,odd=reflected+transmitted,reflected-transmitted
    return (*(g[i]*(1-w)*even+n[i]*w*facing*odd for i in range(3)),even,
            *(v*even for v in mix(basis(g)[4:],basis(n)[4:],w)))

def unit(r):
    n=tuple(r.gauss(0,1) for _ in range(3))
    return tuple(x/math.sqrt(dot(n,n)) for x in n)

def direct(g,b,w,facing,wrap,share,spec,phase=1):
    ground=(max(0,g)+wrap)/(1+4*wrap)
    blade=(abs(b)+wrap)/(1+2*wrap)
    front=.5+.5*facing*max(-1,min(1,b*10))
    common=ground*(1-.085714286*spec)
    reserve=1-spec*(.04+.96*(1-abs(b))**5)
    resolved=blade*reserve
    reflect=(1-share)*((1-w)*common+w*resolved*front)
    transmit=share*((1-w)*common+w*resolved*(1-front))*(.35+.65*phase)
    return reflect,transmit,common,resolved

class EnergyBalance(unittest.TestCase):
    def test_sh_matches_explicit_weighted_hemispheres(self):
        r=random.Random(72)
        for _ in range(10000):
            g,n=unit(r),unit(r)
            w,share,tint=r.random(),r.random(),r.random()
            facing=r.uniform(-1,1)
            c=tuple(r.uniform(-4,4) for _ in range(9))
            front,back=dot(c,basis(n)),dot(c,basis(tuple(-x for x in n)))
            visible=(front+back)*.5+facing*(front-back)*.5
            opposite=(front+back)*.5-facing*(front-back)*.5
            expected=(1-w)*(1-share+share*tint)*dot(c,basis(g))+w*((1-share)*visible+share*tint*opposite)
            actual=dot(c,balanced_basis(g,n,w,facing,share,tint))
            self.assertAlmostEqual(expected,actual,places=12)

    def test_sign_lod_and_isotropic_invariance(self):
        r=random.Random(172)
        for _ in range(2000):
            g,n=unit(r),unit(r)
            w,share,facing=r.random(),r.random(),r.uniform(-1,1)
            self.assertEqual(balanced_basis(g,n,w,facing,share,1),
                             balanced_basis(g,tuple(-x for x in n),w,-facing,share,1))
            self.assertEqual(balanced_basis(g,n,0,facing,share,1),basis(g))
            self.assertAlmostEqual(dot((0,0,0,.37,0,0,0,0,0),balanced_basis(g,n,w,facing,share,1)),.37)
            self.assertEqual(dot((0,)*9,balanced_basis(g,n,w,facing,share,1)),0)
            self.assertEqual(balanced_basis(g,n,1,1,0,1),basis(n))
            self.assertEqual(balanced_basis(g,n,1,1,1,1),basis(tuple(-x for x in n)))

    def test_wrap_angular_mean(self):
        for wrap in (0,.1,.35,.75,1):
            self.assertAlmostEqual((.25+wrap)/(1+4*wrap),.25)
            self.assertAlmostEqual((.5+wrap)/(1+2*wrap),.5)

    def test_budget_fresnel_and_view_invariance(self):
        r=random.Random(273)
        for _ in range(10000):
            g,b,facing=r.uniform(-1,1),r.uniform(-1,1),r.uniform(-1,1)
            w,wrap,share,spec,phase=(r.random() for _ in range(5))
            refl,trans,common,resolved=direct(g,b,w,facing,wrap,share,spec,phase)
            self.assertGreaterEqual(min(refl,trans),0)
            self.assertLessEqual(refl+trans,(1-w)*common+w*resolved+1e-12)
            self.assertEqual((refl,trans),direct(g,-b,w,-facing,wrap,share,spec,phase)[:2])
            self.assertGreaterEqual(trans,0)

    def test_full_strength_and_forward_peak(self):
        self.assertEqual(direct(0,1,1,1,0,0,0)[:2],(1,0))
        self.assertEqual(direct(0,-1,1,1,0,1,0)[:2],(0,1))
        self.assertAlmostEqual(direct(0,-1,1,1,0,1,0,0)[1],.35)
        self.assertAlmostEqual(direct(0,-1,1,1,0,1,1)[1],.96)
        self.assertAlmostEqual(sum(direct(1,0,0,0,0,.8,0)[:2]),1)

    def test_source_contract(self):
        light=(P/'Shaders/GrassLighting.cginc').read_text()
        probe=light.split('half3 GrassBalancedSceneProbe(',1)[1].split('float2 GrassBalancedDirect(',1)[0]
        self.assertIn('ground*(1-w)',probe)
        self.assertIn('blade*(w*facing)',probe)
        self.assertIn('lerp(ground.xyzz*ground.yzzx,blade.xyzz*blade.yzzx,w)',probe)
        self.assertEqual(probe.count('dot(unity_SH'),6)
        self.assertNotIn('ShadeSH9(',probe)
        self.assertNotIn('SampleLevel',probe)
        self.assertLess(probe.index('sh=max(0,sh)'),probe.index('LinearToGammaSpace(sh)'))
        self.assertIn('return saturate(_TransmissionStrength);',light)
        self.assertNotIn('return .5*saturate(_TransmissionStrength);',light)
        self.assertIn('float3 probe = GrassBalancedSceneProbe(groundNormal,bladeNormal,detail,facing);',light)
        self.assertIn('float3 probe = max(0, ShadeSH9(half4(groundNormal,1)));',light)
        self.assertIn('if(bakedLight.a>.5)probe=bakedLight.rgb;',light)
        self.assertIn('irradiance = additiveMode ? probe + volume*influence : lerp(probe,volume,influence);',light)
        for family in ('SilkyGrass','SilkyGrassField','SilkyGrassTriangles','SilkyGrassCustomPlant','SilkyGrassAggregate'):
            shader=(P/'Shaders'/(family+'.shader')).read_text()
            program=(P/'Shaders'/(family+'Program.cginc')).read_text()
            self.assertIn('#pragma shader_feature_local _ WG_ENERGY_BALANCED',shader)
            self.assertNotIn('WG_ENERGY_BALANCED',shader.split('// SG_SHADOW_PASS_BEGIN',1)[1])
            self.assertIn('GrassBalancedDirect(',program)
            self.assertIn('o.transmission*=leafDirect.y;',program)
            self.assertIn('GrassTransmissionTint()*i.transmission',program)

if __name__=='__main__':
    unittest.main(verbosity=2)

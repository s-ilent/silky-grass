"""CPU numerical reference for energy-balanced SH and direct lobe budgeting.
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

def balanced_basis(g,n,w):
    x,y,z=g
    q=basis(g)[4:]
    r=basis(n)[4:]
    return (x*(1-w),y*(1-w),z*(1-w),1,*mix(q,r,w))

def unit(r):
    n=tuple(r.gauss(0,1) for _ in range(3))
    return tuple(x/math.sqrt(dot(n,n)) for x in n)

class EnergyBalance(unittest.TestCase):
    def test_sh_basis_matches_three_expansions(self):
        r=random.Random(71)
        for _ in range(10000):
            g,n=unit(r),unit(r)
            w=r.random()
            c=tuple(r.uniform(-4,4) for _ in range(9))
            expected=(1-w)*dot(c,basis(g))+w*.5*(dot(c,basis(n))+dot(c,basis(tuple(-x for x in n))))
            self.assertAlmostEqual(expected,dot(c,balanced_basis(g,n,w)),places=12)

    def test_sign_lod_and_isotropic_invariance(self):
        r=random.Random(172)
        for _ in range(2000):
            g,n=unit(r),unit(r)
            c=tuple(r.uniform(-2,2) for _ in range(9))
            w=r.random()
            self.assertEqual(balanced_basis(g,n,w),balanced_basis(g,tuple(-x for x in n),w))
            self.assertEqual(balanced_basis(g,n,0),basis(g))
            self.assertAlmostEqual(dot((0,0,0,.37,0,0,0,0,0),balanced_basis(g,n,w)),.37)
            self.assertEqual(dot((0,)*9,balanced_basis(g,n,w)),0)
            self.assertAlmostEqual(dot(c,balanced_basis(g,n,1)),.5*(dot(c,basis(n))+dot(c,basis(tuple(-x for x in n)))),places=12)

    def test_wrap_angular_mean(self):
        # Analytic uniform-sphere expectation of the clamped and absolute cosine blend.
        for w in (0,.25,.5,.75,1):
            for wrap in (0,.1,.35,.75,1):
                mean=(1+w)*.25
                result=(mean+wrap)*(1+w)/(1+w+4*wrap)
                self.assertAlmostEqual(result,mean,places=12)

    def test_diffuse_transmission_budget(self):
        for w in (0,.5,1):
            for wrap in (0,.35,1):
                for transmission in (0,.5,1):
                    for spec in (0,.8,1):
                        for ndl in (0,.5,1):
                            share=.5*transmission
                            remaining=1-.085714286*spec
                            diffuse=(ndl+wrap)*(1+w)/(1+w+4*wrap)*(1-share)*remaining
                            self.assertGreaterEqual(diffuse,0)
                            self.assertLessEqual(diffuse+share*remaining,remaining+1e-12)

    def test_source_contract(self):
        light=(P/'Shaders/GrassLighting.cginc').read_text()
        probe=light.split('half3 GrassBalancedSceneProbe(',1)[1].split('float GrassBalancedDiffuse(',1)[0]
        self.assertIn('ground*(1-w)',probe)
        self.assertIn('lerp(ground.xyzz*ground.yzzx,blade.xyzz*blade.yzzx,w)',probe)
        self.assertEqual(probe.count('dot(unity_SH'),6)
        self.assertNotIn('ShadeSH9(',probe)
        self.assertNotIn('SampleLevel',probe)
        self.assertLess(probe.index('sh=max(0,sh)'),probe.index('LinearToGammaSpace(sh)'))
        self.assertIn('float3 probe = GrassBalancedSceneProbe(groundNormal,bladeNormal,detail);',light)
        self.assertIn('float3 probe = max(0, ShadeSH9(half4(groundNormal,1)));',light)
        self.assertIn('if(bakedLight.a>.5)probe=bakedLight.rgb;',light)
        self.assertIn('irradiance = additiveMode ? probe + volume*influence : lerp(probe,volume,influence);',light)

if __name__=='__main__':
    unittest.main(verbosity=2)

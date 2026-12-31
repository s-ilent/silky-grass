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

def directional_albedo(roughness,mu):
    x=(roughness-.4)/.6
    return .039171+x*(-.033732+x*.010745)+.266154*(1-mu)**2/((1+x*(2.537599+x*.690599))*(1+(3.895793+x*.220655)*mu))+.011

def mean_albedo(roughness):
    x=(roughness-.4)/.6
    return .0557573+x*(-.05277748+x*.01621233)+.001

def integrate_ggx(roughness,mu,n=128):
    # NDF importance integration. Sample h ~ D(h)*NoH; reflect
    # the incident vector to v. PDF(v)=D*NoH/(4*LoH).
    # The D term cancels. This is the exact fast visibility function
    # and denominator clamp used by GrassSpecular, not smooth Fresnel.
    a=roughness**2
    a2=a*a
    sin_l=math.sqrt(max(0,1-mu*mu))
    cos_phi=[math.cos((i+.5)*math.pi/n) for i in range(2*n)]
    total=0
    for i in range(n):
        u=(i+.5)/n
        nh=math.sqrt((1-u)/(1+(a2-1)*u))
        sh=math.sqrt(max(0,1-nh*nh))
        for cp in cos_phi:
            lh=mu*nh+sin_l*sh*cp
            nv=2*lh*nh-mu
            if lh<=0 or nv<=0:
                continue
            vis=.5/max(mu*(nv*(1-a)+a)+nv*(mu*(1-a)+a),1e-4)
            fresnel=.04+.96*(1-lh)**5
            total+=4*vis*fresnel*nv*lh/nh
    return total/(2*n*n)

def direct(g,b,w,facing,wrap,share,spec,phase=1,roughness=.6,filtered_cos=None,fade=1):
    ground=(max(0,g)+wrap)/(1+4*wrap)
    blade=(abs(b)+wrap)/(1+2*wrap)
    front=.5+.5*facing*max(-1,min(1,b*10))
    incidence=abs(b if filtered_cos is None else filtered_cos)
    reserve=1-spec*fade*directional_albedo(roughness,incidence)
    common=ground*reserve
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
        self.assertAlmostEqual(direct(0,-1,1,1,0,1,1)[1],1-directional_albedo(.6,1))
        self.assertAlmostEqual(sum(direct(1,0,0,0,0,.8,0)[:2]),1)

    def test_ggx_albedo_reference(self):
        # Coarse repeatable check; dense quadrature results are in the ledger.
        for roughness in (.4,.47,.6,.73,.9,1):
            for mu in (0,.05,.13,.3,.6,.9,1):
                actual=integrate_ggx(roughness,mu)
                estimate=directional_albedo(roughness,mu)
                self.assertLess(abs(estimate-actual),.035)
                self.assertGreaterEqual(estimate+.004,actual)
        for roughness in (.4,.6,.8,1):
            # Midpoint integrate the cosine-weighted incident average.
            n=32
            mean=sum(2*((i+.5)/n)*integrate_ggx(roughness,(i+.5)/n,64) for i in range(n))/n
            self.assertLess(abs(mean_albedo(roughness)-mean),.004)

    def test_filtered_specular_budget_endpoints(self):
        for r in (.4,.6,.8,1):
            self.assertGreater(1-directional_albedo(r,0),.65)
            self.assertLess(mean_albedo(r),.06)
            for mu in (0,.2,.5,1):
                self.assertTrue(0<=directional_albedo(r,mu)<=1)
                self.assertEqual(direct(1,-1,1,1,0,1,1,roughness=r,fade=0)[1],1)
                self.assertAlmostEqual(direct(0,-1,1,1,0,1,1,roughness=r,filtered_cos=mu)[1],
                                       1-directional_albedo(r,mu))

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
        self.assertIn('GrassGGXDirectionalAlbedo(r,abs(dot(n,l)))',light)
        self.assertIn('GrassGGXMeanAlbedo(r)',light)
        self.assertIn('irradiance*=indirectReserve;',light)
        self.assertNotIn('GrassEnergyNonSpecular()',light)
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
            if family!='SilkyGrassAggregate':
                self.assertLess(program.index('o.specular=GrassVegetationSpecular'),program.index('float2 leafDirect=GrassBalancedDirect'))
                self.assertIn('detail,leafFacing,leafReserve.x)',program)
                self.assertIn('surface.a,leafFacing,leafReserve.y',program)
            else:
                self.assertIn('GrassBalancedDirect(ndl,0,0,0,1)',program)

if __name__=='__main__':
    unittest.main(verbosity=2)

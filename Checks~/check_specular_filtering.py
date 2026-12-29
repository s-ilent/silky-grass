"""Scalar reference and source isolation checks; not a raster/GPU benchmark."""
from source_view import read_source
import hashlib, json, math, unittest, random, re
from pathlib import Path
from check_specular import reflect, dot, sat, unit
from plant_variant import forward_only, raw_forward_only
P=Path(__file__).resolve().parents[1]
R=random.Random(731)
def smooth(a,b,x):
    x=sat((x-a)/(b-a));return x*x*(3-2*x)
def face(n,v,l):
    nv=dot(n,v)
    return [-x for x in n] if nv<0 or (nv==0 and dot(n,l)<0) else n
def filtered(v,l,n,g,px,d,mode=1,rough=.48,filtering=1,ao=1,t=1,rootao=.3,bakedao=1,fade=1,legacy_detail=1,plant=False):
    if mode==0:return reflect(v,l,n,rough,legacy_detail,filtering,fade)
    variance=max(1-smooth(1,4,px),smooth(12*.35,32,d))
    nv=dot(n,v);n=face(n,v,l);g=face(g,v,l)
    retain=(1-filtering)+filtering*(1-variance)*smooth(0,.2,abs(nv))
    if mode==2:retain=0
    b=[a+(c-a)*retain for a,c in zip(g,n)]
    inv=1/math.sqrt(max(dot(b,b),1e-8));b=[x*inv for x in b]
    variance=max(variance,.65 if mode==2 else .22) if plant or mode==2 else .22
    occ=(1+(sat(ao)-1)*sat(bakedao))*(1-sat(rootao)*(1-sat(t))**2)
    return reflect(v,l,b,rough,1-variance,filtering,fade if plant or mode==2 else 1)*occ
class Filtering(unittest.TestCase):
    def test_legacy_exact_reference(self):
        for _ in range(1000):
            v,l,n,g=unit(),unit(),unit(),unit();r=R.uniform(.4,1);f=R.random();detail=R.random()
            self.assertEqual(filtered(v,l,n,g,3,5,0,r,f,legacy_detail=detail),reflect(v,l,n,r,detail,f))
    def test_normal_sign_and_finite(self):
        for _ in range(12000):
            v,l,n,g=unit(),unit(),unit(),unit();px=R.uniform(0,10);d=R.uniform(0,48);r=R.uniform(.4,1)
            for mode in (1,):
                a=filtered(v,l,n,g,px,d,mode,r);b=filtered(v,l,[-x for x in n],g,px,d,mode,r)
                self.assertTrue(math.isfinite(a) and a>=0)
                self.assertAlmostEqual(a,b,places=12)
    def test_unresolved_normal_convergence(self):
        v=[.6,.8,0];l=[-.6,.8,0];g=[0,1,0]
        vals=[filtered(v,l,unit(),g,.5,18) for _ in range(1000)]
        self.assertAlmostEqual(max(vals)-min(vals),0,places=12)
    def test_peak_and_occlusion(self):
        n=[0,1,0];v=n;l=n
        self.assertLess(filtered(v,l,n,n,8,0),reflect(v,l,n))
        self.assertAlmostEqual(filtered(v,l,n,n,.5,0),filtered(v,l,n,n,8,0))
        self.assertLess(filtered(v,l,n,n,.5,0,plant=True),filtered(v,l,n,n,8,0,plant=True))
        self.assertAlmostEqual(filtered(v,l,n,n,8,0,ao=.25,t=0),filtered(v,l,n,n,8,0)*.25*.7)
        self.assertEqual(filtered(v,l,n,n,8,0,ao=0),0)
        self.assertEqual(filtered(v,l,n,n,8,0,fade=0,plant=True),0)
        self.assertEqual(filtered(v,l,n,n,8,0,fade=0),filtered(v,l,n,n,8,0))
    def test_grazing_aggregate_sheen(self):
        # Same material, normal, and symmetric grazing incidence. Coherent
        # reflection should survive while geometry remains visible at far LOD.
        theta=math.radians(15);g=[0,1,0];v=[math.cos(theta),math.sin(theta),0];l=[-v[0],v[1],0]
        near=filtered(v,l,g,g,8,0)
        for d in (12,24,36,47):
            x=sat((d-12)/36);fade=1-x*x*(3-2*x)
            self.assertAlmostEqual(filtered(v,l,g,g,.5,d,fade=fade),near)
            self.assertGreater(near,filtered(v,l,g,g,.5,d,fade=fade,plant=True))
        self.assertEqual(filtered(v,[0,-1,0],g,g,.5,36),0)
    def test_resolved_blade_unchanged(self):
        for _ in range(1000):
            v,l,n,g=unit(),unit(),unit(),unit()
            self.assertAlmostEqual(filtered(v,l,n,g,8,0),filtered(v,l,n,g,8,0,plant=True),places=12)
    def test_silhouette_sign_crossing(self):
        v=[0,0,1];l=[0,1,0];g=[0,1,0];eps=1e-5
        def n(z):return [math.sqrt(1-z*z),0,z]
        self.assertLess(abs(filtered(v,l,n(eps),g,8,0)-filtered(v,l,n(-eps),g,8,0)),1e-5)
    def test_source_isolation(self):
        for name,digest in json.loads(read_source((Path(__file__).parent/'specular_preview21_sha256.json'))).items():
            s=read_source((P/'Shaders'/name))
            # Dispatch is placement metadata only. Retain the historic digest of
            # the actual forward program and every other shader property.
            source=s.replace('        [HideInInspector] _FieldDispatch("Field dispatch",Vector)=(0,0,0,0)\n','').replace('        [HideInInspector] _TriDispatch("Triangle dispatch",Vector)=(0,0,0,0)\n','').replace('        [HideInInspector] _TriWindowMap("Triangle window offsets",2D)="black" {}\n','')
            # Strip only the explicitly marked, optional paired-profile additions.
            # The original single-profile forward program remains digest-checked.
            for section in ('PROPERTIES','SHAPE','TINT'):
                source=re.sub(r'^ *// SG_FIELD_PAIR_'+section+r'_BEGIN\n.*?^ *// SG_FIELD_PAIR_'+section+r'_END\n','',source,flags=re.M|re.S)
            source=source.replace('            #pragma shader_feature_local_vertex _ WG_FIELD_PAIR\n','')
            # Ignore only the sparse-address metadata declaration and variant pragma.
            source=source.replace('        [HideInInspector] _FieldTileMap("Sparse tile addresses",2D)="black" {}\n','').replace('        [HideInInspector] _FieldTileShift("Sparse atlas column shift",Float)=0\n','').replace('            #pragma shader_feature_local_vertex _ WG_FIELD_SPARSE\n','')
            # Sparse work dispatch adds only hidden address metadata and a vertex variant.
            source=source.replace('        [HideInInspector] _FieldWork("Sparse work ranges",2D)="black" {}\n','').replace('        [HideInInspector] _FieldWorkGrid("Work camera bin",Vector)=(0,0,0,0)\n','').replace('        [HideInInspector] _FieldWorkInfo("Work dimensions",Vector)=(0,0,0,0)\n','').replace('            #pragma shader_feature_local_vertex _ WG_FIELD_WORK\n','')
            self.assertEqual(hashlib.sha256(forward_only(source).replace("SilkyGrass","WorldGrass").replace("Silky Grass","World Grass").replace("silky-grass","world-grass").replace("SG_","WG_").encode()).hexdigest(),digest,name)
            if name.endswith('.shader'):
                self.assertNotIn('_SpecularModel',s)
                self.assertEqual(s.count('GrassVegetationSpecular('),1)
                self.assertNotIn('GrassVegetationSpecular',read_source((P/'Shaders'/(name[:-7]+'Shadow.cginc'))))
                self.assertEqual(s.count('#pragma shader_feature_local _ WG_SPECULAR'),1)
        lighting=read_source((P/'Shaders/GrassLighting.cginc'))
        self.assertNotIn('_SpecularModel',lighting)
        self.assertIn('max(variance,.22)',lighting)
        self.assertIn('const float roughnessVariance=.22;\n    fade=1;',lighting)
        self.assertNotIn('legacyScreenDetail',lighting)
        self.assertFalse((P/'Editor/GrassSpecularBenchmark.cs').exists())
if __name__=='__main__':unittest.main(verbosity=2)

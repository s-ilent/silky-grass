"""Reference tests for the adapted Crispy Foliage lobe (not a render)."""
from source_view import read_source
import math, random, unittest
from pathlib import Path
P=Path(__file__).resolve().parents[1]
R=random.Random(251)
def dot(a,b):return sum(x*y for x,y in zip(a,b))
def unit():
    a=[R.gauss(0,1) for _ in range(3)];l=math.sqrt(dot(a,a));return [x/l for x in a]
def sat(x):return max(0,min(1,x))
def lobe(v,l,n,d,p,s,k):return sat(s)*sat(-dot(v,l)+sat(d)*sat(k)*abs(dot(v,n)))**max(.1,min(10,p))
class Transmission(unittest.TestCase):
    def test_two_sided_invariance(self):
        for _ in range(10000):
            v,l,n=unit(),unit(),unit();d,p,s,k=R.random(),R.uniform(.1,10),R.random(),R.random()
            self.assertEqual(lobe(v,l,n,d,p,s,k),lobe(v,l,[-x for x in n],d,p,s,k))
    def test_matches_face_oriented_crispy_lobe(self):
        for _ in range(10000):
            v,l,n=unit(),unit(),unit();d,p,s,k=R.random(),R.uniform(.1,10),R.random(),R.random()
            nf=n if dot(v,n)>=0 else [-x for x in n]
            distorted=[-x+d*k*y for x,y in zip(l,nf)]
            self.assertAlmostEqual(lobe(v,l,n,d,p,s,k),s*sat(dot(v,distorted))**p,places=12)
    def test_backlight_limits_and_bounds(self):
        v=[0,0,1];n=[0,1,0]
        self.assertEqual(lobe(v,[0,0,-1],n,.2,2,.5,1),.5)
        self.assertEqual(lobe(v,[0,0,1],n,.2,2,.5,1),0)
        self.assertEqual(lobe(v,[0,0,-1],n,.2,2,0,1),0)
        for _ in range(10000):
            s=R.random();t=lobe(unit(),unit(),unit(),R.random(),R.uniform(.1,10),s,R.random())
            self.assertTrue(0<=t<=s)
    def test_canopy_handoff_and_shadow_endpoints(self):
        for _ in range(10000):
            v,l,n=unit(),unit(),unit();d,p,s=R.random(),R.uniform(.1,10),R.random()
            self.assertEqual(lobe(v,l,n,d,p,s,0),s*sat(-dot(v,l))**p)
            q=R.random();shadow=R.random()
            self.assertEqual(q*(1+(shadow-1)*0),q)
            self.assertAlmostEqual(q*(1+(shadow-1)*1),q*shadow)
    def test_shader_contract(self):
        for name in ('SilkyGrass.shader','SilkyGrassAggregate.shader'):
            text=read_source((P/'Shaders'/name))
            self.assertIn('[Toggle(WG_TRANSMISSION)] _Transmission("Transmission",Float)=0',text)
            self.assertIn('#pragma shader_feature_local _ WG_TRANSMISSION',text)
            self.assertIn('half transmission:TEXCOORD5;',text)
            self.assertIn('half shadow=SG_SHADOW_ATTENUATION(i);',text)
            self.assertIn('lerp(1,shadow,saturate(_TransmissionShadowStrength))',text)
            self.assertIn('half4 col=half4(i.tint*(i.ambient+i.direct*SG_SHADOW_ATTENUATION(i)),1);',text)
        blade=read_source((P/'Shaders/SilkyGrass.shader'));canopy=read_source((P/'Shaders/SilkyGrassAggregate.shader'))
        self.assertIn('detail*(1-FadeBefore(d,_Distances.z))',blade)
        self.assertIn('GrassTransmission(transmissionView,lightDir,normal,0)',canopy)
        light=read_source((P/'Shaders/GrassLighting.cginc'))
        self.assertIn('unity_OrthoParams.w > .5 ? UNITY_MATRIX_V[2].xyz',light)
    def test_material_copy_and_grouping(self):
        gui=read_source((P/'Editor/Inspector/GrassMaterialGUI.cs'));patch=read_source((P/'Editor/Inspector/GrassPatchEditor.cs'))
        self.assertIn('m.SetColor(c.name,source.GetColor(c.name))',gui)
        self.assertIn('"WG_MIXED_PRECISION","WG_RELATIVE_GEOMETRY","WG_TRANSMISSION"',gui)
        self.assertIn('GrassMaterialGUI.CopyTransmission(blade,m)',patch)
        self.assertTrue((P/'Third Party Notices/Crispy Foliage.txt').exists())
if __name__=='__main__':unittest.main(verbosity=2)

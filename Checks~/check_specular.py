from source_view import read_source
from plant_variant import without_plants
"""Independent reference and source checks for 0.26 coverage / reflection (not GPU execution)."""
import math, random, unittest, re, json, hashlib
from pathlib import Path
P=Path(__file__).resolve().parents[1]
R=random.Random(26)
def without_specular(text):
    # Preserve original branch byte-for-byte, including nested transmission blocks.
    text=re.sub(r'^.*\b_Specular\w*\("[^\n]*\n','',text,flags=re.M)
    text=re.sub(r'^[ \t]*#pragma shader_feature_local _ WG_SPECULAR\n','',text,flags=re.M)
    lines=text.splitlines(keepends=True);out=[];i=0
    while i<len(lines):
        if lines[i].strip()!='#if defined(WG_SPECULAR)':out.append(lines[i]);i+=1;continue
        depth=1;keep=False;i+=1
        while i<len(lines) and depth:
            t=lines[i].strip()
            if t.startswith(('#if ','#ifdef ','#ifndef ')):depth+=1
            elif t=='#endif':depth-=1
            elif t=='#else' and depth==1:keep=True;i+=1;continue
            if keep and depth:out.append(lines[i])
            i+=1
    result=''.join(out)
    # New common helper block inserted before an existing comment, with a separating blank line.
    if '// Legacy SH' in result:result=result.replace('\n\n\n// Legacy SH','\n\n// Legacy SH',1)
    return result

def dot(a,b):return sum(x*y for x,y in zip(a,b))
def sat(x):return min(1,max(0,x))
def unit():
    a=[R.gauss(0,1) for _ in range(3)];l=math.sqrt(dot(a,a));return [x/l for x in a]
def reflect(v,l,n,rough=.48,detail=1,filtering=1,fade=1,strength=.8):
    nv=dot(n,v);n=[-x for x in n] if nv<0 or (nv==0 and dot(n,l)<0) else n
    NoV=sat(abs(nv));NoL=sat(dot(n,l));hv=[a+b for a,b in zip(v,l)];inv=1/math.sqrt(max(dot(hv,hv),1e-8));h=[x*inv for x in hv]
    NoH=sat(dot(n,h));VoH=sat(dot(v,h));r=max(.4,min(1,rough));r+=(1-r)*sat(filtering)*(1-sat(detail));a=r*r;a2=a*a
    den=1-NoH*NoH+NoH*NoH*a2;D=a2/(math.pi*den*den);V=.5/max(NoL*(NoV*(1-a)+a)+NoV*(NoL*(1-a)+a),1e-4);F=.04+.96*(1-VoH)**5
    return D*V*F*NoL*sat(strength)*sat(fade)
def fade(d,near=12,far=48):
    x=sat((d-near)/(far-near));return 1-x*x*(3-2*x)
class Specular(unittest.TestCase):
    def test_two_sided_invariant_and_finite(self):
        peak=0
        for _ in range(30000):
            v,l,n=unit(),unit(),unit();r=R.uniform(.4,1);detail=R.random();f=R.random();s=R.random()
            x=reflect(v,l,n,r,detail,1,f,s);y=reflect(v,l,[-a for a in n],r,detail,1,f,s)
            self.assertAlmostEqual(x,y,places=12);self.assertTrue(math.isfinite(x) and 0<=x<40);peak=max(peak,x)
        self.assertGreater(peak,.05)
    def test_opposite_side_and_degenerate_half_vector(self):
        n=[0,1,0];v=[0,1,0];self.assertEqual(reflect(v,[0,-1,0],n),0)
        self.assertEqual(reflect(v,[0,1,0],n,strength=0),0)
        self.assertGreater(reflect(v,[0,1,0],n),0)
        self.assertEqual(reflect(v,[0,1,0],n,fade=0),0)
        self.assertTrue(math.isfinite(reflect([1,0,0],[-1,0,0],n)))
        self.assertEqual(reflect([1,0,0],[0,1,0],n),reflect([1,0,0],[0,1,0],[0,-1,0]))
    def test_peak_filtering_and_fade(self):
        n=[0,1,0];v=n;l=n
        self.assertGreater(reflect(v,l,n,detail=1),reflect(v,l,n,detail=0))
        self.assertEqual(fade(0),1);self.assertEqual(fade(48),0)
        self.assertTrue(all(fade(x)>=fade(x+1) for x in range(60)))
    def test_density_and_budget(self):
        s=read_source((P/'Runtime/Settings/GrassSettings.cs'))
        self.assertIn('DenseDensity=512, DenseWidthMin=.016f, DenseWidthMax=.034f, DenseClumpDensity=.20f',s)
        self.assertIn('density=DenseDensity',s);self.assertIn('widthMin=DenseWidthMin, widthMax=DenseWidthMax',s)
        self.assertAlmostEqual(512*(.016+.034)/2/(128*(.008+.018)/2),7.6923076923)
        self.assertIn('maxBlades=3000000',s)
    def test_shader_contract(self):
        s=read_source((P/'Shaders/SilkyGrass.shader'));l=read_source((P/'Shaders/GrassLighting.cginc'));g=read_source((P/'Editor/Inspector/GrassMaterialGUI.cs'));b=read_source((P/'Editor/Baking/SilkyGrassBaker.cs'));i=read_source((P/'Editor/Inspector/GrassPatchEditor.cs'))
        self.assertIn('half specular:TEXCOORD6',s);self.assertIn('i.tint*lighting+_LightColor0.rgb*i.specular*shadow',s)
        self.assertIn('1-smoothstep(_Distances.x,_Distances.z,d)',s);self.assertIn('clamp(_SpecularRoughness,.4,1)',l)
        self.assertNotIn('WG_SPECULAR',read_source((P/'Shaders/SilkyGrassAggregate.shader')))
        self.assertIn('m.SetFloat("_Specular",1);m.EnableKeyword("WG_SPECULAR")',b)
        self.assertIn('"WG_TRANSMISSION","WG_SPECULAR"',g);self.assertIn('Use dense grass defaults',i)
    def test_disabled_shader_source_matches_v25(self):
        expected=json.loads(read_source((Path(__file__).parent/'shader_025_sha256.json')))
        for name,sha in expected.items():
            data=without_specular(without_plants(read_source((P/'Shaders'/name))))
            self.assertEqual(hashlib.sha256(data.replace("SilkyGrass","WorldGrass").replace("Silky Grass","World Grass").replace("silky-grass","world-grass").replace("SG_","WG_").encode()).hexdigest(),sha,name)
if __name__=='__main__':unittest.main(verbosity=2)

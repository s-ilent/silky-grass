"""Reference tests for the depth-guided screen-space shadow resolve."""
from source_view import read_source
import unittest
from pathlib import Path
from source_view import NAMES, SHADERS, read_shader

def resolve(uv, depth, texel, sample, eye=(0,0,1,1)):
    best=uv; error=abs(depth-sample(uv)); reads=1
    if error>1e-5:
        lo=[eye[i]+texel[i]*.5 for i in range(2)]
        hi=[eye[i]+eye[i+2]-texel[i]*.5 for i in range(2)]
        for offset in [(texel[0],0),(-texel[0],0),(0,texel[1]),(0,-texel[1])]:
            candidate=tuple(max(lo[i],min(hi[i],uv[i]+offset[i])) for i in range(2))
            e=abs(depth-sample(candidate)); reads+=1
            if e<error: best,error=candidate,e
    return best,reads

class ScreenShadows(unittest.TestCase):
    def test_centre_match(self):
        self.assertEqual(resolve((.5,.5),.2,(.1,.1),lambda uv:.200001),((.5,.5),1))
    def test_all_directions_and_reversed_z(self):
        for direction in [(1,0),(-1,0),(0,1),(0,-1)]:
            wanted=tuple(.5+d*.1 for d in direction)
            for rev in (False,True):
                f=lambda v:1-v if rev else v
                self.assertEqual(resolve((.5,.5),f(.2),(.1,.1),lambda uv:f(.2 if uv==wanted else .8)),(wanted,5))
    def test_no_improvement(self):
        self.assertEqual(resolve((.5,.5),.2,(.1,.1),lambda uv:.3),((.5,.5),5))
    def test_eye_boundary(self):
        for eye,uv in [((0,0,.5,1),(.49,.5)),((.5,0,.5,1),(.51,.5))]:
            seen=[]
            resolve(uv,.2,(.02,.02),lambda p:seen.append(p) or .8,eye)
            self.assertEqual(len(seen),5)
            self.assertTrue(all(eye[0]<=p[0]<=eye[0]+eye[2] for p in seen))
    def test_target_border(self):
        seen=[]
        resolve((.01,.99),.2,(.02,.02),lambda p:seen.append(p) or .8)
        self.assertTrue(all(.01<=x<=.99 and .01<=y<=.99 for x,y in seen))
    def test_integration(self):
        helper=read_source((SHADERS/'GrassScreenShadows.cginc'))
        for token in ('defined(SHADOWS_SCREEN)','!defined(UNITY_NO_SCREENSPACE_SHADOWS)','defined(SHADER_API_D3D11)','UNITY_DECLARE_DEPTH_TEXTURE(_CameraDepthTexture)','SAMPLE_DEPTH_TEXTURE_LOD','if(bestError>1e-5)','UNITY_BRANCH','unity_StereoScaleOffset[unity_StereoEyeIndex]','unitySampleShadow(float4(bestUV,0,1))','#define SG_SHADOW_ATTENUATION(i) SHADOW_ATTENUATION(i)','(i).pos.z'):
            self.assertIn(token,helper)
        self.assertEqual(helper.count('GrassCloserShadowDepth(clamp('),4)
        for name in NAMES:
            s=read_source((SHADERS/(name+'.shader')))
            frag=s.split('half4 frag(v2f i):SV_Target',1)[1].split('ENDCG',1)[0]
            self.assertLess(frag.index('UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i)'),frag.index('SG_SHADOW_ATTENUATION(i)'))
            self.assertNotIn('SHADOW_ATTENUATION(i)',frag.replace('SG_SHADOW_ATTENUATION(i)',''))
            self.assertNotIn('GrassScreenShadows',read_shader(SHADERS/(name+'Shadow.cginc')))
        self.assertIn('"GrassScreenShadows.cginc"',read_source((SHADERS.parent/'Editor/Lighting/GrassLightVolumes.cs')))
if __name__=='__main__':unittest.main(verbosity=2)

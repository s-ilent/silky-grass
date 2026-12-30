"""Reference math and integration contracts for optional ground lightmap inheritance."""
from source_view import read_source
import random
import unittest, struct
from pathlib import Path
from plant_variant import forward_only
P=Path(__file__).resolve().parents[1]

def sample(uv,st):return tuple(uv[i]*st[i]+st[i+2] for i in range(2))
def directional(rgb, direction, normal):
    f=max(0,sum((direction[i]-.5)*normal[i] for i in range(3))+.5)/max(direction[3],1e-4)
    return tuple(c*f for c in rgb)
def lighting(probe, baked, lv, enabled, additive, influence):
    base=baked[:3] if baked[3] else probe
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
    def test_inherited_irradiance_is_unmodified(self):
        baked=(4,2,1,2); probe=(1,1,1); lv=(2,3,4)
        self.assertEqual(lighting(probe,baked,lv,False,False,1),((4,2,1),0))
        self.assertEqual(lighting(probe,baked,lv,True,True,1),((6,5,5),0))
        self.assertEqual(lighting(probe,baked,lv,True,False,.5),((3,2.5,2.5),.5))
        self.assertEqual(lighting(probe,baked,lv,True,False,1),(lv,1))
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
    def test_packed_atlas_addresses(self):
        rng=random.Random(482)
        for slot in range(16):
            for uv in [(0,0),(1,1),(.5,.625)]+[(rng.random(),rng.random()) for _ in range(2000)]:
                u,v=(round(x*16383) for x in uv); word=u|(v<<14)|(slot<<28)
                rgba=struct.pack('<I',word)
                # Actual RGBA32 UNorm texture read and HLSL byte reconstruction.
                packed=sum(round((byte/255)*255)<<(8*i) for i,byte in enumerate(rgba))
                self.assertEqual(packed>>28,slot)
                for original,decoded in zip(uv,((packed&16383)/16383,((packed>>14)&16383)/16383)):
                    self.assertLessEqual(abs(original-decoded)*8192,.251)
        for slot in range(33):
            for n in (0,128,255,32768,65535):
                words=(12345,54321,n,slot)
                decoded=tuple(round((x/65535)*65535) for x in words)
                self.assertEqual(decoded,words)
                self.assertEqual(((decoded[2]&255),decoded[2]>>8),(n&255,n>>8))
    def test_directional_mask_halves(self):
        for mask in (0,1,1<<31,0x80000001,0xffffffff):
            low,high=float(mask&65535),float(mask>>16)
            for i in range(32):self.assertEqual(bool((int(low)|(int(high)<<16))&(1<<i)),bool(mask&(1<<i)))
    def test_affine_mapping_guard(self):
        # Model the actual three-point fit and verify every occupied cell. A
        # missing atlas, different atlas, UV seam or mismatched normal is a rejection.
        def fit(points,size):
            if len(points)<3 or any(p[2]==0 or p[2]!=points[0][2] or not p[5] for p in points):return False
            a=points[0];b=max(points,key=lambda p:(p[0]-a[0])**2+(p[1]-a[1])**2)
            dx,dz=b[0]-a[0],b[1]-a[1]
            cross=lambda p:dx*(p[1]-a[1])-dz*(p[0]-a[0])
            c=max(points,key=lambda p:abs(cross(p)));det=cross(c)
            if not det:return False
            ex,ez=c[0]-a[0],c[1]-a[1]
            f32=lambda x:struct.unpack('<f',struct.pack('<f',x))[0]
            for axis,dim in ((3,size[0]),(4,size[1])):
                sx=f32(((b[axis]-a[axis])*ez-(c[axis]-a[axis])*dz)/det)
                sz=f32((dx*(c[axis]-a[axis])-ex*(b[axis]-a[axis]))/det)
                for p in points:
                    pred=f32(f32(f32((p[0]-a[0])*sx)+f32((p[1]-a[1])*sz))+a[axis])
                    if abs(pred-p[axis])*dim>.0625:return False
            return True
        points=[(x,z,1,.125+x*.0002+z*.00004,.25+x*.00001+z*.0001,True) for z in (3,101,2400) for x in (5,34,1800)]
        self.assertTrue(fit(points,(8192,8192)))
        for i,value in ((2,0),(2,2),(3,.95),(5,False)):
            broken=points[:];row=list(broken[4]);row[i]=value;broken[4]=tuple(row)
            self.assertFalse(fit(broken,(8192,8192)))
        self.assertFalse(fit(points[:3],(8192,8192)))
    def test_source_contract(self):
        e=P/'Editor'; sh=P/'Shaders'; sampler=read_source((e/'GrassGroundLightmap.cs'));baker=read_source((e/'SilkyGrassBaker.cs'));field=read_source((e/'GrassSurfaceField.cs'));tri=read_source((e/'GrassTrianglePlacement.cs'));analysis=read_source((e/'GrassSourceAnalysis.cs'))
        for s in (baker,field,tri):
            for snippet in ('.uv2','lightmapScaleOffset','lightmapIndex','bakedLight=lm.Sample' if s==tri else ('lightmap.Sample' if s==field else 'lm.Sample')):
                self.assertIn(snippet,s)
        self.assertIn('if(lightData==null)',baker);self.assertIn('if(light==null)light=new Color[attributes.Length]',field)
        self.assertIn('for(int j=0;j<geometryId;j++)bakedLight.Add(default)',tri)
        self.assertIn('if(!texture)return;',sampler);self.assertIn('TextureFormat.RGBAHalf',sampler)
        for forbidden in ('Graphics.Blit','ReadPixels','GetPixels','RenderTexture.GetTemporary','TextureFormat.RGBAHalf,false,true'):
            self.assertNotIn(forbidden,sampler)
        self.assertIn('material.SetTexture("_GroundLightColor"+i,a.color)',sampler)
        self.assertIn('AssetDatabase.Contains(color)',sampler)
        self.assertIn('TryAffine(plan.width,packedGeometry,packedAttributes,bakedLight,sparse?.LogicalIndex(plan.width))',field)
        self.assertIn('if(!affine.Valid)',field)
        self.assertIn('NeedsWide(reuseLightmapNormals)',field)
        self.assertIn('field.BindLightmap(prototype,textures[5])',baker)
        self.assertIn('atlas.direction?Math.Max(atlas.color.width,atlas.direction.width)',sampler)
        self.assertIn('WriteLightmap',analysis);self.assertIn('GetAssetDependencyHash',analysis)
        for name in ('SilkyGrass','SilkyGrassCustomPlant','SilkyGrassField','SilkyGrassTriangles'):
            s=read_source((sh/(name+'.shader')));shadow=read_source((sh/(name+'Shadow.cginc')))
            self.assertIn('#pragma shader_feature_local_vertex _ WG_GROUND_LIGHTMAP',s)
            self.assertIn('bakedLight,directScale',s);self.assertNotIn('bakedView',s);self.assertIn('o.direct*=directScale',s);self.assertNotIn('GrassLoadGroundLightmap',shadow)
            self.assertNotIn('WG_GROUND_LIGHTMAP',forward_only(s))
        lighting_source=read_source((sh/'GrassLighting.cginc'))
        self.assertIn('if(bakedLight.a>.5)probe=bakedLight.rgb;',lighting_source)
        self.assertNotIn('GrassBakedHemisphere',lighting_source)
        self.assertNotIn('bakedView',lighting_source)
        self.assertIn('bakedLightIndex=geometryId',read_source((sh/'GrassTriangles.cginc')))
        self.assertIn('bakedLightCell=cell',read_source((sh/'GrassField.cginc')))
        self.assertIn('GrassLoadFieldGroundLightmap(bakedLightCell,fieldNormal)',read_source((sh/'SilkyGrassField.shader')))
        self.assertIn('index & (width-1u),index >> (uint)firstbithigh(width)',read_source((sh/'GrassLighting.cginc')))
        self.assertIn('return _GroundLightmap.Load(int3(cell,0))',lighting_source) # legacy assets only
        self.assertIn('GrassResolveLightmapAddress(_GroundLightmap.Load(int3(cell,0)),normalEncoded)',lighting_source)
        self.assertIn('return GrassLoadGroundLightmapAffine(cell,normalEncoded)',lighting_source)
        self.assertIn('SampleLevel(sg_lightmap_linear_clamp_sampler,uv,0)',lighting_source)
        self.assertIn('WG_GROUND_LIGHTMAP_REF32',lighting_source)
if __name__=='__main__':unittest.main(verbosity=2)

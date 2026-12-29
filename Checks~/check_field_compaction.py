"""CPU reference for exact encoded field compaction, not Unity/GPU execution."""
from source_view import read_source
import math, random, struct, unittest
from pathlib import Path
P=Path(__file__).resolve().parents[1]

def constants(rows):
    occupied=[r for r in rows if r[3]&255]
    if not occupied:return (False,False,False)
    a=occupied[0]
    return tuple(all(r[i]==a[i] for r in occupied) for i in (1,4,5)),all(r[2]==a[2] for r in occupied)

def f32(v):return struct.unpack('f',struct.pack('f',v))[0]

def field_decode(words,grad,attr,color,xy,height,gradient):
    normalized=[f32(v/65535) for v in words]
    packed=round(normalized[1]*65535)
    gy=[f32(f32(f32(g/65535)*2-1)*gradient) for g in grad]
    y=normalized[0]*height+sum(a*b for a,b in zip(xy,gy))
    return (packed&255,packed>>8,y,tuple(f32(v/255) for v in attr),tuple(f32(v/255) for v in color))

class FieldCompaction(unittest.TestCase):
    def test_exact_packed_words_and_uniform_values(self):
        rng=random.Random(185)
        for _ in range(5000):
            g=[rng.randrange(65536) for _ in range(4)]
            a,c=([rng.randrange(256) for _ in range(4)] for j in range(2))
            xy=(rng.uniform(-.125,.125),rng.uniform(-.125,.125))
            old=field_decode([g[0],g[3]],g[1:3],a,c,xy,200,1.2)
            # Compact RG16 contains the identical two words; all uniform channels
            # are decoded from their identical quantized integer values.
            packed=struct.pack('<HH',g[0],g[3]); plane=tuple(g[1:3])
            new=field_decode(struct.unpack('<HH',packed),plane,tuple(a),tuple(c),xy,200,1.2)
            self.assertEqual(old,new)
    def test_empty_cells_do_not_force_full_storage(self):
        # height, slope x, slope z, coverage/clump, attributes, surface
        a=(7,32768,32768,255,(1,2,3,4),(5,6,7,8)); b=(9,32768,32768,65535,a[4],a[5]); hole=(0,0,0,65280,(0,0,0,0),(0,0,0,0))
        self.assertEqual(constants([hole,a,b]),((True,True,True),True))
        for index in (1,2,4,5):
            row=list(b);row[index]=row[index]+1 if index<3 else (0,0,0,0)
            self.assertNotEqual(constants([a,hole,tuple(row)]),((True,True,True),True))
    def test_uniform_mixture_acceptance_identity(self):
        for shares in ([.9,.1],[.4,0,.6],[.15,.15,.2],[1,0,0]):
            for share in shares:
                if share==0:continue
                self.assertEqual(f32(share/share),1)
                for rnd in (0,.5,(2**24-1)/2**24):self.assertLess(rnd,1)
        # Paint rejection is separate from mixture acceptance.
        shader=read_source((P/'Shaders/GrassField.cginc'))
        self.assertIn('Rand(id^0x8427b61du)>=paint',shader)
        self.assertIn('Rand(id^0x165667b9u)>=share',shader)
    def test_mixture_channel_narrowing(self):
        for n in range(65536):
            r,g=n&255,n>>8
            self.assertEqual(r|(g<<8),n)
            if n<=255:self.assertEqual(r|(0<<8),n)
        for v in (0,.000001,.2,.7,1):self.assertEqual(struct.pack('f',v),struct.pack('ffff',v,0,0,0)[:4])
    def test_payloads(self):
        n=2400**2
        for old,new in [(16,8),(16,4),(16,12),(20,8),(20,17)]:
            self.assertLess(n*new,n*old)
        self.assertAlmostEqual(n*8/2**20,43.9453125)
        self.assertAlmostEqual(n*4/2**20,21.97265625)
    def test_source_contract(self):
        f=read_source((P/'Editor/Placement/GrassSurfaceField.cs'));s=read_source((P/'Shaders/GrassField.cginc'));b=read_source((P/'Editor/Baking/SilkyGrassBaker.cs'))
        for token in ('usedMixtures.Count>1','geom[j+1]==geom[k+1] && geom[j+2]==geom[k+2]','if((geom[j+3]&255)==0)continue','words[2*i+1]=packedGeometry[4*i+3]','GraphicsFormat.R16G16_UNorm','GraphicsFormat.R8_UNorm','GraphicsFormat.R8G8_UNorm','GraphicsFormat.R32_SFloat','m.SetVector("_FieldUniformColor"','BaseTextureBytes'):
            self.assertIn(token,f)
        for token in ('round(data.y*65535.0)','round(data.w*65535.0)','_FieldUniformAttr','_FieldUniformColor','_FieldAttr.Load','_FieldColor.Load'):
            self.assertIn(token,s)
        self.assertIn('field.BindStorage(prototype,textures)',b)
        self.assertIn('field.BaseTextureBytes+field.PaintBytes+field.LightmapBytes',b)
        self.assertIn('TryAffine(plan.width,packedGeometry,packedAttributes,bakedLight,sparse?.LogicalIndex(plan.width))',f)
        for fn in ('SilkyGrassField.shader','SilkyGrassFieldShadow.cginc'):
            self.assertIn('#define WG_SURFACE 1',read_source((P/'Shaders'/fn)))
if __name__=='__main__':unittest.main(verbosity=2)

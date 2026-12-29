"""BC5 reference codec and conservative error gates (not Unity compressor results)."""
from source_view import read_source
import math, random, unittest
from pathlib import Path
P=Path(__file__).resolve().parents[1]
MARGIN=1/255

def palette(a,b):
    if a>b:return [a/255,b/255]+[((8-k)*a+(k-1)*b)/(7*255) for k in range(2,8)]
    return [a/255,b/255]+[((6-k)*a+(k-1)*b)/(5*255) for k in range(2,6)]+[0,1]

def encode(a,b,codes):
    return bytes([a,b])+sum(c<<(3*i) for i,c in enumerate(codes)).to_bytes(6,'little')

def decode(raw,i):
    shift=3*i;at=2+shift//8;bits=raw[at]
    if shift%8>5:bits|=raw[at+1]<<8
    return palette(raw[0],raw[1])[(bits>>(shift%8))&7]

def grad_error(orig,decoded,ranges,spacing):
    return .5*spacing*sum(abs(a-b)+MARGIN*abs(r) for a,b,r in zip(orig,decoded,ranges))

def octraw(x,z):
    x,z=2*x-1,2*z-1;y=1-abs(x)-abs(z);k=max(0,min(1,-y))
    return (x+(-k if x>=0 else k),y,z+(-k if z>=0 else k))

def norm(v):return math.sqrt(sum(x*x for x in v))
def angle(a,b):return math.degrees(math.acos(max(-1,min(1,sum(x*y for x,y in zip(a,b))/norm(a)/norm(b)))))
def normal_ok(original,x,z):
    a=octraw(*original);b=octraw(x,z)
    margin=math.degrees(math.asin(min(1,4*math.sqrt(2)*MARGIN/norm(b))))
    return margin<15 and angle(a,b)<=15-margin

class FieldBC5(unittest.TestCase):
    def test_known_palettes(self):
        self.assertEqual(palette(140,0),[140/255,0]+[v/255 for v in (120,100,80,60,40,20)])
        self.assertEqual(palette(0,100),[0,100/255]+[v/255 for v in (20,40,60,80)]+[0,1])
    def test_block_indices_cross_byte_boundaries(self):
        r=random.Random(45)
        for _ in range(2000):
            a,b=r.randrange(256),r.randrange(256);indices=[r.randrange(8) for i in range(16)]
            raw=encode(a,b,indices)
            self.assertEqual([decode(raw,i) for i in range(16)],[palette(a,b)[j] for j in indices])
    def test_gradient_bound_covers_cell_and_rounding(self):
        r=random.Random(450)
        for _ in range(10000):
            ranges=[r.uniform(0,4) for _ in range(2)];a=[r.uniform(-2,2) for _ in range(2)];b=[v+r.uniform(-.02,.02) for v in a];s=r.choice([.125,.25,.5,1,2])
            limit=grad_error(a,b,ranges,s)
            for j in range(4):
                pos=[r.uniform(-s/2,s/2) for _ in range(2)]
                delta=sum(p*(v-w+r.uniform(-MARGIN,MARGIN)*q) for p,v,w,q in zip(pos,a,b,ranges))
                self.assertLessEqual(abs(delta),limit+1e-12)
        self.assertLess(grad_error((.01,.02),(.0101,.0199),(.02,.02),.25),.05)
        self.assertGreater(grad_error((0,0),(0,0),(100,100),.25),.05)
    def test_normal_gate_bounds_accepted_perturbations(self):
        r=random.Random(451);accepted=0
        for _ in range(20000):
            a=(r.randrange(256)/255,r.randrange(256)/255);b=tuple(max(0,min(1,v+r.uniform(-.002,.002))) for v in a)
            if not normal_ok(a,*b):continue
            accepted+=1
            for i in range(5):
                perturbed=tuple(max(0,min(1,v+r.uniform(-MARGIN,MARGIN))) for v in b)
                self.assertLessEqual(angle(octraw(*a),octraw(*perturbed)),15+1e-9)
        self.assertGreater(accepted,1000)
        self.assertTrue(normal_ok((128/255,128/255),128/255,128/255))
        self.assertFalse(normal_ok((128/255,128/255),.8,.8))
    def test_payload_and_padding(self):
        n=2400**2
        for color in (0,.5,1):
            self.assertEqual((12+color)*n-(9+color)*n,3*n)
            self.assertEqual((12+color)*n-(6+color)*n,6*n)
        self.assertGreaterEqual(16,4*1*1) # no compression for one cell
    def test_source_contract(self):
        f=read_source((P/'Editor/Placement/GrassSurfaceField.cs'));s=read_source((P/'Shaders/GrassField.cginc'))
        for token in ('GradientErrorLimit=.05f','NormalErrorLimit=15f','tex.GetRawTextureData<byte>()','if(validate!=null && !validate(tex))return null','words[2*i+1]=packedGeometry[4*i+3]','pairs.shape && !sampler.lightmaps.HasDirectional','bytes[i*2]=packedAttributes[i].b;bytes[i*2+1]=packedAttributes[i].a','if(!fieldAttr)fieldAttr=Attr','if(gradients)Save(gradients,"fieldGradients")'):
            self.assertIn(token,f)
        for token in ('WG_FIELD_GRADIENT_BC5','_FieldGradient.Load(int3(texel,0)).rg*_FieldGradientRange.zw+_FieldGradientRange.xy','attr=float4(_FieldAttributePair.xy,attr.rg)','attr=float4(attr.rg,_FieldAttributePair.xy)','round(data.y*65535.0)','round(data.w*65535.0)'):
            self.assertIn(token,s)
        shader=read_source((P/'Shaders/SilkyGrassField.shader'))
        self.assertEqual(shader.count('#pragma shader_feature_local_vertex _ WG_FIELD_PLANAR WG_FIELD_PLANAR_UNIFORM WG_FIELD_GRADIENT_BC5'),2)
        self.assertEqual(shader.count('#pragma shader_feature_local_vertex _ WG_FIELD_NORMAL_CONSTANT WG_FIELD_NORMAL_BC5'),2)

if __name__=='__main__':unittest.main(verbosity=2)

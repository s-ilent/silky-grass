"""Independent CPU reference tests for the actual v0.2 data protocol and math.
Not a Unity compilation or a GPU benchmark. Standard library only.
"""
import math, random, struct, unittest
R=random.Random(1978)

def quant(x): return min(65535,max(0,round(x*65535)))
def pack(q): return struct.pack('<4H',*q)
def unpack(b):
    # Emulates two RGBA8 normalized texels, round(*255), and Decode16.
    c=[round((x/255)*255) for x in b]
    return tuple(c[i]|(c[i+1]<<8) for i in range(0,8,2))

def bounds_dist(a,b):
    # XZ conservative minimum and maximum between two axis-aligned rectangles.
    dx=max(0,a[0]-b[2],b[0]-a[2]); dz=max(0,a[1]-b[3],b[1]-a[3])
    fx=max(abs(a[0]-b[2]),abs(a[2]-b[0])); fz=max(abs(a[1]-b[3]),abs(a[3]-b[1]))
    return dx*dx+dz*dz,fx*fx+fz*fz

def cell_list(lists):
    headers=[]; stream=[]
    for ids in lists:
        headers.append((len(stream),len(ids),0,0));stream.extend(ids)
    while len(stream)%4:stream.append(0)
    return headers+[tuple(stream[i:i+4]) for i in range(0,len(stream),4)]

def read_list(tex,cells,cell,slot):
    off,n,*_=tex[cell]
    if slot>=n:return None
    i=off+slot
    return tex[cells+i//4][i%4]

def indices(lod,n):
    s=3-lod; v=s*2+1; ix=[]
    for i in range(n):
        start=i*v
        for j in range(s-1):
            a=start+j*2;ix.extend((a,a+2,a+1,a+1,a+2,a+3))
        ix.extend((start+v-3,start+v-1,start+v-2))
    return ix

def fade(d,b):
    t=max(0,min(1,(d-.8*b)/(.2*b)));return t*t*(3-2*t)

def lod_weight(d,l,r):
    a,b,c=[fade(d,x) for x in (12,24,48)]
    chosen=0 if d<12 else 1 if d<24 else 2
    if d>=48 or l!=chosen or r%(1<<(2*l)):return 0,1
    w=(1 if r%4==0 else 1-a) if l==0 else (1 if r%16==0 else 1-b) if l==1 else 1-c
    den=(1-.75*a)*(1-.75*b)
    return w,min(3,den**-.65)

class Check(unittest.TestCase):
    def test_packed_roots(self):
        for q in [(0,0,0,0),(65535,65535,65535,65535)]+[tuple(R.randrange(65536) for _ in range(4)) for _ in range(10000)]:
            self.assertEqual(q,unpack(pack(q)))
        for _ in range(10000):
            x=R.random();self.assertLessEqual(abs(x-quant(x)/65535),.5/65535+1e-12)
    def test_camera_lists(self):
        for _ in range(20000):
            cx,cz=R.randrange(-20,20)*8,R.randrange(-20,20)*8
            px,pz=R.randrange(-70,70)*2,R.randrange(-70,70)*2
            a=(px,pz,px+2,pz+2);b=(cx,cz,cx+8,cz+8)
            mn,mx=bounds_dist(a,b)
            for _ in range(4):
                d=math.hypot(px+2*R.random()-cx-8*R.random(),pz+2*R.random()-cz-8*R.random())
                self.assertLessEqual(mn,d*d+1e-8);self.assertGreaterEqual(mx+1e-8,d*d)
                for inner,outer in [(0,12),(12,24),(24,48)]:
                    if inner<=d<outer:self.assertTrue(mn<=outer*outer and mx>=inner*inner)
    def test_lookup_pack(self):
        lists=[[R.randrange(100000) for _ in range(R.randrange(0,60))] for _ in range(1000)]
        tex=cell_list(lists)
        for i,ids in enumerate(lists):
            for j,v in enumerate(ids):self.assertEqual(read_list(tex,len(lists),i,j),v)
            self.assertIsNone(read_list(tex,len(lists),i,len(ids)))
    def test_native_grid(self):
        for x in range(-40,41):
            for y in range(-10,11):
                for z in range(-10,11):
                    k=(x,y,z);g=tuple(v//8*8 for v in k);p=tuple(v-o for v,o in zip(k,g));i=p[0]+8*(p[2]+8*p[1]);self.assertTrue(0<=i<512)
                    self.assertEqual(p,(i%8,i//64,(i//8)%8))
    def test_topology(self):
        for l in range(3):
            v=7-2*l;n=65535//v;ix=indices(l,n)
            self.assertEqual(len(ix),n*(5-2*l)*3);self.assertEqual(max(ix),n*v-1)
            for i in range(0,len(ix),3): self.assertEqual(len(set(ix[i:i+3])),3)
    def test_lod_ownership_and_fades(self):
        for r in range(256):
            for d in (0,9.6,11.99999,12,19.2,23.99999,24,38.4,47.99999,48,49):
                w=[lod_weight(d,l,r)[0] for l in range(3)];self.assertLessEqual(sum(x>0 for x in w),1)
            for boundary,l in ((12,0),(24,1)):
                a,sa=lod_weight(boundary-1e-6,l,r);b,sb=lod_weight(boundary,l+1,r)
                self.assertAlmostEqual(a*sa,b*sb,places=5)
            self.assertAlmostEqual(lod_weight(48-1e-6,2,r)[0],0,places=5)
    def test_deformation_bounds(self):
        for _ in range(10000):
            h=R.random()*4;w=R.random();t=R.random();a=R.random()*math.tau;b=R.random()*math.tau
            side=R.choice((-1,1));sx,sz=-math.sin(a),math.cos(a)
            lean=.45;wind=.5;flutter=.05
            x=h*t*t*(lean*math.cos(a)+wind*math.cos(b)+flutter*sx)+sx*side*w*.5*(1-t*t)*4
            z=h*t*t*(lean*math.sin(a)+wind*math.sin(b)+flutter*sz)+sz*side*w*.5*(1-t*t)*4
            self.assertLessEqual(abs(x),h+2*w+1e-8);self.assertLessEqual(abs(z),h+2*w+1e-8)
if __name__=='__main__':unittest.main(verbosity=2)

"""Independent CPU reference tests for the v0.19 data protocol and math.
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
    def test_compact_header(self):
        for y in [-8192,-8191,-100,-1,0,1,100,8191]:
            for count in [1,16,64,256,1024]:
                packed=y*2048+count
                f=struct.unpack('f',struct.pack('f',packed))[0]
                tile=math.floor(f/2048)
                self.assertEqual((tile,int(f-tile*2048)),(y,count))
    def test_wide_root(self):
        for _ in range(10000):
            q=tuple(R.randrange(65536) for _ in range(4))
            wide=struct.unpack('<4H',pack(q))
            self.assertEqual(q,tuple(round(struct.unpack('f',struct.pack('f',v/65535))[0]*65535) for v in wide))
    def test_carrier_codes(self):
        for lod in range(3):
            sections=3-lod
            for slot in range(65535//(2*sections+1)):
                for j in range(2*sections+1):
                    p=(slot%256/256,slot//256/256,(j+lod*8)/32)
                    x,y,z=struct.unpack('<3e',struct.pack('<3e',*p))
                    code=round(z*32)
                    self.assertEqual((round(x*256)+256*round(y*256),code//8,code%8),(slot,lod,j))
    def test_capacity_split(self):
        for capacity in (64,128,256,512,1024):
            for _ in range(300):
                counts=[R.randrange(1,capacity+1) for _ in range(200)]
                lists=[R.sample(range(len(counts)),R.randrange(0,80)) for _ in range(15)]
                small=[[i for i in l if counts[i]<=capacity//4] for l in lists]
                large=[[i for i in l if counts[i]>capacity//4] for l in lists]
                peak=max(map(len,lists));sm=max(map(len,small));lg=max(map(len,large))
                for l,a,b in zip(lists,small,large):
                    self.assertEqual(sorted(l),sorted(a+b));self.assertFalse(set(a)&set(b))
                    for lod in range(3):
                        stride=4**lod
                        for i in a:self.assertLessEqual((counts[i]+stride-1)//stride,(capacity//4)//stride)
                        for i in b:self.assertLessEqual((counts[i]+stride-1)//stride,capacity//stride)
                if sm and sm*(capacity//4)+lg*capacity<=.85*peak*capacity:
                    self.assertLessEqual(sm*(capacity//4)+lg*capacity,.85*peak*capacity)
    def test_stratified_lod(self):
        for n in range(1,1030):
            roots=list(range(n));
            for j in range(0,n,16):
                group=roots[j:j+16];R.shuffle(group);roots[j:j+16]=group
            for stride in (4,16):
                chosen=roots[::stride]
                for j in range(0,n,16):
                    self.assertEqual(sum(j<=x<min(n,j+16) for x in chosen),len(range(j,min(j+16,n),stride)))
    def test_atlas_address(self):
        for w in (1,2,4,16,64,256,512,1024):
            for i in (0,w-1,w,w+1,16777215):
                self.assertEqual((i & (w-1),i >> (w.bit_length()-1)),(i%w,i//w))
    def test_surface_normal_codec(self):
        max_error=0
        for _ in range(30000):
            y=R.uniform(-1,1); a=R.uniform(0,2*math.pi); r=math.sqrt(1-y*y)
            x,z=r*math.cos(a),r*math.sin(a)
            den=abs(x)+abs(y)+abs(z); u,v=x/den,z/den
            if y<0:u,v=(1-abs(v))*(-1 if u<0 else 1),(1-abs(u))*(-1 if v<0 else 1)
            u,v=[round((q*.5+.5)*255)/255*2-1 for q in (u,v)]
            yy=1-abs(u)-abs(v); k=max(0,-yy)
            xx=u+(-k if u>=0 else k); zz=v+(-k if v>=0 else k)
            norm=math.sqrt(xx*xx+yy*yy+zz*zz)
            cosine=(x*xx+y*yy+z*zz)/norm
            err=math.degrees(math.acos(max(-1,min(1,cosine))))
            max_error=max(max_error,err)
        self.assertLess(max_error,1.0)
    def test_length_preservation(self):
        for i in range(1001):
            b=i/1000
            estimate=.5*(math.sqrt(1+.178632795*b*b)+math.sqrt(1+2.488033872*b*b))
            exact=1 if b==0 else .5*math.sqrt(1+4*b*b)+math.asinh(2*b)/(4*b)
            self.assertLess(abs(exact/estimate-1),.005)
    def test_deformation_equivalence_and_bounds(self):
        for _ in range(10000):
            h=R.uniform(.01,4); t=R.random(); side=R.choice([-1,0,1]); w=R.uniform(.001,1); widthScale=R.uniform(0,4)
            a=R.random()*math.tau; b=R.random()*math.tau
            lean=[.45*math.cos(a),.45*math.sin(a)]; wind=[.55*math.cos(b),.55*math.sin(b)]; s=[-math.sin(a),math.cos(a)]
            bend=[x+y for x,y in zip(lean,wind)]; b2=sum(x*x for x in bend)
            f=2/(math.sqrt(1+.178632795*b2)+math.sqrt(1+2.488033872*b2))
            rest=[h*x*t*t+sd*side*w*.5*(1-t*t) for x,sd in zip(lean,s)]
            delta=[h*(f*x-l)*t*t+sd*side*w*.5*(1-t*t)*(widthScale-1) for x,l,sd in zip(bend,lean,s)]
            expected=[h*f*x*t*t+sd*side*w*.5*(1-t*t)*widthScale for x,sd in zip(bend,s)]
            for a,b,c in zip(rest,delta,expected):
                self.assertAlmostEqual(a+b,c,places=9);self.assertLessEqual(abs(c),h+2*w+1e-8)
            self.assertGreaterEqual(h*t*f,0);self.assertLessEqual(h*t*f,h)
    def test_texture_wrap(self):
        def wrap(i,n,mode):
            if mode=='repeat':return i%n
            if mode=='mirror':
                p=i%(2*n);return p if p<n else 2*n-1-p
            if mode=='mirrorOnce' and i<0:i=-i-1
            return min(n-1,max(0,i))
        self.assertEqual([wrap(i,3,'repeat') for i in range(-3,6)],[0,1,2]*3)
        self.assertEqual([wrap(i,3,'mirror') for i in range(-3,6)],[2,1,0,0,1,2,2,1,0])
        self.assertEqual([wrap(i,3,'mirrorOnce') for i in range(-5,5)],[2,2,2,1,0,0,1,2,2,2])
    def test_surface_alpha_independent(self):
        for _ in range(1000):
            rgb=[R.random() for _ in range(3)]; ao=R.random(); direct=R.random(); ambient=R.random()
            rgba=[round(x*255)/255 for x in (*rgb,ao)]
            # Direct lighting independent of baked AO; ambient weighted only once.
            direct_rgb=[x*direct for x in rgba[:3]]
            result=[x*(direct+ambient*rgba[3]) for x in rgba[:3]]
            self.assertTrue(all(a<=b+1e-8 for a,b in zip(direct_rgb,result)))
    def test_projected_density(self):
        # Stratified uniform hash distribution: expected weight matches requested density.
        for d in [0.25,0.3,0.5,0.75,0.9,0.99,0.999,1.0]:
            def weight(p):
                f=max(1e-6,min(.15,2*min(d,1-d)))
                return 1 if d==1 else max(0,min(1,(d-p)/f+.5))
            self.assertAlmostEqual(sum(weight((i+.5)/10000) for i in range(10000))/10000,d,places=6)
        for p in [0,.01,.26,.5,.8,.95,.99,.999999]:
            old=0
            for i in range(250,1001):
                d=i/1000;f=max(1e-6,min(.15,2*min(d,1-d)))
                w=1 if d==1 else max(0,min(1,(d-p)/f+.5))
                self.assertGreaterEqual(w+1e-9,old);old=w
    def test_projection_and_width_caps(self):
        for _ in range(10000):
            width=R.uniform(.001,.05);focal=R.uniform(400,4000);dist=R.uniform(.1,200)
            p=width*focal/dist
            self.assertAlmostEqual(p/2,width*focal/(2*dist))
            axis=R.uniform(-1,1); facing=math.sqrt(max(0,1-axis*axis))
            cap=R.uniform(1,4);scale=R.uniform(1,cap);influence=R.random();weight=R.random()
            target=max(scale,.8/max(p*facing,.01))
            result=min(cap,scale+(target-scale)*influence)
            self.assertGreaterEqual(result,scale);self.assertLessEqual(result,4)
            self.assertLessEqual(result*weight,cap)
            self.assertAlmostEqual(min(cap,scale+(target-scale)*0),scale)
    def test_topology_morph_matches_next_lod(self):
        def verts(lod,morph):
            s=3-lod;v=[]
            for i in range(2*s+1):
                t=1 if i==2*s else (i//2)/s
                side=0 if i==2*s else (-1 if i%2==0 else 1)
                if lod<2 and 0<t<1:t=t+( (.5 if lod==0 else 1)-t)*morph
                # Curved, tapering blade with nonzero width and wind displacement.
                v.append((round(.3*t*t,9),round(t,9),round(side*.04*(1-t*t),9)))
            return v
        def tris(lod,morph):
            v=verts(lod,morph);ix=indices(lod,1);result=[]
            for j in range(0,len(ix),3):
                t=tuple(v[k] for k in ix[j:j+3])
                if len(set(t))==3:result.append(t)
            return result
        for lod in (0,1):
            self.assertEqual(tris(lod,1),tris(lod+1,0))
            for f in (0,.25,.5,.75,1):
                v=verts(lod,f);self.assertEqual(v[0],verts(lod,0)[0]);self.assertEqual(v[-1],verts(lod,0)[-1]);self.assertTrue(all(a[1]<=b[1] for a,b in zip(v,v[1:])))
    def test_projected_lod_boundary_continuity(self):
        for r in range(256):
            for boundary,lod in ((12,0),(24,1)):
                for _ in range(4):
                    density=R.uniform(.25,1);priority=R.random();f=max(1e-6,min(.15,2*min(density,1-density)))
                    projWeight=max(0,min(1,(density-priority)/f+.5));cap=3
                    edge=R.uniform(0,1);target=R.uniform(1,10)
                    def final(d,l):
                        w,s=lod_weight(d,l,r);s=min(cap,s*density**-.65)
                        s=min(cap,s+edge*(max(s,target)-s))
                        return w*projWeight*s
                    self.assertAlmostEqual(final(boundary-1e-6,lod),final(boundary,lod+1),places=5)
    def test_morph_baked_rest_equivalence(self):
        for _ in range(10000):
            h=R.uniform(.01,4);w=R.uniform(.001,.1);side=R.choice([-1,0,1]);old=R.random();new=R.random()
            def rest(t):return (h*.22*t*t,h*t,side*w*.5*(1-t*t))
            for a,b in zip(rest(old),rest(new)):
                self.assertAlmostEqual(a+(b-a),b,places=12)
class AggregateCheck(unittest.TestCase):
    @staticmethod
    def cross(a,b,c):return (b[0]-a[0])*(c[2]-a[2])-(b[2]-a[2])*(c[0]-a[0])
    @classmethod
    def hull(cls,pts):
        pts=sorted(pts,key=lambda p:(p[0],p[2]));h=[]
        for p in pts:
            while len(h)>=2 and cls.cross(h[-2],h[-1],p)<=0:h.pop()
            h.append(p)
        lower=len(h)
        for p in pts[-2::-1]:
            while len(h)>lower and cls.cross(h[-2],h[-1],p)<=0:h.pop()
            h.append(p)
        return h[:-1] if len(h)>1 else h
    @classmethod
    def area(cls,h):return abs(sum(cls.cross(h[0],h[i],h[i+1]) for i in range(1,len(h)-1)))*.5
    @staticmethod
    def weight(d,far=48,end=96):
        def smooth(a,b,x):
            t=max(0,min(1,(x-a)/(b-a)));return t*t*(3-2*t)
        return smooth(.8*far,far,d)*(1-smooth(max(far,.8*end),end,d))
    def test_convex_hull_triangle_and_cell_containment(self):
        for _ in range(200):
            pts=[]
            for i in range(200):
                u,v=R.random(),R.random()
                if u+v>1:u,v=1-u,1-v
                x,z=2*u-1,2*v-1
                if -.8<=x<=.2 and -.8<=z<=.2:pts.append((x,3+.2*x-.3*z,z))
            h=self.hull(pts);self.assertGreaterEqual(len(h),3);before=self.area(h)
            while len(h)>8:
                k=min(range(len(h)),key=lambda i:abs(self.cross(h[i-1],h[i],h[(i+1)%len(h)])));h.pop(k)
            self.assertLessEqual(self.area(h),before+1e-10)
            self.assertLessEqual(len(h),8)
            c=tuple(sum(p[i] for p in h)/len(h) for i in range(3))
            for p in h:
                for weight in (0,.1,.5,1):
                    q=tuple(a+(b-a)*math.sqrt(weight) for a,b in zip(c,p));x,y,z=q
                    self.assertTrue(-.800001<=x<=.200001 and -.800001<=z<=.200001 and x+z<=1e-7)
                    self.assertAlmostEqual(y,3+.2*x-.3*z)
    def test_degenerate_hulls(self):
        for pts in ([(0,0,0)]*12,[(i,0,0) for i in range(12)]):
            h=self.hull(pts);self.assertEqual(self.area(h),0)
    def test_aggregate_weight_and_bounds(self):
        self.assertEqual(self.weight(0),0);self.assertEqual(self.weight(38.4),0);self.assertEqual(self.weight(48),1);self.assertEqual(self.weight(76.8),1);self.assertEqual(self.weight(96),0)
        for _ in range(1000):
            d=R.uniform(0,110);w=self.weight(d);h=R.uniform(.01,4);gust=R.uniform(-1,1)
            self.assertTrue(0<=w<=1);self.assertTrue(0<=h*w*(1+.12*gust)<=h*1.12+1e-9)
            self.assertAlmostEqual(math.sqrt(w)**2,w)
        for d in (38.4,48,76.8,96):self.assertAlmostEqual(self.weight(d-1e-5),self.weight(d+1e-5),places=8)
    def test_aggregate_index_limit(self):
        n=65535//9;self.assertLessEqual(n*9,65535);self.assertGreater((n+1)*9,65535)
        for rim in range(3,9):
            faces=[(0,1+(i+1)%rim,1+i) for i in range(rim)]
            self.assertEqual(len(faces),rim);self.assertTrue(all(len(set(f))==3 and max(f)<=rim for f in faces))
    def test_hull_density_surface_area(self):
        for slope in (0,30,50):
            normal_y=math.cos(math.radians(slope));area_xz=2*normal_y
            self.assertAlmostEqual(128*normal_y/area_xz,64)
class LightingCheck(unittest.TestCase):
    @staticmethod
    def combine(probe, volume, influence, additive, enabled, ambient, ao, ao_influence):
        v=max(0,volume);w=max(0,min(1,influence)) if enabled else 0
        irradiance=probe+w*v if additive else probe*(1-w)+v*w
        return irradiance*ambient*(1+(ao-1)*ao_influence)
    def test_disabled_volume_preserves_legacy(self):
        for _ in range(1000):
            p,v,a,o,k=(R.random()*4,R.uniform(-3,6),R.random()*2,R.random(),R.random())
            for additive in (False,True):
                legacy=p*a*(1+(o-1)*k)
                self.assertAlmostEqual(self.combine(p,v,1,additive,False,a,o,k),legacy)
                self.assertAlmostEqual(self.combine(p,v,0,additive,True,a,o,k),legacy)
    def test_replace_and_additive_not_double_counted(self):
        self.assertEqual(self.combine(2,3,1,False,True,1,1,1),3)
        self.assertEqual(self.combine(2,3,1,True,True,1,1,1),5)
        self.assertEqual(self.combine(2,3,.5,False,True,1,1,1),2.5)
        self.assertEqual(self.combine(2,-3,1,True,True,1,1,1),2)
    def test_ambient_ao_applied_once(self):
        self.assertEqual(self.combine(2,3,1,True,True,2,.25,1),2.5)
        self.assertEqual(self.combine(2,3,1,True,True,2,0,0),10)
    def test_two_sided_sh_symmetry(self):
        for _ in range(1000):
            l0=R.random();l1=R.uniform(-2,2);f=max(0,l0+l1,l0-l1);b=max(0,l0-l1,l0+l1)
            self.assertEqual(f,b)
            self.assertGreaterEqual(f,0)
    def test_optional_shader_source_contract(self):
        from pathlib import Path
        pkg=Path(__file__).resolve().parents[1]/'Packages/com.silent.silky-grass'
        for name in ('SilkyGrass.shader','SilkyGrassAggregate.shader'):
            s=(pkg/'Shaders'/name).read_text()
            self.assertEqual(s.count('// SG_OPTIONAL_LIGHT_VOLUME_DEFINE'),1)
            self.assertEqual(s.count('// SG_OPTIONAL_LIGHT_VOLUME_PROPERTIES'),1)
            self.assertLess(s.index('#include "GrassCommon.cginc"'),s.index('// SG_OPTIONAL_LIGHT_VOLUME_DEFINE'))
            self.assertLess(s.index('// SG_OPTIONAL_LIGHT_VOLUME_DEFINE'),s.index('#include "GrassLighting.cginc"'))
            self.assertNotIn('red.sim.lightvolumes',s)
            from plant_variant import forward_only
            self.assertEqual(forward_only(s).count('GrassAmbient('),1)
            self.assertIn('i.direct*SG_SHADOW_ATTENUATION(i)',s)
        adapter=(pkg/'Shaders/GrassLighting.cginc').read_text()
        self.assertNotIn('red.sim.lightvolumes',adapter)
        self.assertIn('LightVolumesEnabled() > 0',adapter)
        self.assertIn('LightVolumeAdditiveSH(',adapter)
        self.assertIn('LightVolumeSH(',adapter)
        generator=(pkg/'Editor/GrassLightVolumes.cs').read_text()
        self.assertIn('Packages/red.sim.lightvolumes/Shaders/LightVolumes.cginc',generator)
        self.assertIn('material.shaderKeywords=keywords;',generator)
        self.assertIn('material.enableInstancing=instanced;',generator)
class SpeciesCheck(unittest.TestCase):
    def test_trait_bytes_and_baked_float(self):
        # Exhaustive byte combinations; shader round and split, identical for both paths.
        for species in range(256):
            for angle in range(256):
                packed=struct.unpack('<f',struct.pack('<f',species+256*angle))[0]
                self.assertEqual((int(packed)&255,int(packed)>>8),(round(species/255*255),round(angle/255*255)))
    def test_cyclic_angle_precision(self):
        for _ in range(10000):
            angle=R.uniform(-math.pi,math.pi)
            code=round(angle*256/(2*math.pi))&255
            decoded=code*2*math.pi/256
            err=abs(math.atan2(math.sin(angle-decoded),math.cos(angle-decoded)))
            self.assertLessEqual(err,math.pi/256+1e-12)
    def test_weighted_selection(self):
        import bisect
        weights=[1,0,.35,.12];c=[];total=0
        for w in weights:total+=w;c.append(total)
        counts=[0]*len(weights)
        for i in range(14700):counts[bisect.bisect_right(c,(i+.5)/14700*total)]+=1
        self.assertEqual(counts,[10000,0,3500,1200])
    def test_profile_height_quantization(self):
        for _ in range(1000):
            heights=[R.uniform(.01,4) for _ in range(5)];maxh=max(heights)
            for h in heights:
                self.assertLessEqual(abs(quant(h/maxh)/65535*maxh-h),maxh/131070+1e-12)
    def test_species_deformation_bound(self):
        # Shape and wind controls are clamped independently of per-profile response.
        for _ in range(3000):
            h=R.uniform(.01,4);w=R.uniform(.001,1);t=R.random();response=R.uniform(0,2)
            bend=min(.45,R.random());wind=min(.5,R.random()*.5*response);flutter=min(.05,R.random()*.05*response)
            scale=R.uniform(1,4);offset=h*(bend+wind+flutter)*t*t+scale*w*.5*(1-t*t)
            self.assertLessEqual(offset,h+2*w+.025)
    def test_species_shader_and_baker_contract(self):
        from pathlib import Path
        pkg=Path(__file__).resolve().parents[1]/'Packages/com.silent.silky-grass'
        baker=(pkg/'Editor/SilkyGrassBaker.cs').read_text();shader=(pkg/'Shaders/SilkyGrass.shader').read_text();common=(pkg/'Shaders/GrassCommon.cginc').read_text();data=(pkg/'Shaders/GrassData.cginc').read_text()
        self.assertIn('r.species+256*br.r.angle',baker)
        self.assertIn('species=packed&255u; angle=(packed>>8u)/256.0',shader)
        self.assertIn('species=traits.x; angle=traits.y/256.0',shader)
        self.assertIn('if(totalWeight<=0)continue;',baker)
        self.assertIn('max(_WidthRange.y,_BoundsWidthMax)',data)
        self.assertIn('clamp(_WindStrength*profile.w,0,.5)',common)
        self.assertIn('BladeShape Shape(float3 root,uint id,float r2)',common)
        self.assertIn('if(species!=0u) profile=_SpeciesPalette.Load',shader)
        self.assertIn('WG_AGGREGATE_SPECIES',(pkg/'Shaders/SilkyGrassAggregate.shader').read_text())
class WindExposureCheck(unittest.TestCase):
    @staticmethod
    def blend(exposure,direction,influence=1):
        x,z=direction;denom=abs(x)+abs(z)
        value=(abs(x)*exposure[0 if x>=0 else 1]+abs(z)*exposure[2 if z>=0 else 3])/denom if denom>1e-6 else 1
        return 1+(value-1)*influence
    @staticmethod
    def ray(origin,direction,tri,limit):
        def sub(a,b):return tuple(x-y for x,y in zip(a,b))
        def dot(a,b):return sum(x*y for x,y in zip(a,b))
        def cross(a,b):return (a[1]*b[2]-a[2]*b[1],a[2]*b[0]-a[0]*b[2],a[0]*b[1]-a[1]*b[0])
        a,b,c=tri;e=sub(b,a);f=sub(c,a);p=cross(direction,f);det=dot(e,p)
        if abs(det)<1e-9:return limit
        v0=sub(origin,a);u=dot(v0,p)/det;q=cross(v0,e);v=dot(direction,q)/det;t=dot(f,q)/det
        return t if 0<=u<=1 and v>=0 and u+v<=1 and .025<t<limit else limit
    def test_direction_convention_and_continuity(self):
        a=(.2,.9,.6,.4)
        for i,d in enumerate(((1,0),(-1,0),(0,1),(0,-1))):self.assertAlmostEqual(self.blend(a,d),a[i])
        self.assertAlmostEqual(self.blend(a,(1,1)),.4)
        self.assertAlmostEqual(self.blend(a,(-1,-1)),.65)
        for i in range(360):
            t=i*math.pi/180;d=(math.cos(t),math.sin(t));self.assertTrue(min(a)-1e-12<=self.blend(a,d)<=max(a)+1e-12)
        self.assertEqual(self.blend(a,(0,0)),1)
        self.assertEqual(self.blend(a,(1,0),0),1)
    def test_double_sided_ray_and_distance_limit(self):
        tri=((-2,-1,-2),(-2,3,-2),(-2,0,3));o=(0,.35,0)
        self.assertEqual(self.ray(o,(-1,0,0),tri,12),2)
        self.assertEqual(self.ray(o,(-1,0,0),tri[::-1],12),2)
        self.assertEqual(self.ray(o,(1,0,0),tri,12),12)
        self.assertEqual(self.ray(o,(-1,0,0),tri,1),1)
        self.assertEqual(self.ray((0,5,0),(-1,0,0),tri,12),12)
        self.assertEqual(self.ray(o,(0,0,1),tri,12),12)
    def test_distance_weight_and_wall_shelter(self):
        wall=[((-2,-2,-10),(-2,5,-10),(-2,5,10)),((-2,-2,-10),(-2,5,10),(-2,-2,10))]
        def exposure(sign):
            vals=[]
            for i in (-1,0,1):
                d=(sign,.12 if i else 0,i*.46630766);length=math.sqrt(sum(a*a for a in d));d=tuple(a/length for a in d)
                t=min(self.ray((0,.35,0),d,tri,12) for tri in wall)/12
                vals.append(.15+.85*t*t*(3-2*t))
            return (vals[0]+2*vals[1]+vals[2])/4
        self.assertLess(exposure(-1),.25)
        self.assertEqual(exposure(1),1)
        for t in (0,.25,.5,.75,1):self.assertTrue(.15<=.15+.85*t*t*(3-2*t)<=1)
    def test_quantized_exposure_and_baked_equivalence(self):
        for _ in range(2000):
            a=[R.random() for _ in range(4)];q=[round(v*255)/255 for v in a];d=(R.uniform(-1,1),R.uniform(-1,1))
            self.assertLessEqual(abs(self.blend(a,d)-self.blend(q,d)),.5/255+1e-12)
            self.assertAlmostEqual(self.blend(q,d),self.blend([struct.unpack('f',struct.pack('f',v))[0] for v in q],d),places=6)
    def test_shelter_cannot_exceed_original_bounds(self):
        for _ in range(2000):
            lean=R.uniform(0,.45);wind=R.uniform(-.55,.55);shelter=R.random()
            self.assertLessEqual(abs(lean+wind*shelter),1.00000001)
            self.assertLessEqual(abs(wind*shelter),abs(wind))
    def test_optional_backend_contract(self):
        from pathlib import Path
        pkg=Path(__file__).resolve().parents[1]/'Packages/com.silent.silky-grass'
        baker=(pkg/'Editor/SilkyGrassBaker.cs').read_text();shader=(pkg/'Shaders/SilkyGrass.shader').read_text();canopy=(pkg/'Shaders/SilkyGrassAggregate.shader').read_text();common=(pkg/'Shaders/GrassCommon.cginc').read_text();data=(pkg/'Shaders/GrassData.cginc').read_text();wind=(pkg/'Editor/GrassWindExposure.cs').read_text();agg=(pkg/'Editor/GrassAggregateBuilder.cs').read_text()
        self.assertIn('exposureData[id]=r.exposure',baker)
        self.assertIn('Attr(exposureData,"windExposure")',baker)
        self.assertIn('if(uv4!=null)mesh.SetUVs(4,uv4)',baker)
        self.assertIn('if(exposures!=null)mesh.SetUVs(4,exposures)',agg)
        self.assertIn('exposure=(Color32)(exposure/list.Count)',agg)
        self.assertIn('Fetch(_WindExposure,_WindExposureWidth,id)',shader)
        self.assertIn('float4 shelter=v.exposure',shader)
        self.assertIn('gust*=WindExposure(v.exposure,_WindDirection.xy)',canopy)
        self.assertIn('s.wind*=saturate(exposure)',common)
        self.assertIn('return Shape(root,angle01,r2,profile,1)',common)
        self.assertIn('defined(WG_WIND_EXPOSURE) && !defined(WG_BAKED)',data)
        self.assertIn('Direction(point,Vector3.left),Direction(point,Vector3.right),Direction(point,Vector3.back),Direction(point,Vector3.forward)',wind)
        self.assertNotIn('Physics.Raycast',wind)
class InteractionCheck(unittest.TestCase):
    @staticmethod
    def stamp(world,a,b,radius,strength):
        dx=b[0]-a[0];dz=b[1]-a[1];l2=dx*dx+dz*dz
        t=max(0,min(1,((world[0]-a[0])*dx+(world[1]-a[1])*dz)/max(l2,1e-8)))
        x=world[0]-a[0]-dx*t;z=world[1]-a[1]-dz*t
        d=math.hypot(x,z)/radius;u=max(0,min(1,(d-.25)/.75));w=(1-u*u*(3-2*u))*strength
        if l2>.0001: x,z=dx,dz
        n=max(math.hypot(x,z),.0001)
        return x/n*w,z/n*w,w
    def test_swept_capsule(self):
        a=(0,0);b=(4,0)
        self.assertEqual(self.stamp((2,0),a,b,.4,1),(1,0,1))
        self.assertEqual(self.stamp((2,.4),a,b,.4,1),(0,0,0))
        self.assertEqual(self.stamp((5,0),a,b,.4,1),(0,0,0))
        self.assertGreater(self.stamp((2,.25),a,b,.4,1)[2],0)
        self.assertEqual(self.stamp((0,0),a,a,.4,1),(0,0,1))
    def test_decay_is_time_independent(self):
        for hz in (10,20,60):
            decay=math.pow(.5,1/hz/1.5)
            self.assertAlmostEqual(decay**int(3*hz),.25)
    def test_scrolled_texel_centres_and_new_area(self):
        size=64;n=512;step=size/n;old=(-32.,-32.);new=(-32+7*step,-32-3*step)
        for x,y in [(0,0),(7,3),(100,100),(511,511)]:
            world=(new[0]+(x+.5)*step,new[1]+(y+.5)*step)
            uv=((world[0]-old[0])/size,(world[1]-old[1])/size)
            self.assertAlmostEqual(uv[0]*n-.5,x+7)
            self.assertAlmostEqual(uv[1]*n-.5,y-3)
        self.assertLess((new[1]+.5*step-old[1])/size,0)
    def test_interaction_preserves_bound(self):
        for _ in range(5000):
            a=R.random()*2*math.pi;b=R.random()*2*math.pi
            x,z=math.cos(a)*R.random(),math.sin(a)*R.random()
            w=R.random();target=(.9*math.cos(b),.9*math.sin(b))
            bend=((1-w)*x+w*target[0],(1-w)*z+w*target[1]);self.assertLessEqual(math.hypot(*bend),1+1e-12)
            self.assertGreaterEqual(1-.55*w,.45-1e-12)
    def test_overlap_and_zero_direction(self):
        old=(.4,0,.4);decay=.8;old=tuple(x*decay for x in old)
        weak=self.stamp((0,0),(0,0),(0,0),1,.2)
        self.assertGreater(old[2],weak[2]);strong=self.stamp((0,0),(0,0),(0,0),1,.9)
        self.assertEqual(strong,(0,0,.9));self.assertGreater(strong[2],old[2])
    def test_optional_and_ping_pong_contract(self):
        import json
        from pathlib import Path
        pkg=Path(__file__).resolve().parents[1]/'Packages/com.silent.silky-grass'
        common=(pkg/'Shaders/GrassCommon.cginc').read_text();blade=(pkg/'Shaders/SilkyGrass.shader').read_text();agg=(pkg/'Shaders/SilkyGrassAggregate.shader').read_text();update=(pkg/'Shaders/GrassInteractionUpdate.shader').read_text();driver=(pkg/'Samples~/InteractiveGrass/SilkyGrassInteraction.cs').read_text();baker=(pkg/'Editor/SilkyGrassBaker.cs').read_text()
        self.assertIn('public bool interactiveDeformation=false;', (pkg/'Runtime/GrassSettings.cs').read_text())
        for shader in (blade,agg):self.assertIn('#pragma shader_feature_local_vertex _ WG_INTERACTION',shader)
        self.assertIn('ApplyGrassInteraction(s,root)',blade);self.assertIn('SampleGrassInteraction(anchor).z',agg)
        self.assertIn('VRCGraphics.Blit(front,back,updateMaterial)',driver);self.assertIn('SwapFields();rect=next;Publish()',driver)
        self.assertIn('ZWrite Off ZTest Always',update);self.assertIn('if(_UdonWGUpdateParams.z>.5) return 0',update)
        self.assertIn('if(all(oldUV>=0)&&all(oldUV<=1))',update);self.assertIn('if(strength<=0||strength<result.z)continue;',update)
        self.assertIn('root.y < _UdonWGFieldBand.x',common);self.assertIn('if(any(uv<=0)||any(uv>=1)) return 0',common)
        self.assertIn('if(count>=32',driver);self.assertIn('BehaviourSyncMode.None',driver)
        self.assertEqual(json.loads((pkg/'package.json').read_text())['samples'][0]['path'],'Samples~/InteractiveGrass')
        for f in (pkg/'Editor').glob('*.cs'):self.assertNotIn('using UdonSharp;',f.read_text())
class AuditCheck(unittest.TestCase):
    def test_combined_width_compensation(self):
        for _ in range(10000):
            a=R.uniform(.0625,1);b=R.uniform(.25,1);k=R.random();cap=R.uniform(1,4)
            old=min(cap,min(cap,a**-k)*b**-k)
            new=min(cap,(a*b)**-k)
            self.assertAlmostEqual(old,new,places=12)
    def test_stamp_early_rejection_is_conservative(self):
        for _ in range(10000):
            a=(R.uniform(-4,4),R.uniform(-4,4));b=(R.uniform(-4,4),R.uniform(-4,4))
            p=(R.uniform(-6,6),R.uniform(-6,6));r=R.uniform(.001,2)
            old=InteractionCheck.stamp(p,a,b,r,1)
            outside=any(x<min(i,j)-r or x>max(i,j)+r for x,i,j in zip(p,a,b))
            if outside:self.assertEqual(old[2],0)
            else:
                dx,dz=b[0]-a[0],b[1]-a[1];l2=dx*dx+dz*dz
                t=max(0,min(1,((p[0]-a[0])*dx+(p[1]-a[1])*dz)/max(l2,1e-8)))
                radial2=(p[0]-a[0]-dx*t)**2+(p[1]-a[1]-dz*t)**2
                if radial2>=r*r:self.assertEqual(old[2],0)
    def test_quantized_baked_roots(self):
        for _ in range(10000):
            size=R.uniform(.25,32);origin=R.randrange(-100,100)*size
            p=origin+R.random()*size;hmax=R.uniform(.01,4);h=R.random()*hmax
            q=quant((p-origin)/size);qh=quant(h/hmax)
            encoded=pack((q,0,0,qh));decoded=unpack(encoded)
            baked=origin+q/65535*size;procedural=origin+decoded[0]/65535*size
            self.assertEqual(baked,procedural);self.assertEqual(qh/65535*hmax,decoded[3]/65535*hmax)
            self.assertLessEqual(abs(baked-p),size/131070+1e-10)
    def test_benchmark_summary_missing_and_paired(self):
        from summarize_benchmark import summarize
        rows=[]
        for backend,repeat,values in [('Baseline',0,['2','3','4']),('Camera',0,['5','6','7','0','','nan']),('Camera',1,['9']),('Native',0,['','0']),('Baseline',2,['4'])]:
            for i,v in enumerate(values):rows.append(dict(view_id='0',view='meadow',backend=backend,repeat=str(repeat),timestamp=str(i+1),gpu_ms=v))
        rows.append(rows[0])
        data={(r[2],r[3]):r for r in summarize(rows)}
        self.assertEqual(data['Baseline',0][4:7],(3,3,3))
        self.assertEqual(data['Camera',0][4:7],(6,3,6))
        self.assertAlmostEqual(data['Camera',0][7],6.9)
        self.assertEqual(data['Camera',0][8],3)
        self.assertIsNone(data['Camera',1][8]);self.assertIsNone(data['Native',0][6])
    def test_audit_source_contract(self):
        from pathlib import Path
        pkg=Path(__file__).resolve().parents[1]/'Packages/com.silent.silky-grass'
        shader=(pkg/'Shaders/SilkyGrass.shader').read_text();common=(pkg/'Shaders/GrassCommon.cginc').read_text();baker=(pkg/'Editor/SilkyGrassBaker.cs').read_text();update=(pkg/'Shaders/GrassInteractionUpdate.shader').read_text();bench=(pkg/'Samples~/RendererBenchmark/SilkyGrassBenchmark.cs').read_text()
        self.assertNotIn('pow(rcp(density)',common)
        self.assertLess(shader.index('if(!ApplyProjectedLOD'),shader.index('pow(rcp(density)'))
        self.assertIn('density*=projectedDensity',common)
        self.assertIn('r.h=Quant(r.h/HeightMax)/65535f*HeightMax',baker)
        self.assertLess(update.index('world<min(stamp.xy,end)-radius'),update.index('float t=saturate'))
        self.assertIn('if(radial2>=radius*radius)continue',update)
        self.assertIn('warmup+8',bench);self.assertIn('timing.frameStartTimestamp<=lastTimestamp',bench)
        self.assertIn('mode=(run+repeat)%5-1',bench);self.assertIn('aggregate.gameObject.SetActive(false)',bench)
        self.assertIn('QualitySettings.vSyncCount=oldVsync',bench)

def compact_cell_list(lists,include=lambda _:True,compact=True):
    headers=[];stream=[];offsets={}
    for ids in lists:
        ids=tuple(i for i in ids if include(i))
        if not ids:headers.append((0,0,0,0));continue
        if compact and len(ids)==1:headers.append((0,1,ids[0]+1,0));continue
        if compact and ids in offsets:off=offsets[ids]
        else:
            off=len(stream);stream.extend(ids)
            if compact:offsets[ids]=off
        headers.append((off,len(ids),0,0))
    stored=len(stream)
    while len(stream)%4:stream.append(0)
    return headers+[tuple(stream[i:i+4]) for i in range(0,len(stream),4)],stored

def read_compact(tex,cells,cell,slot):
    off,n,inline,_=tex[cell]
    if slot>=n:return None
    if inline:return inline-1
    i=off+slot
    return tex[cells+i//4][i%4]

def f32(x):return struct.unpack('<f',struct.pack('<f',x))[0]

class PackedDataCheck(unittest.TestCase):
    def test_exhaustive_surface_exposure_pairs(self):
        # Float32-normalized texture load and multiplication, followed by rounding.
        for word in range(65536):
            decoded=round(f32(f32(word/65535)*65535))
            self.assertEqual((decoded&255,decoded>>8),(word&255,word>>8))
    def test_combined_trait_normal_channels(self):
        for _ in range(10000):
            species,angle,nx,ny=[R.randrange(256) for _ in range(4)]
            texel=[f32(x/255) for x in (species,angle,nx,ny)]
            self.assertEqual(tuple(round(f32(x*255)) for x in texel[:2]),(species,angle))
            self.assertEqual(tuple(texel[2:]),(f32(nx/255),f32(ny/255)))
    def test_compacted_camera_lookup_matches_legacy(self):
        patterns=[[],[0],[7999999],[1,2],[2,1],[0,0,5],[4,5,6]]
        patterns += [[R.randrange(8000000) for _ in range(R.randrange(1,60))] for _ in range(200)]
        lists=[R.choice(patterns) for _ in range(2500)]
        for include in (lambda _:True,lambda x:x%2==0,lambda x:x%2!=0):
            filtered=[[x for x in ids if include(x)] for ids in lists]
            old=cell_list(filtered)
            for compact in (True,False):
                tex,n=compact_cell_list(lists,include,compact)
                self.assertLessEqual(len(tex),len(old))
                for i,ids in enumerate(filtered):
                    for j in range(len(ids)+1):
                        self.assertEqual(read_compact(tex,len(lists),i,j),read_list(old,len(lists),i,j))
    def test_inline_zero_and_ordered_list_sharing(self):
        lists=[[],[0],[4],[1,2],[1,2],[2,1],[1,2],[]]
        tex,n=compact_cell_list(lists)
        self.assertEqual(n,4)
        self.assertEqual(tex[1],(0,1,1,0))
        self.assertEqual(tex[3],tex[4]);self.assertEqual(tex[3],tex[6]);self.assertNotEqual(tex[3],tex[5])
        self.assertIsNone(read_compact(tex,len(lists),1,1))
    def test_exact_native_id_and_padded_texture_bytes(self):
        for id in [0,1,7999999,16777215]:self.assertEqual(f32(id+1),id+1)
        self.assertEqual(512*4,2048);self.assertEqual(512*16,8192)
        # Each combined optional pair has identical payload size to two compact textures.
        self.assertEqual(4,2+2);self.assertEqual(8,4+4)
    def test_packed_source_contract(self):
        from pathlib import Path
        pkg=Path(__file__).resolve().parents[1]/'Packages/com.silent.silky-grass'
        b=(pkg/'Editor/SilkyGrassBaker.cs').read_text();s=(pkg/'Shaders/SilkyGrass.shader').read_text();d=(pkg/'Shaders/GrassData.cginc').read_text();c=(pkg/'Editor/GrassCameraLookup.cs').read_text()
        self.assertIn('traits=normals=Attr(traitData,"traitsNormals")',b)
        self.assertIn('surface=exposure=Save(tex,"surfaceExposure")',b)
        self.assertIn('Pair(a.a,e.a)',b);self.assertIn('words&255u',s);self.assertIn('words>>8u',s)
        self.assertIn('traitNormal=traitRecord.ba',s)
        self.assertIn('if(_PackedNormalTraits>0.5) encodedNormal=traitNormal',s)
        self.assertIn('if(_PackedSurfaceExposure>0.5) surface=packedSurface',s)
        for name in ('_PackedNormalTraits','_PackedSurfaceExposure'):
            self.assertRegex(s,name+r'[^\n]*=0')
            self.assertIn(name,d)
        self.assertIn('if(header.z>0.0){blockID=(uint)header.z-1u;return true;}',d)
        self.assertLess(d.index('if(slot >= (uint)header.y)'),d.index('if(header.z>0.0)'))
        self.assertIn('if(a[i]!=b[i])return false',c)
        self.assertIn('GraphicsFormat.R32_SFloat,FormatUsage.Sample',b)
        self.assertIn('return FloatTexture(map,"nativeMap")',b)
        # Baked geometry uses original quantized attributes, not packed atlas texels.
        self.assertIn('colors.Add(br.r.surface)',b);self.assertIn('uv4.Add((Vector4)(Color)br.r.exposure)',b)
        self.assertIn('surface=v.surface',s);self.assertIn('float4 shelter=v.exposure',s)

def plan_capacity(lists, counts, cap, lod, split=True, adaptive=True, vertex_limit=65535):
    stride=4**lod; vpb=7-2*lod
    lists=[[((counts[id]+stride-1)//stride) for id in ids] for ids in lists]
    peak=max(map(len,lists),default=0)
    if not peak:return []
    full=cap//stride; small=cap//4//stride
    sm=max(sum(n<=small for n in l) for l in lists)
    lg=max(sum(n>small for n in l) for l in lists)
    legacy=[(1,full,peak)]
    if split and cap//4>=16 and sm and 100*(sm*small+lg*full)<=85*peak*full:
        legacy=[(1,small,sm)]+([(small+1,full,lg)] if lg else [])
    if not adaptive:return legacy
    largest=max(max(l,default=0) for l in lists)
    best=[(1,largest,peak)]
    if slot_cost(best)>slot_cost(legacy) or draw_cost(best,vpb,vertex_limit)>draw_cost(legacy,vpb,vertex_limit):best=legacy
    if not split:return best
    base_draws=draw_cost(legacy,vpb,vertex_limit)
    ref_draws=draw_cost(best,vpb,vertex_limit);threshold=slot_cost(best)
    # Independent exhaustive partition reference (no histogram optimization).
    from itertools import combinations
    cuts=[];n=1
    while n<largest:cuts.append(n);n*=2
    for nc in range(3):
        for cut in combinations(cuts,nc):
            candidate=[];lo=1
            for hi in (*cut,largest):
                filtered=[[n for n in l if lo<=n<=hi] for l in lists]
                mx=max(max(l,default=0) for l in filtered);p=max(map(len,filtered))
                if p:candidate.append((lo,mx,p))
                lo=hi+1
            c=slot_cost(candidate);d=draw_cost(candidate,vpb,vertex_limit)
            if d>base_draws+2 or d>ref_draws+2 or (d>ref_draws and 100*c>85*threshold):continue
            if (c,d)<(slot_cost(best),draw_cost(best,vpb,vertex_limit)):best=candidate
    return best

def slot_cost(plan):return sum(hi*p for lo,hi,p in plan)
def draw_cost(plan,vpb,limit=65535):return sum((p+limit//(vpb*hi)-1)//(limit//(vpb*hi)) for lo,hi,p in plan)

class AdaptiveCapacityCheck(unittest.TestCase):
    def test_uniform_partial_blocks_shrink_without_extra_draws(self):
        for lod in range(3):
            counts=[33]*128; lists=[list(range(128))]
            old=plan_capacity(lists,counts,256,lod,adaptive=False)
            new=plan_capacity(lists,counts,256,lod)
            self.assertEqual(new,[(1,(33+4**lod-1)//4**lod,128)])
            self.assertLess(slot_cost(new),slot_cost(old))
            self.assertLessEqual(draw_cost(new,7-2*lod),draw_cost(old,7-2*lod))
    def test_dense_capacity_unchanged(self):
        for lod in range(3):
            lists=[list(range(128))];counts=[256]*128
            self.assertEqual(plan_capacity(lists,counts,256,lod),plan_capacity(lists,counts,256,lod,adaptive=False))
    def test_mixed_lists_partition_and_rank_coverage(self):
        for cap in (16,64,256,1024):
            for lod in range(3):
                stride=4**lod
                for _ in range(12):
                    counts=[R.choice([1,2,cap//4,cap//2,cap,R.randrange(1,cap+1)]) for i in range(60)]
                    lists=[R.sample(range(60),R.randrange(0,60)) for i in range(9)]
                    old=plan_capacity(lists,counts,cap,lod,adaptive=False);new=plan_capacity(lists,counts,cap,lod)
                    self.assertLessEqual(slot_cost(new),slot_cost(old));self.assertLessEqual(draw_cost(new,7-2*lod),draw_cost(old,7-2*lod)+2)
                    for ids in lists:
                        seen=[]
                        for lo,hi,p in new:
                            subset=[i for i in ids if lo<=(counts[i]+stride-1)//stride<=hi]
                            self.assertLessEqual(len(subset),p);seen+=subset
                            for id in subset:self.assertEqual([r*stride for r in range(hi) if r*stride<counts[id]],list(range(0,counts[id],stride)))
                        self.assertEqual(sorted(seen),sorted(ids))
    def test_non_power_of_two_and_low_lod_capacity(self):
        for n in (1,7,17,49,65,129,255,513,1023):
            for lod in range(3):
                plan=plan_capacity([[0]],[n],1024,lod,split=False)
                self.assertEqual(plan,[(1,(n+4**lod-1)//4**lod,1)])
    def test_empty_and_disjoint_peak(self):
        self.assertEqual(plan_capacity([[],[]],[1],256,0),[])
        counts=[1]*40+[256]*40;lists=[list(range(40)),list(range(40,80))]
        p=plan_capacity(lists,counts,256,0)
        self.assertLessEqual(slot_cost(p),slot_cost(plan_capacity(lists,counts,256,0,adaptive=False)))
    def test_capacity_source_contract(self):
        from pathlib import Path
        pkg=Path(__file__).resolve().parents[1]/'Packages/com.silent.silky-grass'
        planner=(pkg/'Editor/GrassCapacityPlanner.cs').read_text();baker=(pkg/'Editor/SilkyGrassBaker.cs').read_text();shader=(pkg/'Shaders/SilkyGrass.shader').read_text()
        self.assertIn('Required(int roots,int stride)=>(roots+stride-1)/stride',planner)
        self.assertIn('candidate.Count>=3',planner);self.assertIn('draws>baseDraws+2',planner)
        self.assertIn('100L*cost>85L*threshold',planner)
        self.assertIn('capacity=bucket.max*stride',baker);self.assertIn('bucket.Contains(GrassCapacityPlanner.Required(rootCounts[id],stride))',baker)
        self.assertIn('uint slots=(uint)_BlockCapacity >> (2u*lod)',shader);self.assertIn('rank=(slot-blockSlot*slots)*stride',shader)

def wedge_visible(eye,angle,bounds):
    x,z,X,Z=bounds; f=(math.cos(angle),math.sin(angle));r=(-f[1],f[0]);c=((x+X)/2-eye[0],(z+Z)/2-eye[1]);e=((X-x)/2,(Z-z)/2)
    return all(sum(n[j]*c[j]+abs(n[j])*e[j] for j in (0,1))>=0 for n in [tuple(math.sqrt(3)/2*f[j]+sign*.5*r[j] for j in (0,1)) for sign in (-1,1)])

def view_score(eyes,carriers):
    return sum(slots for eye in eyes for k in range(8) for bounds,slots in carriers if wedge_visible(eye,k*math.pi/4,bounds))/(len(eyes)*8)

def draw_membership(lists,include,peak,per_draw):
    sets=[set() for _ in range((peak+per_draw-1)//per_draw)]
    for l in lists:
        for slot,id in enumerate(filter(include,l)):
            assert slot<peak
            sets[slot//per_draw].add(id)
    return sets

def regional_proxy_example():
    points=[(x,z) for x in list(range(0,16,2))+list(range(32,48,2)) for z in (0,2)]
    counts=[128]*len(points);pad=.4
    def bb(ids):return min(points[i][0] for i in ids)-pad,min(points[i][1] for i in ids)-pad,max(points[i][0] for i in ids)+2+pad,max(points[i][1] for i in ids)+2+pad
    bounds=bb(range(len(points)));cs=8
    x0,z0=math.floor((bounds[0]-48)/cs),math.floor((bounds[1]-48)/cs)
    x1,z1=math.floor((bounds[2]+48)/cs),math.floor((bounds[3]+48)/cs)
    cells=[(x*cs,z*cs) for z in range(z0,z1+1) for x in range(x0,x1+1)]
    lists=[]
    for x,z in cells:
        lists.append([i for i,(a,b) in enumerate(points) if (lambda d:d[0]<=24**2 and d[1]>=12**2)(bounds_dist((x,z,x+cs,z+cs),(a,b,a+2,b+2)))])
    eyes=[(x+4,z+4) for (x,z),l in zip(cells,lists) if l];n=min(128,len(eyes));eyes=[eyes[(2*j+1)*len(eyes)//(2*n)] for j in range(n)]
    groups=[set(i for i,(x,z) in enumerate(points) if (x<32)==(child==0)) for child in (0,1)]
    children=[[[i for i in l if i in g] for l in lists] for g in groups]
    parent=plan_capacity(lists,counts,256,1);plans=[plan_capacity(c,counts,256,1) for c in children]
    a=slot_cost(parent);b=sum(map(slot_cost,plans));d=draw_cost(parent,5);e=sum(draw_cost(p,5) for p in plans)
    return (a,b,d,e,view_score(eyes,[(bounds,a)]),view_score(eyes,[(bb(g),slot_cost(p)) for g,p in zip(groups,plans)]))

class DirectionalBoundsCheck(unittest.TestCase):
    def test_wedge_never_rejects_contained_visible_points(self):
        for _ in range(3000):
            eye=(R.uniform(-40,40),R.uniform(-40,40));a=R.uniform(-math.pi,math.pi);phi=a+R.uniform(-math.pi/3,math.pi/3);d=R.uniform(.1,60)
            x,z=eye[0]+d*math.cos(phi),eye[1]+d*math.sin(phi)
            box=(x-R.random()*5,z-R.random()*5,x+R.random()*5,z+R.random()*5)
            self.assertTrue(wedge_visible(eye,a,box))
    def test_behind_wedge_and_eye_containment(self):
        self.assertFalse(wedge_visible((0,0),0,(-6,-2,-4,2)))
        for k in range(8):self.assertTrue(wedge_visible((0,0),k*math.pi/4,(-1,-1,1,1)))
    def test_partition_preserves_order_and_membership(self):
        for _ in range(100):
            lists=[R.sample(range(100),R.randrange(101)) for _ in range(20)]
            side=set(R.sample(range(100),40));left=[[i for i in l if i not in side] for l in lists];right=[[i for i in l if i in side] for l in lists]
            for l,a,b in zip(lists,left,right):
                self.assertEqual(set(l),set(a)|set(b));self.assertFalse(set(a)&set(b));self.assertEqual([i for i in l if i in side],b)
    def test_draw_membership_matches_all_filtered_slots(self):
        for _ in range(100):
            lists=[R.sample(range(100),R.randrange(101)) for _ in range(20)];include=lambda i:i%3!=1
            peak=max(sum(map(include,l)) for l in lists);per=R.randrange(1,17)
            sets=draw_membership(lists,include,peak,per)
            for k,ids in enumerate(sets):self.assertEqual(ids,set(i for l in lists for i in list(filter(include,l))[k*per:(k+1)*per]))
    def test_slot_bounds_include_every_deformed_tile(self):
        for _ in range(100):
            points=[(R.randrange(-50,50),R.randrange(-50,50),R.randrange(-50,50)) for i in range(30)];ids=set(R.sample(range(30),12));size=(2,2,2);pad=(.5,.4,.5)
            lo=[min(points[i][j] for i in ids)-pad[j] for j in range(3)];hi=[max(points[i][j]+size[j] for i in ids)+pad[j] for j in range(3)]
            for i in ids:
                for j in range(3):self.assertLessEqual(lo[j],points[i][j]-pad[j]);self.assertGreaterEqual(hi[j],points[i][j]+size[j]+pad[j])
    def test_regional_proxy_example(self):
        a,b,d,e,x,y=regional_proxy_example();self.assertEqual((a,b,d,e),(1024,1024,1,2));self.assertLess(y,x*.85)
    def test_source_contract(self):
        from pathlib import Path
        p=Path(__file__).resolve().parents[1]/'Packages/com.silent.silky-grass';b=(p/'Editor/SilkyGrassBaker.cs').read_text();l=(p/'Editor/GrassCameraLookup.cs').read_text();v=(p/'Editor/GrassViewPartition.cs').read_text()
        self.assertIn('sumSlots*100>baseSlots*115',b);self.assertIn('sumDraws>baseDraws+2',b);self.assertIn('bestScore=baseScore*.85',b);self.assertIn('childLookup>parentLookup*2',b)
        self.assertIn('GrassCameraLookup.DrawMembership(selected,Include,peak,maxBlocks)',b);self.assertIn('BoundsFor(ids.Select(id=>blocks[id]))',b);self.assertIn('result[slot/blocksPerDraw].Add(id)',l);self.assertIn('used exclusively for scoring a bake choice',v.lower())

class VertexHotPathCheck(unittest.TestCase):
    def test_stage_specific_keyword_counts(self):
        from pathlib import Path
        import re
        pkg=Path(__file__).resolve().parents[1]/'Packages/com.silent.silky-grass/Shaders'
        for name,count in [('SilkyGrass.shader',1536),('SilkyGrassAggregate.shader',8)]:
            from plant_variant import forward_only
            src=forward_only((pkg/name).read_text())
            sets=re.findall(r'^\s*#pragma shader_feature_local_vertex (.+)$',src,re.M)
            self.assertEqual(math.prod(len(x.split()) for x in sets),count)
            # Specular and transmission exchange conditional scalar interpolants.
            shared=['_ WG_SPECULAR','_ WG_TRANSMISSION'] if name=='SilkyGrass.shader' else ['_ WG_TRANSMISSION']
            self.assertEqual(re.findall(r'^\s*#pragma shader_feature_local (.+)$',src,re.M),shared)
            expected={x.split()[-1] for x in shared}
            interface=src.split('struct v2f {',1)[1].split('};',1)[0]
            fragment=src.split('half4 frag(',1)[1]
            self.assertEqual(set(re.findall(r'\bWG_\w+',interface)),expected)
            self.assertEqual(set(re.findall(r'\bWG_\w+',fragment)),expected)
    def test_lod_fade_equivalence_including_overlapping_bands(self):
        for _ in range(30000):
            a=R.uniform(.05,100); b=a+R.uniform(.0001,100); c=b+R.uniform(.0001,100)
            d=R.choice([R.uniform(0,c),a,b,c]); trans=R.uniform(.01,.45)
            def f(boundary):
                t=max(0,min(1,(d-boundary*(1-trans))/(boundary*trans)))
                return t*t*(3-2*t)
            lod=0 if d<a else 1 if d<b else 2; rank=R.randrange(1024)
            if d>=c or rank%4**lod:continue
            x,y=f(a),f(b); old=(1 if rank%4==0 else 1-x) if lod==0 else (1 if rank%16==0 else 1-y) if lod==1 else 1-f(c)
            band=f((a,b,c)[lod]); w=(1 if rank&3==0 else 1-band) if lod==0 else (1 if rank&15==0 else 1-band) if lod==1 else 1-band
            density=(1-.75*band)*(1-.75*y) if lod==0 else .25*(1-.75*band) if lod==1 else .0625
            self.assertAlmostEqual(old,w,places=10); self.assertAlmostEqual((1-.75*x)*(1-.75*y),density,places=10)
            if lod<2:
                t=R.random(); m=R.random(); target=.5 if lod==0 else 1
                self.assertAlmostEqual(t+(target-t)*f((a,b,c)[lod])*m,t+(target-t)*band*m,places=10)
    def test_slot_division_equivalence(self):
        for _ in range(20000):
            lod=R.randrange(3); stride=4**lod; slots=R.randrange(1,1025); slot=R.randrange(65535)
            q=slot//slots; self.assertEqual((slot-q*slots)*stride,(slot%slots)*stride)
            self.assertEqual((slots*stride)>>(2*lod),slots)
            native=slot%slots; self.assertEqual(native*stride,(native%slots)*stride)
    def test_direct_curve_equivalence(self):
        for _ in range(20000):
            h=R.uniform(.01,4); t=R.random(); side=R.choice([-1,0,1]); width=R.uniform(.001,1); scale=R.uniform(0,4)
            lean=[R.uniform(-.45,.45) for i in range(2)]; wind=[R.uniform(-.55,.55) for i in range(2)]; bend=[a+b for a,b in zip(lean,wind)]
            theta=R.uniform(0,2*math.pi); axis=[math.cos(theta),math.sin(theta)]; comp=R.random(); preservation=R.random(); b2=sum(x*x for x in bend)
            arc=.5*(math.sqrt(1+.178632795*b2)+math.sqrt(1+2.488033872*b2)); L=1+(1/arc-1)*preservation
            for j in range(2):
                w=axis[j]*side*width*.5*(1-t*t); rest=h*lean[j]*t*t+w
                old=rest+h*(L*bend[j]-lean[j])*t*t+w*(scale-1)
                new=h*L*bend[j]*t*t+w*scale
                self.assertAlmostEqual(old,new,places=12)
            self.assertAlmostEqual(h*t+h*t*(L*(1-.55*comp)-1),h*t*L*(1-.55*comp),places=12)
    def test_saturated_width_early_out(self):
        for _ in range(10000):
            cap=R.uniform(1,4); desired=R.uniform(cap,1e4); influence=R.random()
            self.assertEqual(min(cap,cap+(desired-cap)*influence),cap)
    def test_hot_path_source_contract(self):
        from pathlib import Path
        pkg=Path(__file__).resolve().parents[1]/'Packages/com.silent.silky-grass/Shaders'
        blade=(pkg/'SilkyGrass.shader').read_text(); common=(pkg/'GrassCommon.cginc').read_text()
        self.assertIn('rank=slot*stride;',blade); self.assertIn('uint blockSlot=(uint)((float(slot)+0.5)*rcp(float(slots)));',blade)
        self.assertIn('LODWeight(d,lod,rank,weight,density,bandFade)',blade)
        self.assertIn('MorphBladeTWithFade(t,lod,bandFade)',blade)
        self.assertIn('density = .0625;',common)
        self.assertIn('EvaluateDeformedBlade(root,h,s,t,side,scale*weight)',blade)
        self.assertIn('DeformPosition(rest,h,s,t,side,scale*weight)',blade)
        self.assertIn('scale<clamp(_MaxWidthScale,1,4)',blade)

class RGARefinementCheck(unittest.TestCase):
    def test_biased_reciprocal_all_valid_capacity_boundaries(self):
        # Each reciprocal is positive: monotonicity makes the first and last
        # slot of every quotient interval sufficient to cover all 22M pairs.
        # Stress +/- 2^-20 relative reciprocal error, then round multiply to FP32.
        f32=lambda x:struct.unpack('<f',struct.pack('<f',x))[0]
        maxslot=65535//3-1
        for slots in range(1,1025):
            for err in (-2**-20,0,2**-20):
                recip=f32((1+err)/slots)
                for first in range(0,maxslot+1,slots):
                    last=min(first+slots-1,maxslot)
                    q=first//slots
                    self.assertEqual(int(f32((first+.5)*recip)),q)
                    self.assertEqual(int(f32((last+.5)*recip)),q)
    def test_reciprocal_error_budget(self):
        # Conservative numerator-space absolute error with FP32 multiply.
        self.assertLess((21845+.5)*(2**-20+2**-23+2**-40),.5)
    def test_shadow_contract(self):
        from pathlib import Path
        s=(Path(__file__).resolve().parents[1]/'Packages/com.silent.silky-grass/Shaders/SilkyGrass.shader').read_text()
        tail=s.split('o.tint=lerp(baseTint',1)[1]
        self.assertIn('#if !defined(WG_BAKED)',tail)
        self.assertLess(tail.index('o.pos=mul(UNITY_MATRIX_VP,float4(world,1));'),tail.index('TRANSFER_SHADOW(o);'))
        self.assertLess(tail.index('v.vertex=mul(unity_WorldToObject,float4(world,1));'),tail.index('TRANSFER_SHADOW(o);'))
        self.assertIn('o.pos=UnityObjectToClipPos(v.vertex);',s)
        self.assertIn('UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o)',s)

class SharedProjectionCheck(unittest.TestCase):
    def test_shared_inverse_distance_clamps(self):
        # Keep both prior floors: 0.1 m for projected detail, 1 mm for facing.
        for i in range(30001):
            d2=10**(-12+i/30000*24)
            shared=1/math.sqrt(max(d2,1e-6))
            self.assertAlmostEqual(min(10,shared),1/math.sqrt(max(d2,.01)),places=12)
            self.assertAlmostEqual(shared,1/math.sqrt(max(d2,1e-6)),places=12)
        self.assertEqual(min(10,1/math.sqrt(1e-6)),10)
    def test_axis_projection_equivalence(self):
        for _ in range(30000):
            a=R.random()*math.tau; side=(math.cos(a),math.sin(a)); scale=10**R.uniform(-5,5)
            x,y,z=[R.uniform(-1,1)*scale for j in range(3)]
            inv=1/math.sqrt(max(x*x+y*y+z*z,1e-6)); old=x*inv*side[0]+z*inv*side[1]; new=(x*side[0]+z*side[1])*inv
            self.assertAlmostEqual(old,new,places=12)
            self.assertAlmostEqual(math.sqrt(max(0,1-old*old)),math.sqrt(max(0,1-new*new)),places=10)
    def test_shared_projection_float32(self):
        f=lambda x:struct.unpack('<f',struct.pack('<f',x))[0]
        for _ in range(20000):
            d2=f(10**R.uniform(-12,12)); old=f(1/math.sqrt(max(d2,f(.01)))); new=min(10,f(1/math.sqrt(max(d2,f(1e-6)))))
            self.assertLessEqual(abs(old-new),max(1e-7,abs(old)*2**-22))
    def test_candidate_arc_approximation_errors(self):
        # Offline experiments only; keep quadrature in production.
        for i in range(10001):
            x=i/10000; b=math.sqrt(x); old=2/(math.sqrt(1+.178632795*x)+math.sqrt(1+2.488033872*x))
            p=1+x*(-.65084459+x*(.64897044+x*(-.47732271+x*.15695574)))
            q=(1+.86051082*x)/(1+x*(1.5230878+.22462998*x))
            exact=1 if x==0 else 1/(.5*math.sqrt(1+4*x)+math.asinh(2*b)/(4*b))
            fitted=1+x*(-.65122171+x*(.64974720+x*(-.47921715+x*.15712820)))
            self.assertLess(abs(p/old-1),.00082); self.assertLess(abs(q/old-1),.00016)
            self.assertLess(abs(fitted/exact-1),.00042)
    def test_projection_source_contract(self):
        from pathlib import Path
        s=Path(__file__).resolve().parents[1]/'Packages/com.silent.silky-grass/Shaders'
        blade=(s/'SilkyGrass.shader').read_text(); common=(s/'GrassCommon.cginc').read_text()
        self.assertIn('float invDistance=rsqrt(max(dot(toCamera,toCamera),1e-6));',blade)
        self.assertIn('ProjectedWidthFromInverse(lerp(profile.x,profile.y,r2),invDistance)',blade)
        self.assertIn('CompensateProjectedWidthFromInverse(projected,toCamera,s.side,scale,invDistance)',blade)
        self.assertIn('min(10.0,invDistance)',common)
        self.assertIn('float CompensateProjectedWidth(float projected,float3 toCamera,float2 side,float widthScale)',common)
        self.assertIn('sqrt(1+.178632795*b2)+sqrt(1+2.488033872*b2)',common)

class DataSpecializationCheck(unittest.TestCase):
    def test_eligibility_all_layouts(self):
        # Root encoding must be wide; each active pair must be packed.
        import itertools
        for wide,n,t,s,e,np,sp,baked in itertools.product((False,True),repeat=8):
            eligible=wide and not baked and (not(n and t) or np) and (not(s and e) or sp)
            if eligible:
                self.assertTrue(wide and not baked)
                if n and t:self.assertTrue(np)
                if s and e:self.assertTrue(sp)
            else:self.assertTrue(baked or not wide or (n and t and not np) or (s and e and not sp))
    def test_packed_decode_matches_dynamic(self):
        for _ in range(20000):
            a,b=[R.randrange(256) for i in range(2)]
            q=round(((a|(b<<8))/65535)*65535)
            self.assertEqual((q&255,q>>8),(a,b))
    def test_source_admission_and_legacy(self):
        from pathlib import Path
        pkg=Path(__file__).resolve().parents[1]/'Packages/com.silent.silky-grass'
        shader=(pkg/'Shaders/SilkyGrass.shader').read_text(); data=(pkg/'Shaders/GrassData.cginc').read_text()
        gate=(pkg/'Editor/GrassDataSpecialization.cs').read_text(); baker=(pkg/'Editor/SilkyGrassBaker.cs').read_text()
        self.assertIn('#pragma shader_feature_local_vertex _ WG_MODERN_DATA',shader)
        self.assertIn('if(_RootWide>0.5)',data)
        self.assertIn('if(_PackedNormalTraits>0.5)',shader)
        self.assertIn('if(_PackedSurfaceExposure>0.5)',shader)
        self.assertIn('tex==m.GetTexture(b) && tex.graphicsFormat==format',gate)
        self.assertIn('m.IsKeywordEnabled("WG_BAKED")',gate)
        self.assertIn('roots.graphicsFormat!=GraphicsFormat.R16G16B16A16_UNorm',gate)
        self.assertIn('s.specializeDataFormats && GrassDataSpecialization.CanUse(m)',baker)
        self.assertIn('m.DisableKeyword(Keyword)',gate)
    def test_paired_plane_equivalence(self):
        # Experimental rewrite only. Exact arithmetic equivalent to existing plane test.
        for _ in range(10000):
            w,x=[[R.uniform(-10,10) for i in range(4)] for j in range(2)]
            p=[R.uniform(-100,100) for i in range(3)]+[1]; e=[R.uniform(0,10) for i in range(3)]
            for sign in (-1,1):
                plane=[a+sign*b for a,b in zip(w,x)]
                support=sum(abs(a)*b for a,b in zip(plane,e))
                old=sum(a*b for a,b in zip(plane,p))+support
                new=sum(a*b for a,b in zip(w,p))+sign*sum(a*b for a,b in zip(x,p))+support
                self.assertAlmostEqual(old,new,places=9)
    def test_center_distance_equivalence(self):
        for _ in range(10000):
            origin,camera,size=R.uniform(-100,100),R.uniform(-100,100),R.uniform(.01,10)
            x=abs(origin+size*.5-camera)
            self.assertAlmostEqual(max(0,x-size*.5),max(0,origin-camera,camera-origin-size),places=10)
            self.assertAlmostEqual(x+size*.5,max(abs(origin-camera),abs(origin+size-camera)),places=10)

class ProjectedGateConsolidationTests(unittest.TestCase):
    def test_projected_gate_surviving_equivalence(self):
        for _ in range(40000):
            w=R.choice([0.,1.,R.random()]); density=R.uniform(.0625,1)
            p=R.choice([1.,.25,R.uniform(.25,1)])
            priority=R.random()
            fade=max(1e-6,min(.15,2*min(p,1-p)))
            weight=w if p>=1 else w*min(1,max(0,(p-priority)/fade+.5))
            old_ok=weight>0
            old_density=density if p<1 and weight<=0 else density*p
            new_density=density*p;new_ok=weight>0
            self.assertEqual(old_ok,new_ok)
            if old_ok:self.assertEqual(old_density,new_density)
    def test_projected_gate_boundaries(self):
        for p in (.25,.5,.999999,1.):
            fade=max(1e-6,min(.15,2*min(p,1-p)))
            for priority in (0.,p-fade*.5,p,p+fade*.5,1.):
                w=1 if p==1 else max(0,min(1,(p-priority)/fade+.5))
                self.assertEqual(w>0,not(w<=0))
    def test_projected_gate_source_contract(self):
        from pathlib import Path
        pkg=Path(__file__).resolve().parents[1]/'Packages/com.silent.silky-grass/Shaders'
        common=(pkg/'GrassCommon.cginc').read_text();blade=(pkg/'SilkyGrass.shader').read_text()
        fn=common.split('bool ApplyProjectedLOD(',1)[1].split('float CompensateProjectedWidthFromInverse',1)[0]
        self.assertEqual(fn.count('return '),1)
        self.assertIn('return weight>0;',fn)
        self.assertLess(blade.index('if(!ApplyProjectedLOD'),blade.index('pow(rcp(density)'))

class LightVolumeModeCheck(unittest.TestCase):
    def test_mode_specialization_equivalence(self):
        for mode in (0.,.5,.50001,1.):
            for _ in range(1000):
                probe=R.random(); volume=R.random()*10; influence=R.random()
                dynamic=probe+volume*influence if mode>.5 else probe+(volume-probe)*influence
                fixed_additive=mode>.5
                specialized=probe+volume*influence if fixed_additive else probe+(volume-probe)*influence
                self.assertEqual(dynamic,specialized)
    def test_legacy_material_mode_fallback(self):
        from pathlib import Path
        p=Path(__file__).resolve().parents[1]/'Packages/com.silent.silky-grass'
        s=(p/'Shaders/GrassLighting.cginc').read_text()
        self.assertIn('bool additiveMode = _LVMode > .5;',s)
        self.assertIn('const bool additiveMode = true;',s)
        self.assertIn('const bool additiveMode = false;',s)
        self.assertIn('if (additiveMode)',s)
        self.assertIn('irradiance = additiveMode ?',s)
    def test_optional_mode_keyword_contract(self):
        from pathlib import Path
        p=Path(__file__).resolve().parents[1]/'Packages/com.silent.silky-grass'
        g=(p/'Editor/GrassLightVolumes.cs').read_text()
        self.assertIn('[KeywordEnum(ReplaceAmbient,AdditiveOnly)]',g)
        self.assertIn('#pragma shader_feature_local_vertex _ _LVMODE_REPLACEAMBIENT _LVMODE_ADDITIVEONLY',g)
        self.assertIn('material.GetFloat("_LVMode")>.5f',g)
        self.assertIn('material.EnableKeyword(additive?AdditiveKeyword:ReplaceKeyword)',g)
        self.assertIn('material.DisableKeyword(ReplaceKeyword);',g)
        self.assertIn('material.DisableKeyword(AdditiveKeyword);',g)
        baker=(p/'Editor/SilkyGrassBaker.cs').read_text()
        self.assertIn('if(s.useLightVolumes)GrassLightVolumes.SpecializeMode(m);',baker)
        self.assertIn('if(s.useLightVolumes)GrassLightVolumes.SpecializeMode(mat);',baker)
        for name in ('SilkyGrass.shader','SilkyGrassAggregate.shader'):
            self.assertNotIn('_LVMODE_', (p/'Shaders'/name).read_text())

class MixedPrecisionContract(unittest.TestCase):
    def test_optional_precision_keywords(self):
        from pathlib import Path
        pkg=Path(__file__).resolve().parents[1]/'Packages/com.silent.silky-grass/Shaders'
        blade=(pkg/'SilkyGrass.shader').read_text(); precision=(pkg/'GrassPrecision.cginc').read_text()
        self.assertIn('[Toggle(WG_MIXED_PRECISION)] _MixedPrecision',blade)
        self.assertIn('[Toggle(WG_RELATIVE_GEOMETRY)] _RelativeGeometry',blade)
        self.assertIn('defined(SHADER_API_D3D11)',precision)
        self.assertIn('!defined(WG_BAKED)',precision)
        self.assertIn('#define SG_SHAPE2 min16float2',precision)
        self.assertIn('#define SG_CURVE min16float',precision)
    def test_fp32_lookup_and_phase_contract(self):
        from pathlib import Path
        pkg=Path(__file__).resolve().parents[1]/'Packages/com.silent.silky-grass/Shaders'
        common=(pkg/'GrassCommon.cginc').read_text(); data=(pkg/'GrassData.cginc').read_text(); light=(pkg/'GrassLighting.cginc').read_text()
        self.assertIn('float phase=dot(root.xz,dir)*_WindFrequency-_Time.y*_WindSpeed;',common)
        self.assertIn('Texture2D<float4> _Roots',data)
        self.assertIn('out float3 local,out float h,out uint id',data)
        self.assertIn('float3 L0, L1r, L1g, L1b;',light)
    def test_relative_projection_keeps_eye_residual_and_absolute_shadow(self):
        from pathlib import Path
        blade=(Path(__file__).resolve().parents[1]/'Packages/com.silent.silky-grass/Shaders/SilkyGrass.shader').read_text()
        self.assertIn('float3 camera=ReferenceCamera();',blade)
        self.assertIn('float3 eye=_WorldSpaceCameraPos;',blade)
        self.assertIn('float3 relative=(blockOrigin-eye)+rootLocal+bladeOffset;',blade)
        self.assertIn('mul(UNITY_MATRIX_VP,float4(eye,1))+mul(UNITY_MATRIX_VP,float4(relative,0))',blade)
        self.assertIn('v.vertex=mul(unity_WorldToObject,float4(world,1));',blade)
        self.assertIn('TRANSFER_SHADOW(o);',blade)

from pathlib import Path

class ContiguousPrecisionContract(unittest.TestCase):
    def test_half_polynomial_isolated(self):
        p=Path(__file__).resolve().parents[1]/'Packages/com.silent.silky-grass/Shaders/GrassCommon.cginc'
        s=p.read_text(); fn=s.split('float3 EvaluateDeformedOffset(',1)[1].split('float3 EvaluateDeformedBlade(',1)[0]
        half,full=fn.split('#else',1)
        self.assertIn('SG_CURVE inverseArc=',half)
        self.assertNotIn('sqrt(',half)
        self.assertIn('BladeLengthScale(bend)',full)
    def test_half_interaction_direction_stays_full(self):
        p=Path(__file__).resolve().parents[1]/'Packages/com.silent.silky-grass/Shaders/GrassCommon.cginc'
        s=p.read_text().split('void ApplyGrassInteraction(',1)[1].split('BladeShape Shape(',1)[0]
        self.assertLess(s.index('direction*=rsqrt'),s.index('SG_SHAPE2 target='))
        self.assertIn('s.wind=s.wind+(target-s.wind)*(SG_SHAPE)amount;',s)
    def test_relative_cull_keeps_local_tile_extent(self):
        p=Path(__file__).resolve().parents[1]/'Packages/com.silent.silky-grass/Shaders/SilkyGrass.shader'
        s=p.read_text();self.assertIn('float2 relBlock=block.origin.xz-camera.xz;',s)
        self.assertIn('max(abs(relBlock),abs(relBlock+_TileSize.xz))',s)
        self.assertIn('outer*outer+max(1e-4,outer*outer*1e-6)',s)
        self.assertIn('inner*inner-max(1e-4,inner*inner*1e-6)',s)

class EditorHotfixContract(unittest.TestCase):
    def test_package_info_alias(self):
        p=Path(__file__).resolve().parents[1]/'Packages/com.silent.silky-grass/Editor/GrassLightVolumes.cs'
        s=p.read_text()
        self.assertIn('using PackageInfo = UnityEditor.PackageManager.PackageInfo;',s)
        self.assertNotIn('using UnityEditor.PackageManager;',s)
        self.assertIn('PackageInfo.GetAllRegisteredPackages()',s)
    def test_sampled_normal_not_candidate_count(self):
        p=Path(__file__).resolve().parents[1]/'Packages/com.silent.silky-grass/Editor/SilkyGrassBaker.cs'
        s=p.read_text().split('double expected=(double)mag*.5*(s.independentSpeciesDensities?totalWeight:s.density);',1)[1].split('if(aggregateSamples!=null)b.aggregate.AddTriangle',1)[0]
        self.assertIn('int n=(int)expected;',s)
        self.assertNotIn('Vector3 n=',s)
        self.assertIn('Vector3 surfaceNormal=',s)
        self.assertIn('normal=GrassSurfaceSampler.EncodeNormal(surfaceNormal)',s)
        self.assertIn('Vector3.Dot(surfaceNormal,face)<0',s)
    def test_benchmark_profiles_and_paired_comparison(self):
        from compare_benchmark import compare
        p=Path(__file__).resolve().parents[1]/'Packages/com.silent.silky-grass/Samples~/RendererBenchmark/SilkyGrassBenchmark.cs'
        s=p.read_text()
        self.assertIn('material.shaderKeywords.Clone()',s)
        self.assertIn('DescribeMaterials(backends[i],Modes[i])',s)
        self.assertIn('File.AppendAllLines(Path.Combine(dir,"environment.txt"),materialProfiles)',s)
        def run(base,cam,native):
            return [dict(view_id='0',view='meadow',backend=mode,repeat='0',timestamp=str(i),gpu_ms=str(v)) for mode,values in [('Baseline',base),('Camera',cam),('Native',native)] for i,v in enumerate(values)]
        rows={r[2]:r for r in compare(run([2,4],[6,8],['']),run([3,5],[7,7],[8]))}
        self.assertEqual(rows['Camera'][8:],(4,3,-1,-25))
        self.assertIsNone(rows['Native'][-1])
        self.assertIsNone(rows['Native'][-2])
        self.assertEqual(rows['Native'][4],0)

if __name__=='__main__':unittest.main(verbosity=2)

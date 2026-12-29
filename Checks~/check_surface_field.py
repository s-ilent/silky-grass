"""CPU reference for the large-landscape field lattice, packing, and source contracts.
These do not execute the Unity C# or shader; EditMode tests cover the bake API.
"""
from source_view import read_source
import math, random, unittest
from pathlib import Path
P=Path(__file__).resolve().parents[1]

def windows(spacing, distances):
    result=[]
    for lod,distance in enumerate(distances):
        step=spacing*(1<<lod)
        r=math.ceil((distance+4*spacing)/step)+1
        side=2*r+1
        inner=-1 if lod==0 else math.floor((distances[lod-1]/math.sqrt(2)-4*spacing)/step)-2
        inner=min(inner,r-1)
        if inner<0: result.append((lod,-r,-r,side,side))
        else:
            hole=2*inner+1; edge=r-inner
            result.extend([(lod,-r,-r,side,edge),(lod,-r,inner+1,side,edge),
                           (lod,-r,-inner,edge,hole),(lod,inner+1,-inner,edge,hole)])
    return result

def hash32(x):
    x &= 0xffffffff
    x ^= x>>16; x=(x*0x7feb352d)&0xffffffff
    x ^= x>>15; x=(x*0x846ca68b)&0xffffffff
    return x^(x>>16)

def hash_coord(x,z,seed):return hash32(x*0x9e3779b9 ^ z*0x85ebca6b ^ seed)
def rand(x):return (hash32(x)&0xffffff)/16777216

def root(x,z,seed,spacing):
    perm=hash_coord(x>>2,z>>2,seed^0x4cf5ad43)
    px=x^(perm&3); pz=z^((perm>>2)&3)
    ident=hash_coord(x,z,seed)
    rank=(x&1)|((z&1)<<1)|((x&2)<<1)|((z&2)<<2)
    return ((px+rand(ident^0x85ebca6b))*spacing,(pz+rand(ident^0xc2b2ae35))*spacing,ident,rank,px,pz)

class FieldReference(unittest.TestCase):
    def test_reported_landscape_budget(self):
        area=361196.3; density=512; dim=math.ceil(math.sqrt(area)/.5)
        samples=dim**2; payload=samples*16/2**20
        self.assertGreater(area*density,184_000_000)
        self.assertLess(payload,23)
        self.assertLess(samples,2*1024*1024)
        for up in (1,math.cos(math.radians(50))):
            spacing=math.sqrt(up/density)
            slots=sum(w*h for _,_,_,w,h in windows(spacing,(12,24,48)))
            self.assertLess(slots,1_400_000)
            self.assertLess(slots,4_000_000)
            print(f'up={up:.4f}: {slots:,} fixed slots, field {payload:.2f} MiB')
    def test_lod_identity_and_permutation(self):
        for seed in (0,1978,-1,0x12345678):
            for gx,gz in ((0,0),(-3,4),(-5,-7),(99,101)):
                roots=[root(x,z,seed,.05) for x in range(4*gx,4*gx+4) for z in range(4*gz,4*gz+4)]
                self.assertEqual(len({(r[4],r[5]) for r in roots}),16)
                for lod in range(3):
                    step=1<<lod
                    subset=[root(x,z,seed,.05) for x in range(4*gx,4*gx+4,step) for z in range(4*gz,4*gz+4,step)]
                    self.assertEqual(set(subset),{r for r in roots if r[3]%(step*step)==0})
    def test_camera_windows_conservative_and_disjoint(self):
        rng=random.Random(59)
        for spacing,distances in ((.25,(2,4,8)),(.14,(1,3,4)),(.5,(1,1.1,2)),(.32,(3,6,12))):
            plan=windows(spacing,distances)
            for _ in range(15):
                cam=(rng.uniform(-10,10),rng.uniform(-10,10))
                for lod,d in enumerate(distances):
                    step=1<<lod; cs=spacing*step
                    cx,cz=(math.floor(cam[0]/cs),math.floor(cam[1]/cs))
                    coords=set()
                    for ll,x,z,w,h in plan:
                        if ll!=lod:continue
                        for a in range(x,x+w):
                            for b in range(z,z+h):
                                k=((a+cx)*step,(b+cz)*step)
                                self.assertNotIn(k,coords);coords.add(k)
                    radius=math.ceil(d/cs)+8
                    for a in range(cx-radius,cx+radius+1):
                        for b in range(cz-radius,cz+radius+1):
                            k=(a*step,b*step); rx,rz,*_=root(*k,1978,spacing)
                            distance=math.hypot(rx-cam[0],rz-cam[1])
                            if (lod==0 or distance>=distances[lod-1]) and distance<d:
                                self.assertIn(k,coords)
    def test_packed_height_and_coverage(self):
        for w in range(256):
            for c in range(256):
                raw=w|(c<<8); p=round(raw/65535*65535)
                self.assertEqual((p&255,p>>8),(w,c))
        rng=random.Random(4); gradient=1.2; extent=200; res=.25
        for _ in range(1000):
            h=rng.random()*extent; gx=rng.uniform(-gradient,gradient);gz=rng.uniform(-gradient,gradient)
            dx,dz=(rng.uniform(-res/2,res/2),rng.uniform(-res/2,res/2))
            hq=round(h/extent*65535)/65535*extent
            def qg(g):return (round((g/gradient*.5+.5)*65535)/65535*2-1)*gradient
            decoded=hq+qg(gx)*dx+qg(gz)*dz
            self.assertLessEqual(abs(decoded-(h+gx*dx+gz*dz)),extent/(2*65535)+gradient*(abs(dx)+abs(dz))/65535+1e-9)
    def test_separate_shader_and_storage(self):
        shader=read_source((P/'Shaders/SilkyGrassField.shader')); normal=read_source((P/'Shaders/SilkyGrass.shader')); baker=read_source((P/'Editor/Baking/SilkyGrassBaker.cs')); data=read_source((P/'Shaders/GrassField.cginc')); field=read_source((P/'Editor/Placement/GrassSurfaceField.cs'))
        self.assertIn('#define SG_FIELD 1',shader);self.assertNotIn('SG_FIELD',normal)
        self.assertIn('FieldRoot(camera,slot,lod',shader);self.assertIn('LODWeight(d,lod,rank',shader)
        self.assertIn('_FieldGeom.Load',data);self.assertIn('GrassSurfaceField.Requested(s,sourceAnalysis)',baker)
        self.assertIn('Accepted root budget exceeded',baker);self.assertNotIn('n>s.maxBlades-b.total',baker)
        self.assertIn('overlapping planting surfaces at different heights',field)
        self.assertIn('GraphicsFormat.R16G16B16A16_UNorm',field)
        self.assertIn('placement.Density(q.p,mask)*q.layerDensity',field)
        self.assertNotIn('new List<Root>',field)
        self.assertIn('GrassLightVolumes.Generate(false,true)',baker)

    def test_mixture_lattices_preserve_expected_density(self):
        # Per-species lattice density is its maximum local share; the weights
        # texture stores conditional acceptance so each cell gets its true share.
        rows=[[.9,.1,0],[.5,.2,.3],[0,.5,.5]]
        maxima=[max(r[i] for r in rows) for i in range(3)]
        for row in rows:
            self.assertAlmostEqual(sum(m*(w/m if m else 0) for m,w in zip(maxima,row)),1)
        for weight in (.01,.1,.5,1):
            spacing=.05
            self.assertAlmostEqual(1/(spacing/math.sqrt(weight))**2,weight/spacing**2)
        field=read_source((P/'Editor/Placement/GrassSurfaceField.cs'))
        baker=read_source((P/'Editor/Baking/SilkyGrassBaker.cs'))
        shader=read_source((P/'Shaders/SilkyGrassField.shader'))
        self.assertIn('mixtures[row][i]/maxShare[i]',field)
        self.assertIn('plan.spacing/Mathf.Sqrt(share)',baker)
        self.assertIn('WG_FIELD_CUSTOM',shader)
        self.assertIn('Unsupported(s)==null',field.split('internal static bool Requested')[1].split('internal static bool UsesSurfaceColor')[0])
        self.assertNotIn('ExceedsCandidateBudget',field.split('internal static bool Requested')[1].split('internal static bool UsesSurfaceColor')[0])

if __name__=='__main__':unittest.main(verbosity=2)

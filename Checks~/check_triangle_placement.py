"""Independent mathematical reference for triangle placement, not a Unity/GPU test."""
from source_view import read_source
import math, random, unittest
from pathlib import Path
P=Path(__file__).resolve().parents[1]
TILE=4

def windows(distances,lod):
    r=math.ceil(distances[lod]/TILE)+2;side=r*2+1
    inner=-1 if lod==0 else math.floor(distances[lod-1]/(math.sqrt(2)*TILE))-3
    if inner<0:return [(-r,-r,side,side)]
    edge=r-inner;hole=inner*2+1
    return [(-r,-r,side,edge),(-r,inner+1,side,edge),(-r,-inner,edge,hole),(inner+1,-inner,edge,hole)]

def blocks(count,phase,policy=0):
    first=0;end=count+phase
    while first<end:
        remain=end-first
        if policy==0:cap=256 if remain>128 else 64 if remain>32 else 16
        elif policy==1:cap=256 if remain>192 else 64 if remain>48 else 16
        else:cap=next(c for c in (256,128,64,32,16) if remain>=c or c==16)
        yield first,cap;first+=cap

def active_ranks(count,phase,lod):
    return [r for first,cap in blocks(count,phase) for r in range(first,first+cap,4**lod) if phase<=r<phase+count]

def hash32(x):
    x&=0xffffffff;x^=x>>16;x=x*0x7feb352d&0xffffffff;x^=x>>15;x=x*0x846ca68b&0xffffffff;return x^(x>>16)
def rand(x):return (hash32(x)&0xffffff)/16777216

def bary(ident):
    u=rand(ident^0x85ebca6b);v=rand(ident^0xc2b2ae35)
    if u+v>1:u,v=1-u,1-v
    return u,v

def tight_windows(distances,lod):
    outer=distances[lod]/TILE;inner=distances[lod-1]/TILE if lod else 0
    radius=math.ceil(outer)+2;active={};result=[]
    for z in range(-radius,radius+1):
        spans=[];start=None
        for x in range(-radius,radius+1):
            near=max(0,abs(x)-2)**2+max(0,abs(z)-2)**2
            far=(abs(x)+2)**2+(abs(z)+2)**2
            include=near<=outer**2+1e-5 and far>=inner**2-1e-5
            if include and start is None:start=x
            if start is not None and (not include or x==radius):
                spans.append((start,(x if include else x-1)-start+1));start=None
        nxt={}
        for span in spans:
            if span in active:
                x0,z0,w,h=active[span];nxt[span]=(x0,z0,w,h+1)
            else:nxt[span]=(span[0],z,span[1],1)
        result.extend(value for key,value in active.items() if key not in nxt)
        active=nxt
    return result+list(active.values())

def uniform_region_cost(roots_per_triangle,triangles_per_tile,policy,tight=False,tiles=64,distances=(12,24,48)):
    # All tiles contain the same cyclic phases. No occupancy split can help.
    from collections import Counter
    per_tile=Counter()
    for i in range(triangles_per_tile):
        per_tile.update(cap for _,cap in blocks(roots_per_triangle,i%16,policy))
    def atlas(count):
        w=min(1024,1<<(max(1,count)-1).bit_length());return w*max(1,math.ceil(count/w))
    verts=draws=texels=0
    for cap,peak in per_tile.items():
        texels+=atlas(tiles**2)+atlas(tiles**2*peak)
        for lod,v in enumerate((7,5,3)):
            areas=[w*h for _,_,w,h in (tight_windows if tight else windows)(distances,lod)]
            if tiles**2<sum(areas):areas=[tiles**2]
            for a in areas:
                slots=a*peak*(cap//4**lod);verts+=slots*v;draws+=math.ceil(slots/(65535//v))
    return verts,draws,texels

class TrianglePlacement(unittest.TestCase):
    def test_power_of_two_atlas_address_equivalence(self):
        rng=random.Random(20261225)
        for shift in range(11):
            width=1<<shift
            indices=[0,1,width-1,width,width+1,(1<<24)-1]
            indices.extend(rng.randrange(1<<24) for _ in range(1000))
            for index in indices:
                self.assertEqual((index & (width-1),index >> shift),(index%width,index//width))
            if width>=4:
                for base in (0,width-4,width,(1<<24)-4,*[4*rng.randrange(1<<22) for _ in range(1000)]):
                    for texel in range(4):
                        self.assertEqual(((base & (width-1))+texel,base >> shift),((base+texel)%width,(base+texel)//width))

    def test_work_block_address_equivalence(self):
        rng=random.Random(271828)
        for capacity in (16,32,64,128,256):
            for lod in (0,1,2):
                stride=1<<(2*lod);per_block=capacity//stride
                shift=capacity.bit_length()-1-2*lod
                self.assertEqual(per_block,1<<shift)
                for peak in (1,2,3,7,16,31,128,257,4096,65535):
                    per_tile=peak*per_block
                    indices=[0,per_block-1,per_block,per_tile-1,per_tile,per_tile+1,(1<<24)-1]
                    indices.extend(rng.randrange(1<<24) for _ in range(500))
                    for index in indices:
                        old_tile,within=divmod(index,per_tile)
                        old_block,rank=divmod(within,per_block)
                        linear_block=index>>shift
                        tile=linear_block//peak
                        block=linear_block-tile*peak
                        new_rank=(index & (per_block-1))*stride
                        self.assertEqual((tile,block,new_rank),(old_tile,old_block,rank*stride))

    def test_atlas_baker_invariants(self):
        baker=read_source((P/'Editor/Baking/SilkyGrassBaker.cs'))
        tri=read_source((P/'Editor/Placement/GrassTrianglePlacement.cs'))
        shader=read_source((P/'Shaders/GrassTriangles.cginc'))
        self.assertIn('AtlasWidth=1024',baker)
        for method in ('FloatTexture','PairTexture'):
            body=baker.split('public Texture2D '+method+'(',1)[1].split('public Texture2D ',1)[0]
            self.assertIn('Mathf.Min(AtlasWidth,Mathf.NextPowerOfTwo(Mathf.Max(1,data.Length)))',body)
        self.assertIn('return remain>128?256:remain>32?64:16',tri)
        self.assertIn('i & (width-1u)',shader)
        self.assertIn('index>>blockShift',shader)
        self.assertIn('linearBlock-tileSlot*peak',shader)
        self.assertIn('recordCoord+int2(3,0)',shader)

    def test_nested_aligned_blocks_without_duplicates(self):
        for count in [1,2,3,15,16,17,31,32,33,64,65,127,128,129,255,256,257,1000,10000]:
            for phase in range(16):
                near=active_ranks(count,phase,0)
                self.assertEqual(near,list(range(phase,count+phase)))
                for lod in (1,2):self.assertEqual(active_ranks(count,phase,lod),[r for r in near if r%(4**lod)==0])
            # Across phases even tiny triangles preserve expected LOD density.
            for lod in (1,2):
                self.assertEqual(sum(len(active_ranks(count,p,lod)) for p in range(16)),count*16//4**lod)
    def test_adaptive_blocks_preserve_rank_identity(self):
        for count in (1,16,31,32,33,64,127,128,129,192,193,256,257,1025):
            for phase in range(16):
                for policy in (0,1,2):
                    for lod in range(3):
                        ranks=[r for first,cap in blocks(count,phase,policy) for r in range(first,first+cap,4**lod) if phase<=r<phase+count]
                        self.assertEqual(ranks,active_ranks(count,phase,lod))
    def test_tight_windows_conservative(self):
        rng=random.Random(919)
        for ds in ((12,24,48),(1,2,3),(4,6,7),(7,29,512)):
            for lod,d in enumerate(ds):
                cells=set()
                for x,z,w,h in tight_windows(ds,lod):
                    for cx in range(x,x+w):
                        for cz in range(z,z+h):
                            self.assertNotIn((cx,cz),cells);cells.add((cx,cz))
                for _ in range(2500):
                    camera=(rng.uniform(-100,100),rng.uniform(-100,100))
                    theta=rng.random()*2*math.pi;r=rng.uniform(ds[lod-1] if lod else 0,d)
                    root=(camera[0]+r*math.cos(theta),camera[1]+r*math.sin(theta))
                    theta=rng.random()*2*math.pi;r=rng.uniform(0,TILE)
                    centroid=(root[0]+r*math.cos(theta),root[1]+r*math.sin(theta))
                    self.assertIn(tuple(math.floor(t/TILE)-math.floor(c/TILE) for t,c in zip(centroid,camera)),cells)
    def test_block_rounding_and_window_cost(self):
        for n,k in ((32,256),(64,128),(128,64),(256,32),(512,16)):
            base=uniform_region_cost(n,k,0)
            plans=[uniform_region_cost(n,k,p,t) for p in range(3) for t in (False,True)]
            best=min(c for c in plans if c[1]<=base[1] and c[2]<=2*base[2])
            print(f'{n:3d} roots/triangle: vertices {base[0]:,} -> {best[0]:,}; draws {base[1]} -> {best[1]}; atlas texels {base[2]:,} -> {best[2]:,}')
            self.assertLessEqual(best[0],base[0]);self.assertLessEqual(best[1],base[1])
            if n==128:self.assertLess(best[0],base[0]*.65)
    def test_barycentric_containment_uniformity_and_stability(self):
        coords=[bary(hash32(372*0x9e3779b9^r*0x85ebca6b^1978)) for r in range(10000)]
        self.assertTrue(all(u>=0 and v>=0 and u+v<=1+1e-10 for u,v in coords))
        for axis in range(2):self.assertAlmostEqual(sum(p[axis] for p in coords)/len(coords),1/3,delta=.012)
        for lod in (1,2):
            for r in active_ranks(9984,7,lod):self.assertEqual(bary(hash32(372*0x9e3779b9^r*0x85ebca6b^1978)),coords[r])
    def test_conservative_windows_and_tile_rejection(self):
        rng=random.Random(422)
        for ds in [(12,24,48),(1,2,3),(2,10,50),(32,64,128),(4,6,7)]:
            for lod,d in enumerate(ds):
                cells=set()
                for x,z,w,h in windows(ds,lod):
                    for i in range(x,x+w):
                        for j in range(z,z+h):
                            self.assertNotIn((i,j),cells);cells.add((i,j))
                for _ in range(2000):
                    camera=(rng.uniform(-1000,1000),rng.uniform(-1000,1000))
                    ang=rng.random()*2*math.pi;radius=rng.uniform(ds[lod-1] if lod else 0,d)
                    root=(camera[0]+radius*math.cos(ang),camera[1]+radius*math.sin(ang))
                    # Triangle centroid is within one longest edge of every root.
                    ang=rng.random()*2*math.pi;length=rng.uniform(0,TILE)
                    centroid=(root[0]+length*math.cos(ang),root[1]+length*math.sin(ang))
                    tx,tz=[math.floor(v/TILE) for v in centroid]
                    cx,cz=[math.floor(v/TILE) for v in camera]
                    self.assertIn((tx-cx,tz-cz),cells)
                    low=(tx*TILE-camera[0]-TILE,tz*TILE-camera[1]-TILE)
                    high=tuple(v+3*TILE for v in low)
                    nearest=tuple(max(l,-h,0) for l,h in zip(low,high));farthest=tuple(max(abs(l),abs(h)) for l,h in zip(low,high))
                    self.assertLessEqual(math.hypot(*nearest),d+1e-8)
                    if lod:self.assertGreaterEqual(math.hypot(*farthest),ds[lod-1]-1e-8)
    def test_record_payload_and_alignment(self):
        # Attribute pairs are exactly representable in binary32.
        import struct
        for hi in range(256):
            for lo in range(256):
                p=lo|(hi<<8);q=int(struct.unpack('f',struct.pack('f',p))[0]);self.assertEqual((q&255,q>>8),(lo,hi))
        # Example: 200k triangles, 925 roots/triangle, no subdivision, single species.
        ntri=200_000;nroots=925;work=sum(len(list(blocks(nroots,p))) for p in range(16))/16*ntri
        payload=(64*ntri+8*work)/2**20
        print(f'Illustrative 200k records, {nroots} roots/record: {work:,.0f} work refs, {payload:.2f} MiB before tile headers/padding')
        self.assertLess(payload,25)
    def test_shared_records_preserve_all_profile_roots_and_light(self):
        import struct
        f32=lambda x:struct.unpack('f',struct.pack('f',x))[0]
        rng=random.Random(1227)
        # Include a surface with no valid illumination, followed by one with HDR
        # illumination, and surfaces with disjoint or overlapping species masks.
        surfaces=[(g, (0,0,0,0) if g%3==0 else (g*.3,2,4,1)) for g in range(29)]
        descriptors=[]
        for g,light in surfaces:
            for _ in range(1+g%5):
                n=rng.randint(1,300);phase=rng.randrange(16);seed=rng.randrange(65536)
                descriptors.append((g,n,phase,seed))
        for old_id,(g,n,phase,seed) in enumerate(descriptors):
            desc=tuple(map(f32,(g,n,phase|(seed<<4),0)))
            geo,count,bits=map(int,desc[:3]);new_phase=bits&15;new_seed=bits>>4
            self.assertEqual((geo,count,new_phase,new_seed),(g,n,phase,seed))
            self.assertEqual(surfaces[g][1],surfaces[geo][1])
            for lod in range(3):
                old_ranks=active_ranks(n,phase,lod)
                new_ranks=active_ranks(count,new_phase,lod)
                self.assertEqual(old_ranks,new_ranks)
                for rank in old_ranks:
                    old=hash32(old_id*0x9e3779b9^rank*0x85ebca6b^seed^1999)
                    new=hash32(old_id*0x9e3779b9^rank*0x85ebca6b^new_seed^1999)
                    self.assertEqual(bary(old),bary(new))
        self.assertLess(len(surfaces)*72+len(descriptors)*16,len(descriptors)*72)
        # One profile per surface never pays for an indirection.
        for n in (1,2,1000):self.assertGreater(n*64+n*16,n*64)
        self.assertEqual(int(f32(15|(65535<<4))),1048575)

    def test_occupancy_partition_reference(self):
        def cost(tiles,distances=(12,24,48),vertices=(7,5,3),capacity=64):
            width=max(x for x,z in tiles)-min(x for x,z in tiles)+1
            height=max(z for x,z in tiles)-min(z for x,z in tiles)+1
            peak=max(tiles.values());v=d=0
            for lod,vpb in enumerate(vertices):
                areas=[w*h for x,z,w,h in windows(distances,lod)]
                if width*height<sum(areas):areas=[width*height]
                for a in areas:
                    slots=a*peak*(capacity//4**lod)
                    v+=slots*vpb;d+=math.ceil(slots/(65535//vpb))
            return v,d
        def split(tiles,condition):
            a={k:n for k,n in tiles.items() if condition(k,n)}
            b={k:n for k,n in tiles.items() if not condition(k,n)}
            self.assertFalse(a.keys()&b.keys());self.assertEqual(a|b,tiles)
            return tuple(x+y for x,y in zip(cost(a),cost(b)))
        hotspot={(x,z):128 if (x,z)==(0,0) else 1 for x in range(40) for z in range(40)}
        self.assertEqual(cost(hotspot),(11175936,172))
        self.assertEqual(split(hotspot,lambda k,n:n<=1),(156432,9))
        islands={(x,z):4 for start in (0,80) for x in range(start,start+3) for z in range(3)}
        self.assertEqual(cost(islands),(308464,7))
        self.assertEqual(split(islands,lambda k,n:k[0]<=41),(38880,6))
        uniform={(x,z):1 for x in range(40) for z in range(40)}
        self.assertGreater(split(uniform,lambda k,n:k[0]<=19)[0],cost(uniform)[0])
        rng=random.Random(119)
        for _ in range(2000):
            cam=rng.uniform(-1000,1000);origin=rng.randint(-256,256)
            self.assertEqual(math.floor((cam-origin*4)/4)+origin,math.floor(cam/4))

    def test_source_contracts(self):
        baker=read_source((P/'Editor/Baking/SilkyGrassBaker.cs'));tri=read_source((P/'Editor/Placement/GrassTrianglePlacement.cs'));shader=read_source((P/'Shaders/GrassTriangles.cginc'));renderer=read_source((P/'Shaders/SilkyGrassTriangles.shader'));field=read_source((P/'Shaders/SilkyGrassField.shader'));inspector=read_source((P/'Editor/Inspector/GrassPatchEditor.cs'))
        self.assertIn('PlanBuckets(bucket,rings,vertices,vertexLimit',tri);self.assertIn('GrassTrianglePlacement.BucketWindows(bucket.width,bucket.height,windows)',baker)
        self.assertIn('RecordTexels=4',tri);self.assertIn('baseIndex=geometryId*4u',shader)
        self.assertIn('b.PairTexture(bucket.works',baker);self.assertIn('b.FloatTexture(packed.records',baker)
        self.assertIn('id=ProfileRecordCount',tri);self.assertIn('if(geometryId<0)',tri)
        self.assertIn('sharedBytes<legacyBytes',tri);self.assertIn('new Vector4(-packed.speciesOffset',baker)
        self.assertIn('bool sharedLayout=_FieldLattice.x<0',shader);self.assertNotRegex(shader,r'\bbool\s+shared\b');self.assertIn('triId*0x9e3779b9u ^ rank*0x85ebca6bu ^ profileSeed',shader)
        self.assertIn('bakedLightIndex=geometryId',shader)
        self.assertNotIn('new List<Root>',tri);self.assertIn('GrassPlacementStorage.TriangleRecords',baker)
        self.assertIn('catch(GrassSurfaceField.OverlappingSurfacesException)',baker)
        self.assertIn('GrassTriangles.cginc',renderer);self.assertNotIn('GrassTriangles.cginc',field)
        self.assertIn('LODWeight(d,lod,rank',renderer);self.assertIn('WG_FIELD_CUSTOM',renderer)
        self.assertIn('terrain.Triangles()',tri);self.assertIn('placement.Density(center,sample.mask)',tri)
        self.assertIn('GrassLightVolumes.Generate(false,false,true)',baker)
        self.assertNotIn('Field("placementStorage"',inspector);self.assertNotIn('Field("fieldResolution"',inspector)

if __name__=='__main__':unittest.main(verbosity=2)

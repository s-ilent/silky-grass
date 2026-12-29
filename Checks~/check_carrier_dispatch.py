"""Reference for production carrier dispatch and storage, not Unity/GPU execution.
Uses the exact preview.46 windows, index topology and FP16 POSITION codes.
"""
from source_view import read_source
import math, lzma, random, struct, unittest
from pathlib import Path
from collections import Counter
import numpy as np
from check_field_first_carriers import choose_windows
from check_triangle_placement import tight_windows, windows as triangle_windows, blocks, uniform_region_cost
P=Path(__file__).resolve().parents[1]


def balanced(n,v,limit):
    cap=limit//v; draws=(n+cap-1)//cap
    return draws,(n+draws-1)//draws


def old_cells(rects):
    for x,z,w,h in rects:
        for dz in range(h):
            for dx in range(w):yield x+dx,z+dz


def field_cell(rects,index):
    x,z,width,height=rects[0]
    if len(rects)>1:
        edge,height_hole=height,rects[2][3];strip=width*edge
        wide=index<2*strip
        offset=index if wide else index-2*strip
        span=strip if wide else edge*height_hole
        second=offset>=span
        index=offset-span if second else offset
        gap=edge+height_hole
        x+=gap if not wide and second else 0
        z+=(gap if second else 0) if wide else edge
        width=width if wide else edge
    return x+index%width,z+index//width


def mesh_bytes(lod,n):
    v=7-2*lod; sections=3-lod
    ranks=np.arange(n,dtype=np.uint32)
    codes=np.empty((n,v,4),dtype='<f2')
    codes[:,:,0]=((ranks%256)/256)[:,None];codes[:,:,1]=((ranks//256)/256)[:,None]
    codes[:,:,2]=(np.arange(v)+lod*8)/32;codes[:,:,3]=1
    pattern=[]
    for j in range(sections-1):
        a=2*j;pattern.extend([a,a+2,a+1,a+1,a+2,a+3])
    pattern.extend([v-3,v-1,v-2])
    ix=(ranks[:,None]*v+np.array(pattern)).astype('<u2' if n*v<=65535 else '<u4')
    return codes.tobytes()+ix.tobytes()


def field_model(side,limit=None):
    ws=choose_windows(side,side,math.sqrt(1/512),(12,24,48))
    unique=set();draws=vertices=0
    if limit is None:
        for lod,x,z,w,h,direct in ws:
            v=7-2*lod;n=w*h;cap=65535//v;vertices+=n*v
            for start in range(0,n,cap):
                unique.add((lod,min(cap,n-start)));draws+=1
    else:
        for lod in range(3):
            n=sum(w*h for l,x,z,w,h,direct in ws if l==lod);v=7-2*lod
            d,q=balanced(n,v,limit);draws+=d;vertices+=d*q*v;unique.add((lod,q))
    raw=compressed=0
    for lod,n in unique:
        data=mesh_bytes(lod,n);raw+=len(data);compressed+=len(lzma.compress(data,preset=3))
    return draws,vertices,len(unique),raw,compressed


class CarrierDispatch(unittest.TestCase):
    def test_exact_field_window_enumeration(self):
        rng=random.Random(47)
        for _ in range(250):
            # Use a small enough lattice to exhaust all original cells, including direct plots.
            spacing=rng.uniform(.25,2)
            d0=rng.uniform(1,8);d1=d0+rng.uniform(1,8);d2=d1+rng.uniform(1,8)
            ws=choose_windows(rng.uniform(.5,80),rng.uniform(.5,80),spacing,(d0,d1,d2))
            for lod in range(3):
                rects=[(x,z,w,h) for l,x,z,w,h,_ in ws if l==lod]
                original=list(old_cells(rects))
                self.assertEqual(len(original),len(set(original)))
                self.assertEqual(original,[field_cell(rects,i) for i in range(len(original))])
                # Shader hash, rank and physical cell depend on logical coords and seed, not draw or slot.
                d,q=balanced(len(original),7-2*lod,rng.choice((31,127,1024,524288)))
                new=[field_cell(rects,start+s) for start in range(0,len(original),q) for s in range(q) if start+s<len(original)]
                self.assertEqual(original,new)

    def test_balanced_capacity_and_exact_half_slot_codes(self):
        rng=random.Random(470)
        for _ in range(20000):
            n=rng.randint(1,(1<<24)-1);limit=rng.choice((65535,131072,262144,524288));v=rng.randint(3,min(limit,2000))
            d,q=balanced(n,v,limit)
            self.assertLessEqual(q*v,limit)
            self.assertEqual(d,math.ceil(n/q));self.assertGreaterEqual(d*q,n);self.assertLess(d*q-n,d)
            self.assertLessEqual(q,524288)
        # Exhaust every slot, including beyond the maximum actually used by a 524288-vertex ribbon.
        i=np.arange(524288,dtype=np.uint32)
        x=((i%256)/256).astype(np.float16).astype(np.float32)
        y=((i//256)/256).astype(np.float16).astype(np.float32)
        np.testing.assert_array_equal(np.rint(x*256).astype(np.uint32)+256*np.rint(y*256).astype(np.uint32),i)
        for lod in range(3):
            v=7-2*lod
            for n in (65535//v,65535//v+1,524288//v):
                raw=mesh_bytes(lod,n);position=n*v*8;stride=2 if n*v<=65535 else 4
                ix=np.frombuffer(raw[position:],dtype='<u2' if stride==2 else '<u4')
                self.assertEqual(int(ix.max()),n*v-1)
                self.assertEqual(len(ix),n*(5-2*lod)*3)

    def test_triangle_group_address_preserves_tiles_blocks_and_ranks(self):
        rng=random.Random(472)
        for _ in range(80):
            a=rng.uniform(1,16);b=a+rng.uniform(1,16);c=b+rng.uniform(1,32)
            for lod in range(3):
                for windows in (triangle_windows,tight_windows):
                    rects=windows((a,b,c),lod);coords=list(old_cells(rects))
                    self.assertEqual(len(coords),len(set(coords)))
                    peak=rng.randint(1,31);cap=rng.choice((16,32,64,128,256));per=cap//(4**lod)
                    total=len(coords)*peak*per;d,q=balanced(total,7-2*lod,262144)
                    # Recover each old rectangle's offset and rank independently.
                    offsets=[];start=0
                    for x,z,w,h in rects:
                        offsets.append((start,start+w*h*peak*per,x,z,w));start+=w*h*peak*per
                    for i in [0,total-1,*[rng.randrange(total) for _ in range(20)]]:
                        begin,end,x,z,w=next(r for r in offsets if r[0]<=i<r[1]);k=i-begin
                        old_tile=k//(peak*per);old_block=(k//per)%peak;old_rank=(k%per)*4**lod
                        tile=i//(peak*per);block=(i//per)%peak;rank=(i%per)*4**lod
                        self.assertEqual((coords[tile],block,rank),((x+old_tile%w,z+old_tile//w),old_block,old_rank))
                        self.assertEqual((i//q)*q+i%q,i)
                    self.assertLess(d*q-total,d)
        # Old-valid 8M-slot rectangles cannot all share a float-addressed range.
        counts=[1<<23,1<<23,1<<23,1<<20];groups=[];n=0
        for v in counts:
            if n and n+v>=1<<24:groups.append(n);n=0
            n+=v
        if n:groups.append(n)
        self.assertEqual(sum(groups),sum(counts));self.assertTrue(all(n<1<<24 for n in groups))

    def test_reference_field_payload(self):
        for side in (1,72,600):
            old=field_model(side);new=field_model(side,524288)
            self.assertLessEqual(new[0],old[0]);self.assertLess(new[1]-old[1],100)
            if side==600:self.assertEqual((old[0],new[0]),(69,10));self.assertEqual(new[2],3)
            if side==72:self.assertEqual((old[0],new[0]),(63,9))
            print(f'{side}m: draws {old[0]} -> {new[0]}, vertices {old[1]} -> {new[1]}, unique meshes {old[2]} -> {new[2]}, raw MiB {old[3]/2**20:.3f} -> {new[3]/2**20:.3f}, synthetic LZMA MiB {old[4]/2**20:.3f} -> {new[4]/2**20:.3f}')

    def test_triangle_reference_allocation(self):
        # Hold the preview.39-46 reference allocator's selected work blocks and windows
        # fixed to isolate submission changes. Production planner may also choose a new layout.
        for roots in (32,64,128,256,512):
            nt=8192//roots;base=uniform_region_cost(roots,nt,0,False);options=[]
            for policy in range(3):
                for tight in (False,True):
                    v,d,t=uniform_region_cost(roots,nt,policy,tight)
                    if d<=base[1] and t<=2*base[2]:options.append((v,d,t,policy,tight))
            old_v,old_d,_,policy,tight=min(options)
            peak=Counter()
            for i in range(nt):peak.update(c for _,c in blocks(roots,i%16,policy))
            new_v=new_d=0
            for cap,n in peak.items():
                for lod,v in enumerate((7,5,3)):
                    area=sum(w*h for _,_,w,h in (tight_windows if tight else triangle_windows)((12,24,48),lod))
                    count=min(area,64**2)*n*(cap//4**lod)
                    d,q=balanced(count,v,262144);new_v+=d*q*v;new_d+=d
            self.assertLessEqual(new_d,old_d);self.assertLess(new_v-old_v,old_d*7)
            print(f'{roots} roots/triangle: fixed plan draws {old_d} -> {new_d}; vertices {old_v} -> {new_v}')

    def test_source_contract(self):
        field=read_source((P/'Editor/Placement/GrassSurfaceField.cs'));b=read_source((P/'Editor/Baking/SilkyGrassBaker.cs'));t=read_source((P/'Editor/Placement/GrassTrianglePlacement.cs'))
        self.assertIn('FieldRibbonVertexLimit=524288',field);self.assertIn('FieldPlantVertexLimit=131072',field);self.assertIn('TriangleVertexLimit=262144',field)
        self.assertIn('vertexCount>MaxCarrierVertices?IndexFormat.UInt32:IndexFormat.UInt16',b)
        self.assertIn('entry.windows.GroupBy(w=>w.lod)',b);self.assertIn('GrassTrianglePlacement.DispatchGroups(bucketWindows,bucket.peak,bucket.capacity)',b)
        self.assertEqual(b.count('mat.enableInstancing=false;'),2)
        self.assertIn('m.enableInstancing=keyword=="WG_NATIVE"',b)
        self.assertIn('DispatchGroups(BucketWindows(width,height,rings),peak,bucket.capacity)',t)
        self.assertIn('cost.vertices+=(long)draws*count*v',t)
        self.assertIn('slots+n>=MaxExactIndex',t)
        self.assertIn('if(vertices<=baseline/4)return 3;',t)
        self.assertIn('packedRibbon[i*vpb+j]=code',b)
        f=read_source((P/'Shaders/GrassField.cginc'));tr=read_source((P/'Shaders/GrassTriangles.cginc'))
        self.assertIn('index>=(uint)FIELD_DISPATCH.z',f);self.assertIn('index>=(uint)_TriDispatch.y',tr)
        self.assertIn('TriLoad(_TriWindowMap,(uint)_TriDispatch.x,tileSlot)',tr)
        for n in ('SilkyGrassField','SilkyGrassTriangles'):
            source=read_source((P/'Shaders'/f'{n}.shader'));shadow=read_source((P/'Shaders'/f'{n}Shadow.cginc'))
            self.assertIn('Dispatch("',source);self.assertNotIn('SV_VertexID',source);self.assertNotIn('SV_VertexID',shadow)

if __name__=='__main__':unittest.main(verbosity=2)

"""Model the bounded block-list planner and check conservative LOD coverage.
Not a Unity or GPU execution test. Actual compiler results are recorded separately.
"""
from source_view import read_source
import math, random, unittest
from pathlib import Path
from collections import defaultdict
from check_field_first_carriers import choose_windows
from check_carrier_dispatch import balanced
P=Path(__file__).resolve().parents[1]


def plan(tiles,w,h,res,spacing,lod,inner,outer,baseline,budget=512*1024):
    best=None;target=baseline*3//4;ex,ez=w*res,h*res
    margin=.001+max(ex,ez,outer)*.000002
    fine_shift=max(2,min(12,math.floor(math.log2(4/spacing))))
    def accept(blocks,shift,count,headers=None,bin_size=0,bx=0,bz=0,width=0,height=0):
        nonlocal best
        if headers is None: data=list(blocks)
        else:
            data=[(0,0)]*(width*height);unique={}
            for i,items in sorted(headers.items()):
                key=tuple(items)
                if key not in unique:
                    unique[key]=len(data);data.extend(blocks[j] for j in items)
                data[i]=(unique[key],len(items))
                if len(data)*4>budget:return
        aw=1
        while aw<min(len(data),256):aw*=2
        nbytes=math.ceil(len(data)/aw)*aw*4
        slots=count*(1<<(2*shift))
        if nbytes<=budget and (best is None or (slots,nbytes)<(best['slots'],best['bytes'])):
            best=dict(slots=slots,bytes=nbytes,data=data,shift=shift,bin=bin_size,bx=bx,bz=bz,w=width,h=height)
    for fs in range(fine_shift,min(12,fine_shift+1)+1):
        shift=fs-lod;size=1<<(2*shift);peak_max=target//size
        if not peak_max:continue
        world=(1<<fs)*spacing;tile=16*res;blocks=set();visits=0
        for x,z in tiles:
            if max(math.floor((min((z+1)*tile,ez)+margin)/world),math.floor((min((x+1)*tile,ex)+margin)/world))>65535:
                visits=1000001;break
            for j in range(max(0,math.floor((z*tile-margin)/world)),math.floor((min((z+1)*tile,ez)+margin)/world)+1):
                for k in range(max(0,math.floor((x*tile-margin)/world)),math.floor((min((x+1)*tile,ex)+margin)/world)+1):
                    blocks.add((k,j));visits+=1
            if len(blocks)>32767 or visits>1000000:break
        if not blocks or len(blocks)>32767 or visits>1000000:continue
        blocks=sorted(blocks,key=lambda p:(p[1],p[0]))
        if len(blocks)<=peak_max:accept(blocks,shift,len(blocks))
        for bin in (4,8):
            bx=bz=math.floor((-outer-margin)/bin)
            width=math.floor((ex+outer+margin)/bin)-bx+1;height=math.floor((ez+outer+margin)/bin)-bz+1
            if width*height*4>budget:continue
            lists=defaultdict(list);peak=visits=0;overflow=False
            r=outer+margin;rin=max(0,inner-margin)
            for bi,(x,z) in enumerate(blocks):
                x0,x1=x*world-margin,(x+1)*world+margin;z0,z1=z*world-margin,(z+1)*world+margin
                for j in range(max(0,math.floor((z0-r)/bin)-bz),min(height-1,math.floor((z1+r)/bin)-bz)+1):
                    for k in range(max(0,math.floor((x0-r)/bin)-bx),min(width-1,math.floor((x1+r)/bin)-bx)+1):
                        visits+=1
                        if visits>1000000:overflow=True;break
                        cx,cz=(k+bx)*bin,(j+bz)*bin
                        dx,dz=max(0,cx-x1,x0-cx-bin),max(0,cz-z1,z0-cz-bin)
                        if dx*dx+dz*dz>r*r:continue
                        dx,dz=max(abs(cx-x1),abs(cx+bin-x0)),max(abs(cz-z1),abs(cz+bin-z0))
                        if dx*dx+dz*dz<rin*rin:continue
                        l=lists[j*width+k];l.append(bi);peak=max(peak,len(l))
                        if peak>peak_max:overflow=True;break
                    if overflow:break
                if overflow:break
            if not overflow and peak and (best is None or peak*size<best['slots']):accept(blocks,shift,peak,lists,bin,bx,bz,width,height)
    return best


def list_for(p,cx,cz):
    if not p['bin']:return p['data']
    x=math.floor(cx/p['bin'])-p['bx'];z=math.floor(cz/p['bin'])-p['bz']
    if not(0<=x<p['w'] and 0<=z<p['h']):return []
    start,count=p['data'][z*p['w']+x];return p['data'][start:start+count]


def reference(tiles,w,h,res,spacing=math.sqrt(1/512),distances=(12,24,48)):
    ws=choose_windows(w*res,h*res,spacing,distances);rows=[]
    for lod,outer in enumerate(distances):
        base=sum(x[3]*x[4] for x in ws if x[0]==lod);inner=distances[lod-1] if lod else 0
        p=plan(tiles,w,h,res,spacing,lod,inner,outer,base);n=p['slots'] if p else base
        d,q=balanced(base,7-2*lod,524288);d2,q2=balanced(n,7-2*lod,524288)
        rows.append((base,n,d,d2,d*q*(7-2*lod),d2*q2*(7-2*lod),p['bytes'] if p else 0,p))
    def raw(n,lod):
        v=7-2*lod;_,q=balanced(n,v,524288)
        return q*(v*8+(5-2*lod)*3*(4 if q*v>65535 else 2))
    # The baker accepts a single-ribbon plan only when raw referenced mesh
    # plus lookup payload across the LODs does not increase.
    if sum(raw(r[1],lod)+r[6] for lod,r in enumerate(rows))>sum(raw(r[0],lod) for lod,r in enumerate(rows)):
        rows=[(r[0],r[0],r[2],r[2],r[4],r[4],0,None) for r in rows]
    return rows


def examples():
    for name,tiles in [
        ('four 32m beds',{(x+ox,z+oz) for ox in (0,71) for oz in (0,71) for x in range(4) for z in range(4)}),
        ('four 128m beds',{(x+ox,z+oz) for ox in (0,59) for oz in (0,59) for x in range(16) for z in range(16)}),
        ('8m perimeter',{(x,z) for x in range(75) for z in range(75) if min(x,z,74-x,74-z)==0}),
        ('four 8m beds',{(x,z) for x in (0,74) for z in (0,74)}),
        ('single 8m verge',{(x,37) for x in range(75)}),
    ]:
        rows=reference(tiles,1200,1200,.5);print(name, [r[:7] for r in rows], 'totals', [sum(r[i] for r in rows) for i in range(7)], 'modes',[(r[-1]['bin'],r[-1]['shift']) if r[-1] else None for r in rows])


class SparseDispatch(unittest.TestCase):
    def test_no_loss_or_duplicate_blocks(self):
        rng=random.Random(5101);accepted=0
        for _ in range(50):
            w,h=rng.randrange(128,384),rng.randrange(128,384);res=rng.choice((.125,.25,.5,1));spacing=rng.uniform(.13,.4)
            tiles={(rng.randrange(math.ceil(w/16)),rng.randrange(math.ceil(h/16))) for _ in range(rng.randrange(2,10))}
            ws=choose_windows(w*res,h*res,spacing,(12,24,48))
            for lod,outer in enumerate((12,24,48)):
                inner=(0,12,24)[lod];base=sum(x[3]*x[4] for x in ws if x[0]==lod)
                p=plan(tiles,w,h,res,spacing,lod,inner,outer,base)
                if p is None:continue
                accepted+=1;self.assertLessEqual(p['slots'],base*3//4);self.assertLessEqual(p['bytes'],512*1024)
                step=1<<lod;q=1<<p['shift'];world=q*step*spacing
                for _ in range(100):
                    tx,tz=rng.choice(sorted(tiles));x=rng.uniform(tx*16*res,min((tx+1)*16,w)*res);z=rng.uniform(tz*16*res,min((tz+1)*16,h)*res)
                    # Every physical position belongs to exactly one 4-aligned logical block.
                    # XOR stays within that block, regardless of the permutation and LOD.
                    radius=rng.uniform(inner,outer);angle=rng.uniform(0,math.tau);cx=x+math.cos(angle)*radius;cz=z+math.sin(angle)*radius
                    blocks=list_for(p,cx,cz);self.assertEqual(len(blocks),len(set(blocks)))
                    self.assertIn((math.floor(x/world),math.floor(z/world)),blocks)
                    self.assertLessEqual(len(blocks)*q*q,p['slots'])
        self.assertGreater(accepted,20)
    def test_budget_and_dense_fallback(self):
        self.assertIsNone(plan({(0,0)},128,128,.5,.05,0,0,12,1000,budget=3))
        self.assertIsNone(plan({(x,z) for x in range(16) for z in range(16)},256,256,.5,.05,0,0,12,250000))
    def test_exact_uint_encoding(self):
        rng=random.Random(5102)
        for _ in range(10000):
            x,z=rng.randrange(65536),rng.randrange(65536)
            packed=x|(z<<16);self.assertEqual((packed&65535,packed>>16),(x,z))
            start,count=rng.randrange(131072),rng.randrange(32768)
            packed=start|(count<<17);self.assertEqual((packed&131071,packed>>17),(start,count))
        self.assertEqual((131071|(32767<<17)),0xffffffff)
    def test_reference_sparse_footprints(self):
        rows=reference({(x,37) for x in range(75)},1200,1200,.5)
        self.assertLess(sum(r[5] for r in rows),sum(r[4] for r in rows))
        self.assertLessEqual(sum(r[3] for r in rows),sum(r[2] for r in rows))
    def test_source_contract(self):
        src=read_source((P/'Editor/Dispatch/GrassSparseDispatch.cs'));shader=read_source((P/'Shaders/GrassField.cginc'));b=read_source((P/'Editor/Baking/SilkyGrassBaker.cs'))
        self.assertIn('int target=baseline*3/4',src);self.assertIn('peak>maxCount',src);self.assertIn('MaxFieldBytes-sparseBytes',b)
        self.assertIn('if(entry.work!=null)entry.work.Bind(mat)',b);self.assertIn('ribbonSpecies<=1',b);self.assertIn('if(ribbonNewBytes>ribbonOldBytes)',b)
        self.assertIn('if(block>=(header>>17))return false',shader);self.assertIn('int2 logical=((blockCell<<workShift)',shader)
        self.assertEqual(read_source((P/'Shaders/SilkyGrassField.shader')).count('#pragma shader_feature_local_vertex _ WG_FIELD_WORK'),2)

if __name__=='__main__':
    import sys
    if '--examples' in sys.argv:examples()
    else:unittest.main(verbosity=2)

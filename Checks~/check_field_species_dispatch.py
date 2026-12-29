"""Reference port of the pair planner and exact address coverage. Not a Unity run."""
from source_view import read_source
import math, random, unittest
from collections import Counter, defaultdict
from pathlib import Path
from check_field_first_carriers import choose_windows, root
from check_carrier_dispatch import balanced, field_cell
P=Path(__file__).resolve().parents[1]


def mesh_bytes(q,lod,stride=8):
    v=q*(7-2*lod)
    return v*stride+q*(5-2*lod)*3*(4 if v>65535 else 2)


def plan(ranges,lod,limit=524288,stride=8):
    v=7-2*lod
    def size(n):return balanced(n,v,limit)[1]
    def count(n):return balanced(n,v,limit)[0]
    refs=Counter(size(n) for _,n,_ in ranges)
    original=sum(mesh_bytes(n,lod,stride) for n in refs);current=original
    budget=original+max(1048576,original//4)
    available=sorted((p,n) for p,n,ok in ranges if ok);paired=set();result=[]
    while len(available)>1:
        best=None
        for i,(p,n) in enumerate(available):
            for j in range(i+1,len(available)):
                other,m=available[j];total=n+m
                if count(total)>=count(n)+count(m):continue
                x,y,z=size(n),size(m),size(total)
                refs[x]-=1;refs[y]-=1
                delta=(mesh_bytes(z,lod,stride) if refs[z]==0 else 0)-(mesh_bytes(x,lod,stride) if refs[x]==0 else 0)-(mesh_bytes(y,lod,stride) if x!=y and refs[y]==0 else 0)
                refs[x]+=1;refs[y]+=1
                if current+delta<=budget and (best is None or delta<best[0]):best=(delta,i,j)
        if best is None:break
        delta,i,j=best;a,n=available[i];b,m=available[j];q=size(n+m)
        refs[size(n)]-=1;refs[size(m)]-=1;refs[q]+=1;current+=delta
        for start in range(0,n+m,q):
            if start>=n:result.append((b,start-n,q,-1,0))
            elif start+q<=n:result.append((a,start,q,-1,0))
            else:result.append((a,start,q,b,n-start))
        paired.update((a,b));available.pop(j);available.pop(i)
    for p,n,_ in ranges:
        if p not in paired:
            q=size(n)
            result.extend((p,start,q,-1,0) for start in range(0,n,q))
    assert current==sum(mesh_bytes(n,lod,stride) for n,c in refs.items() if c>0)
    return result,original,budget


class SpeciesDispatch(unittest.TestCase):
    def verify(self,ranges,lod,limit=524288,stride=8):
        counts={p:n for p,n,_ in ranges};eligible={p for p,n,ok in ranges if ok};v=7-2*lod
        draws,original,budget=plan(ranges,lod,limit,stride)
        old=sum(balanced(n,v,limit)[0] for _,n,_ in ranges)
        self.assertLessEqual(len(draws),old)
        self.assertLessEqual(sum(mesh_bytes(q,lod,stride) for q in set(d[2] for d in draws)),budget)
        coverage=defaultdict(list)
        for p,start,q,other,split in draws:
            self.assertLessEqual(q*v,limit)
            if other>=0:
                self.assertIn(p,eligible);self.assertIn(other,eligible);self.assertNotEqual(p,other)
                self.assertTrue(0<split<q);self.assertEqual(start+split,counts[p]);coverage[p].append((start,start+split))
                coverage[other].append((0,min(q-split,counts[other])))
            else:coverage[p].append((start,min(start+q,counts[p])))
        for p,n in counts.items():
            end=0
            for a,b in sorted(coverage[p]):self.assertEqual(a,end);self.assertGreater(b,a);end=b
            self.assertEqual(end,n)
        self.assertLess(sum(d[2] for d in draws)-sum(counts.values()),len(draws)+1)
        return draws,old,original

    def test_random_ranges_and_eligibility(self):
        rng=random.Random(512)
        for _ in range(600):
            ranges=[(p,rng.randint(1,200000),rng.random()>.25) for p in range(rng.randint(1,12))]
            self.verify(ranges,rng.randrange(3),rng.choice((65535,524288)),rng.choice((8,12)))

    def test_small_field_pair(self):
        for lod in range(3):
            draws,old,_=self.verify([(0,256,True),(1,144,True)],lod)
            self.assertEqual(old,2);self.assertEqual(draws,[(0,0,400,1,256)])
            draws,old,_=self.verify([(0,256,True),(1,144,False)],lod)
            self.assertEqual(len(draws),2);self.assertTrue(all(d[3]<0 for d in draws))

    def test_reference_field_mixtures(self):
        for side in (1,24,72,600):
            for shares in ((1,),(.5,.5),(.8,.2),(.6,.3,.1),(.25,)*4,(.9,.05,.05)):
                old=new=pair=vertices=previous_vertices=old_bytes=new_bytes=0
                for lod in range(3):
                    v=7-2*lod
                    ranges=[(p,sum(w*h for l,x,z,w,h,d in choose_windows(side,side,math.sqrt(1/(512*f)),(12,24,48)) if l==lod),True) for p,f in enumerate(shares)]
                    draws,count,raw=self.verify(ranges,lod)
                    old+=count;new+=len(draws);pair+=sum(d[3]>=0 for d in draws)
                    old_bytes+=raw;new_bytes+=sum(mesh_bytes(q,lod) for q in set(d[2] for d in draws))
                    previous_vertices+=sum(math.prod(balanced(n,v,524288))*v for _,n,_ in ranges);vertices+=sum(d[2]*v for d in draws)
                self.assertLessEqual(new,old);self.assertLessEqual(vertices-previous_vertices,new*7)
                if len(shares)==1:self.assertEqual((old,old_bytes,previous_vertices),(new,new_bytes,vertices))
                print(f'{side}m shares {shares}: {old}->{new} draws ({pair} paired), {previous_vertices}->{vertices} vertices, {old_bytes/2**20:.3f}->{new_bytes/2**20:.3f} MiB raw mesh')

    def test_shader_selector_preserves_logical_cells_and_roots(self):
        # Use differently spaced direct and camera-relative ranges. Draw-boundary
        # selection must retain every original lattice address, including IDs.
        rng=random.Random(29);side=24
        for lod in range(3):
            specs=[]
            for pi,density in enumerate((350,162)):
                spacing=math.sqrt(1/density);ws=[(x,z,w,h,d) for l,x,z,w,h,d in choose_windows(side,side,spacing,(12,24,48)) if l==lod]
                specs.append((spacing,ws,sum(w*h for x,z,w,h,d in ws)))
            draws,_,_=self.verify([(p,s[2],True) for p,s in enumerate(specs)],lod)
            for p,start,q,other,split in draws:
                samples=set([0,q-1,*([split-1,split] if other>=0 else []),*[rng.randrange(q) for _ in range(100)]])
                for slot in samples:
                    profile=other if other>=0 and slot>=split else p
                    index=slot-split if profile==other else slot+start
                    spacing,ws,total=specs[profile]
                    if index>=total:continue
                    cells=[w[:4] for w in ws]
                    x,z=field_cell(cells,index);step=1<<lod
                    if not ws[0][4]:x+=math.floor(7/(spacing*step));z+=math.floor(9/(spacing*step))
                    ident=root(x*step,z*step,1978^(profile*0x9e3779b9),spacing)
                    # Recover pre-merge rectangle addressing independently.
                    old=index
                    for ox,oz,w,h,direct in ws:
                        if old<w*h:
                            ox+=old%w;oz+=old//w
                            if not direct:ox+=math.floor(7/(spacing*step));oz+=math.floor(9/(spacing*step))
                            self.assertEqual(ident,root(ox*step,oz*step,1978^(profile*0x9e3779b9),spacing));break
                        old-=w*h

    def test_source_contract(self):
        source=read_source((P/'Shaders/GrassField.cginc'));shader=read_source((P/'Shaders/SilkyGrassField.shader'));shadow=read_source((P/'Shaders/SilkyGrassFieldShadow.cginc'));b=read_source((P/'Editor/Baking/SilkyGrassBaker.cs'));planner=read_source((P/'Editor/Dispatch/GrassFieldDispatch.cs'))
        for name,legacy in [('LATTICE','_FieldLattice'),('WINDOW','_FieldWindow'),('DISPATCH','_FieldDispatch'),('HEIGHT_MAX','_HeightMax'),('WIDTH_MAX','_WidthRange.y'),('SPECIES','(uint)_FieldSpecies')]:
            self.assertIn(f'#define FIELD_{name} {legacy}',source)
        self.assertIn('slot-=(uint)_FieldPairInfo.z',source);self.assertIn('speciesIndex=(uint)_FieldPairInfo.y',source)
        self.assertIn('if(fieldSecondary)profile=_FieldPairProfile',shader);self.assertIn('if(fieldSecondary)profile=_FieldPairProfile',shadow)
        self.assertIn('if(fieldSecondary)baseTint=lerp(_FieldPairRootColor.rgb,_FieldPairTipColor.rgb,t)',shader)
        self.assertNotIn('_FieldPairRootColor.rgb',shadow)
        self.assertIn('pairable=r.work==null && !field.paintTextures.ContainsKey(r.profile)',b);self.assertIn('mat.enableInstancing=false',b)
        self.assertIn('Count(total)>=Count(a.slots)+Count(b.slots)',planner);self.assertIn('current+delta>budget',planner)

if __name__=='__main__':unittest.main(verbosity=2)

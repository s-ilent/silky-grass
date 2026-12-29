"""Reference sparse staging / dense promotion model and affine order contracts.
Unity's actual managed implementation is also exercised by the EditMode suite.
"""
from source_view import read_source
from pathlib import Path
import random, unittest
from check_sparse_field import layout, lookup, T, ceildiv
P=Path(__file__).resolve().parents[1]

class Raster:
    def __init__(self,w,h,tiled=True):
        self.w,self.h=w,h;self.tiles={} if tiled else None;self.dense={} if not tiled else None
        self.promoted=False
    def add(self,x,z,value):
        if self.tiles is not None:
            key=x//T,z//T
            if key not in self.tiles and 2*(len(self.tiles)+1)*T*T>self.w*self.h:
                self.dense={p:v for tile in self.tiles.values() for p,v in tile.items()}
                self.tiles=None;self.promoted=True
            else:
                self.tiles.setdefault(key,{}).setdefault((x,z),value)
                return
        self.dense.setdefault((x,z),value)
    def cells(self):
        return self.w*self.h if self.tiles is None else len(self.tiles)*T*T
    def pack(self,limit=16384):
        data=self.dense if self.tiles is None else {p:v for tile in self.tiles.values() for p,v in tile.items()}
        old=layout(self.w,self.h,data,limit) if len(data)*2<=self.w*self.h else None
        if self.promoted:assert old is None
        if old is None:return None,data
        if self.tiles is not None:
            # Rebuild the map from first occupied logical indices per tile,
            # without walking the empty full-resolution field.
            ordered=sorted(self.tiles,key=lambda tile:min(z*self.w+x for x,z in self.tiles[tile]))
            mw=ceildiv(self.w,T)
            mapping={z*mw+x:i+1 for i,(x,z) in enumerate(ordered)}
            assert old[-1]==mapping
        return old,{lookup(old,*p):v for p,v in data.items()}

class SparseRaster(unittest.TestCase):
    def test_out_of_order_payload_and_fallback_parity(self):
        rng=random.Random(52)
        sparse=dense=0
        for _ in range(350):
            w,h=rng.randrange(65,181),rng.randrange(65,181)
            cells=[(rng.randrange(w),rng.randrange(h)) for j in range(rng.randrange(1,250))]
            values=[(rng.randrange(65536),rng.getrandbits(32),rng.getrandbits(32),rng.randrange(32),rng.random() if rng.random()<.5 else None) for j in cells]
            ref=Raster(w,h,False);new=Raster(w,h)
            for p,v in zip(cells,values):ref.add(*p,v);new.add(*p,v)
            a,b=ref.pack(),new.pack();self.assertEqual(a,b)
            if a[0]:sparse+=1
            else:dense+=1
        self.assertGreater(sparse,0);self.assertGreater(dense,0)
    def test_partial_tiles_and_first_sample_order(self):
        a=Raster(129,145);b=Raster(129,145,False)
        for i,p in enumerate(((0,15),(17,0),(128,144),(0,0),(0,0),(50,35))):
            a.add(*p,i);b.add(*p,i)
        plan,data=a.pack();self.assertEqual((plan,data),b.pack());self.assertEqual(data[lookup(plan,0,0)],3)
        self.assertEqual(data[lookup(plan,128,144)],2)
        self.assertEqual(a.cells(),4*256)
        self.assertEqual(a.pack(limit=16),b.pack(limit=16))
    def test_dense_promotion_proof(self):
        for w,h in ((129,145),(1200,1200),(64,71),(17,17)):
            a=Raster(w,h)
            for z in range(0,h,T):
                for x in range(0,w,T):a.add(x,z,(x,z))
            self.assertTrue(a.promoted);self.assertEqual(a.cells(),w*h)
            self.assertIsNone(a.pack()[0])
            self.assertEqual(len(a.pack()[1]),ceildiv(w,T)*ceildiv(h,T))
    def test_affine_reference_and_tie_breaking(self):
        def basis(points):
            a=min(points,key=lambda p:(p[1],p[0]));dist=lambda p:(p[0]-a[0])**2+(p[1]-a[1])**2
            b=max(points,key=lambda p:(dist(p),-p[1],-p[0]));dx,dz=b[0]-a[0],b[1]-a[1]
            cross=lambda p:dx*(p[1]-a[1])-dz*(p[0]-a[0])
            c=max(points,key=lambda p:(abs(cross(p)),-p[1],-p[0]))
            return a,b,c,cross(c)
        rng=random.Random(5200)
        for _ in range(1000):
            # The symmetric cases deliberately produce far/third ties.
            points=list({(rng.randrange(32),rng.randrange(32)) for i in range(20)}|{(0,0),(31,31),(0,31),(31,0)})
            row=sorted(points,key=lambda p:(p[1],p[0]));a=row[0];b=max(row,key=lambda p:(p[0]-a[0])**2+(p[1]-a[1])**2)
            cross=lambda p:(b[0]-a[0])*(p[1]-a[1])-(b[1]-a[1])*(p[0]-a[0]);c=max(row,key=lambda p:abs(cross(p)))
            rng.shuffle(points);self.assertEqual(basis(points),(a,b,c,cross(c)))
    def test_reference_payload(self):
        for side in (8,32,128):
            n=side*2;w=h=1200
            a=Raster(w,h)
            for x0,z0 in ((0,0),(w-n,0),(0,h-n),(w-n,h-n)):
                for z in range(z0,z0+n,T):
                    for x in range(x0,x0+n,T):a.add(x,z,1)
            self.assertEqual(a.cells(),4*n*n)
            print(f'four {side}m beds: {w*h:,} -> {a.cells():,} allocated cells; {w*h*16/2**20:.3f} -> {a.cells()*16/2**20:.3f} MiB (geometry, attributes, colour)')
    def test_source_contract(self):
        f=read_source((P/'Editor/Placement/GrassSurfaceField.cs'));l=read_source((P/'Editor/Lighting/GrassGroundLightmap.cs'));b=read_source((P/'Editor/Baking/SilkyGrassBaker.cs'))
        for t in ('new Tile[checked(mapWidth*mapHeight)]','tile=new Tile(SparseTile*SparseTile,colors,mixtures)','tile.firstLogical=Math.Min','order.Sort((a,b)=>tiles[a].firstLogical.CompareTo(tiles[b].firstLogical))','if(promoted || !supported','tiles[t]=null','sparse=raster.Choose','var packed=raster.Pack(sparse)','raster.SetLight(tile,cell,q.bakedLight)'):
            self.assertIn(t,f)
        self.assertLess(f.index('if(weight==0)continue;'),f.index('var tile=raster.Cell(x,z,out int cell)'))
        for t in ('logical<farLogical','logical<thirdLogical','float x=logical%width-u.w','if(id==0 || (slot!=0 && id!=slot)'):
            self.assertIn(t,l)
        self.assertIn('Silky Grass raster staging:',b)
if __name__=='__main__':unittest.main(verbosity=2)

"""Model exact 16-cell tile remapping; C# / GPU execution is covered separately."""
from source_view import read_source
import math, random, unittest
from pathlib import Path
P=Path(__file__).resolve().parents[1]
T=16

def ceildiv(a,b):return (a+b-1)//b

def layout(w,h,occupied,limit=16384):
    mw,mh=ceildiv(w,T),ceildiv(h,T)
    if min(limit,T)!=T or max(mw,mh)>limit:return None
    tiles=sorted({(y//T)*mw+x//T for x,y in occupied})
    # C# assigns IDs in first occupied cell scan order, not tile-major order.
    first={}
    for x,y in sorted(occupied,key=lambda p:p[1]*w+p[0]):
        key=(y//T)*mw+x//T
        if key not in first:first[key]=len(first)+1
    count=len(tiles)
    if count==0 or count>65535:return None
    cap=limit//T;cols=1<<(math.isqrt(count-1)).bit_length()
    while cols>cap:cols//=2
    rows=ceildiv(count,cols)
    if rows>cap:return None
    aw,ah=cols*T,rows*T
    if aw*ah*4+2*mw*mh>2*w*h:return None
    return mw,mh,cols,aw,ah,first

def lookup(plan,x,y):
    mw,mh,cols,aw,ah,tiles=plan
    n=tiles.get(y//T*mw+x//T,0)
    if not n:return None
    i=n-1;shift=cols.bit_length()-1
    return (i&(cols-1))*T+(x&15),(i>>shift)*T+(y&15)

class SparseField(unittest.TestCase):
    def test_exact_mapping_all_cells_and_payloads(self):
        r=random.Random(5050);accepted=0
        for _ in range(200):
            w,h=r.randrange(65,161),r.randrange(65,161)
            occupied={(r.randrange(w),r.randrange(h)) for j in range(r.randrange(1,22))}
            plan=layout(w,h,occupied)
            if not plan:continue
            accepted+=1;mw,mh,cols,aw,ah,tiles=plan
            storage={};seen=set()
            for y in range(h):
                for x in range(w):
                    pos=lookup(plan,x,y)
                    if pos is None:
                        self.assertNotIn((x,y),occupied);continue
                    self.assertTrue(0<=pos[0]<aw and 0<=pos[1]<ah)
                    self.assertNotIn(pos,seen);seen.add(pos)
                    # Encode exact data words, material/mixture indices and source
                    # addresses; holes in occupied tiles retain zero coverage.
                    storage[pos]=(x,y,255 if (x,y) in occupied else 0,(x*17+y)%65536)
            for x,y in occupied:self.assertEqual(storage[lookup(plan,x,y)],(x,y,255,(x*17+y)%65536))
            self.assertLessEqual(aw*ah*4+mw*mh*2,2*w*h)
        self.assertGreater(accepted,100)
    def test_dense_and_tiny_stay_dense(self):
        self.assertIsNone(layout(128,128,{(x,y) for y in range(128) for x in range(128)}))
        self.assertIsNone(layout(1,1,{(0,0)}))
        self.assertIsNone(layout(128,128,set()))
        self.assertIsNone(layout(1025,2,{(0,0)},32))
    def test_block_alignment_and_partial_edge(self):
        w,h=129,145;plan=layout(w,h,{(0,0),(128,144),(27,41)})
        self.assertIsNotNone(plan)
        for x,y in ((0,0),(128,144),(27,41)):
            a,b=lookup(plan,x,y)
            self.assertEqual((a%4,b%4),(x%4,y%4))
            self.assertEqual((a%16,b%16),(x%16,y%16))
    def test_reference_storage(self):
        w=h=1200
        for name,rects in [('four 32m corner beds',[(0,0,64,64),(1136,0,64,64),(0,1136,64,64),(1136,1136,64,64)]),('four 128m corner fields',[(0,0,256,256),(944,0,256,256),(0,944,256,256),(944,944,256,256)]),('8m perimeter verge',[(0,0,1200,16),(0,1184,1200,16),(0,16,16,1168),(1184,16,16,1168)])]:
            occ={(x,y) for a,b,c,d in rects for y in range(b,b+d) for x in range(a,a+c)}
            plan=layout(w,h,occ);self.assertIsNotNone(plan)
            mw,mh,cols,aw,ah,tiles=plan
            before=w*h*6.5;after=aw*ah*6.5+mw*mh*2
            print(f'{name}: {len(occ):,} occupied, {aw*ah:,} stored, {before/2**20:.3f} -> {after/2**20:.3f} MiB')
            self.assertLess(after,before/2)
    def test_source_contract(self):
        f=read_source((P/'Editor/Placement/GrassSurfaceField.cs'));s=read_source((P/'Shaders/GrassField.cginc'));shader=read_source((P/'Shaders/SilkyGrassField.shader'))
        self.assertIn('occupied*2L>(long)width*height',f)
        self.assertIn('TryAffine(plan.width,packedGeometry,packedAttributes,bakedLight,sparse?.LogicalIndex(plan.width))',f)
        self.assertLess(f.index('var packedGeometry='),f.index('TryAffine(plan.width,packedGeometry,packedAttributes,bakedLight,sparse?.LogicalIndex(plan.width))'))
        self.assertIn('sampler.lightmaps.Texture(storageWidth,storageHeight,bakedLight',f)
        self.assertIn('var bakedLight=packed.light;',f)
        self.assertIn('int2 paintCell=cell-(int2)_FieldPaintRect.xy;',s)
        self.assertIn('float2 rel=local-(float2(cell)+.5)*_FieldGrid.z;',s)
        self.assertIn('#if defined(WG_GROUND_LIGHTMAP_AFFINE)\n    bakedLightCell=cell;\n    #else\n    bakedLightCell=texel;',s)
        for name in ('Geom','Attr','Color','Mixture','Gradient'):self.assertIn('_Field'+name+'.Load(int3(texel,0))',s)
        self.assertLess(s.index('if(tile==0u)return false;'),s.index('_FieldGeom.Load'))
        self.assertEqual(shader.count('#pragma shader_feature_local_vertex _ WG_FIELD_SPARSE'),2)
if __name__=='__main__':unittest.main(verbosity=2)

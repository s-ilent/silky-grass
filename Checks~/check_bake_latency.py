"""Reference models for the shipping size policy and field raster work. Not Unity timings."""
from source_view import read_source
import math, random, unittest, struct, hashlib
from pathlib import Path
import numpy as np
P=Path(__file__).resolve().parents[1]/'Editor'

def dims(lo,hi,r):
    return tuple(max(1,math.ceil((b-math.floor(a/r)*r)/r)) for a,b in zip(lo,hi))

def resolution(lo,hi):
    if math.prod(dims(lo,hi,.125))<=512*1024:return .125
    r=.25
    while r<2 and math.prod(dims(lo,hi,r))>2*1024*1024:r*=2
    return r

def axis(o,step,cells,g,r,count):
    o,step,g,r=map(np.float32,(o,step,g,r)); i=np.arange(cells,dtype=np.float32)
    lo=o+i*step;hi=o+(i+np.float32(1))*step
    first=np.maximum(0,np.ceil((lo-g)/r-np.float32(.5)))
    last=np.minimum(count-1,np.floor((hi-g)/r-np.float32(.5)))
    return np.flatnonzero(first<=last)

class BakeLatency(unittest.TestCase):
    def test_budget_and_size(self):
        for side,r in [(1,.125),(72,.125),(100,.25),(256,.25),(400,.5),(600,.5),(1000,1),(2000,2)]:
            self.assertEqual(resolution((0,0),(side,side)),r)
        n=math.prod(dims((0,0),(600,600),.5));self.assertEqual(n,1440000)
        self.assertAlmostEqual(n*6.5/2**20,8.9263916015625)
        self.assertAlmostEqual(n*16/2**20,21.97265625)
    def test_aligned_boundary_and_axis_parity(self):
        self.assertEqual(axis(0,.25,2,0,.5,1).tolist(),[0,1])
        rng=random.Random(46)
        for _ in range(1200):
            o=rng.uniform(-500,500);step=rng.uniform(.02,2);cells=rng.randrange(1,256);r=rng.choice([.125,.25,.5,1,2]);g=math.floor(o/r)*r
            count=math.ceil((o+step*cells-g)/r)
            # Original raster bounds (float32 at every operation).
            oo,ss,gg,rr=map(np.float32,(o,step,g,r)); expected=[]
            for i in range(cells):
                a=oo+np.float32(i)*ss;b=oo+np.float32(i+1)*ss
                first=max(0,math.ceil(np.float32((a-gg)/rr-np.float32(.5))))
                last=min(count-1,math.floor(np.float32((b-gg)/rr-np.float32(.5))))
                if first<=last:expected.append(i)
            self.assertEqual(axis(o,step,cells,g,r,count).tolist(),expected)
    def test_heightmap_work_model(self):
        for cells in (1024,2048,4096):
            for r in (.25,.5):
                n=len(axis(0,600/cells,cells,0,r,round(600/r)))
                count=2*n*n
                self.assertLessEqual(count,2*cells*cells)
                print(f'600m / {cells+1} height samples / {r}m grid: {count:,} raster triangles of {2*cells*cells:,} source triangles')
        n=len(axis(0,600/4096,4096,0,.5,1200))
        self.assertLess(2*n*n,3_000_000)
    def test_bulk_float_stream_and_holes(self):
        rng=np.random.default_rng(46);a=rng.normal(size=(129,137,7)).astype('<f4');holes=rng.integers(0,2,(129,137),dtype=np.uint8)
        old=b''.join(struct.pack('<f',v) for v in a.flat)+b''.join(struct.pack('<?',bool(v)) for v in holes.flat)
        new=a.tobytes()+holes.tobytes()
        self.assertEqual(hashlib.sha256(old).digest(),hashlib.sha256(new).digest())
    def test_incremental_tile_map_roundtrip(self):
        rng=random.Random(58)
        for _ in range(300):
            n=rng.randrange(1,4096);count=rng.randrange(1,n+1)
            positions=rng.sample(range(n),count)
            original=np.zeros(n,dtype=np.uint16)
            for i,pos in enumerate(positions):original[pos]=i+1
            packed=np.empty(count,dtype=np.int32)
            for i,slot in enumerate(original):
                if slot:packed[int(slot)-1]=i
            rebuilt=np.zeros(n,dtype=np.uint16)
            for i,pos in enumerate(packed):rebuilt[pos]=i+1
            np.testing.assert_array_equal(original,rebuilt)
    def test_incremental_pipeline_contract(self):
        cache=(P/'Placement/GrassSurfaceField.Cache.cs').read_text()
        bake=(P/'Baking/SilkyGrassBaker.Field.cs').read_text()
        analysis=(P/'Placement/GrassSourceAnalysis.cs').read_text()
        patch=(P/'Authoring/GrassPatch.cs').read_text()
        for token in ('recipe==patch.FieldPlacementRecipe','fingerprint!=analysis.fingerprint','environment!=EnvironmentKey','patch.OutputIsCurrent(previous)','AssetDatabase.IsSubAsset(o)','assets.Contains(p.texture)','tiles[Sparse.map[i]-1]=i'):
            self.assertIn(token,cache)
        self.assertIn('var field=reuse?null:',bake)
        self.assertIn('if(!reuse){progress?.Invoke("Packing surface field textures"',bake)
        self.assertIn('if(!fingerprintOnly)terrain.Analyze(result,slope)',analysis)
        self.assertLess(analysis.index('result.fingerprint!=verifiedCandidate.fingerprint'),analysis.index('verifiedCandidate.RestoreAnalysis(result)'))
        self.assertIn('return Capture(filters,s,orderedTerrains,terrainSnapshots);',analysis)
        self.assertIn('generated=pending.Concat(reused).Concat(sharedMeshes.Cast<Object>())',patch)
        self.assertIn('fieldCache=g.fieldCache',patch)
        self.assertIn('m!=fieldCache?.prototype',patch)
    def test_snapshot_workers_and_serial_commit(self):
        raster=(P/'Placement/GrassSurfaceField.Raster.cs').read_text()
        terrain=(P/'Placement/GrassTerrainSource.cs').read_text()
        comp=(P/'Placement/GrassSurfaceField.Compression.cs').read_text()
        worker=raster.split('internal static void PackTerrainAttributes',1)[1].split('sealed class TerrainAttributeBatch',1)[0]
        for token in ('FieldRanges(count,4096','EncodeAttributes(q.normal','terrain.ColorAt(q.uv)'):
            self.assertIn(token,worker)
        for token in ('terrain.Height(', 'terrain.Normal(', 'AssetDatabase.', 'raster.Cell(', 'progress?.Invoke'):
            self.assertNotIn(token,worker)
        batch=raster.split('sealed class TerrainAttributeBatch',1)[1].split('internal long parallelAttributeSamples',1)[0]
        self.assertIn('Capacity=32768',batch)
        self.assertLess(batch.index('PackTerrainAttributes(samples'),batch.index('field.raster.Cell(q.x,q.z'))
        self.assertIn('batch?.Flush();',raster)
        self.assertIn('hasColors=hasColors&&batch==null',raster)
        self.assertIn('Math.Min(8,Math.Max(1,Environment.ProcessorCount-1))',raster)
        self.assertIn('Parallel.For(0,ranges',raster)
        self.assertIn('FieldRanges(h/4',comp)
        color=terrain.split('internal Color32 ColorAt',1)[1].split('static void WriteFloats',1)[0]
        self.assertNotIn('layers[',color)
        self.assertIn('var q=ControlAt(uv)',color)
    def test_block_row_partition(self):
        # Model worker ownership: every padded texel belongs to exactly one
        # complete block row range, including the right and bottom padding.
        rng=random.Random(62)
        for _ in range(300):
            w,h=[(rng.randrange(1,1500)+3)&~3 for _ in range(2)]
            grain=max(1,32768//(w*4));ranges=(h//4+grain-1)//grain
            rows=[]
            for i in range(ranges):rows.extend(range(i*grain*4,min((i+1)*grain,h//4)*4))
            self.assertEqual(rows,list(range(h)))
    def test_bulk_terrain_coverage_contract(self):
        raster=(P/'Placement/GrassSurfaceField.Raster.cs').read_text()
        terrain=(P/'Placement/GrassTerrainSource.cs').read_text()
        capture=terrain.split('internal FieldHeightGrid CaptureFieldHeights',1)[1].split('internal bool AllHeightsEqual',1)[0]
        self.assertIn('data.GetInterpolatedHeights(u,v,w,h,du,dv)',capture)
        self.assertIn('(long)w*h>GrassSurfaceField.AutoTargetSamples',capture)
        self.assertIn('height-Height(uv)',capture)
        self.assertIn('if(AllHeightsEqual())return new FieldHeightGrid(x0,z0,w,h,null,Height(Vector2.zero))',capture)
        self.assertIn('for(int i=0;i<w;i++)',capture)
        self.assertIn('for(int j=0;j<h;j++)',capture)
        worker=raster.split('internal static void EvaluateTerrainCoverage',1)[1].split('sealed class TerrainCoverageBatch',1)[0]
        for token in ('terrain.Density(q.uv)','SilkyGrassBaker.ClumpField','terrain.FlatNormalAt(q.uv)','FieldRanges(count,4096'):
            self.assertIn(token,worker)
        for token in ('terrain.Height(', 'terrain.Normal(', 'placement.', 'raster.Cell(', 'CommitSample('):
            self.assertNotIn(token,worker)
        batch=raster.split('sealed class TerrainCoverageBatch',1)[1].split('internal long bulkHeightSamples',1)[0]
        self.assertIn('Capacity=32768',batch)
        self.assertLess(batch.index('EvaluateTerrainCoverage(samples'),batch.index('field.CommitSample('))
        self.assertIn('if(!heights.TryHeight(x,z,out p.y))p.y=terrain.Height(uv)',batch)
        self.assertIn('allowBulk && !hasPlacementMask && paintSamples.Count==0',raster)
        self.assertIn('coverage?.Flush();',raster)
        self.assertIn('q.flatNormal?Vector3.up:terrain.Normal(q.uv)',raster)
    def test_direct_axis_span_reference(self):
        # Invert the old inclusive triangle AABB intervals. Preserve every
        # candidate in original source order, including both shared-edge cells.
        rng=random.Random(64)
        cases=[(0,.25,8,0,.5,4),(10,.0625,512,10,.125,256),
               (100000,.001,1000,100000,.125,8)]
        for _ in range(300):
            o=rng.uniform(-500,500);step=rng.uniform(.01,.5);n=rng.randrange(1,256)
            r=max(step,rng.choice([.125,.25,.5,1,2]));g=math.floor(o/r)*r
            cases.append((o,step,n,g,r,math.ceil((o+step*n-g)/r)))
        for o,step,n,g,r,w in cases:
            o,step,g,r=map(np.float32,(o,step,g,r))
            expected=[[] for _ in range(w)];spans=[None]*w;fallback=False
            for i in range(n):
                lo=o+np.float32(i)*step;hi=o+np.float32(i+1)*step
                first=max(0,math.ceil(float((lo-g)/r-np.float32(.5))))
                last=min(w-1,math.floor(float((hi-g)/r-np.float32(.5))))
                for j in range(first,last+1):
                    expected[j].append(i)
                    if spans[j] is None:spans[j]=(i,i)
                    elif spans[j]==(i-1,i-1):spans[j]=(i-1,i)
                    else:fallback=True
            if fallback:
                self.assertTrue(any(len(v)>2 or v!=list(range(v[0],v[-1]+1)) for v in expected if v))
            else:
                self.assertEqual(expected,[list(range(v[0],v[1]+1)) if v else [] for v in spans])
    def test_direct_terrain_worker_contract(self):
        raster=(P/'Placement/GrassSurfaceField.Raster.cs').read_text()
        terrain=(P/'Placement/GrassTerrainSource.cs').read_text()
        spans=terrain.split('internal static Vector2Int[] FieldAxisSpans',1)[1].split('internal bool TryFieldAxes',1)[0]
        self.assertIn('if(resolution<step)return null',spans)
        self.assertIn('else return null',spans)
        faces=terrain.split('internal int FieldFaces',1)[1].split('internal Vector2 UV',1)[0]
        self.assertIn('if(!Solid(x,z))continue',faces)
        self.assertIn('Add(a);Add(b);',faces)
        self.assertLess(faces.index('u< -1e-5f'),faces.index('tri.Cross'))
        for forbidden in ('data.Get','terrain.Get','AssetDatabase','Normal(','Height('):self.assertNotIn(forbidden,faces)
        direct=raster.split('bool TryRasterTerrainSamples',1)[1].split('internal long directTerrainSamples',1)[0]
        self.assertIn('Capacity=8192,FacesPerSample=8',direct)
        self.assertLess(direct.index('FieldRanges(size,1024'),direct.index('coverage.Add('))
        self.assertIn('if(!(allowDirect && coverage!=null && TryRasterTerrainSamples',raster)
    def test_bulk_grid_and_flat_stencil_reference(self):
        # Reference indexing only, not an emulation of Unity's native interpolation.
        for o,size,r in ((10,32,.125),(-21.5,600,.5),(100,72,.125)):
            g=math.floor(o/r)*r
            count=math.ceil((o+size-g)/r)
            x0=max(0,math.ceil((o-g)/r-.5));x1=min(count-1,math.floor((o+size-g)/r-.5))
            base=np.float32((g+(x0+.5)*r-o)/size);du=np.float32(r/size)
            for x in range(x0,x1+1):
                scalar=np.float32((g+(x+.5)*r-o)/size)
                bulk=base+np.float32(x-x0)*du
                self.assertLess(abs(float(scalar-bulk))*size,.001)
        h=np.zeros((9,9),dtype=np.float32);h[4,4]=1
        for z in range(1,7):
            for x in range(1,7):
                patch=h[z-1:z+3,x-1:x+3]
                flat=np.all(patch==patch[1,1])
                self.assertEqual(flat,not (x-1<=4<=x+2 and z-1<=4<=z+2))
        self.assertEqual(1200*1200*4,5760000)
    def test_shipping_policy_source(self):
        field=read_source((P/'GrassSurfaceField.cs'));bake=read_source((P/'SilkyGrassBaker.cs'));terrain=read_source((P/'GrassTerrainSource.cs'));lv=read_source((P/'GrassLightVolumes.cs'));patch=read_source((P/'GrassPatch.cs'))
        for token in ('AutoTargetSamples=2L*1024*1024','GradientErrorLimit=.05f','NormalErrorLimit=15f','Mathf.Max(GradientErrorLimit,.2f*spacing)','TextureCompressionQuality.Fast','!pairs.shape && !sampler.lightmaps.HasDirectional','totalDensity=s.TotalDensity','if(density<=0)continue','terrain.FieldTriangles','terrain.PrepareColors(sampler)'):
            self.assertIn(token,field)
        self.assertIn('if(force || changed || !AssetDatabase.LoadAssetAtPath<Shader>(path))',lv)
        self.assertIn('StorePending(pending,false)',patch);self.assertIn('[PreferBinarySerialization]',patch)
        self.assertIn('Buffer.BlockCopy(values,at,chunk,0,n)',terrain)
        for token in ('terrainSnapshots?.Clear()','source analysis {analysisSeconds:F2}s','texture packing {packSeconds:F2}s','Editor asset size is not the VRChat bundle size'):
            self.assertIn(token,bake)

if __name__=='__main__':unittest.main(verbosity=2)

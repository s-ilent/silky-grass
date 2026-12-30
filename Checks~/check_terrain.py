"""Terrain integration source contracts. Unity API execution is covered by EditMode tests."""
from source_view import read_source
import unittest
import numpy as np
from pathlib import Path
P=Path(__file__).resolve().parents[1]
def read(f):return read_source((P/f))
T=read('Editor/Placement/GrassTerrainSource.cs');B=read('Editor/Baking/SilkyGrassBaker.cs');A=read('Editor/Placement/GrassSourceAnalysis.cs');I=read('Editor/Inspector/GrassPatchEditor.cs')
class TerrainContracts(unittest.TestCase):
    def test_native_heightfield_no_generated_source_mesh(self):
        for api in ('GetHeights(', 'GetHoles(', 'GetInterpolatedHeight(', 'GetInterpolatedNormal(', 'GetAlphamaps('):self.assertIn(api,T)
        for forbidden in ('new Mesh(', 'new GameObject(', 'AddComponent<', 'SetHeights(', 'SetAlphamaps(', 'SetHoles('):self.assertNotIn(forbidden,T)
        self.assertIn('if(!Solid(x,z))continue',T)
        self.assertIn('terrain.Height(texUV)',B)
    def test_shared_bake_preview_and_estimates(self):
        self.assertIn('terrain.Analyze(result,slope)',A);self.assertIn('terrain.Triangles()',B)
        self.assertIn('terrain.Eligible(s)',A);self.assertIn('terrain.Eligible(s)',B)
        self.assertIn('GrassSourceAnalysis.Capture(filters,s,terrains,terrainSnapshots)',B)
        self.assertIn('OrderedTerrains(terrains)',B)
        self.assertIn('terrain.Density(texUV)',B)
        self.assertIn('terrain.ColorAt(texUV)',B)
    def test_area_scan_numeric_parity(self):
        rng=np.random.default_rng(57)
        for origin in ((10,3,20),(-123.5,-2.7,300.1),(100000,3,-100000)):
            for flat in (False,True):
                n=32
                h=(np.full((n+1,n+1),.25) if flat else rng.random((n+1,n+1))).astype(np.float32)
                xs=np.float32(origin[0])+np.arange(n+1,dtype=np.float32)*np.float32(8/n)
                zs=np.float32(origin[2])+np.arange(n+1,dtype=np.float32)*np.float32(4/n)
                ys=np.float32(origin[1])+h*np.float32(3)
                for holes in (np.ones((n,n),bool),rng.random((n,n))>.25,np.zeros((n,n),bool)):
                    x,z=np.meshgrid(xs,zs);points=np.stack((x,ys,z),axis=-1)
                    p,q,r,t=points[:-1,:-1],points[:-1,1:],points[1:,:-1],points[1:,1:]
                    c0=np.cross(r-p,q-p);c1=np.cross(r-q,t-q)
                    horizontal=(p[...,1]==q[...,1])&(p[...,1]==r[...,1])&(p[...,1]==t[...,1])
                    # Reuse exactly the same cross for flat cells.
                    new_c1=np.where(horizontal[...,None],c0,c1)
                    np.testing.assert_array_equal(c1,new_c1)
                    for slope in (np.float32(.02),np.float32(.65),np.float32(1)):
                        def summary(second):
                            crosses=np.stack((c0,second),axis=2)
                            mag=np.sqrt(np.sum(crosses*crosses,axis=-1,dtype=np.float32))
                            good=(mag>1e-8)&(crosses[...,1]>=slope*mag)&holes[...,None]
                            area=mag[good].sum(dtype=np.float64)*.5
                            up=(crosses[...,1][good]/mag[good]).min(initial=1)
                            # Both accepted faces include q and r; each includes only its own corner.
                            verts=np.concatenate((p[good[...,0]],q[good.any(axis=2)],r[good.any(axis=2)],t[good[...,1]]))
                            return area,up,verts.min(axis=0).tolist() if len(verts) else None,verts.max(axis=0).tolist() if len(verts) else None
                        self.assertEqual(summary(c1),summary(new_c1))
    def test_parallel_analysis_is_snapshot_only(self):
        scan=T.split('internal void Analyze(',1)[1].split('internal static int[] FieldAxis',1)[0]
        for token in ('Parallel.For(0,bands.Length','MaxDegreeOfParallelism=workers','rowsPerBand=32'):
            self.assertIn(token,scan)
        for token in ('data.Get','AssetDatabase','terrain.GetPosition','yield return'):
            self.assertNotIn(token,scan)
        self.assertIn('terrain.WriteFingerprint(w,WriteTexture)',A)
        self.assertIn('result.AddTerrainSummary(total.area,total.minUp,total.lo,total.hi)',scan)
    def test_fingerprints_and_editor(self):
        for token in ('WriteFloats(w,heights)', 'foreach(bool solid in holes)', 'WriteFloats(w,alpha)', 'writeTexture(w,l.diffuseTexture)'):self.assertIn(token,T)
        for event in ('heightmapChanged','textureChanged'):
            self.assertIn('TerrainCallbacks.'+event+'+=',I);self.assertIn('TerrainCallbacks.'+event+'-=',I)
        self.assertIn('GrassPatch.Terrains',read('Editor/Authoring/GrassSceneAuthoring.cs'))
        self.assertIn('GrassPatch.Terrains',read('Editor/Inspector/GrassPatchEditor.Paint.cs'))
        self.assertIn('terrain.Hit(ray,terrainSlope',read('Editor/Inspector/GrassBrushPicker.cs'))
        self.assertIn('while(x>=0 && x<cells && z>=0 && z<cells',T)
if __name__=='__main__':unittest.main(verbosity=2)

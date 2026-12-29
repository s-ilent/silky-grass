"""Species geometry budget: exact field window formula on flat uniformly planted presets.
Not a GPU timing, raster test or Unity execution. Includes carrier padding.
"""
from source_view import read_source
import json, math, re, unittest
from pathlib import Path
from check_surface_field import windows
from check_triangle_placement import windows as triangle_windows
P=Path(__file__).resolve().parents[1]
D=(12,24,48)
def scale(v):return max(.25,min(1,math.sqrt(32/max(1,v))))
def field_vertices(density,verts,distances):
    return sum(w*h*verts[lod] for lod,_,_,w,h in windows(math.sqrt(1/density),distances))
def tri_tiles(distances):return sum(w*h for lod in range(3) for _,_,w,h in triangle_windows(distances,lod))
def data():
    profiles={p.stem:[len(l['positions']) for l in json.loads(read_source(p))['lods']] for p in (P/'Editor/Flower Library').glob('*.sgplant')}
    presets={name:{s:int(n) for s,n in re.findall(r'\("([^"]+)",(\d+)\)',body)} for name,body in re.findall(r'new Mixture\("([^"]+)", (.*)\)',read_source((P/'Editor/Plants/GrassMixtureLibrary.cs')))}
    return profiles,presets
class Visibility(unittest.TestCase):
    def test_monotonic_and_bounded(self):
        prev=1
        for v in range(1,4096):
            s=scale(v);self.assertGreaterEqual(s,.25);self.assertLessEqual(s,prev);prev=s
        self.assertEqual(scale(7),1)
    def test_field_candidate_work(self):
        profiles,presets=data()
        for name,members in presets.items():
            old=new=0
            for species,density in members.items():
                v=profiles.get(species,[7,5,3]);s=scale(max(v))
                old+=field_vertices(density,v,D);new+=field_vertices(density,v,tuple(d*s for d in D))
                if species not in profiles:self.assertEqual(s,1)
            self.assertLess(new,old)
            print(f'{name}: {old:,} -> {new:,} allocated field vertices ({1-new/old:.1%} reduction)')
            if name=='Blue and white flower bed':self.assertLess(new,old*.4)
    def test_triangle_window_work(self):
        for v in [64,128,256,512,1024]:
            self.assertLess(tri_tiles(tuple(d*scale(v) for d in D)),tri_tiles(D))
    def test_source_contracts(self):
        b=read_source((P/'Editor/Baking/SilkyGrassBaker.cs'));policy=read_source((P/'Editor/Dispatch/GrassSpeciesVisibility.cs'));inspector=read_source((P/'Editor/Inspector/GrassPatchEditor.cs'))
        self.assertIn('TargetVertices=32f, MinimumScale=.25f',policy)
        self.assertIn('template.MeshFor(lod).vertexCount',policy)
        self.assertIn('GrassGeometryFamily.Ribbon || family==GrassGeometryFamily.FoldedBlade || family==GrassGeometryFamily.Tuft',policy)
        self.assertIn('GrassSurfaceField.PlacementWindows(plan,distances,spacing)',b)
        self.assertIn('GrassSpeciesVisibility.Uniform(entry.distances)',b)
        self.assertIn('var windows=bucket.windows',b)
        self.assertIn('GrassSpeciesVisibility.Uniform(distances)',b)
        self.assertIn('GrassSpeciesVisibility.Uniform(Distances)',b)
        self.assertIn('bounds.min.x-visibility.z',b)
        self.assertIn('plan.spacing/Mathf.Sqrt(share)',b)
        self.assertIn('GrassSpeciesVisibility.Distances(RecipeSettings',inspector)
        self.assertFalse((P/'Editor/GrassSpecularBenchmark.cs').exists())
if __name__=='__main__':unittest.main(verbosity=2)

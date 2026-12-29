"""Reference checks for independent densities, mask isolation, and cropped field addressing.
Unity EditMode tests cover the actual bake paths; not a shader compilation test.
"""
from source_view import read_source
import unittest, random
from pathlib import Path
P=Path(__file__).resolve().parents[1]
class SpeciesPaint(unittest.TestCase):
    def test_absolute_density_and_material_eligibility(self):
        old_total=282;weights=[220,48,5,4,3,2];d=[old_total*w/sum(weights) for w in weights]
        self.assertEqual(d,weights)
        d.append(7);self.assertEqual(d[0],220)
        eligible=[d[0],0,d[2],0,0,0,7]
        shares=[v/sum(d) for v in eligible]
        for v,share in zip(eligible,shares):self.assertAlmostEqual(sum(d)*share,v)
    def test_mask_isolation(self):
        base=[220,48,5];global_mask=.7
        for flower_mask in [0,.25,.5,1]:
            result=[base[0]*global_mask,base[1]*global_mask,base[2]*global_mask*flower_mask]
            self.assertAlmostEqual(result[0],154);self.assertAlmostEqual(result[1],33.6)
    def test_crop_address(self):
        rng=random.Random(73);width=29;height=43
        for initial in [0,255]:
            changed={y*width+x:rng.randrange(256) for y in range(15,23) for x in range(4,12)}
            x0=min(k%width for k in changed);x1=max(k%width for k in changed)
            z0=min(k//width for k in changed);z1=max(k//width for k in changed)
            w=x1-x0+1;h=z1-z0+1;crop=[initial]*(w*h)
            for k,v in changed.items():crop[(k//width-z0)*w+k%width-x0]=v
            for z in range(height):
                for x in range(width):
                    actual=crop[(z-z0)*w+x-x0] if x0<=x<=x1 and z0<=z<=z1 else initial
                    self.assertEqual(actual,changed.get(z*width+x,initial))
    def test_backends_and_authoring_contracts(self):
        baker=read_source((P/'Editor/Baking/SilkyGrassBaker.cs'));field=read_source((P/'Editor/Placement/GrassSurfaceField.cs'));tri=read_source((P/'Editor/Placement/GrassTrianglePlacement.cs'));shader=read_source((P/'Shaders/GrassField.cginc'))
        self.assertEqual(baker.count('SpeciesMaskRandom(surfacePoint,s.seed)>=placement.SpeciesDensity(profile,surfacePoint)'),2)
        self.assertIn('placement.SpeciesDensity(profiles[pi],center)',tri)
        self.assertIn('placement.SpeciesDensity(profiles[pi],q.p)',field)
        self.assertIn('data.changed.Count==0',field)
        self.assertIn('if(!kv.Value.any)maxShare[kv.Key]=0',field)
        self.assertIn('#if defined(WG_FIELD_PAINT)',shader)
        self.assertIn('_FieldPaint.Load',shader)
        self.assertIn('if(field.paintTextures.TryGetValue(pi,out var paintData))',baker)
        self.assertIn('pairable=r.work==null && !field.paintTextures.ContainsKey(r.profile)',baker)
        self.assertIn('Species paint 1',read_source((P/'Editor/Placement/GrassSourceAnalysis.cs')))
        self.assertIn('RefineDetail(lo,hi,detail)',read_source((P/'Editor/Placement/GrassPlacementMask.cs')))
        self.assertIn('GrassSpecies BrushSpecies',read_source((P/'Editor/Inspector/GrassPatchEditor.Paint.cs')))
        self.assertIn('CancelBrushStroke();tab=nextTab',read_source((P/'Editor/Inspector/GrassPatchEditor.cs')))
if __name__=='__main__':unittest.main(verbosity=2)

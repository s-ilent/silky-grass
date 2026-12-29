"""Offline placement mask source/fixture contracts; Unity tests exercise real bake APIs."""
from source_view import read_source
import unittest,re,math
from pathlib import Path
P=Path(__file__).resolve().parents[1]
M=read_source((P/'Editor/Placement/GrassPlacementMask.cs'));B=read_source((P/'Editor/Baking/SilkyGrassBaker.cs'));A=read_source((P/'Editor/Placement/GrassSourceAnalysis.cs'));I=read_source((P/'Editor/Inspector/GrassPatchEditor.cs'))
class PlacementMasks(unittest.TestCase):
    def test_density_and_height_independent(self):
        self.assertIn('draw<Density(surfacePoint,mask)',M)
        self.assertIn('settings.maskSource==GrassMaskSource.None?1:Mathf.Clamp01(mask.r)',M)
        self.assertIn('Mathf.Lerp(settings.maskMinimumHeight,1,Mathf.Clamp01(mask.g))',M)
        self.assertIn('placement.HeightScale(mask)',B)
    def test_separate_random_stream_and_no_empty_tiles(self):
        self.assertIn('maskRandom.NextDouble()',B)
        self.assertLess(B.index('placement.Allows(surfacePoint'),B.index('if(!tiles.TryGetValue(k,out var list))'))
        self.assertLess(B.index('byte angle=b.useTraits'),B.index('placement.Allows(surfacePoint'))
    def test_local_space_boxes_and_canopy_guard(self):
        self.assertIn('worldToLocal.MultiplyPoint3x4(world)-center',M)
        self.assertIn('worldToLocal=matrix.inverse,center=c.center,size=size',M)
        self.assertNotIn('c.enabled',M)
        self.assertIn('canopy footprints can bridge gaps',M)
    def test_fingerprint_and_storage(self):
        for token in ['WriteTexture(w,s.placementMask)','WriteTransform(w,box.worldToLocal)','Write(w,box.center)','Write(w,box.size)','s.maskSource==GrassMaskSource.VertexColors']:
            self.assertIn(token,A)
        self.assertIn('TryGetGUIDAndLocalFileIdentifier',M)
        self.assertIn('p.exclusionIds=oldExclusions',read_source((P/'Editor/Authoring/GrassSceneAuthoring.cs')))
    def test_existing_sample_and_no_menu(self):
        scene=read_source((P/'Samples~/TestRange/Silky Grass Test Range.unity'))
        for name in ['Texture density and height','Vertex colour density and height','Rotated exclusion box']:
            self.assertIn('m_Name: "'+name+'"',scene)
        self.assertIn('maskSource: 1',scene);self.assertIn('maskSource: 2',scene);self.assertIn('  exclusions:',scene)
        self.assertNotIn('MenuItem(',M)
        self.assertIn('Heading("Grass blockers");Exclusions();',I)
    def test_model_footprint_and_shared_bake_path(self):
        model=read_source((P/'Editor/Placement/GrassModelBlockers.cs'))
        self.assertIn('MeshUtility.AcquireReadOnlyMeshData',model)
        self.assertIn('GetComponentsInChildren<MeshFilter>(true)',model)
        self.assertIn('u+v<=1.000001f',model)
        self.assertIn('a.y+e.y*u+f.y*v>=p.y-ContactTolerance',model)
        self.assertIn('if(models.Contains(surfacePoint))return 0;',M)
        self.assertIn('new GrassModelBlockers(s,false).WriteFingerprint(w)',A)
        triangle=read_source((P/'Editor/Placement/GrassTrianglePlacement.cs'))
        field=read_source((P/'Editor/Placement/GrassSurfaceField.cs'))
        self.assertIn('placement.ModelMayOverlap(p,q,r)',triangle)
        self.assertIn('placement.RequiresAttributeSubdivision',triangle)
        self.assertIn('placement.Density(center,sample.mask)',triangle)
        self.assertIn('placement.Density(q.p,mask)',field)
        self.assertIn('GrassModelBlockers.IsSupported',I)
        # Independent projected barycentric reference: footprint is not a box;
        # mirrored winding is equivalent, and models below the root do not block.
        def contains(a,b,c,p):
            e=[b[i]-a[i] for i in range(3)];f=[c[i]-a[i] for i in range(3)]
            d=e[0]*f[2]-e[2]*f[0]
            if abs(d)<1e-12:return False
            x,z=p[0]-a[0],p[2]-a[2]
            u=(x*f[2]-z*f[0])/d;v=(e[0]*z-e[2]*x)/d
            return min(u,v)>=-1e-6 and u+v<=1.000001 and a[1]+e[1]*u+f[1]*v>=p[1]-.02
        a,b,c=(0,.25,0),(1,.25,0),(0,.25,1)
        for x,y,z,expected in [( .2,0,.2,True),(.8,0,.8,False),(.2,.5,.2,False),(.5,.26,.5,True)]:
            self.assertEqual(expected,contains(a,b,c,(x,y,z)))
            self.assertEqual(expected,contains(a,c,b,(x,y,z)))
if __name__=='__main__':unittest.main(verbosity=2)

"""Numerical and source contracts for the optional whole-plant carrier path.
Unity tests execute the actual C# templates and bake; these checks do not.
"""
from source_view import read_source
import math,random,unittest,re
from pathlib import Path
import numpy as np
P=Path(__file__).resolve().parents[1]
B=read_source((P/'Editor/Baking/SilkyGrassBaker.cs')); G=read_source((P/'Editor/Plants/GrassPlantGeometry.cs')); S=read_source((P/'Shaders/SilkyGrass.shader'))
class PlantGeometry(unittest.TestCase):
    def test_capacity_and_density(self):
        # 10 folded, 25 tuft, 48 seed, 60 flower, 25 rosette vertices per root.
        for vertices in [10,25,48,60,25]:
            for lod in range(3):
                for cap in [16,32,64,128,256,512,1024]:
                    slots=cap//(4**lod); per=65535//(vertices*slots)
                    self.assertGreater(per,0)
                    self.assertLessEqual(per*vertices*slots,65535)
            self.assertLessEqual((65535//vertices)*vertices,65535)
        self.assertIn('m.vertices.Count>63',G)
        self.assertIn('65535/profiles.Where',B)
        self.assertIn('VerticesPerRoot(lod)*slots',B)
    def test_family_batching_and_shared_atlas(self):
        self.assertIn('tile.Value.GroupBy(r=>(family:profiles[r.species].geometry,customId:b.CustomId(profiles[r.species])))',B)
        self.assertIn('b.blocks.GroupBy(x=>(family:x.family,customId:x.customId))',B)
        self.assertEqual(B.count('b.Pack();'),1)
        self.assertIn('foreach(var group in familyBlocks.GroupBy',B)
        self.assertIn('key=family==GrassGeometryFamily.Ribbon?key:family+',B)
        self.assertIn('profiles.Length>1',B)
        self.assertIn('data[i*4+3]=GrassSurfaceSampler.WorkingColor(p.bloomColor)',B)
        self.assertIn('if(family!=GrassGeometryFamily.Ribbon && family!=GrassGeometryFamily.Custom)m.EnableKeyword("WG_PLANT")',B)
    def test_normal_transform_matches_inverse_transpose(self):
        rng=random.Random(881)
        # Independent linear-algebra reference for normal under spread, rise, yaw
        # and quadratic centreline shear. XZ rotation matches shader side/forward.
        for _ in range(2500):
            a=rng.uniform(-math.pi,math.pi); f=np.array([math.cos(a),math.sin(a)]); side=np.array([-f[1],f[0]])
            spread=10**rng.uniform(-4,0); rise=10**rng.uniform(-2,0.6); slope=np.array([rng.uniform(-2,2),rng.uniform(-2,2)])
            n=np.array([rng.uniform(-1,1) for _ in range(3)])
            J=np.array([[spread*f[0],slope[0],spread*side[0]],[0,rise,0],[spread*f[1],slope[1],spread*side[1]]])
            ref=np.linalg.solve(J.T,n)
            nxz=(f*n[0]+side*n[2])/spread; actual=np.array([nxz[0],(n[1]-np.dot(nxz,slope))/rise,nxz[1]])
            self.assertTrue(np.allclose(actual,ref,rtol=1e-9,atol=1e-8))
        self.assertIn('float normalY=(v.plantNormal.y-dot(normalXZ,2*h*lengthScale*bend*t))/rise;',S)
    def test_geometry_is_not_a_runtime_mask_or_per_species_draw(self):
        self.assertIn('mesh.SetUVs(5,plantUV);mesh.SetUVs(6,plantNormals);',B)
        self.assertIn('float4 plant:TEXCOORD5',S)
        self.assertIn('float3 plantNormal:TEXCOORD6',S)
        self.assertIn('if(v.plant.w>.5)',S)
        self.assertIn('inherit=0;',S)
        self.assertIn('cache.TryGetValue(family',G)
        self.assertIn('b.aggregate!=null',B)
        self.assertIn('Distant canopy is not supported for mixed plant geometry',B)
    def test_saved_plant_plots_and_presets(self):
        scene=read_source((P/'Samples~/TestRange/Silky Grass Test Range.unity'))
        section=scene.split('m_Name: "10 Plant geometry"',1)[1]
        for geometry in range(1,6):self.assertIn(f'geometry: {geometry}',section)
        self.assertEqual(section.count('guid: 4ad16b87a0f84c498d0d205cb8fc1936'),7)
        self.assertIn('Mixed wildflower meadow',section)
        profiles=read_source((P/'Editor/Plants/GrassSpeciesLibrary.cs'))
        self.assertEqual(len(re.findall(r'Plant\(GrassGeometryFamily\.',profiles)),6)
        for p in ['Folded sedge','Bunchgrass','Golden seed heads','White meadow flower','Pink meadow flower','Broadleaf groundcover']:self.assertIn(p,profiles)
if __name__=='__main__':unittest.main(verbosity=2)

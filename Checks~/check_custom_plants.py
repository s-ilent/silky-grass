from source_view import read_source
from plant_variant import forward_only
import csv,hashlib,json,math,unittest
from pathlib import Path
import numpy as np
P=Path(__file__).resolve().parents[1]
C=Path(__file__).resolve().parent
B=read_source((P/'Editor/Baking/SilkyGrassBaker.cs')); G=read_source((P/'Editor/Plants/GrassCustomPlants.cs')); S=read_source((P/'Shaders/SilkyGrassCustomPlant.shader'))
class CustomPlants(unittest.TestCase):
    def test_original_shader_and_includes_byte_identical(self):
        for name,digest in json.loads(read_source((C/'grass_preview8_shader_sha256.json'))).items():
            self.assertEqual(hashlib.sha256(forward_only(read_source((P/'Shaders'/name))).replace("SilkyGrass","WorldGrass").replace("Silky Grass","World Grass").replace("silky-grass","world-grass").replace("SG_","WG_").encode()).hexdigest(),digest,name)
        old=read_source((P/'Shaders/SilkyGrass.shader'))
        self.assertNotIn('plantColor',old);self.assertNotIn('Custom Plant',old)
        self.assertIn('#define WG_PLANT 1',S);self.assertNotIn('#pragma shader_feature_local_vertex _ WG_PLANT',S)
        self.assertIn('float4 plantColor:TEXCOORD7;',S)
    def test_capacity_is_family_local(self):
        self.assertIn('GroupCapacity(GrassGeometryFamily f,int id)',B);self.assertIn('f==GrassGeometryFamily.Custom?GrassCustomPlants.Capacity',B)
        self.assertIn('mesh.SetUVs(7,plantColors)',B);self.assertIn('plantColors=family==GrassGeometryFamily.Custom && !packPlant?',B)
        for requested in [16,32,64,128,256,512,1024]:
            for levels in [(87,87,87),(4095,4095,4095),(4,4095,100),(63,100,1000),(255,63,10)]:
                cap=requested
                for lod,v in enumerate(levels):
                    while (cap>>(2*lod))*v>65535:cap//=2
                self.assertGreaterEqual(cap,16)
                for lod,v in enumerate(levels):
                    slots=cap>>(2*lod);self.assertGreater(slots,0);self.assertLessEqual(slots*v,65535)
                if cap<requested:self.assertTrue(any(((2*cap)>>(2*l))*v>65535 for l,v in enumerate(levels)))
    def test_actual_plant_lab_import_assets(self):
        for name,verts,tris in [('Tussock',60,60),('Rosette',60,60),('Poppy',87,88)]:
            p=P/'Samples~/TestRange/Custom Plants'/f'Plant Lab {name}.sgplant';d=json.loads(read_source(p));self.assertEqual(d['version'],1);self.assertFalse(d['colorsAreSRGB']);l=d['lods'][0]
            v=np.array([[p[k] for k in 'xyz'] for p in l['positions']]);n=np.array([[p[k] for k in 'xyz'] for p in l['normals']]);ix=np.array(l['indices']).reshape(-1,3)
            self.assertEqual(len(v),verts);self.assertEqual(len(ix),tris);self.assertEqual(v[:,1].min(),0);self.assertTrue(np.all(np.isfinite(v)));self.assertTrue(np.allclose(np.linalg.norm(n,axis=1),1,atol=1e-4));self.assertTrue(np.all((ix>=0)&(ix<verts)))
            self.assertTrue(np.all(np.linalg.norm(np.cross(v[ix[:,1]]-v[ix[:,0]],v[ix[:,2]]-v[ix[:,0]]),axis=1)>0))
            self.assertTrue(all(p['a']==0 for p in l['colors']))
    def test_disabled_custom_does_not_change_existing_scatter(self):
        self.assertIn('extraSpecies.Where(p=>p.geometry!=GrassGeometryFamily.Custom || p.weight>0)',B)
        self.assertIn('int species=profiles.Length>1?PickSpecies',B)
        self.assertIn('useTraits=profiles.Length>1||s.clumpOrientation>0',B)
        self.assertIn('p.geometry!=GrassGeometryFamily.Custom||p.weight>0',read_source((P/'Editor/Placement/GrassSourceAnalysis.cs')))
    def test_compiler_evidence(self):
        for name,count in [('grass_unchanged_compile_results.csv',30),('custom_plant_compile_results.csv',15)]:
            with (C/name).open() as stream:
                rows=list(csv.DictReader(stream))
            self.assertEqual(len(rows),count)
            self.assertTrue(all(r['returncode']=='0' and len(r['sha256'])==64 and int(r['spirv_bytes'])>0 for r in rows))
    def test_stable_recipe_and_reference_copy(self):
        self.assertIn('TryGetGUIDAndLocalFileIdentifier',G)
        self.assertIn('copy.species[i].plantTemplate=null',read_source((P/'Editor/Placement/GrassPlacementMask.cs')))
        for path in ['GrassPatch.cs','GrassSceneAuthoring.cs','GrassPatchEditor.cs']:
            self.assertIn('GrassCustomPlants.CopyReferences',read_source((P/'Editor'/path)))
        self.assertIn('GrassCustomPlants.Load(template)',read_source((P/'Editor/Placement/GrassSourceAnalysis.cs')))
if __name__=='__main__':unittest.main(verbosity=2)

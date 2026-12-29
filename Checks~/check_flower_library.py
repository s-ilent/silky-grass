from source_view import read_source
from plant_variant import forward_only
"""Validate the actual shipped sgplant payloads and grass isolation offline."""
import hashlib,json,unittest,re
from pathlib import Path
import numpy as np
P=Path(__file__).resolve().parents[1]
ROOT=P/'Editor/Flower Library'
EXPECTED={'Field Poppy':[(266, 352), (96, 90), (75, 66)],'Baby Blue Eyes':[(327, 400), (169, 168), (112, 106)],'Common Daisy':[(346, 388), (219, 208), (103, 86)],'Meadow Buttercup':[(269, 314), (141, 128), (108, 94)],'White Clover':[(519,648),(224,244),(130,134)],'Garden Cosmos':[(562,656),(328,300),(208,188)],'English Lavender':[(579,744),(306,336),(168,174)],'Sweet Violet':[(393,480),(169,160),(122,108)],'Red Spider Lily':[(866,950),(466,474),(309,282)],'Woodland Fern':[(805,670),(485,370),(345,260)],'Meadow Foxtail':[(579,688),(264,318),(168,172)],'Cotton Grass':[(693,806),(387,438),(225,262)],'Broadleaf Plantain':[(210, 266), (133, 126), (112, 98)]}
class FlowerLibrary(unittest.TestCase):
    def test_public_mesh_contract(self):
        self.assertEqual({p.stem for p in ROOT.glob('*.sgplant')},set(EXPECTED))
        for name,counts in EXPECTED.items():
            with self.subTest(name=name):
                d=json.loads(read_source((ROOT/(name+'.sgplant'))));self.assertEqual(d['version'],1);self.assertFalse(d['colorsAreSRGB']);self.assertEqual(len(d['lods']),3)
                for i,l in enumerate(d['lods']):
                    v=np.array([[p[k] for k in 'xyz'] for p in l['positions']]);n=np.array([[p[k] for k in 'xyz'] for p in l['normals']]);c=np.array([[p[k] for k in 'rgba'] for p in l['colors']]);ix=np.array(l['indices']).reshape(-1,3)
                    self.assertEqual((len(v),len(ix)),counts[i]);self.assertTrue(3<=len(v)<=4095);self.assertEqual(v.shape,n.shape);self.assertEqual(c.shape,(len(v),4));self.assertTrue(all(np.isfinite(x).all() for x in (v,n,c)));self.assertTrue(np.allclose(np.linalg.norm(n,axis=1),1,atol=1e-5));self.assertTrue(((c>=0)&(c<=1)).all());self.assertTrue(((ix>=0)&(ix<len(v))).all());self.assertTrue(np.all(np.linalg.norm(np.cross(v[ix[:,1]]-v[ix[:,0]],v[ix[:,2]]-v[ix[:,0]]),axis=1)>1e-12))
                    h=v[:,1].max();r=np.linalg.norm(v[:,[0,2]],axis=1).max();self.assertEqual(v[:,1].min(),0)
                    if i==0:h0,r0=h,r
                    else:self.assertTrue(.85*h0<=h<=h0*1.001);self.assertTrue(.55*r0<=r<=r0*1.001)
                    self.assertTrue((c[:,3]>0).any())
                    if name in ('Woodland Fern','Broadleaf Plantain'):
                        self.assertTrue((c[:,3]>0).all())
                    else:
                        self.assertTrue((c[:,3]==0).any())
                        if name not in ('Meadow Foxtail','Cotton Grass'):self.assertGreater((c[v[:,1]>h*.82,3]==0).mean(),.9)
                    cap=256
                    while (cap>>(2*i))*len(v)>65535:cap//=2
                    self.assertGreaterEqual(cap,16)
    def test_distinct_blooms(self):
        hues={}
        for name in ('Field Poppy','Baby Blue Eyes','Common Daisy','Meadow Buttercup'):
            l=json.loads(read_source((ROOT/(name+'.sgplant'))))['lods'][0];v=np.array([[p[k] for k in 'xyz'] for p in l['positions']]);c=np.array([[p[k] for k in 'rgba'] for p in l['colors']]);h=v[:,1].max();pigment=c[(v[:,1]>h*.82)&(c[:,3]==0),:3];hues[name]=np.mean(pigment,axis=0)
        self.assertGreater(hues['Field Poppy'][0],hues['Field Poppy'][1]*2);self.assertGreater(hues['Baby Blue Eyes'][2],hues['Baby Blue Eyes'][0]);self.assertGreater(hues['Common Daisy'].min(),.3);self.assertLess(hues['Meadow Buttercup'][2],hues['Meadow Buttercup'][0]*.15)
    def test_second_collection_pigmentation(self):
        for name in ['White Clover','Garden Cosmos','English Lavender','Sweet Violet','Red Spider Lily']:
            for lod in json.loads(read_source((ROOT/(name+'.sgplant'))))['lods']:
                c=np.array([[p[k] for k in 'rgba'] for p in lod['colors']]);v=np.array([[p[k] for k in 'xyz'] for p in lod['positions']]);pig=c[(v[:,1]>.82*v[:,1].max())&(c[:,3]==0),:3]
                if name=='White Clover':self.assertGreater(pig.mean(),.25)
                elif name=='Red Spider Lily':self.assertGreater(pig[:,0].mean(),pig[:,1].mean()*2)
                elif name=='English Lavender':self.assertGreater(pig[:,2].mean(),pig[:,1].mean()*1.5)
                elif name=='Sweet Violet':
                    ix=np.array(lod['indices']).reshape(-1,3);area=np.linalg.norm(np.cross(v[ix[:,1]]-v[ix[:,0]],v[ix[:,2]]-v[ix[:,0]]),axis=1);top=(v[ix,1].mean(1)>.82*v[:,1].max())&(c[ix,3].max(1)==0);visible=np.average(c[ix,:3].mean(1)[top],axis=0,weights=area[top]);self.assertGreater(visible[2],visible[1]*1.5)
                else:self.assertGreater(pig[:,0].mean(),pig[:,1].mean()*1.3)
    def test_groundcover_pigmentation_and_budget(self):
        for name in ('Woodland Fern','Meadow Foxtail','Cotton Grass','Broadleaf Plantain'):
            lods=json.loads(read_source((ROOT/(name+'.sgplant'))))['lods'];counts=[len(l['indices'])//3 for l in lods]
            self.assertTrue(counts[0]>counts[1]>counts[2]);self.assertLessEqual(counts[2],300)
            for l in lods:
                c=np.array([[p[k] for k in 'rgba'] for p in l['colors']]);fol=c[c[:,3]>0,:3].mean(0)
                self.assertGreater(fol[1],fol[0]);self.assertGreater(fol[1],fol[2])
                if name in ('Meadow Foxtail','Cotton Grass'):
                    seeds=c[c[:,3]==0,:3].mean(0)
                    self.assertGreater(seeds[0],fol[0]*1.5)
                    if name=='Cotton Grass':self.assertGreater(seeds.min(),.5)
    def test_existing_inspector_only_adds_on_demand(self):
        lib=read_source((P/'Editor/Plants/GrassFlowerLibrary.cs'));inspector=read_source((P/'Editor/Inspector/GrassPatchEditor.cs'));self.assertIn('AssetDatabase.LoadAssetAtPath<GrassPlantTemplate>',lib);self.assertEqual(inspector.count('GrassFlowerLibrary.Profiles()'),1);self.assertIn('GrassSpeciesLibrary.Profiles().Concat(GrassFlowerLibrary.Profiles())',inspector);self.assertNotIn('MenuItem',lib);self.assertNotIn('CreateAsset',lib)
        for name in EXPECTED:self.assertIn('Profile("'+name+'"',lib)
    def test_guid_uniqueness_and_correct_importer(self):
        guids=[]
        for meta in P.rglob('*.meta'):
            m=re.search(r'^guid: ([a-f0-9]{32})$',read_source(meta),re.M)
            if m:guids.append(m.group(1))
        self.assertEqual(len(guids),len(set(guids)))
        importer=re.search(r'^guid: ([a-f0-9]{32})$',read_source((P/'Editor/Plants/GrassPlantFileImporter.cs.meta')),re.M).group(1)
        for name in EXPECTED:self.assertIn('guid: '+importer,read_source((ROOT/(name+'.sgplant.meta'))))
    def test_hero_plant_simplified_triangle_attributes(self):
        reference=json.loads(read_source((Path(__file__).parent/'hero_plant_simplified_sha256.json')))
        reference['English Lavender']=json.loads(read_source((Path(__file__).parent/'lavender_refined_sha256.json')))
        for name,hashes in reference.items():
            for lod,digest in zip(json.loads(read_source((ROOT/(name+'.sgplant'))))['lods'],hashes):
                stream=[[lod[k][i] for k in ('positions','normals','colors')] for i in lod['indices']]
                self.assertEqual(hashlib.sha256(json.dumps(stream,separators=(',',':'),sort_keys=True).encode()).hexdigest(),digest)
    def test_hero_plant_organ_counts_and_carriers(self):
        # Organ counts are independent of the exact indexed attribute hashes.
        for name,expected in {'English Lavender':[81,57,33],'Red Spider Lily':[96,56,46]}.items():
            for i,lod in enumerate(json.loads(read_source((ROOT/(name+'.sgplant'))))['lods']):
                parent=list(range(len(lod['positions'])))
                def find(x):
                    while parent[x]!=x:
                        parent[x]=parent[parent[x]];x=parent[x]
                    return x
                for a,b,c in zip(*[iter(lod['indices'])]*3):
                    parent[find(b)]=find(a);parent[find(c)]=find(a)
                self.assertEqual(len({find(v) for v in range(len(parent))}),expected[i])
                if i==0:
                    self.assertLessEqual(64*len(parent),65535)
                    self.assertGreater(128*len(parent),65535)
    def test_baseline_shader_hashes(self):
        for name,digest in json.loads(read_source((Path(__file__).parent/'grass_preview8_shader_sha256.json'))).items():self.assertEqual(hashlib.sha256(forward_only(read_source((P/'Shaders'/name))).replace("SilkyGrass","WorldGrass").replace("Silky Grass","World Grass").replace("silky-grass","world-grass").replace("SG_","WG_").encode()).hexdigest(),digest,name)
if __name__=='__main__':unittest.main()

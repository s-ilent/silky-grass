"""Reference quantization and raw unique-carrier byte model, not Unity execution."""
from source_view import read_source
import ctypes, json, math, unittest
from pathlib import Path
import numpy as np
from check_species_visibility import data, scale, D
from check_surface_field import windows
P=Path(__file__).resolve().parents[1]

class PlantVertex(ctypes.LittleEndianStructure):
    _pack_=1
    _fields_=[('position',ctypes.c_uint16*4),('shape',ctypes.c_int16*4),('normal',ctypes.c_int8*4)]
class CustomVertex(ctypes.LittleEndianStructure):
    _pack_=1
    _fields_=[('plant',PlantVertex),('color',ctypes.c_uint8*4)]

def normalized(v):
    return v/np.linalg.norm(v,axis=1)[:,None]

def arrays(level,dimensions):
    shape=np.array([[v[k] for k in 'xyz'] for v in level['positions']],dtype=np.float32)/dimensions
    shape[:,1]=shape[:,1].clip(0,1)
    normal=normalized(np.array([[v[k] for k in 'xyz'] for v in level['normals']],dtype=np.float32)*dimensions)
    color=np.array([[v[k] for k in 'rgba'] for v in level['colors']],dtype=np.float32)
    return shape,normal,color,np.array(level['indices']).reshape(-1,3)

def cross(v,ix):
    return np.cross(v[ix[:,1]]-v[ix[:,0]],v[ix[:,2]]-v[ix[:,0]])

class PlantCarrierPacking(unittest.TestCase):
    def test_layout_contract(self):
        self.assertEqual(ctypes.sizeof(PlantVertex),20);self.assertEqual(ctypes.sizeof(CustomVertex),24)
        self.assertEqual(PlantVertex.shape.offset,8);self.assertEqual(PlantVertex.normal.offset,16);self.assertEqual(CustomVertex.color.offset,20)
        source=read_source((P/'Editor/Baking/SilkyGrassBaker.cs'))
        for sem,fmt in [('Position','Float16'),('TexCoord5','SNorm16'),('TexCoord6','SNorm8'),('TexCoord7','UNorm8')]:
            self.assertIn(f'VertexAttribute.{sem},VertexAttributeFormat.{fmt},4',source)
        self.assertIn('baked==null && plant!=null && CanPackPlant(plant,custom)',source)
        self.assertIn('Vector3.Dot(n,q)<=0',source)
        self.assertIn('plant!=null && !packPlant',source)
        # All procedural forward/shadow entry points use floating-point attributes.
        for name in ['SilkyGrass','SilkyGrassCustomPlant','SilkyGrassField','SilkyGrassTriangles']:
            for suffix in ['.shader','Shadow.cginc']:
                text=read_source((P/'Shaders'/f'{name}{suffix}'))
                self.assertIn('float4 plant:TEXCOORD5',text);self.assertIn('float3 plantNormal:TEXCOORD6',text)

    def test_bundled_mesh_quantization(self):
        totals=dict(assets=0,lods=0,vertices=0,triangles=0,shape_error=0.,normal_degrees=0.,authored_aspect_degrees=0.,color_error=0.,half_bad=0)
        for path in sorted(P.rglob('*.sgplant')):
            d=json.loads(read_source(path));totals['assets']+=1
            base=np.array([[v[k] for k in 'xyz'] for v in d['lods'][0]['positions']],dtype=np.float32)
            radius=np.linalg.norm(base[:,[0,2]],axis=1).max();dims=np.array([radius*2,base[:,1].max(),radius*2],dtype=np.float32)
            for level in d['lods']:
                v,n,c,ix=arrays(level,dims);q=np.round(v*32767)/32767;qn=np.round(n*127)/127;qc=np.round(c*255)/255
                orig=cross(v,ix);quantized=cross(q,ix)
                valid=np.sum(orig*orig,axis=1)>0
                self.assertFalse(np.any(valid & (np.sum(orig*quantized,axis=1)<=0)),path.name)
                # Why use SNorm16 rather than FP16 for the shape stream?
                halfcross=cross(v.astype(np.float16).astype(np.float32),ix)
                totals['half_bad']+=int(np.count_nonzero(valid & (np.sum(orig*halfcross,axis=1)<=0)))
                error=float(np.max(np.abs(v-q)));col=float(np.max(np.abs(c-qc)))
                self.assertLessEqual(error,.5/32767+1e-7);self.assertLessEqual(col,.5/255+1e-7)
                # Use double precision for angle calculations to avoid false angular errors.
                def angle(a,b):return float(np.degrees(np.arccos(np.clip(np.sum(normalized(a.astype(float))*normalized(b.astype(float)),axis=1),-1,1))).max())
                ang=angle(n,qn);real=angle(n/dims,qn/dims)
                self.assertLess(ang,.5);self.assertLess(real,1.0)
                totals['shape_error']=max(totals['shape_error'],error);totals['normal_degrees']=max(totals['normal_degrees'],ang);totals['authored_aspect_degrees']=max(totals['authored_aspect_degrees'],real);totals['color_error']=max(totals['color_error'],col)
                totals['lods']+=1;totals['vertices']+=len(v);totals['triangles']+=len(ix)
        self.assertEqual(totals['assets'],16)
        print('Plant packing reference:',json.dumps(totals,sort_keys=True))

    def test_mixture_payload(self):
        profiles,presets=data()
        library={p.stem:json.loads(read_source(p))['lods'] for p in (P/'Editor/Flower Library').glob('*.sgplant')}
        for name,members in presets.items():
            old=new=index=0
            for species,density in members.items():
                if species not in profiles:continue # unchanged ordinary grass, excluded from this model
                counts=profiles[species];factor=scale(max(counts));unique=set()
                for lod,x,z,w,h in windows(math.sqrt(1/density),tuple(d*factor for d in D)):
                    maxslots=65535//counts[lod];slots=w*h
                    for start in range(0,slots,maxslots):unique.add((lod,min(maxslots,slots-start)))
                for lod,slots in unique:
                    vertices=counts[lod]*slots;indices=len(library[species][lod]['indices'])*slots
                    old+=56*vertices;new+=24*vertices;index+=2*indices
            self.assertGreater(old,new)
            print(f'{name}: custom carrier vertex + index raw MiB {(old+index)/2**20:.3f} -> {(new+index)/2**20:.3f}')

if __name__=='__main__':unittest.main(verbosity=2)

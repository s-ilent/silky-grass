"""Field-first policy and carrier reference models. No Unity execution."""
from source_view import read_source
import math, random, struct, unittest
from pathlib import Path
import numpy as np
from check_surface_field import windows, root
P=Path(__file__).resolve().parents[1]


def fixed_dimensions(width, height, spacing, lod):
    step=1<<lod
    return (4*math.ceil(width/(4*spacing))//step,4*math.ceil(height/(4*spacing))//step)


def choose_windows(width,height,spacing,distances):
    moving=windows(spacing,distances)
    result=[]
    for lod in range(3):
        w,h=fixed_dimensions(width,height,spacing,lod)
        ring=[v for v in moving if v[0]==lod]
        if w*h<=sum(v[3]*v[4] for v in ring):
            result.append((lod,0,0,w,h,True))
        else: result.extend((*v,False) for v in ring)
    return result


def carrier_payload(ws,packed):
    # Distinct (LOD, slots) meshes, single ribbon family. Indices are UInt16.
    unique=set(); draws=0; submitted=0
    for lod,x,z,w,h,direct in ws:
        vpb=7-2*lod; n=w*h; cap=65535//vpb
        submitted+=n*vpb
        for i in range(0,n,cap):
            unique.add((lod,min(cap,n-i)));draws+=1
    bytes_=sum(slots*((7-2*lod)*(8 if packed else 12)+(5-2*lod)*3*2) for lod,slots in unique)
    return len(unique),draws,submitted,bytes_


class FieldFirst(unittest.TestCase):
    def test_auto_policy(self):
        f=read_source((P/'Editor/Placement/GrassSurfaceField.cs'));b=read_source((P/'Editor/Baking/SilkyGrassBaker.cs'))
        decision=f.split('internal static bool Requested',1)[1].split('internal static bool UsesSurfaceColor',1)[0]
        self.assertIn('Unsupported(s)==null',decision);self.assertNotIn('ExceedsCandidateBudget',decision)
        self.assertIn('fw*fh<=512*1024',f)
        self.assertIn('s.placementStorage==GrassPlacementStorage.Auto && GrassSurfaceField.Unsupported(s)!=null && GrassTrianglePlacement.Unsupported(s)==null',b)
        self.assertIn('catch(GrassSurfaceField.OverlappingSurfacesException)',b)
        self.assertIn('catch(GrassSurfaceField.FieldExtentException)',b)
        self.assertEqual((72/.125)**2*16/2**20,5.0625)
        self.assertLess((72/.125)**2,512*1024)
        self.assertGreater((600/.125)**2,512*1024)

    def test_fixed_lattice_contains_all_eligible_roots_and_keeps_ids(self):
        rng=random.Random(420)
        for _ in range(120):
            spacing=rng.uniform(.07,.5); w=rng.uniform(.2,6); h=rng.uniform(.2,6)
            for lod in range(3):
                step=1<<lod; nx,nz=fixed_dimensions(w,h,spacing,lod)
                # Exhaust all groups touching the field, including a halo. The permutation
                # can never move a root between groups, including negative cells.
                for x in range(-4,nx*step+4,step):
                    for z in range(-4,nz*step+4,step):
                        rx,rz,ident,rank,*_=root(x,z,1978,spacing)
                        if 0<=rx<w and 0<=rz<h:
                            self.assertTrue(0<=x//step<nx and 0<=z//step<nz)
                            self.assertEqual(rank%(step*step),0)
                            self.assertEqual((rx,rz,ident,rank),root(x,z,1978,spacing)[:4])
        sh=read_source((P/'Shaders/GrassField.cginc'))
        self.assertIn('if(FIELD_WINDOW.z>0)cameraCell=',sh)
        self.assertIn('width=(uint)abs(FIELD_WINDOW.z)',sh)
        self.assertIn('w.direct?-w.width:w.width',read_source((P/'Editor/Baking/SilkyGrassBaker.cs')))

    def test_direct_selection_never_increases_slots(self):
        for w,h in [(1,1),(4,2),(8,8),(16,4),(72,72),(600,600),(1,600)]:
            spacing=math.sqrt(1/512);old=windows(spacing,(12,24,48));new=choose_windows(w,h,spacing,(12,24,48))
            self.assertLessEqual(sum(v[3]*v[4] for v in new),sum(v[3]*v[4] for v in old))
            print(w,h,carrier_payload(new,True))
        a=choose_windows(1,1,spacing,(12,24,48));self.assertTrue(all(v[-1] for v in a))
        self.assertLess(sum(v[3]*v[4] for v in a),1000)

    def test_half_position_codes_exact(self):
        half=lambda x:struct.unpack('<e',struct.pack('<e',x))[0]
        for i in range(65535):
            x=(i%256)/256; y=(i//256)/256
            self.assertEqual(half(x),x);self.assertEqual(half(y),y)
        for lod in range(3):
            for j in range(7-2*lod):
                z=(j+lod*8)/32;self.assertEqual(half(z),z)
        self.assertEqual(half(1),1)

    def test_shared_mesh_bounds_fit_contains_original_aabb(self):
        rng=np.random.default_rng(24)
        for _ in range(500):
            # Nonuniform parent scales with rotated descendants can produce shear.
            a,_=np.linalg.qr(rng.normal(size=(3,3)));b,_=np.linalg.qr(rng.normal(size=(3,3)))
            mat=a@np.diag(rng.uniform(.2,4,3))@b@np.diag(rng.uniform(.2,3,3))
            world_ext=rng.uniform(.02,600,3)
            local_ext=np.abs(np.linalg.inv(mat))@world_ext
            final_ext=np.abs(mat)@local_ext
            self.assertTrue(np.all(final_ext+1e-9>=world_ext))
        b=read_source((P/'Editor/Baking/SilkyGrassBaker.cs'));p=read_source((P/'Editor/Authoring/GrassPatch.cs'))
        self.assertIn('string key=$"shared_{family}_{customId}_{lod}_{slots}"',b)
        self.assertIn('new Bounds(Vector3.zero,Vector3.one)',b)
        self.assertIn('VertexAttributeFormat.Float16,4',b)
        self.assertIn('FitCarrierBounds(entry.transform,entry.bounds)',p)
        self.assertNotIn('boundedMeshes',b)

if __name__=='__main__':unittest.main(verbosity=2)

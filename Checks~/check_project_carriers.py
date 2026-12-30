"""Exact-capacity project cache reference model and lifecycle source contracts.
These are not Unity asset/serialization tests."""
from source_view import read_source
import math
import unittest
from pathlib import Path
from check_carrier_dispatch import balanced, mesh_bytes
from check_field_first_carriers import choose_windows

P=Path(__file__).resolve().parents[1]/'Editor'
C=read_source((P/'GrassCarrierCache.cs'))
B=read_source((P/'SilkyGrassBaker.cs'))
A=read_source((P/'GrassPatch.cs'))
S=read_source((P/'GrassSceneAuthoring.cs'))
R=read_source((P/'GrassAssetCleanup.cs'))

def layout(side,density=512):
    ws=choose_windows(side,side,math.sqrt(1/density),(12,24,48))
    result=[]
    for lod in range(3):
        total=sum(w*h for l,x,z,w,h,direct in ws if l==lod)
        if not total:continue
        v=7-2*lod;d,n=balanced(total,v,524288)
        result.append((lod,n,d))
    return result

def payload(keys):
    return sum(len(mesh_bytes(lod,n)) for lod,n in keys)

class ProjectCarriers(unittest.TestCase):
    def test_identical_field_reuses_large_buffers(self):
        for side in (24,72,600):
            meshes={(l,n) for l,n,d in layout(side)}
            shared={(l,n) for l,n in meshes if n*(7-2*l)>65535}
            private=meshes-shared
            one=payload(meshes)
            before=8*one;after=payload(shared)+8*payload(private)
            self.assertLess(after,before)
            self.assertEqual(len(shared),len(meshes)) if side in (72,600) else None
            print(f'{side}m x8 fields: {before/2**20:.3f} -> {after/2**20:.3f} MiB raw unique carrier streams; {sum(d for l,n,d in layout(side))*8} unchanged renderers')
    def test_mixed_capacity_keys_are_not_merged(self):
        layouts=[layout(n) for n in (1,24,72,600)]
        distinct={(lod,slots) for arr in layouts for lod,slots,d in arr if slots*(7-2*lod)>65535}
        self.assertGreater(len(distinct),3)
        self.assertTrue(all(slots*(7-2*lod)<=524288 for lod,slots in distinct))
        # One mesh per exact protocol, no slot rounding or shared-material dependency.
        for arr in layouts:
            for lod,n,d in arr:self.assertEqual(len(mesh_bytes(lod,n)),n*(7-2*lod)*8+n*(5-2*lod)*3*(4 if n*(7-2*lod)>65535 else 2))
    def test_cache_reuse_checks_layout_and_real_streams(self):
        self.assertIn('ribbon-v1',C)
        self.assertIn('half4":"float3',C)
        self.assertIn('GetAssetDependencyHash(path)',C)
        self.assertIn('Mesh.AcquireReadOnlyMeshData(mesh)',C)
        self.assertIn('GetIndexData<uint>()',C)
        self.assertIn('indices[i*pattern.Count+j]!=(uint)(i*v+pattern[j])',C)
        self.assertIn('!EditorUtility.IsDirty(mesh) && ExactPayload',C)
        self.assertIn('File.Exists(path+".meta")',C)
        self.assertEqual(C.count('AssetDatabase.CreateAsset(fresh,path)'),1)
        self.assertNotIn('DeleteAsset',C)
    def test_shared_assets_are_not_pending_owned_assets(self):
        self.assertIn('b.shareProjectCarriers=patch.SceneManaged',B)
        self.assertIn('!large || family!=GrassGeometryFamily.Ribbon',B)
        self.assertIn('else Save(mesh,"carrier_"+key)',B)
        self.assertIn('generated=pending.Concat(reused).Concat(sharedMeshes.Cast<Object>())',A)
        self.assertIn('sharedMeshes.Any(m=>!GrassCarrierCache.IsShared(m))',A)
        self.assertIn('StorePending(pending,false)',A)
        self.assertIn('AssetDatabase.IsSubAsset(o) && AssetDatabase.GetAssetPath(o)==path',R)
    def test_ownership_ignores_shared_mesh_identity(self):
        self.assertIn('meshes.Where(m=>!GrassCarrierCache.IsExternal(m))',A)
        self.assertIn('if(privateMeshes.Contains(filter.sharedMesh))return true',A)
        self.assertIn('renderer.sharedMaterials.Any(materials.Contains)',A)
        self.assertIn('f.GetComponentInParent<SilkyGrassAuthoring>(true)==owner',A)
        self.assertIn('if(!references.Matches(f) && !ownerCarrier)continue',A)
        self.assertIn('children.Any(x.References().Matches)',S)
        self.assertNotIn('childMeshes.Contains',S)
    def test_manual_cleanup_is_reference_guarded(self):
        self.assertIn('AssetDatabase.LoadAllAssetsAtPath(path).Any(o=>o && o!=mesh)',C)
        self.assertIn('!ExactPayload(mesh,path,lod,slots,half)',C)
        self.assertIn('!dependencies.Contains(AssetDatabase.GetAssetPath(m))',R)
        self.assertIn('LoadedReferences(new HashSet<Object>(unused.Cast<Object>())',R)
        self.assertIn('confirmed.Contains(mesh) && GrassCarrierCache.IsShared(mesh)',R)
        self.assertIn('MoveAssetToTrash(AssetDatabase.GetAssetPath(mesh))',R)

if __name__=='__main__':unittest.main(verbosity=2)

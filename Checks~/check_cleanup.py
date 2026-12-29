"""Lifecycle reference model + source contracts. Not Unity API execution."""
from source_view import read_source
import unittest
from pathlib import Path
P=Path(__file__).resolve().parents[1]/'Editor'
A=read_source((P/'GrassPatch.cs'))
C=read_source((P/'GrassAssetCleanup.cs'))
S=read_source((P/'GrassSceneAuthoring.cs'))
I=read_source((P/'GrassPatchEditor.cs'))

class Model:
    def __init__(self):
        self.current=None; self.retired=set(); self.saved=None; self.output=None; self.dirty=False
    def build(self,g):
        if self.current:self.retired.add(self.current)
        self.current=self.output=g;self.dirty=True
    def remove(self):
        if self.current:self.retired.add(self.current)
        self.current=self.output=None;self.dirty=True
    def save(self):self.saved=self.output;self.dirty=False
    def discard(self):self.output=self.saved;self.dirty=False
    def sweep(self,external=False,refs=(),unknown=False):
        if self.dirty:return
        if self.output is not None and self.output!=self.current:
            if self.output not in self.retired:return
            self.retired.remove(self.output)
            if self.current:self.retired.add(self.current)
            self.current=self.output
        if self.output!=self.current:return
        if not (external or unknown or self.retired.intersection(refs)):self.retired.clear()

class Lifecycle(unittest.TestCase):
    def test_multiple_rebuilds_before_save(self):
        m=Model();m.build('a');m.save();m.build('b');m.build('c');m.sweep();self.assertEqual(m.retired,{'a','b'});m.save();m.sweep();self.assertEqual(m.retired,set());self.assertEqual(m.current,'c')
    def test_discard_restores_saved_generation(self):
        m=Model();m.build('a');m.save();m.build('b');m.build('c');m.discard();m.sweep();self.assertEqual((m.current,m.output,m.retired),('a','a',set()))
    def test_remove_save_and_discard(self):
        m=Model();m.build('a');m.save();m.remove();m.sweep();self.assertEqual(m.retired,{'a'});m.discard();m.sweep();self.assertEqual(m.current,'a');m.remove();m.save();m.sweep();self.assertEqual((m.current,m.retired),(None,set()))
    def test_closed_asset_reference_protects_retired(self):
        m=Model();m.build('a');m.save();m.build('b');m.save();m.sweep(external=True);self.assertEqual(m.retired,{'a'});m.sweep();self.assertEqual(m.retired,set())
    def test_loaded_reference_and_unknown_graph_fail_closed(self):
        m=Model();m.build('a');m.save();m.build('b');m.save();m.sweep(refs={'a'});self.assertEqual(m.retired,{'a'});m.sweep(unknown=True);self.assertEqual(m.retired,{'a'});m.sweep();self.assertEqual(m.retired,set())
    def test_manual_root_deletion_keeps_current_data(self):
        m=Model();m.build('a');m.save();m.build('b');m.save();m.output=None;m.save();m.sweep();self.assertEqual(m.current,'b');self.assertEqual(m.retired,{'a'})
    def test_generation_restore_contract(self):
        self.assertIn('RememberCurrent();',A)
        self.assertIn('SetGeneration(saved)',A)
        self.assertIn('Except(saved.assets)',A)
        self.assertIn('previousBakes=oldHistory',A)
        self.assertIn('EditorSceneManager.sceneOpened',A)
        self.assertIn('scene.isDirty',A)
    def test_project_references_and_subasset_guards(self):
        r=C.split('internal static void Retire(',1)[1].split('static bool CanTrash(',1)[0]
        self.assertIn('AssetDatabase.GetDependencies(files,false)',C)
        self.assertIn('FileReferences(path,scene.path)',r)
        self.assertIn('LoadedReferences(candidates,path,scene)',r)
        self.assertIn('!current.Contains(o)',r)
        self.assertIn('AssetDatabase.IsSubAsset(o) && AssetDatabase.GetAssetPath(o)==path',r)
        self.assertLess(r.index('FileReferences(path,scene.path)'),r.index('Object.DestroyImmediate(o,true)'))
        self.assertIn('AssetDatabase.LoadAllAssetsAtPath(path)',r)
        self.assertIn('SerializedPropertyType.ObjectReference',C)
        self.assertIn('EditorUtility.IsDirty(o)',C)
    def test_whole_asset_trash_is_explicit_and_rechecked(self):
        t=C.split('static bool CanTrash(',1)[1]
        self.assertIn('!patch.SceneManaged',t)
        self.assertIn('!owned.Contains(o)',t)
        self.assertIn('!FileReferences(path,null)',t)
        self.assertIn('!LoadedReferences(references,path,default(Scene))',t)
        self.assertLess(t.index('DisplayDialog("Trash unused grass data?"'),t.index('MoveAssetToTrash'))
        self.assertIn('if(CanTrash(patch) && AssetDatabase.MoveAssetToTrash',t)
        self.assertNotIn('AssetDatabase.DeleteAsset',C)
    def test_remove_and_rebuild_protect_custom_hierarchy(self):
        self.assertIn('generation.hierarchy!=HierarchySignature(output)',A)
        self.assertIn('r.sharedMaterials.Any(m=>!materials.Contains(m))',A)
        remove=A.split('internal void RemoveGrass()',1)[1].split('internal void RetireAfterSceneSave',1)[0]
        self.assertLess(remove.index('FindOutput()'),remove.index('Object.DestroyImmediate(output)'))
        self.assertLess(remove.index('AssetDatabase.SaveAssets()'),remove.index('Object.DestroyImmediate(output)'))
        self.assertIn('Patch.RemoveGrass()',I)
    def test_recover_unlinked_first_bake(self):
        self.assertIn('x.sceneOwnerId==owner && x.ScenePath==a.gameObject.scene.path',S)
        self.assertIn('if(matches.Length>1)throw',S)
        self.assertIn('if(matches.Length==1)p=matches[0]',S)

if __name__=='__main__':unittest.main(verbosity=2)

"""Source contracts for deferred persistence. Real Unity test is in GrassStorageDiagnostics."""
from source_view import read_source
import unittest
from pathlib import Path
P=Path(__file__).resolve().parents[1]/'Editor'
A=read_source((P/'GrassPatch.cs'))
B=read_source((P/'SilkyGrassBaker.cs'))
D=read_source((P/'GrassStorageDiagnostics.cs'))
class Storage(unittest.TestCase):
    def test_save_before_subasset_query(self):
        s=A.split('internal void StorePending(',1)[1].split('void RememberCurrent()',1)[0]
        self.assertLess(s.index('AssetDatabase.AddObjectToAsset'),s.index('AssetDatabase.SaveAssetIfDirty(this)'))
        self.assertLess(s.index('AssetDatabase.SaveAssetIfDirty(this)'),s.index('AssetDatabase.IsSubAsset(o)'))
        self.assertLess(s.index('AssetDatabase.SetMainObject(this,path)'),s.index('AssetDatabase.ImportAsset(path'))
        self.assertIn('pending.Any(o=>!Stored(o))',s)
        self.assertIn('if(!Stored(o))',s)
        self.assertIn('AssetDatabase.LoadMainAssetAtPath(path)!=this',s)
    def test_readability_flag_after_persistence(self):
        s=A.split('internal void StorePending(',1)[1].split('void RememberCurrent()',1)[0]
        self.assertLess(s.index('if(!Stored(o))'),s.index('FindProperty("m_IsReadable")'))
        self.assertIn('pending.OfType<Texture2D>()',s)
        self.assertIn('readable.boolValue=false;',s)
        self.assertIn('if(changed){EditorUtility.SetDirty(this);if(saveReadability)AssetDatabase.SaveAssetIfDirty(this);}',s)
        self.assertIn('AsyncGPUReadback.Request(texture,0)',D)
        self.assertIn('SerializedReadable(storedTexture)',D)
    def test_commit_keeps_old_generation_until_store(self):
        s=A.split('internal void Commit(',1)[1].split('internal void StorePending(',1)[0]
        self.assertLess(s.index('StorePending(pending,false)'),s.index('RememberCurrent()'))
        self.assertLess(s.index('AssetDatabase.SaveAssetIfDirty(this)'),s.index('Object.DestroyImmediate(previous)'))
        self.assertIn('SetGeneration(oldGeneration);retired=oldRetired;previousBakes=oldHistory',s)
    def test_preflight_and_rollback(self):
        self.assertIn('!seen.Add(o) || EditorUtility.IsPersistent(o)',A)
        self.assertIn('objectPath==patchPath && o!=patch && !AssetDatabase.IsMainAsset(o)',B)
        self.assertIn('string.IsNullOrEmpty(objectPath) && !EditorUtility.IsPersistent(o)',B)
    def test_smoke_test_isolated(self):
        self.assertIn('AssetDatabase.GenerateUniqueAssetPath',D)
        self.assertIn('patch.StorePending(pending)',D)
        self.assertIn('storedMaterial.GetTexture("_Roots")!=storedTexture',D)
        self.assertIn('ReadRaw<ushort>(storedTexture)[0]!=12345',D)
        self.assertIn('AssetDatabase.GetAssetPath(patch)==path)AssetDatabase.DeleteAsset(path)',D)
if __name__=='__main__':unittest.main(verbosity=2)

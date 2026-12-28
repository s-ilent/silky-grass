"""Source contracts; Unity lifecycle coverage is in GrassLifecycleTests."""
import unittest
from pathlib import Path
P=Path(__file__).resolve().parents[1]/'Packages/com.silent.silky-grass'
class AppearanceRecipe(unittest.TestCase):
    def test_recipe_owned_by_authoring(self):
        for f in ['Runtime/SilkyGrassAuthoring.cs','Editor/GrassPatch.cs']:
            self.assertIn('internal GrassAppearance appearance', (P/f).read_text())
        self.assertIn('Profile blades=new Profile(), canopy=new Profile()', (P/'Runtime/GrassAppearance.cs').read_text())
    def test_apply_precedes_commit(self):
        b=(P/'Editor/SilkyGrassBaker.cs').read_text()
        self.assertLess(b.index('GrassMaterialGUI.CopyLiveSettings(patch'),b.index('patch.Commit(b.root'))
        g=(P/'Editor/GrassMaterialGUI.cs').read_text()
        self.assertIn('if(profile.initialized){Apply(profile,m,patch.settings.inheritGroundColor);continue;}',g)
    def test_remove_migrates_legacy(self):
        r=(P/'Editor/GrassPatch.cs').read_text().split('internal void RemoveGrass()',1)[1]
        self.assertLess(r.index('RememberAppearance()'),r.index('SetGeneration(new BakeGeneration'))
    def test_preview_is_transient(self):
        g=(P/'Editor/GrassMaterialGUI.cs').read_text()
        self.assertIn('HideFlags.HideAndDontSave',g)
        i=(P/'Editor/GrassPatchEditor.cs').read_text()
        self.assertIn('if(previewMaterial)DestroyImmediate(previewMaterial)',i)
        self.assertIn('GrassMaterialGUI.SaveAppearance(AppearanceOwner,canopy,mats[0],inheritGroundColor:inheritGroundColor)',i)
    def test_recipe_does_not_change_placement_hash(self):
        for f,needle in [('Editor/GrassPatch.cs','internal string Recipe =>'),('Editor/GrassSceneAuthoring.cs','internal static string Recipe(')]:
            s=(P/f).read_text().split(needle,1)[1].split(';',1)[0]
            self.assertNotIn('appearance',s)

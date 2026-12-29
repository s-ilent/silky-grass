"""Source contracts; Unity lifecycle coverage is in GrassLifecycleTests."""
from source_view import read_source
import unittest
from pathlib import Path
P=Path(__file__).resolve().parents[1]
class AppearanceRecipe(unittest.TestCase):
    def test_recipe_owned_by_authoring(self):
        for f in ['Runtime/Authoring/SilkyGrassAuthoring.cs','Editor/Authoring/GrassPatch.cs']:
            self.assertIn('internal GrassAppearance appearance', read_source((P/f)))
        self.assertIn('Profile blades=new Profile(), canopy=new Profile()', read_source((P/'Runtime/Settings/GrassAppearance.cs')))
    def test_apply_precedes_commit(self):
        b=read_source((P/'Editor/Baking/SilkyGrassBaker.cs'))
        self.assertLess(b.index('GrassMaterialGUI.CopyLiveSettings(patch'),b.index('patch.Commit(b.root'))
        g=read_source((P/'Editor/Inspector/GrassMaterialGUI.cs'))
        self.assertIn('if(profile.initialized){Apply(profile,m,patch.settings.inheritGroundColor);continue;}',g)
    def test_remove_migrates_legacy(self):
        r=read_source((P/'Editor/Authoring/GrassPatch.cs')).split('internal void RemoveGrass()',1)[1]
        self.assertLess(r.index('RememberAppearance()'),r.index('SetGeneration(new BakeGeneration'))
    def test_preview_is_transient(self):
        g=read_source((P/'Editor/Inspector/GrassMaterialGUI.cs'))
        self.assertIn('HideFlags.HideAndDontSave',g)
        i=read_source((P/'Editor/Inspector/GrassPatchEditor.cs'))
        self.assertIn('if(previewMaterial)DestroyImmediate(previewMaterial)',i)
        self.assertIn('GrassMaterialGUI.SaveAppearance(AppearanceOwner,canopy,mats[0],inheritGroundColor:inheritGroundColor)',i)
    def test_recipe_does_not_change_placement_hash(self):
        for f,needle in [('Editor/Authoring/GrassPatch.cs','internal string Recipe =>'),('Editor/Authoring/GrassSceneAuthoring.cs','internal static string Recipe(')]:
            s=read_source((P/f)).split(needle,1)[1].split(';',1)[0]
            self.assertNotIn('appearance',s)

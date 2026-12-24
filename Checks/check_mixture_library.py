"""Offline source-contract and candidate-budget checks for the editor recipes."""
import json,re,unittest
from pathlib import Path
P=Path(__file__).resolve().parents[1]/'Packages/com.silent.world-grass'
class MixtureLibrary(unittest.TestCase):
    def test_member_budgets_and_valid_names(self):
        src=(P/'Editor/GrassMixtureLibrary.cs').read_text()
        recipes=re.findall(r'new Mixture\("([^"]+)", (.*)\)',src)
        self.assertEqual(len(recipes),6)
        self.assertEqual(len(set(n for n,_ in recipes)),6)
        names={p.stem for p in (P/'Editor/Flower Library').glob('*.wgplant')}
        ribbons=set(re.findall(r'Profile\("([^"]+)"',(P/'Editor/GrassSpeciesLibrary.cs').read_text()))
        for name,recipe in recipes:
            members=re.findall(r'\("([^"]+)",(\d+)\)',recipe)
            self.assertEqual(len(members),len(set(n for n,_ in members)))
            self.assertTrue(all(n in names|ribbons and int(r)>0 for n,r in members))
            self.assertTrue(any(n in names for n,r in members))
            self.assertLessEqual(sum(int(r) for _,r in members),512)
            vertices=sum(int(r)*(len(json.loads((P/'Editor/Flower Library'/(n+'.wgplant')).read_text())['lods'][0]['positions']) if n in names else 7) for n,r in members)
            self.assertLess(vertices,40000)
    def test_editor_opt_in_and_atomic_resolution(self):
        src=(P/'Editor/GrassMixtureLibrary.cs').read_text();editor=(P/'Editor/GrassPatchEditor.cs').read_text()
        apply=src.split('internal static void Apply(')[1]
        self.assertLess(apply.index('Resolve(mixture)'),apply.index('settings.species='))
        self.assertEqual(set(re.findall(r'settings\.(\w+)\s*=',apply)),{'species','defaultSpeciesWeight','density','independentSpeciesDensities','defaultSpeciesPaintFromEmpty','defaultSpeciesPaintStamps'})
        self.assertIn('EditorUtility.DisplayDialog("Replace planting mixture?"',editor)
        self.assertIn('Undo.RecordObject(target,"Replace planting mixture")',editor)
        self.assertIn('Run(()=>ApplyMixture(selected))',editor)
if __name__=='__main__':unittest.main()

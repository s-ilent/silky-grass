"""Regression tests for the offline planting-bed proxy (not Unity)."""
from source_view import read_source
import sys,json,unittest
from pathlib import Path
import numpy as np
ROOT=Path(__file__).resolve().parents[1]
sys.path.insert(0,str(ROOT/'Tools~/FlowerLibrary'))
from evaluate_mixtures import load,scatter,budget,clustered,counts,geometry
class MixtureStudy(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.recipes,cls.profiles=load()
        cls.report=json.loads(read_source((ROOT/'Validation~/mixture-study.json')))
    def test_current_budgets_and_nested_lod(self):
        for name,r in self.recipes.items():
            with self.subTest(name=name):
                sc=scatter(r,self.profiles,4,1978);b=budget(sc,self.profiles)
                self.assertEqual(b,self.report[name]['plot'])
                self.assertEqual([[sum(n*counts(self.profiles[s],l)[i] for s,n in r.items()) for i in range(2)] for l in range(3)],self.report[name]['nominal_per_m2'])
                for l in range(3):
                    self.assertLessEqual(b[l]['vertices'],b[l]['legacy_full_block_vertices'])
                    if l:self.assertLessEqual(b[l]['roots'],b[l-1]['roots'])
                    mesh=geometry(sc,self.profiles,l)
                    self.assertEqual((len(mesh[0]),len(mesh[2])),(b[l]['vertices'],b[l]['triangles']))
    def test_cluster_preserves_positions_counts_and_near_geometry_budget(self):
        for name,r in self.recipes.items():
            sc=scatter(r,self.profiles,4,1978);alt=clustered(sc,self.profiles,1978)
            np.testing.assert_array_equal(sc[0],alt[0]);b=budget(sc,self.profiles);a=budget(alt,self.profiles)
            self.assertEqual(a,self.report[name]['cluster_experiment']['alternative_plot'])
            for key in ('roots','vertices','triangles','species'):self.assertEqual(b[0][key],a[0][key])
if __name__=='__main__':unittest.main()

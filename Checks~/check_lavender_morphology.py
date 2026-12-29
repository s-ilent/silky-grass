"""Measure shipped leaf attachment and decussate phyllotaxis in all LODs."""
from source_view import read_source
import json, sys, unittest
from pathlib import Path
import numpy as np
ROOT=Path(__file__).resolve().parents[1]
sys.path.insert(0,str(ROOT/'Tools~/FlowerLibrary'))
from refine_lavender import organs, stem_centers, center_at

class LavenderMorphology(unittest.TestCase):
    def test_leaf_pairs_are_opposite_and_successive_nodes_perpendicular(self):
        data=json.loads(read_source((ROOT/'Editor/Flower Library/English Lavender.sgplant')))
        all_axes=[]
        for level,lod in enumerate(data['lods']):
            positions=np.array([[p[k] for k in 'xyz'] for p in lod['positions']]); axes=[]
            for stem,pairs in organs(lod,level):
                centers=stem_centers(lod,stem,level); prev=None; shoot_axes=[]; heights=[]
                for pair in pairs:
                    roots=[]; dirs=[]
                    for ids in pair:
                        p=positions[ids]; root=p[p[:,1].argmin()]; tip=p[p[:,1].argmax()]; d=(tip-root)[[0,2]]; d/=np.linalg.norm(d)
                        roots.append(root);dirs.append(d)
                        np.testing.assert_allclose(root,center_at(centers,root[1]),atol=1e-8,rtol=0)
                    np.testing.assert_allclose(*roots,atol=1e-8,rtol=0)
                    self.assertLess(np.dot(*dirs),-.999)
                    if prev is not None:self.assertLess(abs(np.dot(prev,dirs[0])),.001)
                    prev=dirs[0]; shoot_axes.append(prev); heights.append(roots[0][1])
                self.assertTrue(all(b>a for a,b in zip(heights,heights[1:])))
                axes.append(shoot_axes)
            all_axes.append(axes)
        for axes in all_axes[1:]:
            for base,actual in zip(all_axes[0],axes):
                np.testing.assert_allclose(base[:len(actual)],actual,atol=1e-5,rtol=0)

if __name__=='__main__':unittest.main()

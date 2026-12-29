"""Regression checks for preview 17 geometry and preserved authoring budget."""
from source_view import read_source
import json,sys,unittest
from pathlib import Path
import numpy as np
ROOT=Path(__file__).resolve().parents[1];sys.path.insert(0,str(ROOT/'Tools~/FlowerLibrary'))
from refine_groundcover import NAMES, hashes, xyz, components, center
LIB=ROOT/'Editor/Flower Library'
class GroundcoverMorphology(unittest.TestCase):
    def test_canonical_hashes_and_budget(self):
        ref=json.loads(read_source((ROOT/'Checks~/groundcover_refined_sha256.json')))
        budget={'Cotton Grass':[(753,818),(456,456),(261,274)],'Sweet Violet':[(408,510),(173,168),(122,108)],'White Clover':[(588,656),(272,244),(160,134)]}
        for name in NAMES:
            d=json.loads(read_source((LIB/(name+'.sgplant'))));self.assertEqual(hashes(d),ref[name]['after'])
            for l,(v,t) in zip(d['lods'],budget[name]):
                self.assertLessEqual(len(l['positions']),v);self.assertLessEqual(len(l['indices'])//3,t)
    def test_organs_and_leaf_anchors(self):
        for name in NAMES:
            for level,l in enumerate(json.loads(read_source((LIB/(name+'.sgplant'))))['lods']):
                p=xyz(l);g=[g for g,_ in components(l)]
                if name=='Cotton Grass':
                    wisps=[24,12,5][level];stride=2+wisps;self.assertEqual(len(g),5+3*stride)
                    for i in range(3):
                        off=5+i*stride;top=center(p,g[off],[6,5,4][level])[-1]
                        self.assertLess(np.linalg.norm(p[g[off+1][0]]-top),.014)
                        for w in g[off+2:off+stride]:self.assertLess(np.linalg.norm(p[w[0]]-top),.019)
                else:
                    v=name=='Sweet Violet';count=([5,4,3] if v else [4,3,2])[level];stride=2 if v else 4
                    for i in range(count):
                        off=i*stride;anchor=center(p,g[off],[6,4,4][level])[-1]
                        for leaf in g[off+1:off+stride]:
                            self.assertLess(np.min(np.linalg.norm(p[leaf]-anchor,axis=1)),1e-10)
                            if v:
                                d=p[leaf[0]]-anchor;d[1]=0;self.assertLess(np.min((p[leaf]-anchor)@d),0)
                    if not v:self.assertEqual(len(g)-count*stride-2,[22,13,8][level])

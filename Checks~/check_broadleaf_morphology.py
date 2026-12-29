"""Preview 18 foliage morphology and budget regression checks."""
from source_view import read_source
import json,sys,unittest
from pathlib import Path
import numpy as np
ROOT=Path(__file__).resolve().parents[1];sys.path.insert(0,str(ROOT/'Tools~/FlowerLibrary'))
from refine_broadleaf import NAMES,hashes,xyz,components,center,at
LIB=ROOT/'Editor/Flower Library'
BUDGET={'Common Daisy':[(352,388),(225,208),(107,86)],'Broadleaf Plantain':[(266,322),(161,154),(140,126)],'Baby Blue Eyes':[(343,400),(185,168),(120,106)],'Meadow Buttercup':[(323,374),(186,170),(138,122)],'Field Poppy':[(269,352),(99,96),(77,70)]}
class BroadleafMorphology(unittest.TestCase):
    def test_hashes_and_budget(self):
        ref=json.loads(read_source((ROOT/'Checks~/broadleaf_refined_sha256.json')))
        for name in NAMES:
            d=json.loads(read_source((LIB/(name+'.sgplant'))));self.assertEqual(hashes(d),ref[name]['after'])
            for l,(v,t) in zip(d['lods'],BUDGET[name]):
                self.assertLessEqual(len(l['positions']),v);self.assertLessEqual(len(l['indices'])//3,t)
    def test_leaf_attachment_and_node_axes(self):
        for name in NAMES:
            for level,l in enumerate(json.loads(read_source((LIB/(name+'.sgplant'))))['lods']):
                with self.subTest(name=name,level=level):
                    p=xyz(l);gs=[g for g,_ in components(l)]
                    if name=='Broadleaf Plantain':
                        self.assertEqual(len(gs),14)
                        for i in range(7):
                            c=center(p,gs[i*2],4);np.testing.assert_allclose(p[gs[i*2+1][0]],c[-1],atol=1e-9,rtol=0)
                        continue
                    c=center(p,gs[0],[6,5,4][level]);axes=[]
                    count=([6,6,4] if name=='Common Daisy' else [4,4,2] if name=='Baby Blue Eyes' else [3,3,2])[level]
                    for i in range(count):
                        if name in ('Common Daisy','Field Poppy'):
                            target=at(c,0 if name=='Common Daisy' else .14+.19*i);np.testing.assert_allclose(p[gs[1+i][0]],target,atol=1e-9,rtol=0)
                        else:
                            a=center(p,gs[1+2*i],4);target=at(c,.12+.12*(i//2) if name=='Baby Blue Eyes' else .14+.19*i)
                            np.testing.assert_allclose(a[0],target,atol=1e-9,rtol=0);np.testing.assert_allclose(p[gs[2+2*i][0]],a[-1],atol=1e-9,rtol=0)
                            axis=(a[-1]-a[0])[[0,2]];axes.append(axis/np.linalg.norm(axis))
                    if name=='Baby Blue Eyes':
                        for i in range(0,len(axes),2):self.assertLess(np.dot(axes[i],axes[i+1]),-.999999)
                        if len(axes)>2:self.assertLess(abs(np.dot(axes[0],axes[2])),1e-6)
if __name__=='__main__':unittest.main()

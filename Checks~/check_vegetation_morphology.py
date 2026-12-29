"""Regression coverage for curved-parent attachments and cosmos phyllotaxis."""
from source_view import read_source
import json,sys,unittest
from pathlib import Path
import numpy as np
ROOT=Path(__file__).resolve().parents[1]
sys.path.insert(0,str(ROOT/'Tools~/FlowerLibrary'))
from refine_attachments import NAMES,xyz,attachments,center,at,root,hashes
LIB=ROOT/'Editor/Flower Library'
class VegetationMorphology(unittest.TestCase):
    def test_attachment_centres_and_opposite_cosmos_nodes(self):
        for name in NAMES[3:]:
            d=json.loads(read_source((LIB/(name+'.sgplant'))))
            for level,l in enumerate(d['lods']):
                with self.subTest(name=name,level=level):
                    p=xyz(l); axes=[]; nodes=[]; count=0
                    for groups,w,c,t,tube in attachments(l,name,level):
                        parent=at(c,t); child=center(p,groups[0],w)[0] if tube else root(p,groups[0],w)
                        np.testing.assert_allclose(child,parent,atol=1e-9,rtol=0);count+=1
                        if name=='Garden Cosmos':
                            d=center(p,groups[0],w)[-1]-child; d=d[[0,2]];axes.append(d/np.linalg.norm(d));nodes.append(child)
                    expected={'Field Poppy':[3,3,2],'Baby Blue Eyes':[4,4,2],'Meadow Buttercup':[3,3,2],'Garden Cosmos':[4,4,2],'Woodland Fern':[85,65,45],'Meadow Foxtail':[3,3,3]}
                    self.assertEqual(count,expected[name][level])
                    if axes:
                        for i in range(0,len(axes),2):
                            np.testing.assert_allclose(nodes[i],nodes[i+1],atol=1e-9,rtol=0);self.assertLess(np.dot(axes[i],axes[i+1]),-.999999)
                        if len(axes)>2:self.assertLess(abs(np.dot(axes[0],axes[2])),1e-5)
    def test_canonical_output_hashes(self):
        ref=json.loads(read_source((ROOT/'Checks~/attachment_morphology_sha256.json')))
        for name in NAMES[3:]:self.assertEqual(hashes(json.loads(read_source((LIB/(name+'.sgplant'))))),ref[name]['after'])
if __name__=='__main__':unittest.main()

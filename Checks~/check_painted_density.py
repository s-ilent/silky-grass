"""Brush reference math and source contracts. Actual Scene view input needs Unity."""
from source_view import read_source
import math, random, unittest
from collections import defaultdict
from pathlib import Path
P=Path(__file__).resolve().parents[1]
M=read_source((P/'Editor/Placement/GrassPaintMask.cs'))
I=read_source((P/'Editor/Inspector/GrassPatchEditor.Paint.cs'))
B=read_source((P/'Editor/Placement/GrassPlacementMask.cs'))
A=read_source((P/'Editor/Placement/GrassSourceAnalysis.cs'))
S=read_source((P/'Editor/Inspector/GrassPatchEditor.cs'))
def apply(value,stamp,point):
    center,radius,strength,erase=stamp
    d=sum((a-b)**2 for a,b in zip(point,center))/radius**2
    if d>=1:return value
    t=min(1,max(0,(1-math.sqrt(d))/.4));blend=t*t*(3-2*t)*strength
    return value+((0 if erase else 1)-value)*blend
class Brush(unittest.TestCase):
    def test_ordered_soft_brush(self):
        erase=((0,0,0),2,1,True);paint=((0,0,0),.5,1,False)
        self.assertEqual(apply(1,erase,(0,0,0)),0)
        self.assertEqual(apply(apply(1,erase,(0,0,0)),paint,(0,0,0)),1)
        self.assertAlmostEqual(apply(1,erase,(1.6,0,0)),.5)
        self.assertEqual(apply(1,erase,(0,3,0)),1)
    def test_index_matches_naive(self):
        rng=random.Random(24);stamps=[(tuple(rng.uniform(-10,10) for _ in range(3)),rng.uniform(.1,5),rng.random(),bool(i%2)) for i in range(400)]
        grids=defaultdict(lambda:defaultdict(list))
        def cell(p,size):return tuple(math.floor(x/size) for x in p)
        for i,(p,r,_,_) in enumerate(stamps):
            size=2**math.ceil(math.log2(r));lo=cell(tuple(x-r for x in p),size);hi=cell(tuple(x+r for x in p),size)
            for x in range(lo[0],hi[0]+1):
                for y in range(lo[1],hi[1]+1):
                    for z in range(lo[2],hi[2]+1):grids[size][x,y,z].append(i)
        for _ in range(600):
            p=tuple(rng.uniform(-14,14) for _ in range(3));v=w=.5
            for stamp in stamps:v=apply(v,stamp,p)
            for i in sorted(i for size,g in grids.items() for i in g.get(cell(p,size),[])):w=apply(w,stamps[i],p)
            self.assertAlmostEqual(v,w,places=12)
        self.assertIn('scratch.Sort()',M)
    def test_bake_integration_and_persistence(self):
        self.assertIn('density*paint.Density(surfacePoint)',B)
        self.assertIn('GrassPaintMask.Active(s)',B)
        self.assertIn('foreach(var stamp in stamps){Write(w,stamp.center)',A)
        self.assertIn('MaxStamps=4096',M)
    def test_scene_input_lifecycle(self):
        for token in ['Undo.RegisterCompleteObjectUndo(target,name)','EventType.MouseUp','CancelBrushStroke()','KeyCode.Escape','GUIUtility.hotControl=0','HandleUtility.GUIPointToWorldRay','HandleUtility.AddDefaultControl']:
            self.assertIn(token,I)
        self.assertIn('if(tab!=0 && tab!=1 && brushMode!=0)StopBrush()',S)
        self.assertIn('AssemblyReloadEvents.beforeAssemblyReload+=StopBrush',S)
        self.assertNotIn('MenuItem(',I)
        self.assertNotIn('AssetDatabase.',I)
        self.assertNotIn('RequestAnalysis()',I)
        self.assertIn('brushMode==2?"Erase grass":"Paint grass"),false)',I)
        self.assertIn('|| brushControl!=0)return;',S)
    def test_saved_fixture(self):
        scene=read_source((P/'Samples~/TestRange/Silky Grass Test Range.unity'))
        self.assertIn('m_Name: "Painted density"',scene)
        self.assertIn('paintStamps:',scene)
        self.assertIn('erase: 1',scene);self.assertIn('erase: 0',scene)
if __name__=='__main__':unittest.main(verbosity=2)

"""Refine the optimized lavender's leaf phyllotaxis, without upstream dependencies.
Run after simplify_hero.py. The original generator remains the historical mesh
source; this is the canonical morphology stage for all three LODs.
"""
import argparse
import copy
import json
import math
from pathlib import Path
from simplify_hero import components, triangle_hash

NAME = 'English Lavender'
CHECKS = Path(__file__).resolve().parents[2] / 'Checks~'
# Authored deterministic offsets per shoot/node, shared across all LODs.
PHASE = (-0.19, 0.32, -0.11)
NODE_OFFSET = ((-.006,.009,-.004),(.012,-.009,.008),(-.009,.005,.013))
LENGTH = ((1.04,.94,1.02),(.95,1.06,.97),(1.02,.97,1.05))
RISE = ((.91,1.10,.97),(1.08,.94,1.06),(.96,1.05,.92))


def vector(p): return tuple(p[k] for k in 'xyz')
def point(v): return dict(zip('xyz',v))
def add(a,b): return tuple(x+y for x,y in zip(a,b))
def sub(a,b): return tuple(x-y for x,y in zip(a,b))
def scale(a,s): return tuple(x*s for x in a)
def rotate(v,a):
    # Unity mesh is reflected in X; rotate in its XZ plane.
    x,y,z=v; c,s=math.cos(a),math.sin(a)
    return (c*x-s*z,y,s*x+c*z)


def organs(lod,level):
    """Return each shoot's indexed stem rings and leaf pairs in node order."""
    stems=[]; leaves=[]
    for ids,faces in components(lod):
        if (len(ids),len(faces)) == [(25,40),(12,16),(6,6)][level]:
            stems.append(ids); leaves.append([])
        elif (len(ids),len(faces)) == [(8,8),(5,4),(5,4)][level]:
            leaves[-1].append(ids)
    if len(stems)!=3 or any(len(l)!=[6,6,4][level] for l in leaves):
        raise ValueError('Unexpected lavender organ topology')
    return [(stem,[ls[i:i+2] for i in range(0,len(ls),2)]) for stem,ls in zip(stems,leaves)]


def stem_centers(lod,stem,level):
    cols=[5,4,3][level]
    return [tuple(sum(lod['positions'][idx][k] for idx in stem[i:i+cols])/cols for k in 'xyz') for i in range(0,len(stem),cols)]


def center_at(centers,y):
    for a,b in zip(centers,centers[1:]):
        if a[1]<=y<=b[1]:
            t=(y-a[1])/(b[1]-a[1]); return add(a,scale(sub(b,a),t))
    raise ValueError('Leaf node outside stem')


def refine(lod,level):
    result=copy.deepcopy(lod)
    for shoot,(stem,pairs) in enumerate(organs(lod,level)):
        centers=stem_centers(lod,stem,level)
        height=centers[-1][1]
        for node,pair in enumerate(pairs):
            # Opposite leaves at a shared node. Successive nodes rotate 90°.
            angle=PHASE[shoot]+node*math.pi/2
            length=LENGTH[shoot][node]; rise=RISE[shoot][node]
            for side,ids in enumerate(pair):
                origin=min((vector(lod['positions'][i]) for i in ids),key=lambda p:p[1])
                anchor=center_at(centers,height*(.10+node*.13+NODE_OFFSET[shoot][node]))
                # Modest individual asymmetry, deterministic across LODs.
                ls=length*(1+(.035 if side==0 else -.035))
                ys=rise*(1+(-.025 if side==0 else .025))
                for i in ids:
                    x,y,z=sub(vector(lod['positions'][i]),origin)
                    result['positions'][i]=point(add(anchor,rotate((x*ls,y*ys,z*ls),angle)))
                    x,y,z=vector(lod['normals'][i]); n=rotate((x/ls,y/ys,z/ls),angle)
                    result['normals'][i]=point(scale(n,1/math.sqrt(sum(v*v for v in n))))
    return result


def main():
    parser=argparse.ArgumentParser(description=__doc__); parser.add_argument('library',type=Path); args=parser.parse_args()
    path=args.library/(NAME+'.sgplant'); data=json.loads(path.read_text())
    hashes=[triangle_hash(l) for l in data['lods']]
    expected=json.loads((CHECKS/'lavender_refined_sha256.json').read_text())
    if hashes==expected: print('Lavender already refined'); return
    original=json.loads((CHECKS/'hero_plant_simplified_sha256.json').read_text())[NAME]
    if hashes!=original: raise ValueError('Unexpected lavender input mesh')
    data['lods']=[refine(l,i) for i,l in enumerate(data['lods'])]
    if [triangle_hash(l) for l in data['lods']]!=expected: raise ValueError('Unexpected lavender output')
    path.write_text(json.dumps(data,separators=(',',':'))+'\n')

if __name__=='__main__': main()

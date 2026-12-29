"""Organ-aware topology reduction of compacted preview-13 hero plants.
Uses only the public payload, no modeller/runtime dependency. Run after compact.py.
Collapses narrow end rings and removes redundant rings on straight pedicels.
"""
import argparse
import json
import hashlib
import math
from collections import Counter
from pathlib import Path
from compact import NAMES, CHANNELS


def components(lod):
    adj = [set() for _ in lod['positions']]
    faces = list(zip(*[iter(lod['indices'])]*3))
    for a,b,c in faces:
        adj[a].update((b,c)); adj[b].update((a,c)); adj[c].update((a,b))
    remaining = set(range(len(adj)))
    while remaining:
        start = min(remaining); pending = [start]; group = {start}; remaining.remove(start)
        while pending:
            for n in sorted(adj[pending.pop()] & remaining):
                remaining.remove(n); group.add(n); pending.append(n)
        yield sorted(group), [f for f in faces if f[0] in group]


def average(values, normal=False):
    result = {k: sum(v[k] for v in values)/len(values) for k in values[0]}
    if normal:
        length = math.sqrt(sum(v*v for v in result.values()))
        if length < 1e-6: raise ValueError('Undefined averaged normal')
        result = {k:v/length for k,v in result.items()}
    return result


def distance(a,b):
    return math.dist(tuple(a.values()), tuple(b.values()))


def simplify(lod, name, level):
    result = {k: [] for k in (*CHANNELS, 'indices')}
    counts = Counter()
    for ids, faces in components(lod):
        n,t = len(ids),len(faces)
        p = [lod['positions'][i] for i in ids]
        groups = [[i] for i in ids]
        replacement = None
        def collapse(indices, limit):
            chosen = [ids[i] for i in indices]
            center = average([lod['positions'][i] for i in chosen])
            if max(distance(lod['positions'][i],center) for i in chosen) > limit:
                raise ValueError(f'{name} LOD {level}: unexpected pole width')
            groups[:] = [g for g in groups if g[0] not in chosen]
            groups.append(chosen)
        if name == 'English Lavender':
            cols = 4 if level == 0 else 3
            if (n,t) == (3*cols,4*cols):
                collapse(range(cols), .00015); collapse(range(2*cols,3*cols), .00015)
                counts['floret'] += 1
            elif (n,t) == ((12,12) if level == 0 else (9,8)):
                collapse(range(3), .00015); collapse(range(n-3,n), .00015)
                counts['leaf'] += 1
        else:
            if level == 0 and (n,t) == (20,30):
                # Four five-sided rings on a straight tapered pedicel. Verify
                # that interior samples lie on endpoint segments before removing.
                for row in (1,2):
                    for col in range(5):
                        a,b=p[col],p[15+col]; q={k:a[k]+(b[k]-a[k])*row/3 for k in a}
                        if distance(q,p[row*5+col]) > .0001: raise ValueError('Curved pedicel')
                groups = [[i] for i in ids[:5]+ids[-5:]]
                replacement=[]
                for j in range(5):
                    k=(j+1)%5
                    replacement.extend([(ids[j],ids[15+k],ids[k]),(ids[j],ids[15+j],ids[15+k])])
                counts['pedicel'] += 1
            elif (n,t) == ((15,16),(12,12),(9,8))[level]:
                collapse(range(3), .00025); counts['tepal'] += 1
            elif level == 0 and (n,t) == (6,4):
                collapse(range(2), .0004); collapse(range(4,6), .0004); counts['anther'] += 1
        # Keep unchanged vertex attributes verbatim. Only averaged end poles
        # receive a new position/normal/colour; no cross-organ welding.
        mapping={}
        for group in groups:
            index=len(result['positions'])
            for i in group: mapping[i]=index
            for k in CHANNELS:
                values=[lod[k][i] for i in group]
                result[k].append(values[0] if len(group)==1 else average(values,k=='normals'))
        for face in replacement if replacement is not None else faces:
            mapped=[mapping[i] for i in face]
            if len(set(mapped))==3: result['indices'].extend(mapped)
    return result,counts


EXPECTED={
    'English Lavender': [dict(floret=60,leaf=18),dict(floret=36,leaf=18),dict(floret=18,leaf=12)],
    'Red Spider Lily': [dict(pedicel=5,tepal=30,anther=30),dict(tepal=30),dict(tepal=30)],
}


def triangle_hash(lod):
    stream = [[lod[k][i] for k in CHANNELS] for i in lod['indices']]
    return hashlib.sha256(json.dumps(stream,separators=(',',':'),sort_keys=True).encode()).hexdigest()


def main():
    parser=argparse.ArgumentParser(description=__doc__); parser.add_argument('library',type=Path); args=parser.parse_args()
    checks = Path(__file__).resolve().parents[2]/'Checks~'
    inputs = json.loads((checks/'hero_plant_triangle_sha256.json').read_text())
    outputs = json.loads((checks/'hero_plant_simplified_sha256.json').read_text())
    pending = []
    for name in NAMES:
        path=args.library/(name+'.sgplant'); data=json.loads(path.read_text()); new=[]
        hashes = [triangle_hash(lod) for lod in data['lods']]
        refined = checks / "lavender_refined_sha256.json"
        if hashes == outputs[name] or (name == "English Lavender" and refined.exists() and hashes == json.loads(refined.read_text())):
            print(name, 'already simplified'); continue
        if hashes != inputs[name]: raise ValueError(f'Unexpected input mesh: {name}')
        for level,lod in enumerate(data['lods']):
            simplified,counts=simplify(lod,name,level)
            if dict(counts)!=EXPECTED[name][level]: raise ValueError(f'Unexpected source topology: {name} LOD {level}: {counts}')
            new.append(simplified)
            print(name,level,len(lod['positions']),len(lod['indices'])//3,'->',len(simplified['positions']),len(simplified['indices'])//3,dict(counts))
        if [triangle_hash(lod) for lod in new] != outputs[name]: raise ValueError(f'Unexpected output mesh: {name}')
        data['lods']=new; pending.append((path,data))
    for path,data in pending:
        path.write_text(json.dumps(data,separators=(',',':'))+'\n')

if __name__=='__main__': main()

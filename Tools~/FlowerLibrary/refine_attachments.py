"""Correct organ placement on the actual indexed stem/rachis, and opposite cosmos leaves.
Replays on preview 15 geometry, without upstream modeller dependencies.
"""
import argparse, copy, json, math
from pathlib import Path
import numpy as np
from simplify_hero import components, triangle_hash

NAMES=('Field Poppy','Baby Blue Eyes','Meadow Buttercup','Garden Cosmos','Woodland Fern','Meadow Foxtail')
CHECKS=Path(__file__).resolve().parents[2]/'Checks~'

def xyz(l,k='positions'):
    return np.array([[p[c] for c in 'xyz'] for p in l[k]])
def put(l,k,ids,p):
    for i,v in zip(ids,p): l[k][i]=dict(zip('xyz',map(float,v)))
def center(p,g,width):
    # The un-compacted sweep has a repeated seam vertex at each ring.
    return p[g].reshape(-1,width,3)[:,:-1].mean(axis=1)
def at(c,t):
    u=t*(len(c)-1); i=min(int(u),len(c)-2)
    return c[i]+(c[i+1]-c[i])*(u-i)
def root(p,g,width):
    return p[g[:width]].mean(axis=0)
def move(p,g,delta): p[g]+=delta

def attachments(l,name,level):
    """Return (organ group, root row width, parent ring centers, node t) tuples."""
    p=xyz(l); gs=[g for g,_ in components(l)]
    if name in NAMES[:3]:
        c=center(p,gs[0],[6,5,4][level]); count=[3,3,2][level] if name!='Baby Blue Eyes' else [4,4,2][level]
        stride={'Field Poppy':1,'Baby Blue Eyes':3,'Meadow Buttercup':4}[name]
        for i in range(count):
            g=gs[1+i*stride]; t=.12+.12*(i%3) if name=='Baby Blue Eyes' else .14+.19*i
            yield gs[1+i*stride:1+(i+1)*stride],3 if stride==1 else 4,c,t,stride!=1
    elif name=='Woodland Fern':
        pairs=[8,6,4][level]; stride=2*pairs+2
        for i in range(5):
            c=center(p,gs[i*stride],4)
            for j in range(pairs):
                for k in range(2): yield [gs[i*stride+1+2*j+k]],2,c,.20+.72*j/pairs,False
            yield [gs[(i+1)*stride-1]],3,c,.88,False
    elif name=='Meadow Foxtail':
        stride=11 if level==0 else 3
        for i in range(3):
            off=5+i*stride; c=center(p,gs[off],[6,5,4][level])
            yield [gs[off+1]],3,c,.38,False
    elif name=='Garden Cosmos':
        # Canonical output has 4 compound leaves (2 nodes) at near/mid, 2 at far.
        # Each group is identified by its petiole's distinct sweep topology.
        c=center(p,gs[0],[6,5,4][level]); n=[4,4,2][level]; cursor=1
        for i in range(n):
            # Final topology: two pairs of segments on each compound leaf.
            groups=gs[cursor:cursor+6]; cursor+=6
            yield groups,[6,4,4][level],c,[.18,.18,.37,.37][i],True

def cosmos(l,level):
    p=xyz(l); n=xyz(l,'normals'); gs=[g for g,_ in components(l)]; c=center(p,gs[0],[6,5,4][level]); r={k:[] for k in ('positions','normals','colors','indices')}
    def emit(groups,rot=0,origin=None,target=None):
        ids=[i for g in groups for i in g]; mapping={v:i+len(r['positions']) for i,v in enumerate(ids)}
        q=p[ids].copy(); nn=n[ids].copy(); co,si=math.cos(rot),math.sin(rot); R=np.array([[co,0,-si],[0,1,0],[si,0,co]])
        if origin is not None: q=(q-origin)@R.T+target; nn=nn@R.T
        r['positions'].extend(dict(zip('xyz',map(float,v))) for v in q);r['normals'].extend(dict(zip('xyz',map(float,v))) for v in nn);r['colors'].extend(l['colors'][i] for i in ids)
        r['indices'].extend(mapping[i] for f in zip(*[iter(l['indices'])]*3) if f[0] in mapping for i in f)
    emit([gs[0]])
    stride=[8,6,6][level]; oldcount=[3,3,2][level]
    for j in range(2 if level<2 else 1):
        # Preserve first two source shapes; resample only the near leaf's third
        # segment pair away to pay for the extra opposite compound leaf.
        g=gs[1+j*stride:1+(j+1)*stride]; keep=g[:5]+[g[-1]]
        origin=center(p,g[0],[6,4,4][level])[0]; target=at(c,.18+.19*j)
        # Source azimuths: golden-angle; choose alternating opposite node axes.
        delta=j*(2.399963229728653-math.pi/2)
        emit(keep,delta,origin,target); emit(keep,delta+math.pi,origin,target)
    emit(gs[1+oldcount*stride:]);return r

def refine(l,name,level):
    if name=='Garden Cosmos': return cosmos(l,level)
    p=xyz(l); result=copy.deepcopy(l)
    for groups,width,c,t,tube in attachments(l,name,level):
        base=center(p,groups[0],width)[0] if tube else root(p,groups[0],width)
        for g in groups: move(p,g,at(c,t)-base)
    put(result,'positions',range(len(p)),p);return result

def refine_all(lods,name):
    out=[refine(l,name,i) for i,l in enumerate(lods)]
    # Preserve the public LOD envelope, using the same uniform axis correction
    # as the original generators. Affine scaling preserves all attachments.
    near=xyz(out[0]); h=near[:,1].max(); r=np.linalg.norm(near[:,[0,2]],axis=1).max()
    for l in out[1:]:
        p=xyz(l); n=xyz(l,'normals'); sx=min(1,r/np.linalg.norm(p[:,[0,2]],axis=1).max()); sy=min(1,h/p[:,1].max())
        if min(sx,sy)<.95: raise ValueError('Unexpected LOD extent change: '+name)
        if sx<1 or sy<1:
            scale=np.array([sx,sy,sx]); p*=scale; n/=scale; n/=np.linalg.norm(n,axis=1)[:,None]
            put(l,'positions',range(len(p)),p);put(l,'normals',range(len(n)),n)
    return out

def hashes(d): return [triangle_hash(l) for l in d['lods']]

def main():
    parser=argparse.ArgumentParser(description=__doc__);parser.add_argument('library',type=Path);args=parser.parse_args()
    ref=json.loads((CHECKS/'attachment_morphology_sha256.json').read_text())
    for name in NAMES:
        path=args.library/(name+'.sgplant');d=json.loads(path.read_text());h=hashes(d)
        if h==ref[name]['after']: continue
        if h!=ref[name]['before']: raise ValueError('Unexpected input: '+name)
        d['lods']=refine_all(d['lods'],name)
        if hashes(d)!=ref[name]['after']: raise ValueError('Unexpected output: '+name)
        path.write_text(json.dumps(d,separators=(',',':'))+'\n')
if __name__=='__main__':main()

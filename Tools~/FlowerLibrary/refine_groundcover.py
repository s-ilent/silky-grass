"""Replay preview 17 leaf and cotton head replacements on canonical preview 16 assets."""
import argparse, json, math
from pathlib import Path
import numpy as np
from refine_attachments import xyz, center, hashes
from simplify_hero import components
NAMES=('Cotton Grass','Sweet Violet','White Clover')
CHECKS=Path(__file__).resolve().parents[2]/'Checks~'
GOLDEN=2.399963229728653

def unit(p): return p/np.linalg.norm(p)
def linear(s):
    x=np.array([int(s[i:i+2],16)/255 for i in (0,2,4)])
    return np.where(x<=.04045,x/12.92,((x+.055)/1.055)**2.4)
def mix(a,b,t): return a*(1-t)+b*t
class Mesh:
    def __init__(self): self.d={k:[] for k in ('positions','normals','colors','indices')}
    def keep(self,l,g):
        ids,f=g; off=len(self.d['positions']); mapping={v:off+i for i,v in enumerate(ids)}
        for k in ('positions','normals','colors'): self.d[k].extend(l[k][i] for i in ids)
        self.d['indices'].extend(mapping[i] for face in f for i in face)
    def add(self,p,f,c,alpha,n=None):
        p=np.array(p); f=np.array(f,dtype=int); off=len(self.d['positions'])
        if n is None:
            face=np.cross(p[f[:,1]]-p[f[:,0]],p[f[:,2]]-p[f[:,0]]); n=np.zeros_like(p)
            for j in range(3): np.add.at(n,f[:,j],face)
        n=np.array([unit(v) for v in n]); self.d['positions'].extend(dict(zip('xyz',map(float,v))) for v in p);self.d['normals'].extend(dict(zip('xyz',map(float,v))) for v in n)
        self.d['colors'].extend(dict(zip('rgba',map(float,[*v,alpha]))) for v in c);self.d['indices'].extend((f+off).ravel().tolist())

def leaf_frame(p,ids):
    a=p[ids[:3]].mean(0); b=p[ids[-3:]].mean(0); d=b-a; d[1]=0; return a,unit(d),np.linalg.norm(d),b[1]-a[1]

def violet(m,p,g,anchor,level,i):
    _,d,L,rise=leaf_frame(p,g[0]); side=np.cross(d,[0,1,0]); w=.020*(1+.045*math.sin(i*2.1)); L*=1+.035*math.sin(i*1.7)
    # Petiole meets the sinus; basal lobes extend behind it. Same physical
    # landmark points across LODs, extra scallop samples only near.
    half=[(0,0),(-.16,.34),(-.18,.70),(-.02,.92),(.22,1),(.48,.85),(.72,.54),(1,0)]
    if level==1: half=[half[k] for k in [0,1,3,4,6,7]]
    if level==2: half=[half[k] for k in [0,1,4,6,7]]
    outline=half+[(t,-x) for t,x in half[-2:0:-1]]; uv=[(.37,0)]+outline
    points=[]; colors=[]; green=linear('426f37'); vein=linear('85a16a')
    for j,(t,x) in enumerate(uv):
        y=rise*t+.0045*math.sin(math.pi*max(0,t))-.0035*x*x
        points.append(anchor+d*(L*t)+side*(w*x)+[0,y,0]); colors.append(mix(green,vein,.18 if j==0 else .025)*(.93+.10*max(t,0)))
    f=[(0,j,1+j%len(outline)) for j in range(1,len(outline)+1)]
    if np.cross(np.array(points[f[0][1]])-points[0],np.array(points[f[0][2]])-points[0])[1]<0:f=[(a,c,b) for a,b,c in f]
    m.add(points,f,colors,.18)

def clover(m,p,g,anchor,level,i,k):
    _,d,L,rise=leaf_frame(p,g[0]); side=np.cross(d,[0,1,0]); w=.010*(1+.035*math.sin(i*2+k));
    # Broad obovate leaflets with rounded distal shoulders; chevron sampled
    # at explicit transverse vertices, not a texture or added decal.
    rows=[(0,0),(.22,.48),(.48,.87),(.71,1),(.89,.72),(1,0)] if level==0 else [(0,0),(.35,.72),(.66,1),(.89,.68),(1,0)] if level==1 else [(0,0),(.46,.90),(.78,.92),(1,0)]
    pts=[]; cols=[]; strips=[]; green=linear('508338'); pale=linear('a7c184')
    for j,(t,width) in enumerate(rows):
        strip=[]
        for x in ([0] if width==0 else [-1,0,1]):
            u=t+(.07*abs(x) if 0<t<.85 else 0); y=rise*u+.0035*math.sin(math.pi*u)-.0019*abs(x)*width
            strip.append(len(pts));pts.append(anchor+d*(L*u)+side*(w*x*width)+[0,y,0]);
            strength=.72 if j==(2 if level==0 else 1) else .04
            cols.append(mix(green,pale,strength*(1-.22*abs(x))))
        strips.append(strip)
    f=[]
    for a,b in zip(strips,strips[1:]):
        if len(a)==1:f.extend([(a[0],b[0],b[1]),(a[0],b[1],b[2])])
        elif len(b)==1:f.extend([(a[0],b[0],a[1]),(a[1],b[0],a[2])])
        else:
            for j in range(2): f.extend([(a[j],b[j],b[j+1]),(a[j],b[j+1],a[j+1])])
    if np.cross(np.array(pts[f[0][1]])-pts[0],np.array(pts[f[0][2]])-pts[0])[1]<0:f=[(a,c,b) for a,b,c in f]
    m.add(pts,f,cols,.18)

def clover_head(m,top,level):
    # Small overlapping pea-like florets, rising at the crown and bending
    # out/down at the base. Near: 22 florets; coarser tiers retain the dome.
    rings=([9,8,5] if level==0 else [6,4,3] if level==1 else [5,3])
    base=linear('c1c7a0'); ivory=linear('fff8e9'); rose=linear('e5c6c6')
    for j,count in enumerate(rings):
        angle=[.10,.62,1.13][j] if level<2 else [.20,.92][j]
        for k in range(count):
            a=k*2*math.pi/count+j*.41; radial=np.array([math.cos(a),0,math.sin(a)]); y=np.array([0,1,0]); side=unit(np.cross(radial,y))
            root=top+radial*(.0068*math.cos(angle))+y*(.0064*math.sin(angle))
            axis=unit(radial*math.cos(angle)+y*math.sin(angle)); up=unit(np.cross(side,axis)); L=.0098*(1-.075*j)*(1+.06*math.sin(k*2+j)); bend=-.0032 if j==0 else -.0005
            mid=root+axis*(L*.60)+y*bend*.30; tip=root+axis*L+y*bend
            n=4 if level==0 else 3; pts=[]; col=[]; norm=[]
            # Four-sided tapered base plus rounded banner-like tip near;
            # two poles and one triangular cross-section at lower LOD.
            sections=[(root,.00095,.00085),(mid,.00235,.00165)] if level==0 else [(mid,.0025,.0018)]
            if level>0: pts.append(root);col.append(base);norm.append(-axis)
            for c,w,h in sections:
                for q in range(n):
                    phi=(q+.5)*2*math.pi/n; v=side*math.cos(phi)+up*math.sin(phi)
                    pts.append(c+side*w*math.cos(phi)+up*h*math.sin(phi));norm.append(unit(v+axis*.15));col.append(mix(ivory,rose,.15*(j==0)) if c is mid else base)
            t=len(pts);pts.append(tip);col.append(ivory);norm.append(axis);f=[]
            for q in range(n):
                r=(q+1)%n
                if level==0:f.extend([(q,r,r+n),(q,r+n,q+n),(q+n,r+n,t)])
                else:f.extend([(0,1+q,1+r),(1+q,1+r,t)])
            f=[(a,c,b) if np.dot(np.cross(pts[b]-pts[a],pts[c]-pts[a]),norm[a]+norm[b]+norm[c])<0 else (a,b,c) for a,b,c in f]
            m.add(pts,f,col,0,norm)

def cotton(m,anchor,axis,level,i):
    x=unit(np.cross(axis,[0,0,1])); z=unit(np.cross(axis,x)); base=linear('b5b8a5'); white=linear('f6f4e9');
    # Single connected ovoid wool mass, deliberately irregular longitudinal
    # ridges. The lower pole embeds into the terminal culm.
    n=[12,9,7][level]; rings=[(-.008,.009),(.001,.015),(.011,.013),(.019,.006)] if level==0 else [(-.007,.010),(.003,.015),(.016,.009)]
    pts=[anchor-axis*.013]; norms=[-axis]; cols=[base];
    for j,(h,r) in enumerate(rings):
        for k in range(n):
            a=2*math.pi*k/n+.17*j+i*.4; rad=x*math.cos(a)+z*math.sin(a); w=1+.085*math.sin(a*5+j*1.7)+.055*math.cos(a*3-i)
            pts.append(anchor+axis*(h+.0012*math.sin(a*3+j))*1.0+rad*r*w);norms.append(unit(rad+axis*(h-.004)/.014));cols.append(mix(base,white,min(1,.67+j*.16))*(.96+.035*math.sin(a*5+j)))
    tip=len(pts);pts.append(anchor+axis*.022);norms.append(axis);cols.append(white);f=[]
    for k in range(n):
        q=(k+1)%n;f.append((0,1+q,1+k))
        for j in range(len(rings)-1):
            a=1+j*n+k;b=1+j*n+q;f.extend([(a,b,b+n),(a,b+n,a+n)])
        a=1+(len(rings)-1)*n;f.append((a+k,a+q,tip))
    # Orient faces consistently with analytic normals.
    f=[(a,c,b) if np.dot(np.cross(pts[b]-pts[a],pts[c]-pts[a]),norms[a]+norms[b]+norms[c])<0 else (a,b,c) for a,b,c in f]
    m.add(pts,f,cols,0,norms)
    # Narrow tapered, folded bristle bundles: no transparent cards. Origins
    # are embedded in the core; tips diverge mostly along the spikelet axis.
    for j in range([24,12,5][level]):
        a=j*GOLDEN+i*.85;rad=x*math.cos(a)+z*math.sin(a); tangent=unit(np.cross(axis,rad)); t=(j*.61803398875)%1
        root=anchor+axis*(-.004+.018*t)+rad*(.007+.002*math.sin(j*2))
        length=.012+.006*(.5+.5*math.sin(j*2.17+i)); direct=unit(rad*(.68-.22*t)+axis*(.72+.20*t)); end=root+direct*length
        mid=root+(end-root)*.48; w=.00115 if level==0 else .00145 if level==1 else .0018
        pts=[root,mid+tangent*w,mid+rad*w*.55,mid-tangent*w,end];f=[(0,1,2),(0,2,3),(1,4,2),(2,4,3)]
        m.add(pts,f,[mix(base,white,.72),white,white*.97,white,white],0)

def refine(l,name,level):
    p=xyz(l); gs=list(components(l)); m=Mesh()
    if name=='Cotton Grass':
        for g in gs[:5]:m.keep(l,g)
        stride=[17,12,5][level]
        for i in range(3):
            stem=gs[5+i*stride];m.keep(l,stem); c=center(p,stem[0],[6,5,4][level]); axis=unit(c[-1]-c[-2]);cotton(m,c[-1],axis,level,i)
    else:
        isv=name=='Sweet Violet'; count=([5,4,3] if isv else [4,3,2])[level]; stride=2 if isv else 4
        for i in range(count):
            stem=gs[i*stride];m.keep(l,stem); anchor=center(p,stem[0],[6,4,4][level])[-1]
            for k in range(stride-1):
                g=gs[i*stride+1+k]
                if isv:violet(m,p,g,anchor,level,i)
                else:clover(m,p,g,anchor,level,i,k)
        if isv:
            for g in gs[count*stride:]:m.keep(l,g)
        else:
            stalk,core=gs[count*stride:count*stride+2];m.keep(l,stalk);m.keep(l,core)
            clover_head(m,center(p,stalk[0],[6,5,4][level])[-1],level)
    return m.d

def refine_all(lods,name):
    out=[refine(l,name,i) for i,l in enumerate(lods)]; p=xyz(out[0]); h=p[:,1].max();r=np.linalg.norm(p[:,[0,2]],axis=1).max()
    for l in out[1:]:
        p=xyz(l); n=xyz(l,'normals'); scale=np.array([min(1,r/np.linalg.norm(p[:,[0,2]],axis=1).max()),min(1,h/p[:,1].max()),min(1,r/np.linalg.norm(p[:,[0,2]],axis=1).max())]);
        if min(scale)<.94:raise ValueError('Unexpected envelope change')
        if min(scale)<1:
            p*=scale;n/=scale;n=np.array([unit(v) for v in n]);l['positions']=[dict(zip('xyz',map(float,v))) for v in p];l['normals']=[dict(zip('xyz',map(float,v))) for v in n]
    return out

def main():
    ap=argparse.ArgumentParser(description=__doc__);ap.add_argument('library',type=Path);a=ap.parse_args();ref=json.loads((CHECKS/'groundcover_refined_sha256.json').read_text())
    for name in NAMES:
        path=a.library/(name+'.sgplant');d=json.loads(path.read_text());h=hashes(d)
        if h==ref[name]['after']:continue
        if h!=ref[name]['before']:raise ValueError('Unexpected input: '+name)
        d['lods']=refine_all(d['lods'],name)
        if hashes(d)!=ref[name]['after']:raise ValueError('Unexpected output: '+name)
        path.write_text(json.dumps(d,separators=(',',':'))+'\n')
if __name__=='__main__':main()

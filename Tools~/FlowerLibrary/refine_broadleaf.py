"""Preview 18: species-specific lamina meshes, replayed on preview 17 assets."""
import argparse, copy, json, math
from pathlib import Path
import numpy as np
from refine_groundcover import Mesh, unit, linear, mix, leaf_frame
from refine_attachments import xyz, center, at, hashes, put
from simplify_hero import components
NAMES=('Common Daisy','Broadleaf Plantain','Baby Blue Eyes','Meadow Buttercup','Field Poppy')
ROOT=Path(__file__).resolve().parents[2]

def strip(m, anchor, d, length, rise, width, rows, color, arch, cols=3, rib=False, slant=0):
    """Indexed folded lamina with pointed root/tip and explicit margin samples."""
    side=np.cross(d,[0,1,0]); pts=[]; cs=[]; bands=[]; green=linear(color); vein=linear('a4b77b')
    for j,(t,w) in enumerate(rows):
        band=[]
        for x in ([0.] if w==0 else np.linspace(-1,1,cols)):
            u=t+slant*abs(x)*w
            h=rise*u+arch*math.sin(math.pi*u)-width*.17*w*x*x
            if rib and cols==5: h+=width*.075*w*(1 if abs(x)==.5 else 0)
            band.append(len(pts));pts.append(anchor+d*(length*u)+side*(width*x*w)+[0,h,0])
            strength=(.42 if rib and x==0 else .30 if rib and abs(x)==.5 else .22 if x==0 else .015)*math.sin(math.pi*t)
            cs.append(mix(green,vein,strength)*(.94+.06*math.sin(j*1.6+x)))
        bands.append(band)
    f=[]
    for a,b in zip(bands,bands[1:]):
        if len(a)==1:f.extend((a[0],b[k],b[k+1]) for k in range(len(b)-1))
        elif len(b)==1:f.extend((a[k],b[0],a[k+1]) for k in range(len(a)-1))
        else:
            for k in range(len(a)-1):f.extend([(a[k],b[k],b[k+1]),(a[k],b[k+1],a[k+1])])
    if np.cross(pts[f[0][1]]-pts[f[0][0]],pts[f[0][2]]-pts[f[0][0]])[1]<0:f=[(a,c,b) for a,b,c in f]
    m.add(pts,f,cs,.18)

def palmate(m,anchor,d,L,rise,level):
    # One continuous deeply incised blade, with a wider lower pair of lobes.
    side=np.cross(d,[0,1,0]); green=linear('46833b'); vein=linear('91a86a')
    # Central lobe has a distinct pointed, toothed apex; sinuses reach toward base.
    half=[(-1.28,.50),(-1.12,.77),(-.92,.65),(-.76,.24),(-.57,.75),(-.38,.88),(-.22,.39),(-.15,.86),(0,1)]
    if level:half=[half[k] for k in [0,1,3,5,6,8]]
    outline=half+ [(-a,r) for a,r in half[-2::-1]]
    pts=[anchor];cs=[mix(green,vein,.3)]
    for a,r in outline:
        t=r*math.cos(a); x=r*math.sin(a)
        pts.append(anchor+d*(L*t)+side*(L*x)+[0,rise*t+.003*math.sin(math.pi*t)-.002*abs(x),0]);cs.append(green*(.91+.09*r))
    f=[(0,i,i+1) for i in range(1,len(pts)-1)]
    if np.cross(pts[1]-pts[0],pts[2]-pts[0])[1]<0:f=[(a,c,b) for a,b,c in f]
    m.add(pts,f,cs,.18)

def refine(l,name,level):
    p=xyz(l); gs=list(components(l)); m=Mesh()
    if name=='Broadleaf Plantain':
        for i in range(7):
            stem,g=gs[i*2:i*2+2];m.keep(l,stem); anchor=center(p,stem[0],4)[-1]
            ids=g[0]; cols=[5,3,3][level]; a=p[ids[:cols]].mean(0); b=p[ids[-cols:]].mean(0); d=b-a;rise=d[1];d[1]=0;L=np.linalg.norm(d);d=unit(d)
            rows=[(0,0),(.18,.66),(.40,1),(.66,.95),(.86,.60),(1,0)] if level==0 else [(0,0),(.24,.82),(.55,1),(.82,.67),(1,0)] if level==1 else [(0,0),(.30,.91),(.67,.93),(1,0)]
            strip(m,anchor,d,L,rise,.033 if i<4 else .023,rows,'52793a',.020 if i<4 else .012,cols,rib=True)
        return m.d
    m.keep(l,gs[0]); c=center(p,gs[0][0],[6,5,4][level]); count=([6,6,4] if name=='Common Daisy' else [4,4,2] if name=='Baby Blue Eyes' else [3,3,2])[level]
    stride={'Common Daisy':1,'Field Poppy':1,'Baby Blue Eyes':3,'Meadow Buttercup':4}[name]
    for i in range(count):
        g=gs[1+i*stride:1+(i+1)*stride]
        if stride==1:
            anchor=at(c,0 if name=='Common Daisy' else .14+.19*i); _,d,L,rise=leaf_frame(p,g[0][0])
            if name=='Common Daisy':
                rows=[(0,0),(.30,.25),(.57,.79),(.76,1),(.91,.77),(1,0)] if level==0 else [(0,0),(.36,.32),(.76,1),(1,0)]
                strip(m,anchor,d,L,rise,.009,rows,'53813c',.008)
            else:
                rows=[(0,0),(.16,.24),(.27,1),(.37,.27),(.49,.85),(.59,.24),(.76,.58),(1,0)] if level==0 else [(0,0),(.30,1),(.52,.24),(.74,.58),(1,0)]
                # Far tiers have 8 triangles per leaf: retain one notch and a terminal lobe using a two-edge outline.
                strip(m,anchor,d,L,rise,.014,rows,'537d38',.009,3 if level==0 else 2,slant=.075)
        elif name=='Meadow Buttercup':
            m.keep(l,g[0]);anchor=center(p,g[0][0],4)[-1]; _,d,L,rise=leaf_frame(p,g[2][0]);palmate(m,anchor,d,L*1.18,rise,level)
        else:
            # Opposite compound-like lobed leaves at each node, alternating axes.
            j=i//2; source=gs[1+j*stride:1+(j+1)*stride]; stem=source[0]; origin=center(p,stem[0],4)[0]; target=at(c,.12+.12*j)
            # Aim each pair using the actual source petiole axis; alternate by 90 degrees.
            axis=center(p,stem[0],4)[-1]-origin; angle=math.atan2(axis[2],axis[0]); first=center(p,gs[1][0],4)[-1]-center(p,gs[1][0],4)[0]; base=math.atan2(first[2],first[0]); theta=base+j*math.pi/2+(i%2)*math.pi-angle
            co,si=math.cos(theta),math.sin(theta); R=np.array([[co,0,-si],[0,1,0],[si,0,co]])
            tmp=copy.deepcopy(l); ids=stem[0]; q=(p[ids]-origin)@R.T+target;put(tmp,'positions',ids,q);put(tmp,'normals',ids,xyz(l,'normals')[ids]@R.T);m.keep(tmp,stem)
            anchor=center(xyz(tmp),ids,4)[-1];d=unit(np.array([axis[0],0,axis[2]])@R.T)
            rows=[(0,0),(.12,.38),(.20,.82),(.28,.85),(.38,.37),(.49,1),(.59,.95),(.70,.36),(.84,.68),(1,0)] if level==0 else [(0,0),(.24,.87),(.43,.37),(.62,1),(.80,.42),(1,0)]
            strip(m,anchor,d,.031-.003*j,.013,.011,rows,'609248',.006)
    for g in gs[1+count*stride:]:m.keep(l,g)
    return m.d

def refine_all(lods,name):
    out=[refine(l,name,i) for i,l in enumerate(lods)];p=xyz(out[0]);h=p[:,1].max();r=np.linalg.norm(p[:,[0,2]],axis=1).max()
    for l in out[1:]:
        p=xyz(l);n=xyz(l,'normals');scale=np.array([min(1,r/np.linalg.norm(p[:,[0,2]],axis=1).max()),min(1,h/p[:,1].max()),min(1,r/np.linalg.norm(p[:,[0,2]],axis=1).max())]);
        if min(scale)<.90:raise ValueError('Unexpected envelope change '+name)
        if min(scale)<1:
            p*=scale;n/=scale;n/=np.linalg.norm(n,axis=1)[:,None];put(l,'positions',range(len(p)),p);put(l,'normals',range(len(n)),n)
    return out

def main():
    ap=argparse.ArgumentParser(description=__doc__);ap.add_argument('library',type=Path);a=ap.parse_args();ref=json.loads((ROOT/'Checks~/broadleaf_refined_sha256.json').read_text())
    for name in NAMES:
        path=a.library/(name+'.sgplant');d=json.loads(path.read_text());h=hashes(d)
        if h==ref[name]['after']:continue
        if h!=ref[name]['before']:raise ValueError('Unexpected input '+name)
        d['lods']=refine_all(d['lods'],name)
        if hashes(d)!=ref[name]['after']:raise ValueError('Unexpected output '+name)
        path.write_text(json.dumps(d,separators=(',',':'))+'\n')
if __name__=='__main__':main()

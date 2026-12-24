"""Flat-plot CPU study; no Unity/GPU timings. Requires numpy, numba, Pillow.
Usage: python Tools/FlowerLibrary/evaluate_mixtures.py OUTPUT_DIR
"""
import sys,json,re,math
from pathlib import Path
from collections import defaultdict
import numpy as np
try:
    from numba import njit
except ImportError:
    # Analysis-only users can still import the budget functions without numba.
    def njit(**kwargs):
        def decorate(func): return func
        return decorate
from PIL import Image,ImageDraw
from render import arrays,font
P=Path(__file__).resolve().parents[2]/'Packages/com.silent.world-grass'
def load():
    recipes={n:{s:int(w) for s,w in re.findall(r'\("([^"]+)",(\d+)\)',r)} for n,r in re.findall(r'new Mixture\("([^"]+)", (.*)\)',(P/'Editor/GrassMixtureLibrary.cs').read_text())};profiles={}
    for n,args in re.findall(r'Profile\("([^"]+)",([^)]*)\)',(P/'Editor/GrassFlowerLibrary.cs').read_text()):
        _,h,w,b,_=map(lambda s:float(s.strip().rstrip('f')),args.split(','));meshes=[arrays(l) for l in json.loads((P/'Editor/Flower Library'/(n+'.wgplant')).read_text())['lods']];p=meshes[0][0];profiles[n]=((h*.82,h*1.14),(w*.85,w*1.12),b,meshes,np.linalg.norm(p[:,[0,2]],axis=1).max()*2,p[:,1].max())
    for n,args,c0,c1 in re.findall(r'^\s*Profile\("([^"]+)",([^)]*?)new Color\(([^)]*)\),new Color\(([^)]*)\)',(P/'Editor/GrassSpeciesLibrary.cs').read_text(),re.M):
        _,h0,h1,w0,w1,b,_=map(lambda s:float(s.strip().rstrip('f')),args.rstrip(',').split(','));color=lambda s:np.array([float(x.rstrip('f')) for x in s.split(',')]);profiles[n]=((h0,h1),(w0,w1),b,None,color(c0),color(c1))
    assert all(n in profiles for r in recipes.values() for n in r);return recipes,profiles
def counts(p,l):return (len(p[3][l][0]),len(p[3][l][3])) if p[3] else (7-2*l,5-2*l)
def capacity(p):
    c=256
    while any(c//4**l*counts(p,l)[0]>65535 for l in range(3)):c//=2
    return c
def hash01(x):
    x=np.asarray(x,dtype=np.uint32);x=(x^(x>>16))*np.uint32(0x7feb352d);x=(x^(x>>15))*np.uint32(0x846ca68b);return ((x^(x>>16))&0xffffff)/16777216.
def scatter(r,p,side,seed):
    rng=np.random.default_rng(seed);xy=rng.uniform(0,side,(sum(r.values())*side**2,2));q=xy/1.2;ij=np.floor(q).astype(np.uint32);u,v=(q-np.floor(q)).T;u=u*u*(3-2*u);v=v*v*(3-2*v)
    def at(a,b):return hash01((ij[:,0]+np.uint32(a))*np.uint32(0x9e3779b9)^(ij[:,1]+np.uint32(b))*np.uint32(0x85ebca6b)^np.uint32(seed))
    cl=(at(0,0)*(1-u)+at(1,0)*u)*(1-v)+(at(0,1)*(1-u)+at(1,1)*u)*v;keep=rng.random(len(xy))<.8+.2*cl;xy=xy[keep];cl=cl[keep];n=len(xy);names=rng.choice(list(r),n,p=np.array(list(r.values()))/sum(r.values()));h=.65*rng.random(n)+.35*cl;w=rng.random(n);a=rng.uniform(0,2*np.pi,n);
    rank,blocks=rank_groups(xy,names,p,rng)
    return xy,names,h,w,a,rank,blocks

def rank_groups(xy,names,p,rng):
    rank=np.empty(len(xy),int);groups=defaultdict(list)
    for i,(tile,name) in enumerate(zip((xy//2).astype(int),names)):groups[(*tile,name if p[name][3] else 'ribbon')].append(i)
    blocks=[]
    for (_,_,g),ids in groups.items():
        ids=np.array(ids);q=np.clip(((xy[ids]%2)/2*1023).astype(int),0,1023);m=np.zeros(len(ids),int)
        for b in range(10):m|=((q[:,0]>>b)&1)<<(3*b);m|=((q[:,1]>>b)&1)<<(3*b+1)
        ids=ids[np.argsort(m,kind='stable')];cap=256 if g=='ribbon' else capacity(p[g]);
        for start in range(0,len(ids),16):rng.shuffle(ids[start:start+16])
        rank[ids]=np.arange(len(ids))%cap
        for start in range(0,len(ids),cap):blocks.append((g,len(ids[start:start+cap]),cap))
    return rank,blocks

def clustered(sc,p,seed):
    """Counterfactual: shuffle species labels only, preserving every count/root.
    Rare custom species preferentially occupy localized patches; ribbons fill remainder.
    This is a study, not the production scatter algorithm.
    """
    xy,names,h,w,a,_,_=sc;rng=np.random.default_rng(seed);out=names.copy();remaining=np.arange(len(xy));species,totals=np.unique(names,return_counts=True)
    custom=sorted(((n,k) for n,k in zip(species,totals) if p[n][3]),key=lambda x:x[1])
    for n,k in custom:
        # Smooth radial patch influence over several metres, independent by species.
        centers=rng.uniform(0,4,(3,2));dist=np.min(np.sum((xy[remaining,None,:]-centers[None,:,:])**2,axis=2),axis=1)
        weights=.08+np.exp(-dist/(2*.48**2))*8;chosen=rng.choice(len(remaining),int(k),replace=False,p=weights/weights.sum());out[remaining[chosen]]=n;remaining=np.delete(remaining,chosen)
    ribbons=names[np.array([not p[n][3] for n in names])].copy();rng.shuffle(ribbons);out[remaining]=ribbons
    rank,blocks=rank_groups(xy,out,p,rng);return xy,out,h,w,a,rank,blocks

def budget(sc,p):
    _,names,_,_,_,rank,blocks=sc;out=[]
    for l in range(3):
        keep=rank%4**l==0;pop={str(n):int(np.count_nonzero(keep&(names==n))) for n in sorted(set(names))};v,t=[sum(n*counts(p[s],l)[i] for s,n in pop.items()) for i in range(2)];pad=sum(c//4**l*(7-2*l if g=='ribbon' else counts(p[g],l)[0]) for g,_,c in blocks);out.append(dict(roots=int(keep.sum()),vertices=v,triangles=t,species=pop,blocks=len(blocks),legacy_full_block_vertices=pad))
    return out
def geometry(sc,profiles,l):
    xy,names,hs,ws,angles,ranks,_=sc;pp=[];cc=[];ff=[];cursor=0
    for i in np.flatnonzero(ranks%4**l==0):
        hr,wr,b,mesh,s0,s1=profiles[names[i]];h=np.interp(hs[i],[0,1],hr);w=np.interp(ws[i],[0,1],wr);a=angles[i];co,si=np.cos(a),np.sin(a);bend=b*(.4+.6*ws[i]);length=1/(1+.55*bend*bend);scale=min(3,(4**l)**.65)
        if mesh:
            p,_,c,f=mesh[l];p=p.copy();p[:,[0,2]]*=w*min(scale,1.5)/s0;t=p[:,1]/s1;p[:,1]=t*h*length
        else:
            sections=3-l;t=np.r_[np.repeat(np.arange(sections)/sections,2),1.];p=np.zeros((len(t),3));p[:,1]=t*h*length;p[:,2]=np.r_[np.tile([-1.,1.],sections),0]*w*.5*(1-t*t)*scale;c=s0+(s1-s0)*t[:,None];f=[]
            for j in range(sections-1):f.extend([[2*j,2*j+2,2*j+1],[2*j+1,2*j+2,2*j+3]])
            f=np.array(f+[[len(t)-3,len(t)-1,len(t)-2]])
        p[:,0]+=h*length*bend*t*t;x=p[:,0]*co-p[:,2]*si;z=p[:,0]*si+p[:,2]*co;p[:,0]=x+xy[i,0];p[:,2]=z+xy[i,1];pp.append(p);cc.append(c);ff.append(f+cursor);cursor+=len(p)
    return np.concatenate(pp),np.concatenate(cc),np.concatenate(ff)
@njit(cache=True)
def raster(p,c,f,w,h):
    depth=np.full((h,w),-1e20);img=np.zeros((h,w,3));mask=np.zeros((h,w),np.uint8)
    for k in range(len(f)):
        ia,ib,ic=f[k];a=p[ia];b=p[ib];d=p[ic];den=(b[1]-d[1])*(a[0]-d[0])+(d[0]-b[0])*(a[1]-d[1])
        if abs(den)<1e-9:continue
        for y in range(max(0,int(math.floor(min(a[1],b[1],d[1])))),min(h-1,int(math.ceil(max(a[1],b[1],d[1]))))+1):
            for x in range(max(0,int(math.floor(min(a[0],b[0],d[0])))),min(w-1,int(math.ceil(max(a[0],b[0],d[0]))))+1):
                u=((b[1]-d[1])*(x+.5-d[0])+(d[0]-b[0])*(y+.5-d[1]))/den;v=((d[1]-a[1])*(x+.5-d[0])+(a[0]-d[0])*(y+.5-d[1]))/den;s=1-u-v;z=u*a[2]+v*b[2]+s*d[2]
                if min(u,v,s)>=-1e-7 and z>depth[y,x]:
                    depth[y,x]=z;mask[y,x]=1
                    for j in range(3):img[y,x,j]=u*c[ia,j]+v*c[ib,j]+s*c[ic,j]
    return img,mask
def view(mesh,side,top=False,size=(548,330)):
    p,c,f=mesh;w,h=size;az,elev=np.radians([0 if top else 32,90 if top else 35]);v=np.array([np.sin(az)*np.cos(elev),np.sin(elev),np.cos(az)*np.cos(elev)]);r=np.array([np.cos(az),0,-np.sin(az)]);u=np.cross(v,r);q=(p-np.array([side/2,0,side/2]))@np.stack([r,u,v],axis=1);scale=min((w-28)/(side*(abs(r[0])+abs(r[2]))),(h-35)/(side*(abs(u[0])+abs(u[2]))+.65*abs(u[1]))) if not top else min(w,h)/side;q[:,0]=q[:,0]*scale+w/2;q[:,1]=-q[:,1]*scale+h/2+(0 if top else .24*scale)
    if not top:
        pts=p[f];normal=np.cross(pts[:,1]-pts[:,0],pts[:,2]-pts[:,0]);normal/=np.maximum(np.linalg.norm(normal,axis=1)[:,None],1e-12);shade=.58+.42*np.abs(normal@np.array([-.38,.84,.38]));q=q[f].reshape(-1,3);c=(c[f]*shade[:,None,None]).reshape(-1,3);f=np.arange(len(q)).reshape(-1,3)
    rgb,m=raster(q,c,f,w,h);rgb=np.where(m[:,:,None],rgb,np.array([.12,.145,.065]));rgb=np.where(rgb<=.0031308,12.92*rgb,1.055*np.maximum(rgb,0)**(1/2.4)-.055);return Image.fromarray(np.uint8(np.clip(rgb,0,1)*255)),float(m.mean())
def cluster_index(sc,p):
    # Same 1 m square cells, area 16 m²; variance/mean near 1 for iid labels.
    xy,names,*_=sc;out={}
    cell=(xy//1).astype(int);cell=cell[:,0]*4+cell[:,1]
    for n in np.unique(names):
        if not p[n][3]:continue
        c=np.bincount(cell[names==n],minlength=16);out[str(n)]=float(np.var(c)/np.mean(c))
    return out

def main(out):
    out.mkdir(parents=True,exist_ok=True);recipes,p=load();report={};sheet=Image.new('RGB',(1680,2500),'#e3e5e0');cluster_sheet=Image.new('RGB',(1120,2500),'#e3e5e0');cd=ImageDraw.Draw(cluster_sheet);cd.text((20,14),'WORLD GRASS  /  SPECIES PATCH STUDY',font=font(29,True),fill='#293f2c');cd.text((20,53),'Same root positions and species totals • near LOD • experimental label assignment',font=font(16),fill='#46594b');d=ImageDraw.Draw(sheet);d.text((20,14),'WORLD GRASS  /  MIXTURE STUDY',font=font(29,True),fill='#293f2c');d.text((20,53),'4 × 4 m plots • nested root subsets • CPU geometry proxy, not Unity',font=font(19),fill='#46594b')
    for k,(name,r) in enumerate(recipes.items()):
        sc=scatter(r,p,4,1978);samples=[budget(scatter(r,p,8,seed),p) for seed in range(1978,1994)];b=budget(sc,p);nominal=[[sum(n*counts(p[s],l)[i] for s,n in r.items()) for i in range(2)] for l in range(3)];row=100+400*k;d.text((20,row),name,font=font(23,True),fill='#293f2c');coverage=[]
        for l in range(3):
            mesh=geometry(sc,p,l);im,_=view(mesh,4);_,cov=view(mesh,4,top=True,size=(400,400));coverage.append(cov);x=l*560+6;sheet.paste(im,(x,row+31));d.text((x+9,row+365),f'LOD {l}   {b[l]["roots"]} roots   {b[l]["triangles"]:,} tris   {cov:.0%} plan cover',font=font(16),fill='#293f2c')
        report[name]=dict(density=sum(r.values()),nominal_per_m2=nominal,plot=b,plot_plan_coverage=coverage,mean_8m=[{key:float(np.mean([s[l][key] for s in samples])) for key in ('roots','vertices','triangles','blocks','legacy_full_block_vertices')}|{'species':{s:float(np.mean([a[l]['species'].get(s,0) for a in samples])) for s in r}} for l in range(3)])
        alt=clustered(sc,p,1978);before=cluster_index(sc,p);after=cluster_index(alt,p)
        cd.text((20,row),name,font=font(23,True),fill='#293f2c')
        for j,(sample,label,idx) in enumerate(((sc,'Existing independent species choice',before),(alt,'Experimental spatial preference',after))):
            im,_=view(geometry(sample,p,0),4);cluster_sheet.paste(im,(j*560+6,row+31));cd.text((j*560+15,row+365),f'{label}  |  dispersion {np.mean(list(idx.values())):.1f}',font=font(16),fill='#293f2c')
        report[name]['cluster_experiment']={'existing_variance_mean':before,'spatial_variance_mean':after,'alternative_plot':budget(alt,p)}
        print(name,[round(c*100,1) for c in coverage],flush=True)
    sheet.save(out/'mixture-study.png');cluster_sheet.save(out/'mixture-clustering.png');(out/'mixture-study.json').write_text(json.dumps(report,indent=2)+'\n')
if __name__=='__main__':main(Path(sys.argv[1]))

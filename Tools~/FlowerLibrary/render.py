"""CPU inspection of actual sgplant meshes, not a Unity render.
Requires numpy and Pillow. Usage: render.py <library dir> <output png>.
"""
import json, sys, math
from pathlib import Path
import numpy as np
from PIL import Image, ImageDraw, ImageFont

def normalized(v): return v / np.maximum(np.linalg.norm(v,axis=-1,keepdims=True),1e-12)
def srgb(v): return np.where(v<=.0031308,12.92*v,1.055*np.maximum(v,0)**(1/2.4)-.055)
def arrays(l):
    return (np.array([[p[k] for k in 'xyz'] for p in l['positions']]),np.array([[p[k] for k in 'xyz'] for p in l['normals']]),np.array([[p[k] for k in 'rgb'] for p in l['colors']]),np.array(l['indices']).reshape(-1,3))
def render(l,extent,az=32,elev=24,size=(360,370),top=False):
    p,n,c,f=arrays(l); w,h=size; az,elev=np.radians([az,elev]); view=np.array([np.sin(az)*np.cos(elev),np.sin(elev),np.cos(az)*np.cos(elev)])
    right=normalized(np.cross([0,1,0],view)); up=np.cross(view,right); m=np.stack([right,up,view],axis=1)
    q=p@m; q0=extent@m; lo=q0.min(0); hi=q0.max(0); center=(lo+hi)*.5
    scale=min((w-40)/(hi[0]-lo[0]),(h-30)/(hi[1]-lo[1])); pix=(q[:,:2]-center[:2])*scale*np.array([1,-1])+np.array([w/2,h/2]); z=q[:,2]
    # background and subtle floor shadow; shadows are illustration, not a shader simulation
    bg=np.zeros((h,w,3),np.float32); yy,xx=np.mgrid[:h,:w]; bg[:]=np.array([.88,.89,.87]);
    if not top:
        root=(-center[:2])*scale*np.array([1,-1])+np.array([w/2,h/2]); sh=np.exp(-((xx-root[0])/(w*.16))**2-((yy-root[1])/(h*.027))**2)*.13; bg-=sh[:,:,None]
    depth=np.full((h,w),-np.inf)
    light=normalized(np.array([-.45,.85,.42])); light2=normalized(np.array([.7,.35,-.6]));
    for face in f:
        a,b,d=pix[face]; mins=np.maximum(np.floor(np.min([a,b,d],axis=0)).astype(int),0); maxs=np.minimum(np.ceil(np.max([a,b,d],axis=0)).astype(int),[w-1,h-1]);
        if np.any(maxs<mins):continue
        x,y=np.meshgrid(np.arange(mins[0],maxs[0]+1)+.5,np.arange(mins[1],maxs[1]+1)+.5)
        den=(b[1]-d[1])*(a[0]-d[0])+(d[0]-b[0])*(a[1]-d[1]);
        if abs(den)<1e-10:continue
        u=((b[1]-d[1])*(x-d[0])+(d[0]-b[0])*(y-d[1]))/den; v=((d[1]-a[1])*(x-d[0])+(a[0]-d[0])*(y-d[1]))/den; ww=1-u-v
        zz=u*z[face[0]]+v*z[face[1]]+ww*z[face[2]]; rect=(slice(mins[1],maxs[1]+1),slice(mins[0],maxs[0]+1)); dep=depth[rect]; keep=(u>=-1e-6)&(v>=-1e-6)&(ww>=-1e-6)&(zz>dep)
        if not keep.any():continue
        weights=np.stack([u[keep],v[keep],ww[keep]],axis=1); ns=normalized(weights@n[face]); ns*=np.where(ns@view>=0,1,-1)[:,None]; color=weights@c[face]
        shade=.56+.43*np.maximum(ns@light,0)+.11*np.maximum(ns@light2,0); spec=.065*np.maximum(ns@normalized(light+view),0)**18
        rgb=np.clip(srgb(color*shade[:,None]+spec[:,None]),0,1); bg[rect][keep]=rgb;dep[keep]=zz[keep]
    return Image.fromarray(np.uint8(np.clip(bg*255,0,255)))
def font(sz,bold=False):
    return ImageFont.truetype('/usr/share/fonts/truetype/dejavu/DejaVuSans'+('-Bold' if bold else '')+'.ttf',sz)

def main():
    root=Path(sys.argv[1]); third='--third' in sys.argv; second='--second' in sys.argv; names=['Woodland Fern','Meadow Foxtail','Cotton Grass','Broadleaf Plantain'] if third else ['White Clover','Garden Cosmos','English Lavender','Sweet Violet','Red Spider Lily'] if second else ['Field Poppy','Baby Blue Eyes','Common Daisy','Meadow Buttercup']; W=360*len(names); H=1145
    im=Image.new('RGB',(W,H),'#e3e5e0'); d=ImageDraw.Draw(im);d.text((24,18),'WORLD GRASS   /   '+('GROUND COVER' if third else 'FLOWER LIBRARY '+('02' if second else '01')),font=font(27,True),fill='#283c2a');d.text((24,55),'Actual indexed meshes  •  Opaque vertex colours  •  Native Plant Lab geometry',font=font(18),fill='#4d594e')
    for i,name in enumerate(names):
        l=json.loads((root/(name+'.sgplant')).read_text())['lods']; extent=arrays(l[0])[0]; x=i*360
        d.text((x+18,93),name,font=font(21,True),fill='#243727'); d.text((x+18,122),f'{extent[:,1].max()*100:.0f} cm high',font=font(15),fill='#46594b')
        im.paste(render(l[0],extent,size=(350,355)),(x+5,148))
        # Overhead closeup shows corolla shape with actual stem and foliage hidden by perspective only.
        im.paste(render(l[0],extent,az=18,elev=78,size=(350,250),top=True),(x+5,511))
        d.text((x+18,767),'LOD 0 / 1 / 2',font=font(16,True),fill='#415444')
        for j in range(3):
            thumb=render(l[j],extent,size=(113,220));im.paste(thumb,(x+8+j*115,795));d.text((x+8+j*115,1018),f'{len(l[j]["indices"])//3} tris',font=font(14),fill='#324336')
        d.text((x+18,1050),f'{len(l[0]["positions"])} / {len(l[1]["positions"])} / {len(l[2]["positions"])} vertices',font=font(14),fill='#46594b')
    d.text((24,1100),'Offline neutral-light mesh inspection; not a Unity shader or performance capture.',font=font(17),fill='#46594b');im.save(sys.argv[2])
def field(root,path):
    rng=np.random.default_rng(506); nside=8; cells=.94/nside
    files=['Field Poppy','Baby Blue Eyes','Common Daisy','Meadow Buttercup']; meshes=[arrays(json.loads((root/(f+'.sgplant')).read_text())['lods'][0]) for f in files]
    positions=[]; normals=[]; colors=[]; faces=[]; cursor=0
    for row in range(nside):
        for col in range(nside):
            index=rng.choice(4,p=[.14,.31,.34,.21]);p,n,c,f=meshes[index]; angle=rng.uniform(0,2*np.pi); co,si=np.cos(angle),np.sin(angle); R=np.array([[co,0,si],[0,1,0],[-si,0,co]])
            off=np.array([(col+.5+rng.uniform(-.42,.42))*cells-.47,0,(row+.5+rng.uniform(-.42,.42))*cells-.47]);scale=rng.uniform(.85,1.12);positions.append(p@R*scale+off);normals.append(n@R);colors.append(c);faces.append(f+cursor);cursor+=len(p)
    # A neutral green planting surface; no analytical blades, no false Unity claims.
    positions.append(np.array([[-.49,-.001,-.49],[-.49,-.001,.49],[.49,-.001,.49],[.49,-.001,-.49]]));normals.append(np.tile([0,1,0],(4,1)));colors.append(np.tile([.12,.19,.071],(4,1)));faces.append(np.array([[0,1,2],[0,2,3]])+cursor)
    p=np.concatenate(positions);n=np.concatenate(normals);c=np.concatenate(colors);f=np.concatenate(faces);l={'positions':[dict(zip('xyz',x)) for x in p],'normals':[dict(zip('xyz',x)) for x in n],'colors':[dict(zip('rgb',x)) for x in c],'indices':f.ravel().tolist()}
    im=render(l,p,az=35,elev=38,size=(1250,850),top=True); final=Image.new('RGB',(1250,925),'#e3e5e0');final.paste(im,(0,0));d=ImageDraw.Draw(final);d.text((22,856),'Mixed flower bed  /  64 actual meshes  /  0.94 × 0.94 m',font=font(23,True),fill='#283c2a');d.text((22,889),'Offline static geometry study • LOD 0 • no grass, wind, Unity lighting or runtime benchmark',font=font(16),fill='#46594b');final.save(path)
if __name__=='__main__':
    main()
    if len(sys.argv)>3 and not sys.argv[3].startswith('--'):field(Path(sys.argv[1]),sys.argv[3])

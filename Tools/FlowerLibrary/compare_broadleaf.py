"""Matched-scale near meshes, with close views of the foliage (CPU renderer)."""
import json,subprocess,sys
from pathlib import Path
import numpy as np
from PIL import Image,ImageDraw
from render import arrays,render,font
from refine_broadleaf import NAMES
LIB=Path('Packages/com.silent.world-grass/Editor/Flower Library')
im=Image.new('RGB',(1320,1850),'#e3e5e0');d=ImageDraw.Draw(im)
d.text((20,12),'World Grass / broadleaf refinement',font=font(28,True),fill='#283c2a');d.text((20,48),'Matched scale · near geometry · foliage close-ups · CPU preview',font=font(17),fill='#46594b')
for row,name in enumerate(NAMES):
    path=LIB/(name+'.wgplant');old=json.loads(subprocess.check_output(['git','show','baae0de:'+str(path)]))['lods'][0];new=json.loads(path.read_text())['lods'][0];extent=np.concatenate([arrays(l)[0] for l in (old,new)]);y=80+row*350
    d.text((18,y),name,font=font(22,True),fill='#283c2a')
    def foliage(l):
        ix=np.array(l['indices']).reshape(-1,3);alpha=np.array([c['a'] for c in l['colors']]);p=arrays(l)[0];f=ix[(alpha[ix]>0).all(1)]; # omit flower stalk above leaf area in crop, not actual geometry
        h={'Common Daisy':.045,'Baby Blue Eyes':.075,'Meadow Buttercup':.18,'Field Poppy':.22,'Broadleaf Plantain':1}[name]
        f=f[(p[f,1].max(1)<h)];return dict(l,indices=f.ravel().tolist()),p[np.unique(f)]
    fs=[foliage(l) for l in (old,new)]; ext=np.concatenate([x[1] for x in fs])
    for col,l in enumerate((old,new)):
        x=col*660;d.text((x+18,y+30),f'{("BEFORE","AFTER")[col]} · {len(l["indices"])//3} triangles',font=font(16),fill='#46594b');im.paste(render(l,extent,az=35,elev=24,size=(300,280)),(x+8,y+52));im.paste(render(fs[col][0],ext,az=35,elev=65,size=(340,280),top=True),(x+312,y+52))
im.save(sys.argv[1])

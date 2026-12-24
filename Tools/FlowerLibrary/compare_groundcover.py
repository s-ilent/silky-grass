"""Matched scale before/after views of preview 17 actual geometry."""
import json,subprocess,sys
from pathlib import Path
import numpy as np
from PIL import Image,ImageDraw
from render import arrays,render,font
LIB=Path('Packages/com.silent.world-grass/Editor/Flower Library')
image=Image.new('RGB',(1200,1595),'#e3e5e0');d=ImageDraw.Draw(image)
d.text((20,14),'World Grass / groundcover refinement',font=font(27,True),fill='#283c2a');d.text((20,48),'Matched scale · actual near meshes · CPU preview',font=font(17),fill='#46594b')
for row,(name,az,el) in enumerate([('Cotton Grass',35,18),('Sweet Violet',32,61),('White Clover',26,65)]):
    path=LIB/(name+'.wgplant');old=json.loads(subprocess.check_output(['git','show','84eb9b5:'+str(path)]))['lods'][0];new=json.loads(path.read_text())['lods'][0];extent=np.concatenate([arrays(l)[0] for l in (old,new)]);y=75+row*505
    d.text((20,y),name,font=font(23,True),fill='#283c2a')
    for col,l in enumerate((old,new)):
        x=col*600;d.text((x+20,y+35),f'{("BEFORE","AFTER")[col]} · {len(l["indices"])//3} triangles',font=font(17),fill='#46594b');image.paste(render(l,extent,az=az,elev=el,size=(580,440)),(x+10,y+58))
image.save(sys.argv[1])

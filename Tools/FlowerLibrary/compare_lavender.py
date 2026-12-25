"""CPU inspection of the actual before/after lavender mesh at matching scale."""
import json, subprocess, argparse
from pathlib import Path
import numpy as np
from PIL import Image, ImageDraw
from render import render, arrays, font

p=argparse.ArgumentParser(description=__doc__);p.add_argument('output',type=Path);p.add_argument('--baseline',default='b8d76a7');args=p.parse_args()
path=Path('Packages/com.silent.silky-grass/Editor/Flower Library/English Lavender.sgplant')
before=json.loads(subprocess.check_output(['git','show',args.baseline+':'+str(path)]))['lods'];after=json.loads(path.read_text())['lods']
extent=np.concatenate([arrays(l[0])[0] for l in (before,after)])
canvas=Image.new('RGB',(1200,1080),'#e3e5e0');d=ImageDraw.Draw(canvas)
d.text((24,17),'ENGLISH LAVENDER / LEAF ARRANGEMENT',font=font(26,True),fill='#283c2a')
d.text((24,53),'Actual indexed meshes · identical scale and lighting · no added triangles',font=font(18),fill='#46594b')
for col,(az,el) in enumerate([(32,20),(122,20),(18,78)]):
    x=col*400;d.text((x+15,94),['Front oblique','Quarter-turn','Overhead'][col],font=font(19,True),fill='#283c2a')
    for row,meshes in enumerate((before,after)):
        y=130+row*465;d.text((x+15,y),['BEFORE / stacked pairs','AFTER / alternating pairs'][row],font=font(16,True),fill='#46594b')
        canvas.paste(render(meshes[0],extent,az=az,elev=el,size=(390,425),top=col==2),(x+5,y+29))
canvas.save(args.output)

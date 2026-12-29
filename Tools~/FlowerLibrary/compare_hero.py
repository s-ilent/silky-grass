import argparse, json,subprocess
from pathlib import Path
import numpy as np
from PIL import Image, ImageDraw
from render import render, arrays,font
from simplify_hero import components
parser=argparse.ArgumentParser(description='Compare shipped hero meshes with an earlier git revision using a CPU renderer.')
parser.add_argument('output',type=Path);parser.add_argument('--baseline',default='03e6b90');parser.add_argument('--metrics',type=Path);args=parser.parse_args()
root=Path('Editor/Flower Library')
canvas=Image.new('RGB',(1200,1110),'#e3e5e0'); d=ImageDraw.Draw(canvas)
d.text((18,12),'WORLD GRASS / HERO PLANT TOPOLOGY',font=font(25,True),fill='#283c2a')
d.text((18,45),'Preview 13 → 14 · same scale and camera · offline mesh inspection',font=font(17),fill='#46594b')
metrics={}
for row,name in enumerate(['English Lavender','Red Spider Lily']):
 path=root/(name+'.sgplant'); before=json.loads(subprocess.check_output(['git','show',args.baseline+':Packages/com.silent.silky-grass/'+str(path)]))['lods'];after=json.loads(path.read_text())['lods']; ext=arrays(before[0])[0]; y=80+row*510
 d.text((18,y),name,font=font(20,True),fill='#283c2a')
 for j,(b,a) in enumerate(zip(before,after)):
  p,_,_,_=arrays(b);q,_,_,_=arrays(a); print(name,j,'components',len(list(components(b))),len(list(components(a))),'height/radius',p[:,1].max(),q[:,1].max(),np.linalg.norm(p[:,[0,2]],axis=1).max(),np.linalg.norm(q[:,[0,2]],axis=1).max())
  scores=[]
  for az,el in [(32,24),(122,24),(212,24),(302,24),(18,78),(108,78)]:
   ib=render(b,ext,az=az,elev=el,size=(360,360),top=True);ia=render(a,ext,az=az,elev=el,size=(360,360),top=True)
   bg=np.array([224,226,221]); mb=np.max(abs(np.array(ib).astype(int)-bg),axis=-1)>4;ma=np.max(abs(np.array(ia).astype(int)-bg),axis=-1)>4
   union=mb|ma; iou=(mb&ma).sum()/union.sum(); err=np.abs(np.array(ib).astype(float)-np.array(ia).astype(float))[union].mean();scores.append((iou,err))
  print('  min IoU, max RGB MAE', min(s[0] for s in scores),max(s[1] for s in scores)); metrics[f'{name} LOD {j}']={'min_iou':min(s[0] for s in scores),'max_rgb_mae':max(s[1] for s in scores),'components':len(list(components(b)))}
  for k,l in enumerate((b,a)):
   x=j*400+k*200;d.text((x+12,y+32),f'LOD {j} · '+('before' if k==0 else 'after'),font=font(15,True),fill='#46594b');canvas.paste(render(l,ext,size=(196,320)),(x+2,y+55));canvas.paste(render(l,ext,az=18,elev=78,size=(196,100),top=True),(x+2,y+378));d.text((x+12,y+480),f'{len(l["indices"])//3} tris',font=font(14),fill='#283c2a')
canvas.save(args.output)
if args.metrics: args.metrics.write_text(json.dumps(metrics,indent=2)+'\n')

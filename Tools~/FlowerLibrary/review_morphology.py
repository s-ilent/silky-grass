"""Render the actual library for morphology review and two before/after closeups."""
import argparse,json,subprocess
from pathlib import Path
import numpy as np
from PIL import Image,ImageDraw
from render import arrays,render,font
LIB=Path('Editor/Flower Library')
def main():
    ap=argparse.ArgumentParser(description=__doc__);ap.add_argument('output',type=Path);ap.add_argument('--baseline',default='c685184');a=ap.parse_args();a.output.mkdir(parents=True,exist_ok=True)
    names=sorted(LIB.glob('*.sgplant'));w,h=270,340
    im=Image.new('RGB',(w*5,h*3+75),'#e3e5e0');d=ImageDraw.Draw(im);d.text((18,14),'Silky Grass / morphology review',font=font(26,True),fill='#283c2a');d.text((18,46),'Actual LOD 0 meshes · individually fitted views · neutral CPU lighting',font=font(16),fill='#46594b')
    for i,path in enumerate(names):
        l=json.loads(path.read_text())['lods'][0];x=i%5*w;y=i//5*h+75;d.text((x+12,y+7),path.stem,font=font(18,True),fill='#283c2a');im.paste(render(l,arrays(l)[0],size=(w-8,h-38)),(x+4,y+34))
    im.save(a.output/'vegetation-review.png')
    im=Image.new('RGB',(1200,1220),'#e3e5e0');d=ImageDraw.Draw(im);d.text((20,15),'Cosmos and fern / morphology correction',font=font(26,True),fill='#283c2a');d.text((20,48),'Matched scale per row · actual meshes · neutral CPU lighting',font=font(17),fill='#46594b')
    for row,(name,level,az,el) in enumerate([('Garden Cosmos',0,36,20),('Woodland Fern',2,30,35)]):
        path=LIB/(name+'.sgplant');old=json.loads(subprocess.check_output(['git','show',a.baseline+':Packages/com.silent.silky-grass/'+str(path)]))['lods'][level];new=json.loads(path.read_text())['lods'][level];extent=np.concatenate([arrays(l)[0] for l in (old,new)]);y=80+row*565
        d.text((20,y),f'{name} / LOD {level}',font=font(22,True),fill='#283c2a')
        for col,l in enumerate((old,new)):
            x=col*600;d.text((x+20,y+35),('BEFORE','AFTER')[col],font=font(18,True),fill='#46594b');im.paste(render(l,extent,az=az,elev=el,size=(580,490)),(x+10,y+60))
    im.save(a.output/'vegetation-morphology.png')
if __name__=='__main__':main()

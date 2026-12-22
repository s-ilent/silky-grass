from pathlib import Path
import argparse,sys,subprocess,json,csv,zipfile
from concurrent.futures import ThreadPoolExecutor
H=Path(__file__).resolve().parent
p=argparse.ArgumentParser();p.add_argument('--tools',type=Path,required=True);p.add_argument('--baseline',type=Path);p.add_argument('--jobs',type=int,default=4);p.add_argument('--out',type=Path,required=True);a=p.parse_args()
S=H.parents[1]/'Packages/com.silent.world-grass/Shaders';root=a.out.resolve();root.mkdir(parents=True,exist_ok=True)
sources={'current':S}
if a.baseline:
 old=root/'baseline';old.mkdir(exist_ok=True)
 with zipfile.ZipFile(a.baseline) as z:
  for n in z.namelist():
   if '/Shaders/' in n and n.endswith(('.shader','.cginc')):(old/Path(n).name).write_bytes(z.read(n))
 sources['old']=old
for tag,src in sources.items():
 s=(src/'WorldGrass.shader').read_text().split('CGPROGRAM',1)[1].split('ENDCG',1)[0]
 s='#define half float\n#define half2 float2\n#define half3 float3\n#define half4 float4\n'+s
 for lv in ['off','lv']:
  (root/f'{tag}_{lv}.hlsl').write_text(s if lv=='off' else s.replace('// WG_OPTIONAL_LIGHT_VOLUME_DEFINE','#define WG_LIGHT_VOLUMES 1\n#include "LightVolumes.cginc"'))
jobs=[]
for gpu in ['gfx1100','gfx1151','gfx1201']:
 for backend,lv,precision in [('camera','off','fp32'),('native','off','fp32'),('baked','off','fp32'),('camera','lv','mixed')]:
  for mode in ['disabled','specular','both']+(['old'] if 'old' in sources else []):jobs.append((gpu,backend,lv,precision,'vert',mode))
 for mode in ['disabled','specular','both','transmission']+(['old'] if 'old' in sources else []):jobs.append((gpu,'camera','off','fp32','frag',mode))
def run(job):
 gpu,backend,lv,precision,stage,mode=job;tag='old' if mode=='old' else 'current';dest=root/gpu/f'{backend}_{lv}_{precision}_{stage}_{mode}';dest.mkdir(parents=True,exist_ok=True)
 defs=['SHADER_TARGET=45','SHADER_API_VULKAN=1','WG_NATIVE_FP16=1','WG_MODERN_DATA=1','WG_TEST_SHADOW_WORLD=1']
 if backend!='camera':defs+=['WG_'+backend.upper()+'=1']
 if stage=='vert':defs += [k+'=1' for k in ['WG_SURFACE','WG_NORMALS','WG_TRAITS','WG_WIND_EXPOSURE','WG_INTERACTION']]
 if lv=='lv':defs += [k+'=1' for k in ['VRCLV_FORCE_FULL_FEATURES','VRCLV_DISABLE_POINT_LIGHTS','VRCLV_DISABLE_SPOT_LIGHTS','VRCLV_DISABLE_AREA_LIGHTS','_LVMODE_ADDITIVEONLY']]
 if precision=='mixed':defs+=['WG_MIXED_PRECISION=1','WG_RELATIVE_GEOMETRY=1']
 if mode in ['both','specular']:defs+=['WG_SPECULAR=1']
 if mode in ['both','transmission']:defs+=['WG_TRANSMISSION=1']
 cmd=[sys.executable,str(H/'analyze.py'),str(root/f'{tag}_{lv}.hlsl'),'--fp16','--stage',stage,'--entry',stage,'--tools',str(a.tools.resolve()),'-I',str(H),'-I',str(sources[tag]),'-I',str(H/'upstream'),'--target',gpu,'--out',str(dest)]+['-D'+k for k in defs]
 r=subprocess.run(cmd,stdout=subprocess.PIPE,stderr=subprocess.STDOUT,text=True);(dest/'wrapper.log').write_text(r.stdout)
 row=dict(target=gpu,backend=backend,lv=lv,precision=precision,stage=stage,mode=mode,returncode=r.returncode)
 if not r.returncode:
  j=json.loads((dest/'report.json').read_text());row.update({k:j[k] for k in ['static_instruction_lines','texture_instruction_lines','compiler_vgpr_count','compiler_sgpr_count','scratch_bytes']})
 print(row,flush=True);return row
with ThreadPoolExecutor(max_workers=a.jobs) as pool:rows=list(pool.map(run,jobs))
with (root/'summary.csv').open('w',newline='') as f:
 w=csv.DictWriter(f,fieldnames=list(dict.fromkeys(k for r in rows for k in r)));w.writeheader();w.writerows(rows)
if any(r['returncode'] for r in rows):sys.exit(1)

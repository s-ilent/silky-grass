"""Compile optional whole-plant variants via glslang and the existing Unity shims.
This tests HLSL to SPIR-V syntax/semantics, not actual Unity/VRChat compilation.
Optional --lv points to the original LV3 Shaders folder, including build config.
"""
import argparse,csv,itertools,subprocess,tempfile,hashlib
from pathlib import Path
from concurrent.futures import ThreadPoolExecutor
H=Path(__file__).resolve().parent
S=H.parents[1]/'Packages/com.silent.silky-grass/Shaders'
p=argparse.ArgumentParser();p.add_argument('--glslang',type=Path,required=True);p.add_argument('--lv',type=Path);p.add_argument('--out',type=Path,required=True);p.add_argument('--custom',action='store_true');a=p.parse_args()
source=(S/('SilkyGrassCustomPlant.shader' if a.custom else 'SilkyGrass.shader')).read_text().split('CGPROGRAM',1)[1].split('ENDCG',1)[0]
source='#define half float\n#define half2 float2\n#define half3 float3\n#define half4 float4\n'+source
with tempfile.TemporaryDirectory() as tmp:
 tmp=Path(tmp);(tmp/'base.hlsl').write_text(source)
 if a.lv:(tmp/'lv.hlsl').write_text(source.replace('// SG_OPTIONAL_LIGHT_VOLUME_DEFINE','#define SG_LIGHT_VOLUMES 1\n#include "LightVolumes.cginc"'))
 jobs=[]
 for backend in ['camera','native','baked']:
  for mode,precision,features in itertools.product(['custom'] if a.custom else ['ribbon','plant'],['fp32','mixed-relative'] if backend!='baked' else ['fp32'],['minimal','full']):
   jobs.append((backend,mode,precision,features,'base'))
   if a.lv and features=='full':jobs.append((backend,mode,precision,features,'lv'))
 def run(job):
  backend,mode,precision,features,lv=job
  defs=['SHADER_TARGET=45','SHADER_API_VULKAN=1','SG_NATIVE_FP16=1','SG_TEST_SHADOW_WORLD=1']
  if backend!='camera':defs+=['WG_'+backend.upper()+'=1']
  if mode=='plant':defs+=['WG_PLANT=1','WG_TRAITS=1']
  if mode=='custom':defs+=['WG_TRAITS=1']
  if features=='full':defs+=['WG_'+v+'=1' for v in ['SURFACE','NORMALS','TRAITS','WIND_EXPOSURE','INTERACTION','MODERN_DATA','SPECULAR','TRANSMISSION']]
  if precision=='mixed-relative':defs+=['WG_MIXED_PRECISION=1','WG_RELATIVE_GEOMETRY=1']
  if lv=='lv':defs+=['VRCLV_FORCE_FULL_FEATURES=1','VRCLV_DISABLE_POINT_LIGHTS=1','VRCLV_DISABLE_SPOT_LIGHTS=1','VRCLV_DISABLE_AREA_LIGHTS=1','_LVMODE_ADDITIVEONLY=1']
  target=tmp/('_'.join(job)+'.spv');cmd=[str(a.glslang.resolve()),'-V','--target-env','vulkan1.1','-S','vert','-e','vert','-o',str(target),'-D','--auto-map-bindings','--auto-map-locations','--hlsl-enable-16bit-types','-I'+str(H),'-I'+str(S)]
  if a.lv:cmd+=['-I'+str(a.lv.resolve())]
  r=subprocess.run(cmd+['-D'+d for d in sorted(set(defs))]+[str(tmp/(lv+'.hlsl'))],capture_output=True,text=True)
  if r.returncode:print(job,r.stdout,r.stderr,flush=True)
  return dict(zip(['backend','geometry','precision','features','lighting'],job),returncode=r.returncode,spirv_bytes=target.stat().st_size if target.exists() else 0,sha256=hashlib.sha256(target.read_bytes()).hexdigest() if target.exists() else "")
 with ThreadPoolExecutor(max_workers=4) as pool:rows=list(pool.map(run,jobs))
 with a.out.open('w',newline='') as f:w=csv.DictWriter(f,fieldnames=rows[0]);w.writeheader();w.writerows(rows)
 print(f'{sum(r["returncode"]==0 for r in rows)}/{len(rows)} variants compiled')
 if any(r['returncode'] for r in rows):raise SystemExit(1)

#!/usr/bin/env python3
"""Offline Vulkan fragment shader ISA and liveness analysis, no RGA GUI/driver."""
import argparse, collections, json, pathlib, re, subprocess, time
ROOT=pathlib.Path(__file__).resolve().parent
TARGETS={'gfx1100':('11.0.0','gfx11'),'gfx1151':('11.5.1','gfx11_5'),'gfx1201':('12.0.1','gfx12')}
p=argparse.ArgumentParser(description=__doc__)
p.add_argument('shader',type=pathlib.Path); p.add_argument('--target',choices=TARGETS,default='gfx1100'); p.add_argument('--out',type=pathlib.Path,required=True); p.add_argument('--tools',type=pathlib.Path,default=ROOT/'tools'); p.add_argument('--stage',choices=['vert','frag'],default='frag'); p.add_argument('--entry',default='main'); p.add_argument('--hlsl',action='store_true'); p.add_argument('--fp16',action='store_true'); p.add_argument('-D',dest='defines',action='append',default=[]); p.add_argument('-I',dest='includes',action='append',default=[])
a=p.parse_args(); a.out=a.out.resolve(); a.out.mkdir(parents=True,exist_ok=True); a.tools=a.tools.resolve(); shader=a.shader.resolve(); gfx,isa=TARGETS[a.target]

def run(name,args):
    start=time.monotonic(); r=subprocess.run(list(map(str,args)),cwd=a.out,stdout=subprocess.PIPE,stderr=subprocess.STDOUT,text=True,timeout=120); (a.out/f'{name}.log').write_text(r.stdout)
    if r.returncode: raise SystemExit(f'{name} failed ({r.returncode}), see {a.out/name}.log\n{r.stdout[-2000:]}')
    return round(time.monotonic()-start,3)

spv=a.out/'shader.spv'; asm=a.out/'shader.s'; raw=a.out/'shader.isa'
times={}
if shader.suffix=='.spv': spv.write_bytes(shader.read_bytes())
else:
    args=[a.tools/'vulkan/tools/linux/bin/glslangValidator','-V','--target-env','vulkan1.1','-S',a.stage,'-e',a.entry,'-o',spv]
    if a.hlsl or shader.suffix=='.hlsl': args+=['-D','--auto-map-bindings','--auto-map-locations']
    if a.fp16: args+=['--hlsl-enable-16bit-types']
    args+=['-D'+d for d in a.defines]+['-I'+str(pathlib.Path(i).resolve()) for i in a.includes]+[shader]
    times['glslang']=run('glslang',args)
times['amdllpc']=run('amdllpc',[a.tools/'vulkan_offline/linux/amdllpc','--gfxip='+gfx,'--auto-layout-desc','--filetype=asm','-o',asm,spv])
s=asm.read_text(); m=re.search(r'^_amdgpu_(?:ps|gs|vs)_main:\s*\n(.*?)^\.Lfunc_end\d+:',s,re.M|re.S)
if not m: raise SystemExit('Could not locate the pixel shader body in LLPC assembly')
body=m.group(1); raw.write_text(body)
meta=s.split('.amdgpu_pal_metadata',1)[-1]
def field(key):
    match=re.search(r'^\s*\.'+re.escape(key)+r':\s*(0x[0-9a-f]+|\d+)\s*$',meta,re.M|re.I)
    if not match: raise SystemExit(f'Missing PAL metadata: {key}')
    return int(match.group(1),0)
wave=field('wavefront_size'); peak={}
for kind in ('vgpr','sgpr'):
    dest=a.out/f'{kind}.txt'; times['shae_'+kind]=run('shae_'+kind,[a.tools/'shae','-i',isa,'-a',a.target,'-t','raw','analyse-liveness','-w',str(wave),'--reg-type',kind,raw,dest]); t=dest.read_text(); match=re.search(r'Maximum # '+kind.upper()+r' used\s+(\d+)',t)
    if not match: raise SystemExit(f'SHAE did not report {kind} liveness')
    peak[kind]=int(match.group(1))
# Count static issued assembly lines, not dynamic execution or VOPD constituent ops.
ops=collections.Counter()
for line in body.splitlines():
    line=line.split(';',1)[0].strip()
    if not line or line.startswith('.') or line.endswith(':'): continue
    op=line.split()[0]; ops[op]+=1
report={'shader':shader.name,'target':a.target,'wave_size':wave,'static_instruction_lines':sum(ops.values()),'texture_instruction_lines':sum(n for op,n in ops.items() if op.startswith('image_')),'wait_instruction_lines':sum(n for op,n in ops.items() if op.startswith('s_wait')),'compiler_vgpr_count':field('vgpr_count'),'compiler_sgpr_count':field('sgpr_count'),'scratch_bytes':field('scratch_memory_size'),'shae_peak_live':peak,'opcodes':dict(sorted(ops.items())),'host_tool_seconds':times}
(a.out/'report.json').write_text(json.dumps(report,indent=2)+'\n'); print(json.dumps(report,indent=2))

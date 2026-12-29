import pathlib as p, subprocess as sp, sys, re, json, csv, concurrent.futures as cf
H=p.Path(__file__).resolve().parent; OUT=H.parent/'results'; OUT.mkdir(exist_ok=True); S=p.Path(sys.argv[1]).resolve(); L=p.Path(sys.argv[2]).resolve(); sys.path.insert(0,str(L)); from cost import analyze as analyze_cost; from dynamic import occupancy
T=L/'tools'; DXC=T/'dxc/bin/dxc'; LLPC=T/'vulkan_offline/linux/amdllpc'; TARGETS={'gfx1100':'11.0.0','gfx1151':'11.5.1','gfx1201':'12.0.1'}
# Preserve extracted source and actual includes, use repository's Unity interface stubs.
for backend,name in [('roots','SilkyGrass'),('field','SilkyGrassField'),('triangles','SilkyGrassTriangles'),('custom','SilkyGrassCustomPlant'),('aggregate','SilkyGrassAggregate')]:
 s=(S/(name+'.shader')).read_text(); prog=s.split('CGPROGRAM',1)[1].split('ENDCG',1)[0]; prog=re.sub(r'^\s*#pragma[^\n]*','',prog,flags=re.M)
 (H/(backend+'.hlsl')).write_text('#define half float\n#define half2 float2\n#define half3 float3\n#define half4 float4\n'+prog)
 shadow=(S/(name+'Shadow.cginc')).read_text(); (H/(backend+'_shadow.hlsl')).write_text('#define half float\n#define half2 float2\n#define half3 float3\n#define half4 float4\n'+shadow)
base=['WG_NORMALS']
layouts={'legacy':['WG_SURFACE'],'gradient':['WG_SURFACE','WG_FIELD_GRADIENT_BC5'],'normal_constant':['WG_SURFACE','WG_FIELD_NORMAL_CONSTANT'],'normal_bc5':['WG_SURFACE','WG_FIELD_NORMAL_BC5'],'gradient_normal_constant':['WG_SURFACE','WG_FIELD_GRADIENT_BC5','WG_FIELD_NORMAL_CONSTANT'],'gradient_normal_bc5':['WG_SURFACE','WG_FIELD_GRADIENT_BC5','WG_FIELD_NORMAL_BC5'],'planar':['WG_SURFACE','WG_FIELD_PLANAR'],'planar_normal_constant':['WG_SURFACE','WG_FIELD_PLANAR','WG_FIELD_NORMAL_CONSTANT']}
modes=dict(layouts)
modes.update({layout+'_lit':defs+['WG_SPECULAR']+([] if 'WG_FIELD_NORMAL_BC5' in defs else ['WG_GROUND_LIGHTMAP_AFFINE']) for layout,defs in layouts.items()})
modes['legacy_specular']=layouts['legacy']+['WG_SPECULAR']
modes['gradient_specular']=layouts['gradient']+['WG_SPECULAR']
modes.update({layout+'_mixed':defs+['WG_FIELD_CUSTOM','WG_FIELD_MIXTURE','WG_FIELD_PAINT','WG_SPECULAR']+([] if 'WG_FIELD_NORMAL_BC5' in defs else ['WG_GROUND_LIGHTMAP_REF']) for layout,defs in layouts.items() if layout in ('legacy','gradient','gradient_normal_constant','gradient_normal_bc5')})
jobs=[('field','vert',mode) for mode in modes]+[('field','shadow',mode) for mode in layouts]
def run(cmd,log):
 r=sp.run(list(map(str,cmd)),capture_output=True,text=True,timeout=90);log.write_text(r.stdout+r.stderr);return r.returncode

def compile_one(job):
 b,stage,mode=job; name='_'.join(job); d=OUT/name;d.mkdir(exist_ok=True); entry='frag' if stage=='frag' else 'vert'; shader=H/(b+('_shadow' if stage=='shadow' else '')+'.hlsl'); defs=['SHADER_TARGET=45','SHADER_API_VULKAN=1','SG_NATIVE_FP16=1','SG_TEST_SHADOW_WORLD=1']+base+modes[mode]
 if b in ('roots','custom'):defs+=['WG_MODERN_DATA','WG_TRAITS']
 inc=S
 cmd=[DXC,'-spirv','-fspv-target-env=vulkan1.1','-T','vs_6_0' if entry=='vert' else 'ps_6_0','-E',entry,'-fspv-entrypoint-name=main','-HV','2021','-O3','-Fo',d/'shader.spv','-I',H,'-I',inc,'-fvk-auto-shift-bindings']
 for kind,shift in [('b',0),('t',1024),('s',2048),('u',3072)]:cmd += [f'-fvk-{kind}-shift',str(shift),'all']
 cmd += ['-D'+x for x in defs]+[shader]; (d/'command.json').write_text(json.dumps(list(map(str,cmd)),indent=2))
 if run(cmd,d/'dxc.log'): print('DXC FAIL',name,(d/'dxc.log').read_text()[-600:],flush=True);return None
 return job

def native(job):
 b,stage,mode,gpu=job; d=OUT/'_'.join(job[:3]); dest=d/gpu;dest.mkdir(exist_ok=True);asm=dest/'shader.s'; row=dict(backend=b,stage=stage,mode=mode,target=gpu)
 if run([LLPC,'--gfxip='+TARGETS[gpu],'--auto-layout-desc','--filetype=asm','-o',asm,str(d/'shader.spv')+',main'],dest/'llpc.log'):print('LLPC FAIL',job,(dest/'llpc.log').read_text()[-600:],flush=True);return row|dict(status='llpc_failed')
 s=asm.read_text(); m=re.search(r'^_amdgpu_(?:ps|gs|vs)_main:\s*\n(.*?)^\.Lfunc_end\d+:',s,re.M|re.S)
 if not m: print('BODY FAIL',job,flush=True);return row|dict(status='body_failed')
 body=m.group(1);(dest/'shader.isa').write_text(body);meta=s.split('.amdgpu_pal_metadata',1)[-1]
 def field(key):
  m=re.search(r'^\s*\.'+key+r':\s*(0x[0-9a-f]+|\d+)\s*$',meta,re.M|re.I);return int(m.group(1),0) if m else None
 wave=field('wavefront_size'); vg=field('vgpr_count'); sg=field('sgpr_count'); scratch=field('scratch_memory_size'); c=analyze_cost(body,gpu,wave); (dest/'cost.json').write_text(json.dumps(c,indent=2)); r=c['resource_counts']; row.update(status='ok',wave=wave,vgpr=vg,sgpr=sg,scratch=scratch,lines=c['instruction_lines'],nonmem_weight=c['nonmemory_weight_sum_not_cycles'],total_weight=c['known_class_weight_sum_not_cycles'],texture=sum(1 for line in body.splitlines() if re.match(r"\s*image_",line)),sample_requests=r['texture_requests'],valu=r['vector_alu_lines'],trans=r['transcendental_lines'],salu=r['scalar_alu_lines'],unknown=json.dumps(c['unknown_opcodes'],sort_keys=True));
 if gpu=='gfx1100' and vg:row['vgpr_wave_ceiling']=occupancy(vg,wave,1536,24,16)['vgpr_slot_ceiling']
 (dest/'summary.json').write_text(json.dumps(row,indent=2));print(row,flush=True);return row
with cf.ThreadPoolExecutor(max_workers=4) as pool: compiled=list(pool.map(compile_one,jobs))
with cf.ThreadPoolExecutor(max_workers=4) as pool: rows=list(pool.map(native,[(*j,gpu) for j in compiled if j for gpu in TARGETS]))
with (H.parent/'summary.csv').open('w',newline='') as f:
 w=csv.DictWriter(f,fieldnames=list(dict.fromkeys(k for r in rows for k in r)));w.writeheader();w.writerows(rows)
print('COMPLETE',sum(j is not None for j in compiled),len(jobs),len(rows),flush=True)

if len(rows)!=len(jobs)*len(TARGETS) or any(r['status']!='ok' for r in rows): sys.exit(1)

#!/usr/bin/env python3
"""Compile actual forward fragments with Unity-interface shims; no Unity/VR claims."""
import csv, re, subprocess, sys, tempfile
from pathlib import Path
from concurrent.futures import ThreadPoolExecutor
H=Path(__file__).resolve().parent
S=H.parents[2]/'Packages/com.silent.silky-grass/Shaders'
L=Path(sys.argv[1]).resolve(); DXC=L/'tools/dxc/bin/dxc'; LLPC=L/'tools/vulkan_offline/linux/amdllpc'
NAMES=('SilkyGrass','SilkyGrassField','SilkyGrassTriangles','SilkyGrassCustomPlant','SilkyGrassAggregate')
MODES={'mono':['SHADOWS_SCREEN'],'spi':['SHADOWS_SCREEN','UNITY_STEREO_INSTANCING_ENABLED'],'packed':['SHADOWS_SCREEN','UNITY_SINGLE_PASS_STEREO'],'unshadowed':[],'direct':['SHADOWS_SCREEN','UNITY_NO_SCREENSPACE_SHADOWS']}
with tempfile.TemporaryDirectory() as tmp:
    out=Path(tmp)
    for name in NAMES:
        src=(S/(name+'.shader')).read_text().split('CGPROGRAM',1)[1].split('ENDCG',1)[0]
        src=re.sub(r'^\s*#pragma[^\n]*','',src,flags=re.M)
        (out/(name+'.hlsl')).write_text(src)
    def run(job):
        name,mode,features=job; tag='_'.join(job); spv=out/(tag+'.spv'); asm=out/(tag+'.s')
        defs=['SHADER_API_D3D11=1','SHADER_TARGET=45']+MODES[mode]
        if features=='full':defs+=['WG_TRANSMISSION']+(['WG_SPECULAR'] if name!='SilkyGrassAggregate' else [])
        cmd=[str(DXC),'-spirv','-fspv-target-env=vulkan1.1','-T','ps_6_0','-E','frag','-fspv-entrypoint-name=main','-HV','2021','-O3','-I',str(H),'-I',str(S),'-fvk-auto-shift-bindings']
        for kind,shift in [('b',0),('t',1024),('s',2048),('u',3072)]:cmd+=['-fvk-'+kind+'-shift',str(shift),'all']
        cmd+=['-D'+d for d in defs]+['-Fo',str(spv),str(out/(name+'.hlsl'))]
        r=subprocess.run(cmd,capture_output=True,text=True,timeout=30)
        if r.returncode:raise RuntimeError(tag+' DXC\n'+r.stdout+r.stderr)
        r=subprocess.run([str(LLPC),'--gfxip=11.0.0','--auto-layout-desc','--filetype=asm','-o',str(asm),str(spv)+',main'],capture_output=True,text=True,timeout=30)
        if r.returncode:raise RuntimeError(tag+' LLPC\n'+r.stdout+r.stderr)
        text=asm.read_text(); body=re.search(r'^_amdgpu_ps_main:\s*\n(.*?)^\.Lfunc_end\d+:',text,re.M|re.S)[1]; meta=text.split('.amdgpu_pal_metadata',1)[-1]
        def field(key):
            m=re.search(r'^\s*\.'+key+r':\s*(0x[0-9a-f]+|\d+)\s*$',meta,re.M|re.I);return int(m.group(1),0) if m else ''
        return dict(shader=name,mode=mode,features=features,isa_image_ops=sum(bool(re.match(r'\s*image_',line)) for line in body.splitlines()),vgpr=field('vgpr_count'),sgpr=field('sgpr_count'),scratch=field('scratch_memory_size'),status='ok')
    jobs=[(name,mode,features) for name in NAMES for mode in MODES for features in ('basic','full')]
    with ThreadPoolExecutor(max_workers=4) as pool: rows=list(pool.map(run,jobs))
    with (H/'summary.csv').open('w') as f:
        w=csv.DictWriter(f,fieldnames=rows[0]);w.writeheader();w.writerows(rows)
    print(f'{len(rows)} DXC + RDNA3 native fragment compiles passed')

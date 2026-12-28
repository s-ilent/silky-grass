"""Strip just the optional plant path for historical ribbon source regressions."""
from pathlib import Path
import sys
sys.path.insert(0,str(Path(__file__).resolve().parents[1]/'Tools'))
from generate_shadow_passes import forward_only as raw_forward_only
import re

def forward_only(text):
    text=raw_forward_only(text)
    # Preview.43 adds only field storage modes; retain the historical shading
    # isolation hash by removing their declarations/aliases, not shader logic.
    text=re.sub(r'^[ \t]*\[HideInInspector\] _Field(?:Plane|UniformAttr|UniformColor|Gradient|GradientRange|AttributePair)\([^\n]*\n','',text,flags=re.M)
    text=text.replace('#pragma shader_feature_local_vertex _ WG_SURFACE WG_FIELD_CONSTANT_COLOR','#pragma shader_feature_local_vertex _ WG_SURFACE')
    text=re.sub(r'^[ \t]*#pragma shader_feature_local_vertex _ WG_FIELD_PLANAR WG_FIELD_PLANAR_UNIFORM(?: WG_FIELD_GRADIENT_BC5)?\n','',text,flags=re.M)
    text=re.sub(r'^[ \t]*#if defined\(WG_FIELD_CONSTANT_COLOR\)\n[ \t]*#define WG_SURFACE 1\n[ \t]*#endif\n','',text,flags=re.M)
    text=re.sub(r'^[ \t]*#pragma shader_feature_local_vertex _ WG_FIELD_NORMAL_CONSTANT WG_FIELD_NORMAL_BC5\n','',text,flags=re.M)
    # Historical shader hashes precede the separately tested vertical fade.
    text=re.sub(r'^[ \t]*// SG_VERTICAL_VISIBILITY_BEGIN\n.*?^[ \t]*// SG_VERTICAL_VISIBILITY_END\n','',text,flags=re.M|re.S)
    # Historical forward shader baseline predates screen-space shadow correction.
    text=re.sub(r'^[ \t]*#include "GrassScreenShadows.cginc"\n','',text,flags=re.M)
    text=text.replace('SG_SHADOW_ATTENUATION(i)','SHADOW_ATTENUATION(i)')
    # Strip the opt-in baked-light path, retaining exact legacy branches.
    for tag in ('PROPERTIES','SHARED','BASE','LV'):
        text=re.sub(r'^[ \t]*// SG_BAKED_LIGHT_'+tag+r'_BEGIN\n.*?^[ \t]*// SG_BAKED_LIGHT_'+tag+r'_END\n','',text,flags=re.M|re.S)
    for tag in ('VERTEX','INDEX'):
        text=re.sub(r'^[ \t]*// SG_BAKED_LIGHT_'+tag+r'_BEGIN\n.*?^[ \t]*#else\n(.*?)^[ \t]*#endif\n[ \t]*// SG_BAKED_LIGHT_'+tag+r'_END\n',r'\1',text,flags=re.M|re.S)
    text=re.sub(r'\n[ \t]*// SG_BAKED_LIGHT_ARGS_BEGIN\n.*?^[ \t]*// SG_BAKED_LIGHT_ARGS_END\n[ \t]*\)',')',text,flags=re.M|re.S)
    text=re.sub(r'^[ \t]*#pragma shader_feature_local_vertex _ WG_GROUND_LIGHTMAP(?: WG_GROUND_LIGHTMAP_[A-Z0-9]+)*\n','',text,flags=re.M)
    text=re.sub(r'^.*_SpecularModel\("[^\n]*\n','',text,flags=re.M)
    old='''                // Actual rendering eye for near reflections; fade through the middle/far
                // LODs. No glossy aggregate surface and no change to blade coverage.
                float specularFade=1-smoothstep(_Distances.x,_Distances.z,d);
                o.specular=GrassSpecular(GrassSpecularView(world),lightDir,n,screenDetail,specularFade);
'''
    text=re.sub(r'^                // SG_SPECULAR_FILTERED_BEGIN\n.*?^                // SG_SPECULAR_FILTERED_END\n',old,text,flags=re.M|re.S)
    text=re.sub(r'^// SG_SPECULAR_FILTERED_BEGIN\n.*?^// SG_SPECULAR_FILTERED_END\n','',text,flags=re.M|re.S)
    return text

def without_plants(text):
    # Historical baselines cover the forward pass; the new independent shadow
    # pass is covered by its own regeneration and geometry-contract tests.
    text=forward_only(text)
    lines=text.splitlines(keepends=True);out=[];i=0
    while i<len(lines):
        t=lines[i].strip()
        if t=='#pragma shader_feature_local_vertex _ WG_PLANT':i+=1;continue
        if t!='#if defined(WG_PLANT)':out.append(lines[i]);i+=1;continue
        depth=1;keep=False;i+=1
        while i<len(lines) and depth:
            t=lines[i].strip()
            if t.startswith(('#if ','#ifdef ','#ifndef ')):depth+=1
            elif t.startswith('#endif'):depth-=1
            elif t=='#else' and depth==1:keep=True;i+=1;continue
            if keep and depth:out.append(lines[i])
            i+=1
    return ''.join(out)

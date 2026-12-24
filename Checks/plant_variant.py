"""Strip just the optional plant path for historical ribbon source regressions."""
from pathlib import Path
import sys
sys.path.insert(0,str(Path(__file__).resolve().parents[1]/'Tools'))
from generate_shadow_passes import forward_only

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

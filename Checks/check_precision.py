#!/usr/bin/env python3
"""Numerical reference (NumPy), not shader execution. Separate FP16 operations, no FMA."""
import numpy as np
import json
from pathlib import Path
rng=np.random.default_rng(21412); N=200000
f=np.float32; h16=np.float16
angle=rng.uniform(0,2*np.pi,N).astype(f); axis=np.stack((-np.sin(angle),np.cos(angle)),1)
direction=np.stack((np.cos(angle),np.sin(angle)),1)
leanScale=rng.uniform(0,.45,(N,1)).astype(f)*rng.uniform(.4,1,(N,1)).astype(f)
windAngle=rng.uniform(0,2*np.pi,N).astype(f); windDir=np.stack((np.cos(windAngle),np.sin(windAngle)),1)
perp=windDir[:,::-1]*np.array([-1,1],dtype=f)
gust=rng.uniform(.1,1,(N,1)).astype(f); turbulence=rng.uniform(-1,1,(N,1)).astype(f)
a=windDir*gust;b=perp*turbulence;mix=rng.random((N,1)).astype(f)
strength=rng.uniform(0,.5,(N,1)).astype(f); flutter=rng.uniform(-.05,.05,(N,1)).astype(f); exposure=rng.random((N,1)).astype(f)
lean=direction*leanScale;wind=(a+(b-a)*mix)*strength+axis*flutter;wind*=exposure
leanH=direction.astype(h16)*leanScale.astype(h16); axisH=axis.astype(h16)
windH=((a.astype(h16)+(b.astype(h16)-a.astype(h16))*mix.astype(h16))*strength.astype(h16)+axisH*flutter.astype(h16))*exposure.astype(h16)
# Interaction uses FP32 interpolation with quantized shape inputs; cast output.
compression=rng.random((N,1)).astype(f);compression[:N//2]=0
interactionDir=rng.normal(size=(N,2)).astype(f);interactionDir/=np.maximum(1,np.linalg.norm(interactionDir,axis=1,keepdims=True));interactionDir*=.9
wind=wind+(interactionDir-lean-wind)*compression
windH=(windH.astype(f)+(interactionDir-leanH.astype(f)-windH.astype(f))*compression).astype(h16)
bend=lean+wind;bendH=leanH+windH
t=rng.random((N,1)).astype(f);t[:N//5]=1; preservation=rng.random((N,1)).astype(f)
height=rng.uniform(.01,4,(N,1)).astype(f); width=np.exp(rng.uniform(np.log(.00001),np.log(1),(N,1))).astype(f);side=rng.choice([-1,0,1],size=(N,1)).astype(f);scale=rng.uniform(0,4,(N,1)).astype(f)
# Half ops follow the shader's explicit casts, including FP32 sqrt then half result.
b2=np.sum(bend*bend,axis=1,keepdims=True);b2H=(bendH[:,0:1]*bendH[:,0:1]+bendH[:,1:2]*bendH[:,1:2])
arc=.5*(np.sqrt(1+.178632795*b2)+np.sqrt(1+2.488033872*b2));L=1+(1/arc-1)*preservation
arcH=h16(.5)*(np.sqrt((h16(1)+h16(.178632795)*b2H).astype(f)).astype(h16)+np.sqrt((h16(1)+h16(2.488033872)*b2H).astype(f)).astype(h16))
LH=h16(1)+(h16(1)/arcH-h16(1))*preservation.astype(h16)
curve=L*bend;curveH=(LH*bendH).astype(f);rise=L*(1-.55*compression);riseH=(LH*(h16(1)-h16(.55)*compression.astype(h16))).astype(f)
widthTerm=side*width*.5*(1-t*t)*scale
p=np.concatenate((height*curve*t*t+axis*widthTerm,height*t*rise),axis=1)
pH=np.concatenate((height*curveH*t*t+axisH.astype(f)*widthTerm,height*t*riseH),axis=1)
error=np.linalg.norm(pH-p,axis=1); rel=error/height[:,0]
# Normal with positive up >= .45, bounded normalization.
up=1-.55*compression;upH=h16(1)-h16(.55)*compression.astype(h16)
slope=2*t*(bend[:,0:1]*axis[:,1:2]-bend[:,1:2]*axis[:,0:1]);slopeH=h16(2)*t.astype(h16)*(bendH[:,0:1]*axisH[:,1:2]-bendH[:,1:2]*axisH[:,0:1])
n=np.concatenate((-axis[:,1:2]*up,slope,axis[:,0:1]*up),axis=1);n/=np.linalg.norm(n,axis=1,keepdims=True)
nH=np.concatenate((-axisH[:,1:2]*upH,slopeH,axisH[:,0:1]*upH),axis=1)
nh2=nH*nH; nH=(nH*(1/np.sqrt((nh2[:,0:1]+nh2[:,1:2]+nh2[:,2:3]).astype(f))).astype(h16)).astype(f)
nhUnit=nH/np.linalg.norm(nH,axis=1,keepdims=True);angleErr=np.degrees(np.arccos(np.clip(np.sum(n*nhUnit,axis=1),-1,1)))
# Direct shading: FP16 dot and diffuse response, bounded material factors.
light=rng.normal(size=(N,3)).astype(f); light/=np.linalg.norm(light,axis=1,keepdims=True);ground=rng.normal(size=(N,3)).astype(f);ground/=np.linalg.norm(ground,axis=1,keepdims=True)
detail=rng.random(N).astype(f); wrap=rng.random(N).astype(f)
g=np.clip(np.sum(ground*light,axis=1),0,1);b=np.abs(np.sum(n*light,axis=1)); diffuse=np.clip((g+(b-g)*detail+wrap)/(1+wrap),0,1)
def hdot(x,y):
 q=x.astype(h16)*y.astype(h16);return q[:,0]+q[:,1]+q[:,2]
gh=np.clip(hdot(ground,light),0,1);bh=np.abs(hdot(nH,light));dh=np.clip((gh+(bh-gh)*detail.astype(h16)+wrap.astype(h16))/(h16(1)+wrap.astype(h16)),0,1)
assert np.isfinite(pH).all() and np.isfinite(nH).all() and np.isfinite(dh).all()
def stats(x):return {k:float(v) for k,v in zip(['median','p95','p99','max'],np.quantile(x,[.5,.95,.99,1]))}
report={'cases':N,'position_error_metres_all_heights':stats(error),'position_error_relative_to_height':stats(rel),'position_error_metres_height_under_0_85':stats(error[height[:,0]<=.85]),'normal_error_degrees':stats(angleErr),'diffuse_absolute_error':stats(np.abs(diffuse-dh.astype(f)))}
# Split homogeneous projection identity with arbitrary affine/projective matrices.
# Compare blade separation in a translated world with camera-aligned axes.
# No claim of eliminating FP32 camera-matrix translation error.
projection={}
for distance in (100,1000,10000,100000,1000000):
 eye=np.array([distance,0,0],dtype=f); origin=eye+np.array([2,0,8],dtype=f)
 local=rng.random((N,3)).astype(f)*2; delta=rng.uniform(-.02,.02,(N,3)).astype(f)
 # view relative x, use camera translation exactly represented in this axis-aligned case.
 # Differences between two blade vertices (metres) demonstrate sub-ULP detail retention.
 base=(origin+local)-eye; tip=(origin+local+delta)-eye
 relative=(origin-eye)+local; relativeTip=relative+delta
 er=np.abs((tip-base)-delta)[:,0]; erR=np.abs((relativeTip-relative)-delta)[:,0]
 projection[str(distance)]={'absolute_x_separation_error':stats(er),'relative_x_separation_error':stats(erR)}
report['split_projection_axis_aligned']=projection
# Arbitrary camera matrix algebra in FP64 (not accuracy guarantee of float matrices).
M=rng.normal(size=(2000,4,4));eye=rng.normal(size=(2000,3))*1000;O=eye+rng.normal(size=(2000,3))*10;loc=rng.random((2000,3));off=rng.random((2000,3))*.2
ones=np.ones((2000,1)); zeros=np.zeros_like(ones)
world=np.concatenate((O+loc+off,ones),axis=1); relv=np.concatenate(((O-eye)+loc+off,zeros),axis=1)
full=np.einsum('nij,nj->ni',M,world); split=np.einsum('nij,nj->ni',M,np.concatenate((eye,ones),axis=1))+np.einsum('nij,nj->ni',M,relv)
report['homogeneous_projection_identity_max_abs_fp64']=float(np.max(np.abs(full-split)))
assert report['homogeneous_projection_identity_max_abs_fp64']<1e-10
assert report['position_error_metres_height_under_0_85']['max']<.006
assert report['normal_error_degrees']['max']<1
assert report['diffuse_absolute_error']['max']<.01
print(json.dumps(report,indent=2))

// Silky Grass flower collection: authored organ geometry using Plant Lab's
// upstream TreeGen makeBrush (not stock plant meshes or textured cards).
// Usage: node generate.mjs /path/to/ProcThreeTree-main output-directory
import {resolve,join} from 'node:path';
import {pathToFileURL} from 'node:url';
import {mkdirSync,writeFileSync} from 'node:fs';
const upstream=resolve(process.argv[2]),out=resolve(process.argv[3]);
const T=await import(pathToFileURL(join(upstream,'node_modules/three/build/three.module.js')));
const {makeBrush}=await import(pathToFileURL(join(upstream,'src/nature/brush.js')));
const V=(x=0,y=0,z=0)=>new T.Vector3(x,y,z), C=s=>new T.Color(s), tau=Math.PI*2, golden=2.399963229728653;
const specs={
 'White Clover':{h:.105,foliage:'#508338',density:80},
 'Garden Cosmos':{h:.47,foliage:'#537e37',density:22},
 'English Lavender':{h:.36,foliage:'#748b65',density:25},
 'Sweet Violet':{h:.105,foliage:'#426f37',density:75},
 'Red Spider Lily':{h:.39,foliage:'#4d813e',density:18},
};
class MeshSink {
  count=0; positions=[];normals=[];colors=[];indices=[];alpha=[];
  vertex(p,n,u,v,c){this.count++;this.positions.push(p.x,Math.max(0,p.y),p.z);this.normals.push(...n);this.colors.push(c.r,c.g,c.b);this.alpha.push(v<.5?.18:0);}
  quad(a,b,c,d){this.indices.push(a,b,c,a,c,d);}
  geometry(){const g=new T.BufferGeometry();g.setAttribute('position',new T.Float32BufferAttribute(this.positions,3));g.setAttribute('normal',new T.Float32BufferAttribute(this.normals,3));g.setAttribute('color',new T.Float32BufferAttribute(this.colors,3));g.setIndex(this.indices);return g;}
}
function build(name,s,lod){
 const sink=new MeshSink();const p={detail:'normal',seed:113,variation:0,leaf:s.foliage,tips:s.foliage,mount:true,height:s.h,spread:1,lean:0};
 const b=makeBrush(sink,p,{},()=>.5), green=C(s.foliage);
 const polar=(a,r,y=0)=>V(Math.cos(a)*r,y,Math.sin(a)*r);
 const stem=(a,z,r=.0015)=>b.stem(a,z,r,r*.67,green,{rows:lod===0?3:1,cols:lod===0?5:3});
 const leaf=(at,a,len,rise,w,opts={})=>b.blade(at,a,len,rise,w,green,{rows:[4,3,2][lod],cols:2,arch:len*.12,fold:.2,power:.48,...opts});
 // Petal patch: a radial centreline plus transverse width, with independently
 // sampled pigment. All surfaces are opaque; no texture coverage is used.
 function petal(at,axis,a,r,width,curve,colors,opts={}){
   const ref=Math.abs(axis.y)>.95?V(1,0,0):V(0,1,0);
   const d=ref.clone().addScaledVector(axis,-ref.dot(axis)).normalize().applyAxisAngle(axis,a),side=axis.clone().cross(d).normalize();
   b.patch(opts.rows??[4,3,2][lod],opts.cols??(lod===0?4:2),2,(u,t)=>{
     const x=2*u-1, w=width*(.045+.955*Math.sin(Math.PI*t*.89)**.65);
     const [rr,hh]=curve(t,x);
     const q=at.clone().addScaledVector(d,r*rr).addScaledVector(axis,r*hh).addScaledVector(side,x*w);
     return [q,colors(t,x)];
   });
 }
 if(name==='White Clover'){
   // Creeping habit, trifoliate leaves on long petioles. Keep all three leaflets.
   const count=[4,3,2][lod];
   for(let i=0;i<count;i++){
     const a=i*golden+.3, at=polar(a,.026+.005*(i%2),.035+.012*(i%3));stem(V(),at,.0011);
     for(let k=-1;k<=1;k++)leaf(at,a+k*1.32,.029*(k===0?1:.88),.004,.0087,{arch:.004,fold:.13,power:.40,flare:.65,paint:(t,x,c)=>c.clone().lerp(C('#b7c68d'),.76*Math.exp(-Math.pow((t-.50)/.14,2))*(1-.30*Math.abs(x)))});
   }
   const top=V(.008,s.h,0);b.sweep(t=>V(.008*t*t,s.h*t,0),t=>.0015*(1-.32*t),green,{rows:[4,2,1][lod],cols:[5,4,3][lod]});
   // Individual tubular florets around a low dome, fewer at distance.
   b.bead(top,.010,.008,C('#d3d5ab'),{rows:2,cols:[8,6,5][lod]});
   const rings=lod===2?[5,3]:[lod===0?8:6,lod===0?6:4,3];
   for(let j=0;j<rings.length;j++)for(let i=0;i<rings[j];i++){
     const a=i*tau/rings[j]+j*.55, angle=.48+j*.52, dir=polar(a,Math.cos(angle),Math.sin(angle));
     const base=top.clone().addScaledVector(dir,.006), len=.012-.001*j;
     b.sweep(t=>base.clone().addScaledVector(dir,len*t).add(V(0,-.003*t*t,0)),t=>.0012+.0016*Math.sin(Math.PI*t*.85),C('#f2eee0'),{tile:2,rows:lod===0?2:1,cols:lod===0?4:3,paint:(t,a,c)=>C('#c2b898').lerp(c,Math.min(1,t*2.8))});
   }
 }else if(name==='Garden Cosmos'){
   const path=t=>V(.034*t*t,s.h*t,.012*Math.sin(Math.PI*t));b.sweep(path,t=>.0022*(1-.6*t),green,{rows:[6,3,2][lod],cols:[5,4,3][lod]});
   // Finely divided bipinnate foliage with narrow terminal segments.
   for(let i=0;i<(lod===2?2:3);i++){
     const a=i*golden,at=path(.18+i*.19),end=at.clone().add(polar(a,.077,.037));stem(at,end,.0012);
     for(let j=0;j<(lod===0?3:2);j++){
       const pt=at.clone().lerp(end,(j+1)/5);for(let sign of [-1,1])leaf(pt,a+sign*.82,.033*(1-j*.15),.012,.0021,{rows:2,arch:.003,fold:.25,power:.72});
     }leaf(end,a,.024,.010,.0018,{rows:2});
   }
   const head=path(1),axis=V(.14,.98,.1).normalize();
   for(let i=0;i<8;i++)petal(head,axis,i*tau/8,.052*(1+.06*Math.sin(i*2)),.017,(t,x)=>[.13+.87*t-.08*x*x*t*t,.04*t+.14*x*x*t+.035*Math.sin(x*9)*t*t],(t,x)=>C('#a72e70').lerp(C('#ed97c5'),Math.min(1,t*2.2)).multiplyScalar(.94+.06*Math.cos(x*9)),{rows:[4,2,2][lod]});
   b.bead(head.clone().addScaledVector(axis,.002),.009,.005,C('#e6ad28'),{axis,rows:[3,2,2][lod],cols:[10,7,5][lod],paint:(t,a,c)=>c.clone().multiplyScalar(.8+.18*t+.09*Math.cos(a*6))});
 }else if(name==='English Lavender'){
   // Three independently curved shoots; retain the silhouette at every LOD.
   // Historical base topology: refine_lavender.py applies decussate nodes,
   // shoot variation and LOD-specific stem attachment after simplification.
   for(let i=0;i<3;i++){
     const a=i*tau/3+.25,h=s.h*(i===0?1:.82+.06*i),reach=i===0?.016:.053;
     const path=t=>polar(a,reach*t*t,h*t);b.sweep(path,t=>.00165*(1-.55*t),green,{rows:[4,2,1][lod],cols:[5,4,3][lod]});
     for(let j=0;j<(lod===2?2:3);j++)for(let k=0;k<2;k++)leaf(path(.10+j*.13),a+k*Math.PI,.048-j*.005,.028,.0032,{rows:lod===0?3:2,fold:.28,power:.66,arch:.005});
     const tiers=[5,4,3][lod],n=[4,3,2][lod];
     for(let j=0;j<tiers;j++){
       const t=.72+.23*j/(tiers-1),at=path(t),rad=.014*(1-.38*j/(tiers-1));
       for(let k=0;k<n;k++){
         const phi=k*tau/n+j*.72,axis=polar(phi,.62,.78).normalize(),pt=at.clone().addScaledVector(axis,rad*.58);
         b.bead(pt,rad*.47,.012*(1-.22*j/(tiers-1)),C(j%2?'#8173bc':'#6856a4'),{axis,rows:2,cols:lod===0?4:3,tile:2,paint:(t,a,c)=>C('#50457f').lerp(c,Math.min(1,t*1.8))});
       }
     }
   }
 }else if(name==='Sweet Violet'){
   // A low heart-shaped leaf rosette with a tilted, zygomorphic corolla.
   for(let i=0;i<[5,4,3][lod];i++){
     const a=i*golden+.2,at=polar(a,.027,.023+.008*(i%3));stem(V(),at,.0011);
     leaf(at,a,.040,.009,.023,{rows:[5,3,2][lod],power:.34,flare:-.45,arch:.005,fold:.18,edge:(t,x)=>1-.12*Math.abs(x)*(.5+.5*Math.cos(t*9*Math.PI)),paint:(t,x,c)=>c.clone().multiplyScalar(.92+.12*Math.exp(-x*x*25))});
   }
   const path=t=>V(.018*t*t,s.h*t,.012*t*t);b.sweep(path,t=>.0015*(1-.43*t),green,{rows:[4,2,1][lod],cols:[5,4,3][lod]});
   const head=path(1),axis=V(.12,.67,.73).normalize();
   const angles=[-.38,.38,1.55,Math.PI,4.73];
   for(let i=0;i<5;i++){
     const r=i===3?.034:i<2?.028:.030;
     petal(head,axis,angles[i],r,i===3?.018:.013,(t,x)=>[.08+.92*t-.12*x*x*t*t,.055*t+.17*x*x*t],(t,x)=>C('#c9b9e1').lerp(C(i===3?'#8061be':'#6944a5'),Math.min(1,t*4.0)).multiplyScalar(1-.24*Math.exp(-x*x*30)*(1-t)),{rows:[5,3,2][lod]});
   }
   b.bead(head.clone().addScaledVector(axis,.002),.004,.002,C('#edce70'),{axis,rows:2,cols:5});
 }else if(name==='Red Spider Lily'){
   // Leafless flowering scape, terminal umbel of recurved six-tepalled flowers.
   // Lycoris radiata leaves normally emerge after flowering.
   const top=V(.019,s.h,0);b.sweep(t=>V(.019*t*t,s.h*t,0),t=>.0032*(1-.45*t),green,{rows:[5,3,2][lod],cols:[6,4,3][lod]});
   const blooms=5;
   for(let i=0;i<blooms;i++){
     const a=i*tau/blooms+.1,head=top.clone().add(polar(a,.040,.014+.004*Math.sin(i*2))),axis=polar(a,.75,.66).normalize();
     stem(top,head,.0017);
     for(let j=0;j<6;j++){
       petal(head,axis,j*tau/6,.049,.0042,(t,x)=>[.06+1.02*t-.28*t*t,-.08*t+.64*Math.sin(Math.PI*t*1.3)+.065*x*x*t],(t,x)=>C('#a91624').lerp(C('#f0443f'),Math.min(1,t*2.8)).multiplyScalar(.95+.05*Math.cos(x*8)),{rows:[4,3,2][lod],cols:2});
     }
     // Long red filaments and small yellow anthers define the species silhouette.
     const n=[6,4,2][lod],ref=V(0,1,0).addScaledVector(axis,-axis.y).normalize();
     for(let j=0;j<n;j++){
       const d=ref.clone().applyAxisAngle(axis,j*tau/n+.25),path=t=>head.clone().addScaledVector(axis,.072*t).addScaledVector(d,.031*t*t);
       b.sweep(path,t=>.00065*(1-.3*t),C('#e43a35'),{tile:2,rows:[2,1,1][lod],cols:3});
       if(lod===0){const at=path(1);b.patch(2,1,2,(u,t)=>[at.clone().addScaledVector(d,(u-.5)*.0022*(.25+.75*Math.sin(Math.PI*t))).addScaledVector(axis,(t-.5)*.005),C('#e5aa48')]);}
     }
   }
 }
 // Use brush's native final normals and seam smoothing, but preserve physical
 // coordinates; do not recenter each LOD around its own silhouette.
 p.height=Math.max(...sink.positions.filter((_,i)=>i%3===1));
 const g=b.finish().foliage, pos=g.attributes.position,norm=g.attributes.normal,col=g.attributes.color;
 const positions=[],normals=[],colors=[];
 for(let i=0;i<pos.count;i++){
   const n=V().fromBufferAttribute(norm,i);if(n.lengthSq()<1e-10)throw Error(`${name} zero normal ${i}`);
   positions.push({x:-pos.getX(i),y:pos.getY(i),z:pos.getZ(i)});normals.push({x:-n.x,y:n.y,z:n.z});colors.push({r:Math.min(1,Math.max(0,col.getX(i))),g:Math.min(1,Math.max(0,col.getY(i))),b:Math.min(1,Math.max(0,col.getZ(i))),a:pos.getY(i)>p.height*.75?0:sink.alpha[i]});
 }
 // Reflect X and reverse triangle winding for Unity coordinate convention.
 const indices=[];for(let i=0;i<g.index.count;i+=3)indices.push(g.index.getX(i),g.index.getX(i+2),g.index.getX(i+1));
 return {positions,normals,colors,indices};
}
mkdirSync(out,{recursive:true});
for(const [name,s] of Object.entries(specs)){
 const lods=[0,1,2].map(l=>build(name,s,l));
 const maxY=l=>Math.max(...l.positions.map(p=>p.y)),rad=l=>Math.max(...l.positions.map(p=>Math.hypot(p.x,p.z)));
 // Lower LOD can have a wider coarsened petal than the detailed version.
 // Apply a small uniform horizontal correction only if the public extent contract requires it.
 const h=maxY(lods[0]),r=rad(lods[0]);
 for(const l of lods.slice(1)){
   const sx=Math.min(1,r/rad(l)),sy=Math.min(1,h/maxY(l));
   if(sx<.95||sy<.95)throw Error('Unexpected LOD envelope mismatch: '+name);
   for(let i=0;i<l.positions.length;i++){
     const p=l.positions[i],n=l.normals[i];p.x*=sx;p.z*=sx;p.y*=sy;
     const nn=V(n.x/sx,n.y/sy,n.z/sx).normalize();Object.assign(n,{x:nn.x,y:nn.y,z:nn.z});
   }
 }
 writeFileSync(join(out,name+'.sgplant'),JSON.stringify({version:1,colorsAreSRGB:false,lods})+'\n');
 console.log(name, h.toFixed(3),(2*r).toFixed(3),lods.map(l=>`${l.positions.length}v/${l.indices.length/3}t`).join(' | '));
}

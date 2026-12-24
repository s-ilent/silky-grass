// World Grass flower collection: authored organ geometry using Plant Lab's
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
 'Field Poppy':{h:.29,r:.049,lean:.020,leaves:3,petals:4,foliage:'#537d38',tip:'#ee4626',base:'#471817',heart:'#39342a',disk:.008,weight:.018,density:36},
 'Baby Blue Eyes':{h:.125,r:.031,lean:.009,leaves:4,petals:5,foliage:'#609248',tip:'#86b9f5',base:'#f5f8ff',heart:'#e1d8a9',disk:.0035,weight:.025,density:90},
 'Common Daisy':{h:.105,r:.021,lean:.003,leaves:6,petals:15,foliage:'#53813c',tip:'#fff6ed',base:'#eee5ce',heart:'#e8b52d',disk:.0058,weight:.018,density:115},
 'Meadow Buttercup':{h:.235,r:.019,lean:.017,leaves:3,petals:5,foliage:'#46833b',tip:'#ffcf28',base:'#ec9d16',heart:'#dca022',disk:.0044,weight:.018,density:64},
};
class MeshSink {
  count=0; positions=[];normals=[];colors=[];indices=[];alpha=[];
  vertex(p,n,u,v,c){this.count++;this.positions.push(p.x,Math.max(0,p.y),p.z);this.normals.push(...n);this.colors.push(c.r,c.g,c.b);this.alpha.push(v<.5?.18:0);}
  quad(a,b,c,d){this.indices.push(a,b,c,a,c,d);}
  geometry(){const g=new T.BufferGeometry();g.setAttribute('position',new T.Float32BufferAttribute(this.positions,3));g.setAttribute('normal',new T.Float32BufferAttribute(this.normals,3));g.setAttribute('color',new T.Float32BufferAttribute(this.colors,3));g.setIndex(this.indices);return g;}
}
function build(name,s,lod){
 const sink=new MeshSink();const p={detail:'normal',seed:113,variation:0,leaf:s.foliage,tips:s.foliage,mount:true,height:s.h,spread:1,lean:0};
 const b=makeBrush(sink,p,{},()=>.5);const stem=t=>V(s.lean*t*t,s.h*t,.004*Math.sin(Math.PI*t)*t);const head=stem(1);
 const isD=name==='Common Daisy',isP=name==='Field Poppy',isN=name==='Baby Blue Eyes',isB=name==='Meadow Buttercup';
 const [sr,sc]=[[4,5],[2,4],[1,3]][lod];
 b.sweep(stem,t=>(isP?.0022:isB?.0016:.0012)*(1-.45*t),C(s.foliage),{rows:sr,cols:sc});
 // Species-specific leaves: basal spoon rosette, lobed cauline leaves, or spreading pairs.
 const leafCount=lod===2?(isD?4:2):s.leaves;
 for(let i=0;i<leafCount;i++){
   const angle=i*golden+.35, t=isD?0:isN?.12+.12*(i%3):.14+.19*i;
   const at=stem(t), length=isD?.035+.006*Math.sin(i*1.8):isN?.044-.003*(i%2):isP?.061-.008*i:.044-.006*i;
   const rise=isD?.012+.007*(i%3):isN?.022:isP?.035:.027;
   const width=isD?.008:isN?.010:isP?.012:.009;
   if(isB){
     // Buttercup's lower leaves are divided into three distinct lobes.
     const a=at.clone().add(V(Math.cos(angle)*.018,.012,Math.sin(angle)*.018));
     b.stem(at,a,.001,.0006,C(s.foliage),{rows:1,cols:3});
     for(let k=-1;k<=1;k++)b.blade(a,angle+k*.84,length*(k===0?.70:.52),rise*.55,width*.73,C(s.foliage),{rows:lod===0?3:2,cols:2,arch:.009,fold:.26,power:.48,edge:(t,x)=>1-.26*Math.abs(x)*(.5+.5*Math.cos(5*Math.PI*t))});
     continue;
   }
   if(isN){
     // Paired, low-spreading leaves on short petioles; a different habit from poppy.
     const a=at.clone().add(V(Math.cos(angle)*.014,.004,Math.sin(angle)*.014));
     b.stem(at,a,.0009,.00055,C(s.foliage),{rows:1,cols:3});
     for(let k of [-1,1])b.blade(a,angle+k*.50,length*.66,rise*.5,width*.80,C(s.foliage),{rows:lod===0?4:2,cols:2,arch:.009,fold:.18,power:.48,edge:(t,x)=>1-.24*Math.abs(x)*(.5+.5*Math.cos(5*Math.PI*t))});
     continue;
   }
   b.blade(at,angle,length,rise,width,C(s.foliage),{rows:lod===0?(isP||isB?6:4):2,cols:2,arch:isD?.014:.012,fold:.26,twist:.22*Math.cos(i),power:isD?.42:.58,flare:isD?.8:.0,edge:(t,x)=>isP||isB?1-.40*Math.abs(x)*(.5+.5*Math.cos(6*Math.PI*t)):isN?1-.24*Math.abs(x)*(.5+.5*Math.cos(4*Math.PI*t)):1});
 }
 // Petals are separate curved surfaces, not decals. Parameterisation maintains
 // identical organ positions across LODs; reduce tessellation before organ count.
 const N=isD&&lod===2?8:s.petals, rows=lod===0?(isP?6:isD?3:4):lod===1?2:(isD?1:2), cols=lod===0?(isD?2:4):2;
 for(let i=0;i<N;i++){
   const angle=i*tau/N+.16, d=V(Math.cos(angle),0,Math.sin(angle)), side=V(-d.z,0,d.x);
   const r=s.r*(1+.045*Math.sin(i*2.17));
   b.patch(rows,cols,2,(u,t)=>{
     const x=2*u-1, abs=Math.abs(x);
     // Width opens quickly, stays broad, then rounds the outer edge.
     const w=isD?r*(.052+.062*Math.sin(Math.PI*t*.85))*(lod===2?1.7:1):r*((isP?.10:.045)+(isP?.57:isN?.38:.36)*Math.sin(Math.PI*t*.68));
     const start=isD?s.disk*.80:isP?s.disk*.30:s.disk*.45;
     const radial=start+(r-start)*t-(isP?.12:isD?.07:.13)*r*abs*abs*t*t;
     const cup=isP?r*(.34*t*t+.07*x*x*t):isN?r*(.10*t*t+.04*x*x*t):isD?r*(-.08*t+.02*x*x):r*(.29*t*t+.05*x*x*t);
     const rim=(isP?.038:isN?.014:.009)*r*Math.sin(4*x+i)*t*t;
     const q=head.clone().addScaledVector(d,radial).addScaledVector(side,x*w).add(V(0,cup+rim,0));
     const base=C(s.base), tip=C(s.tip);
     const fade=isP?Math.min(1,t*3.2):isN?Math.min(1,Math.max(0,(t-.16)*1.45)):Math.min(1,t*2.2);
     const c=base.lerp(tip,fade).multiplyScalar(1-.075*abs*abs+.04*Math.sin(i*2.6));
     return [q,c];
   });
 }
 const dr=s.disk; b.bead(head.clone().add(V(0,isP?.002:isD?.0022:.0018,0)),dr,isP?.004:isD?.0038:.0026,C(s.heart),{rows:lod===0?3:2,cols:lod===0?(isD?12:8):lod===1?6:4,paint:(t,a,c)=>c.clone().multiplyScalar(.75+.27*t+.07*Math.cos(a*5))});
 // Use brush's native final normals and seam smoothing, but preserve physical
 // coordinates; do not recenter each LOD around its own silhouette.
 p.height=Math.max(...sink.positions.filter((_,i)=>i%3===1));
 const g=b.finish().foliage, pos=g.attributes.position,norm=g.attributes.normal,col=g.attributes.color;
 const positions=[],normals=[],colors=[];
 for(let i=0;i<pos.count;i++){
   const n=V().fromBufferAttribute(norm,i);if(n.lengthSq()<1e-10)throw Error(`${name} zero normal ${i}`);
   positions.push({x:-pos.getX(i),y:pos.getY(i),z:pos.getZ(i)});normals.push({x:-n.x,y:n.y,z:n.z});colors.push({r:Math.min(1,Math.max(0,col.getX(i))),g:Math.min(1,Math.max(0,col.getY(i))),b:Math.min(1,Math.max(0,col.getZ(i))),a:sink.alpha[i]});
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
 writeFileSync(join(out,name+'.wgplant'),JSON.stringify({version:1,colorsAreSRGB:false,lods})+'\n');
 console.log(name, h.toFixed(3),(2*r).toFixed(3),lods.map(l=>`${l.positions.length}v/${l.indices.length/3}t`).join(' | '));
}

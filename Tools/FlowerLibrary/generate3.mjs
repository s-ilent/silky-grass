// World Grass supporting groundcover collection: authored organ geometry using Plant Lab's
// upstream TreeGen makeBrush (not stock plant meshes or textured cards).
// Usage: node generate3.mjs /path/to/ProcThreeTree-main output-directory
import {resolve,join} from 'node:path';
import {pathToFileURL} from 'node:url';
import {mkdirSync,writeFileSync} from 'node:fs';
const upstream=resolve(process.argv[2]),out=resolve(process.argv[3]);
const T=await import(pathToFileURL(join(upstream,'node_modules/three/build/three.module.js')));
const {makeBrush}=await import(pathToFileURL(join(upstream,'src/nature/brush.js')));
const V=(x=0,y=0,z=0)=>new T.Vector3(x,y,z), C=s=>new T.Color(s), tau=Math.PI*2, golden=2.399963229728653;
const specs={
 'Woodland Fern':{h:.32,foliage:'#507a36'},
 'Meadow Foxtail':{h:.46,foliage:'#738442'},
 'Cotton Grass':{h:.35,foliage:'#657b42'},
 'Broadleaf Plantain':{h:.105,foliage:'#52793a'},
};
class MeshSink {
 count=0; positions=[]; normals=[]; colors=[]; indices=[]; alpha=[];
 vertex(p,n,u,v,c){this.count++;this.positions.push(p.x,Math.max(0,p.y),p.z);this.normals.push(...n);this.colors.push(c.r,c.g,c.b);this.alpha.push(v<.5?.18:0);}
 quad(a,b,c,d){this.indices.push(a,b,c,a,c,d);}
 geometry(){const g=new T.BufferGeometry();g.setAttribute('position',new T.Float32BufferAttribute(this.positions,3));g.setAttribute('normal',new T.Float32BufferAttribute(this.normals,3));g.setAttribute('color',new T.Float32BufferAttribute(this.colors,3));g.setIndex(this.indices);return g;}
}
function build(name,s,lod){
 const sink=new MeshSink(),p={detail:'normal',seed:113,variation:0,leaf:s.foliage,tips:s.foliage,mount:true,height:s.h,spread:1,lean:0};
 const b=makeBrush(sink,p,{},()=>.5),green=C(s.foliage);
 const polar=(a,r,y=0)=>V(Math.cos(a)*r,y,Math.sin(a)*r);
 const stem=(path,r)=>b.sweep(path,t=>r*(1-.57*t),green,{rows:[5,3,2][lod],cols:[5,4,3][lod]});
 const leaf=(at,a,len,rise,w,opts={})=>b.blade(at,a,len,rise,w,green,{rows:[4,3,2][lod],cols:2,arch:len*.14,fold:.15,power:.64,...opts});
 if(name==='Woodland Fern'){
   // Pinnate fronds: a curved rachis with paired, tapering pinnae. The same
   // five frond axes survive all LODs; coarsen leaflet rows and pair count.
   for(let i=0;i<5;i++){
     const a=i*golden+.22, reach=.23+.035*Math.sin(i*2.2),height=.20+.065*Math.cos(i*1.7);
     const path=t=>polar(a,reach*t**1.25,height*(.95*Math.sin(t*Math.PI*.66)+.30*t));
     b.sweep(path,t=>.0017*(1-.75*t),green,{rows:[5,3,2][lod],cols:3});
     const pairs=[8,6,4][lod];
     for(let j=0;j<pairs;j++){
       const t=.20+.72*j/pairs,at=path(t),len=.078*Math.sin(Math.PI*(.09+.87*t))*(1-.10*i/5);
       for(const sign of [-1,1]){
         const phi=a+sign*(1.11-.47*t);
         leaf(at,phi,len,.008+.014*(1-t),len*.18,{rows:lod===0?3:2,cols:1,arch:.008,curve:sign*.006,power:.57,flare:-.15,edge:(u,x)=>1-.10*Math.abs(x)*Math.cos(u*6*Math.PI),paint:(u,x,c)=>c.clone().multiplyScalar(.87+.17*u+.07*Math.exp(-x*x*28))});
       }
     }
     leaf(path(.88),a,.045,.006,.009,{rows:2,arch:.002});
   }
 }else if(name==='Meadow Foxtail'){
   // Long leaves from a basal tuft and three elongated, tapered seed spikes.
   for(let i=0;i<5;i++)leaf(V(),i*golden,.11+.045*(i%3),.17+.045*(i%2),.0065,{arch:.065,twist:.22*Math.sin(i),fold:.28,rows:[5,3,2][lod],power:.55});
   for(let i=0;i<3;i++){
     const a=i*tau/3+.6,h=s.h*(.81+.085*i),r=.06+.012*i,path=t=>polar(a,r*t*t,h*t);
     stem(path,.0017);leaf(path(.38),a+.65,.11,.11,.005,{arch:.035,rows:[4,3,2][lod]});
     const top=path(1),axis=polar(a,.25,.97).normalize(),start=top.clone().addScaledVector(axis,-.067);
     const tip=top.clone().addScaledVector(axis,.018),seed=C('#b5ad6e');
     b.sweep(t=>start.clone().lerp(tip,t),t=>.0006+.0074*Math.sin(Math.PI*t)**.57,seed,{tile:2,rows:[7,5,3][lod],cols:[7,5,4][lod],sculpt:(pt,center,t,phi)=>center.clone().lerp(pt,1+.10*Math.cos(phi*5+t*34)),paint:(t,phi,c)=>C('#787f42').lerp(c,.43+.57*t).multiplyScalar(.88+.12*Math.cos(phi*5+t*29))});
     // Near spikes have a silhouette of tiny overlapping tapered spikelets.
     if(lod===0)for(let j=0;j<8;j++){
       const t=.13+.73*j/8,phi=j*golden,at=start.clone().lerp(tip,t).add(polar(phi,.005*Math.sin(Math.PI*t)));
       b.blade(at,phi,.006,.012,.0016,seed,{tile:2,rows:2,cols:1,arch:.001,fold:.18});
     }
   }
 }else if(name==='Cotton Grass'){
   // Eriophorum-like cotton heads; opaque irregular clumps approximate the
   // fibrous mass rather than tracing thousands of hairs or using alpha cards.
   for(let i=0;i<5;i++)leaf(V(),i*golden,.085+.018*(i%2),.17+.03*(i%3),.0038,{arch:.045,fold:.23,rows:[4,3,2][lod]});
   for(let i=0;i<3;i++){
     const a=i*tau/3+.4,h=s.h*(.80+.09*i),r=.05+.012*i,path=t=>polar(a,r*t*t,h*t);stem(path,.0015);
     const at=path(1),axis=polar(a,.21,.98).normalize(),white=C('#f2f1de');
     b.bead(at,.015,.020,white,{axis,tile:2,rows:[4,3,3][lod],cols:[7,6,5][lod],shape:(z,phi)=>1+.09*Math.cos(phi*5+z*7),paint:(t,phi,c)=>C('#b3b6a0').lerp(c,Math.min(1,t*2.9))});
     const count=[5,4,3][lod];
     for(let j=0;j<count;j++){
       const phi=j*golden,pt=at.clone().add(polar(phi,.010,.006*Math.sin(j*2.4))),dir=polar(phi,.72,.69).normalize();
       b.bead(pt,.0075,.018,white,{axis:dir,tile:2,rows:2,cols:lod===0?5:3,shape:(z,a)=>1+.11*Math.cos(a*3+z*5),paint:(t,a,c)=>C('#c9cbb7').lerp(c,Math.min(1,t*2.4))});
     }
     // Sparse tapered tufts break up the compact wool silhouette. All are
     // individually modelled opaque surfaces, not alpha-tested fibre cards.
     const wisps=[10,6,0][lod];
     for(let j=0;j<wisps;j++){
       const phi=j*golden,base=at.clone().add(polar(phi,.009,.009*Math.sin(j*1.6)));
       b.blade(base,phi,.011+.003*Math.sin(j*2),.009+.004*Math.cos(j*1.2),.0009,white,{tile:2,rows:2,cols:1,arch:.004,power:.85,paint:(t,x,c)=>C('#c6c9b4').lerp(white,Math.min(1,t*2.4))});
     }
   }
 }else if(name==='Broadleaf Plantain'){
   // Broad, ribbed basal leaves with no inflorescence: a low, spreading rosette.
   for(let i=0;i<7;i++){
     const a=i*golden+.3,outer=i<4,len=outer?.105+.015*Math.sin(i*2):.071+.009*Math.sin(i),rise=outer?.023:.073,pt=polar(a,.021,outer?.009:.022);
     b.stem(V(),pt,.0017,.0012,green,{rows:1,cols:3});
     leaf(pt,a,len,rise,outer?.032:.021,{rows:[5,4,3][lod],cols:[4,2,2][lod],arch:outer?.026:.017,power:.48,fold:.12,flare:.24,twist:.12*Math.sin(i),edge:(t,x)=>1-.055*Math.abs(x)*Math.cos(t*10*Math.PI),paint:(t,x,c)=>{
       // Converging longitudinal ribs are pigment, with a folded midrib.
       const v=Math.exp(-Math.pow((Math.abs(x)-.62)/.10,2))*.11+Math.exp(-Math.pow(x/.10,2))*.19;
       return c.clone().lerp(C('#a0b87a'),v*(.6+.4*Math.sin(Math.PI*t)));
     }});
   }
 }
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

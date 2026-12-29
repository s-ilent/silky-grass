// Adapter for the upstream makeBrush API. Generic mesh sink only; all
// botanical surfaces, stems and texture maps come from TreeGen Studio.
export async function nativeBrush({T,api,imp,recipe,parameters},author){
 const {makeBrush}=await imp('src/nature/brush.js');
 const {nature}=await imp('src/nature/catalog.js');
 const {random}=await imp('src/random.js');
 const p=api.rules(recipe),m={...nature[p.species],...recipe.natureOverrides};
 if(!m.form)throw Error('Expected a native nature species');
 class MeshSink {
   count=0; positions=[]; normals=[]; colors=[]; uvs=[]; indices=[];
   vertex(p,n,u,v,c){this.count++;this.positions.push(...p);this.normals.push(...n);this.colors.push(c.r,c.g,c.b);this.uvs.push(u,v);}
   quad(a,b,c,d){this.indices.push(a,b,c,a,c,d);}
   geometry(){
     const g=new T.BufferGeometry();
     for(const [k,a,n] of [['position',this.positions,3],['normal',this.normals,3],['color',this.colors,3],['uv',this.uvs,2]])
       g.setAttribute(k,new T.Float32BufferAttribute(a,n));
     g.setIndex(this.indices);return g;
   }
 }
 const sink=new MeshSink();
 const b=makeBrush(sink,p,m,random(p.seed));
 // Economical blades: native geometry, with the tiny end rows collapsed
 // to one point each. Do not change the sampling of detailed recipes.
 if(parameters.economy){
   const blade=b.blade;
   b.blade=(at,a,length,rise,width,c,opts={})=>{
     const start=sink.count, ix=sink.indices.length;
     const rows=opts.rows, cols=opts.cols;
     const tip=blade(at,a,length,rise,width,c,opts);
     if(!Number.isInteger(rows)||!Number.isInteger(cols))return tip;
     if(sink.count-start!==(rows+1)*(cols+1))throw Error('unexpected blade grid');
     const remap=new Map();
     for(const row of [0,rows]){
       const first=start+row*(cols+1), center=first+Math.floor(cols/2);
       for(const [array,stride] of [[sink.positions,3],[sink.colors,3],[sink.uvs,2]]){
         for(let k=0;k<stride;k++){
           let sum=0;for(let j=0;j<=cols;j++)sum+=array[(first+j)*stride+k];
           array[center*stride+k]=sum/(cols+1);
         }
       }
       for(let j=0;j<=cols;j++)remap.set(first+j,center);
     }
     const tail=sink.indices.splice(ix);
     for(let i=0;i<tail.length;i+=3){
       const [a,b,c]=tail.slice(i,i+3).map(j=>remap.get(j)??j);
       if(a!==b&&b!==c&&c!==a)sink.indices.push(a,b,c);
     }
     return tip;
   };
 }

 await author(b,{T,api,imp,p,m,parameters});
 const result=b.finish(),maps=api.generateMaps(p,'leaf');
 if(parameters.economy){
   const g=result.foliage, remap=new Map(),indices=Array.from(g.index.array,j=>{
     if(!remap.has(j))remap.set(j,remap.size);
     return remap.get(j);
   }), compact=new T.BufferGeometry();
   for(const [name,a] of Object.entries(g.attributes)){
     const out=new Float32Array(remap.size*a.itemSize);
     for(const [old,id] of remap)for(let k=0;k<a.itemSize;k++)out[id*a.itemSize+k]=a.array[old*a.itemSize+k];
     compact.setAttribute(name,new T.BufferAttribute(out,a.itemSize));
   }
   compact.setIndex(indices);compact.computeBoundingBox();compact.computeBoundingSphere();
   result.foliage=compact;g.dispose();
 }
 const mat=new T.MeshStandardMaterial({map:maps.albedo,normalMap:maps.normal,roughnessMap:maps.orm,metalnessMap:maps.orm,vertexColors:true,side:T.DoubleSide});
 return {mesh:new T.Mesh(result.foliage,mat),stats:{nativePatches:result.leaves}};
}

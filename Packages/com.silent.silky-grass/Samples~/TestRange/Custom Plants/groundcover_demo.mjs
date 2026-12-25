import {nativeBrush} from './native_brush.mjs';
export async function build(ctx){
 return nativeBrush(ctx, (b,{T,parameters})=>{
 const V=(x=0,y=0,z=0)=>new T.Vector3(x,y,z), C=x=>new T.Color(x);
 const a=parameters.type, tau=Math.PI*2, gold=2.3999632297;
 if(a==='tussock'){
   for(let i=0;i<5;i++){
     const ang=i*gold, len=.12+.075*(i%3), rise=.22-.023*i;
     b.blade(V(),ang,len,rise,.012+.003*(i%2),C('#719a46'),{rows:3,cols:2,arch:.12,fold:.28,curve:.04*Math.sin(i),twist:.45*Math.cos(i),power:.48});
   }
 }else if(a==='rosette'){
   for(let i=0;i<5;i++){
     const ang=i*gold, len=.15+.018*(i%3),rise=.025+.014*(i%3);
     b.blade(V(),ang,len,rise,.038+.004*(i%2),C(i%2?'#568632':'#719c3f'),{rows:3,cols:2,arch:.045,fold:.23,curve:.015*Math.sin(i),twist:.2*Math.cos(i),power:.56,flare:.2});
   }
 }else if(a==='poppy'){
   const tip=V(.025,.28,-.015), root=V();
   b.sweep(t=>V(.025*t*t,.28*t,-.015*t*t),t=>.0038-.0017*t,C('#557c35'),{rows:2,cols:3});
   b.blade(V(.003,.07,-.001),1.3,.074,.038,.014,C('#649039'),{rows:2,cols:2,arch:.018,fold:.22,power:.55,edge:(t,x)=>1+.14*Math.sin(5*Math.PI*t)*Math.abs(x)});
   // Four broad petals on the same cupped corolla; native patch tessellation.
   for(let i=0;i<4;i++){
     const ang=i*tau/4+.12, d=V(Math.cos(ang),0,Math.sin(ang)), side=V(-d.z,0,d.x);
     b.patch(2,3,2,(u,t)=>{
       const x=2*u-1,w=.041*(.16+.84*Math.sin(t*Math.PI*.65));
       const q=tip.clone().addScaledVector(d,.005+.057*t-.007*t*x*x).addScaledVector(side,x*w).add(V(0,.019*t*t+.007*x*x,0));
       return [q,C('#ec482a').multiplyScalar(.58+.42*t)];
     });
   }
   b.bead(tip.clone().add(V(0,.004,0)),.009,.007,C('#302529'),{rows:2,cols:5});
 }
 });
}

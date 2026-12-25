// Schweber dürfen nie in der Wolke verschwinden, auch wenn die Wolken weiterziehen: 60 Längengrade, vier Uhrstände, bis 2 min nach dem Setzen. Erwartet: überall 0.
// Aufruf: node tests/playthrough.mjs --w 320 --h 180 --quality niedrig --eval "$(grep -v '^//' tests/eval/herd.js | tr '\n' ' ')"
const st=g.get('story'); g.headless=true; void st.go('m4','wolken'); const ch=new MessageChannel(),q=[]; ch.port1.onmessage=()=>q.shift()?.(); const macro=()=>new Promise(r=>{q.push(r);ch.port2.postMessage(0);});
void st.debug.autoplay({from:'m4',stage:'wolken',until:'m5',limit:300,fresh:false});
const cl=g.get('cloudlife')??g.systems.find(s=>s.jupiter); const C=g.get('clouds'); let k=0; while(!(cl.jupiter.placed) && k++<9000){ g.headless = k%40>2; g.tick(performance.now(),.05); await macro(); if(k%50==0) await real(5); }
const H=cl.jupiter,U=C.constructor; const V3=g.ship.pos.constructor; const info={k,t:g.time,alt:g.ship.alt,placed:H.placed};
let ut=null; for(const s of g.systems) if(s&&s.uTime) ut=s.uTime;
const p0=g.ship.pos.clone(), q0=g.ship.quat.clone(), rows=[]; const Y=new V3(0,1,0); const qr=g.ship.quat.clone();
const prof=()=>{ const s=g.ship.pos, h=H.pos; const d=x=>+C.density(x).toFixed(2); const line=[0,.2,.4,.6,.8,1].map(f=>d(s.clone().lerp(h,f))); return line; };

let T=null; g.scene.traverse(o=>{const m=o.material; if(!T&&m&&m.uniforms&&m.uniforms.uTime) T=m.uniforms.uTime;}); info.ut=T&&T.value; const out={};
for(const base of [T.value,800,1700,2600]) { const cnt={}; for(let i=0;i<60;i++){ T.value=base; qr.setFromAxisAngle(Y,i*Math.PI/30); g.ship.pos.copy(p0).applyQuaternion(qr); g.ship.quat.copy(q0).premultiply(qr); H.place(C); C.clearing.r=11000; for(const dt of [0,15,30,60,90,120]){ T.value=base+dt; const h=H.pos; const n=h.clone().normalize(); const near=[0,1,2,3].map(j=>C.density(h.clone().addScaledVector(n,[0,-1200,0,0][j]).addScaledVector(g.ship.pos.clone().sub(h).normalize(),[0,0,900,2200][j]))); const bad=Math.max(...near)>.05; cnt[dt]=(cnt[dt]||0)+(bad?1:0);} } out['uTime '+Math.round(base)]=cnt; }
return {info,out};

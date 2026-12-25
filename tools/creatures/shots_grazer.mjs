const at = (k, cam, look) => `const g=kit.creature.flock.slice().sort((a,b)=>Math.hypot(a.x,a.z)-Math.hypot(b.x,b.z))[${k}];const s=Math.sin(g.heading),c=Math.cos(g.heading);const y=kit.creature.ceil(g.x,g.z);const f=(r,u,w)=>[g.x+c*r+s*w,y+u,g.z-s*r+c*w];return {cam:f(${cam}),look:f(${look})}`;
const S = { warm: { name: '_', t: 14 }, side: { name: 'g_side', js: at(0, [1.25, -0.42, 0.5], [0, -0.12, 0]), fov: 45 }, front: { name: 'g_front', js: at(1, [0.35, -0.55, 1.3], [0, -0.12, 0.1]), fov: 42 },
  flock: { name: 'g_flock', js: at(0, [2.4, -1.3, 2.6], [-1, 0.1, -1]), fov: 60 }, close: { name: 'g_close', js: at(2, [0.9, -0.42, 0.55], [0, -0.17, 0.05]), fov: 45 } };
console.log(JSON.stringify((process.argv[2] ? process.argv[2].split(',') : Object.keys(S)).map((k) => S[k])));
